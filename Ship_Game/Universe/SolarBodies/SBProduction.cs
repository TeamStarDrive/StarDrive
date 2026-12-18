using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using SDGraphics;
using Vector2 = SDGraphics.Vector2;
using SDUtils;
using System.Linq;
using Ship_Game.Data.Serialization;
using Ship_Game.ExtensionMethods;

namespace Ship_Game.Universe.SolarBodies
{
    // Production facilities
    [StarDataType]
    public class SBProduction
    {
        [StarData] readonly Planet P;
        Empire Owner => P.Owner;

        public bool NotEmpty => ConstructionQueue.NotEmpty;
        public bool Empty => ConstructionQueue.IsEmpty;
        public int Count => ConstructionQueue.Count;

        /// <summary>
        /// The Construction queue should be protected
        /// If you want to remove items from this array, use the Cancel method!
        /// </summary>
        [StarData] readonly Array<QueueItem> ConstructionQueue = new();

        // Cached cross-thread snapshot (see GetConstructionQueueSnapshot). Rebuilt lazily only
        // when the queue's membership/order changes, so per-frame UI readers don't allocate.
        QueueItem[] CachedQueueSnapshot;
        bool QueueSnapshotDirty = true;

        float ProductionHere
        {
            get => P.ProdHere;
            set => P.ProdHere = value;
        }

        [StarData] float SurplusThisTurn;
        
        [StarDataConstructor]
        public SBProduction(Planet planet)
        {
            P = planet;
        }

        public IReadOnlyList<QueueItem> GetConstructionQueue()
        {
            return ConstructionQueue;
        }

        // Thread-safe snapshot for cross-thread (UI) readers. The live queue is
        // mutated on the sim thread under lock(ConstructionQueue), so UI code must
        // not iterate GetConstructionQueue() directly or it can index a shrinking list.
        // The snapshot array is cached and only rebuilt when the queue's membership or
        // order changed (QueueSnapshotDirty), so per-frame UI Draw doesn't re-allocate.
        public QueueItem[] GetConstructionQueueSnapshot()
        {
            lock (ConstructionQueue)
            {
                if (QueueSnapshotDirty || CachedQueueSnapshot == null)
                {
                    CachedQueueSnapshot = ConstructionQueue.IsEmpty ? Empty<QueueItem>.Array : ConstructionQueue.ToArray();
                    QueueSnapshotDirty = false;
                }
                return CachedQueueSnapshot;
            }
        }

        // Rush button is used only in debug mode for fast debug rush
        public bool RushProduction(int itemIndex, float maxAmount, bool rushButton = false)
        {
            // don't allow rush if we're crippled
            if (P.IsCrippled || ConstructionQueue.IsEmpty || Owner == null)
                return false;

            // dont charge rush fees if in debug and the rush button was clicked
            bool rushFees = !P.Universe.Debug || !rushButton;

            float amount = maxAmount.UpperBound(ProductionHere);
            if (rushFees && amount > Owner.Money)
                return false; // Not enough credits to rush

            // inject artificial surplus to instantly rush & finish production
            if (P.Universe.Debug && rushButton)
                amount = SurplusThisTurn = 1000;

            return ApplyProductionToQueue(maxAmount: amount, itemIndex, rushFees, immediate: rushButton);
        }

        // Spend up to `max` production for QueueItem
        // @return TRUE if all the production asked for was paid, which leaves the item unfinished when `max` is short of it
        bool SpendProduction(QueueItem q, float max, bool chargeFees)
        {
            float needed = q.ProductionNeeded;
            if (needed <= 0f) return true; // complete!

            float spendMax = Math.Min(needed, max); // how much can we spend?
            float spend = spendMax;

            MathExt.Consume(ref SurplusThisTurn, ref spend);
            P.Storage.ConsumeProduction(ref spend);

            float netSpend     = spendMax - spend;
            q.ProductionSpent += netSpend; // apply it
            if (chargeFees && (!P.Owner.isPlayer || !P.Universe.Debug))
                Owner.ChargeCreditsOnProduction(q, netSpend);

            // if we spent everything, this QueueItem is complete
            return spend <= 0f;
        }

        // @note `maxProduction` is a max limit, this method will attempt
        //       to consume no more than `maxAmount` from local production
        // @return true if at least some production was applied
        bool ApplyProductionToQueue(float maxAmount, int itemIndex, bool rushFees, bool immediate, int itemsAlongside = 0)
        {
            if (maxAmount <= 0.0f || ConstructionQueue.IsEmpty)
                return false;

            // terraformers past the planet's limit go before any production is spent on them; the item asked for keeps its place
            QueueItem asked = ConstructionQueue.Count > itemIndex ? ConstructionQueue[itemIndex] : null;
            DropTerraformersPastTheLimit();
            itemIndex = asked != null ? ConstructionQueue.IndexOfRef(asked) : -1;
            if (asked != null && itemIndex < 0)
                return false; // the item asked for was one of them

            // apply production to specified item
            if (itemIndex >= 0)
            {
                QueueItem item = ConstructionQueue[itemIndex];
                if (rushFees && (!P.OwnerIsPlayer || !P.Universe.Debug))
                {
                    SpendProduction(item, maxAmount, chargeFees: false);
                    Owner.ChargeRushFees(maxAmount, immediate);
                }
                else
                {
                    float spentBefore = item.ProductionSpent;
                    SpendProduction(item, maxAmount, chargeFees: true);
                    if (itemsAlongside > 0 && item.IsComplete)
                        SpendOnItemsBehind(itemIndex, maxAmount - (item.ProductionSpent - spentBefore), itemsAlongside);
                }
            }

            for (int i = 0; i < ConstructionQueue.Count;)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.isTroop && q.RefitTroop == null && !HasRoomForTroops()) // remove excess troops from queue
                {
                    Cancel(q);
                    continue; // this item was removed, so skip ++i
                }
                if (q.IsCancelled)
                {
                    Cancel(q);
                    continue; // this item was removed, so skip ++i
                }
                if (q.IsComplete)
                {
                    ProcessCompleteQueueItem(q);
                    continue; // this item was removed, so skip ++i
                }
                ++i;
            }

            return true;
        }

        // the planet keeps as many queued terraformers as it has room for, the first in the queue
        void DropTerraformersPastTheLimit()
        {
            if (!HasTerraformerQueued())
                return;
            int room = P.Terraformable ? P.TerraformerLimit - P.TerraformersHere : 0;
            for (int i = 0; i < ConstructionQueue.Count;)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.isBuilding && q.Building.IsTerraformer && room-- <= 0)
                    Cancel(q);
                else
                    ++i;
            }
        }

        bool HasTerraformerQueued()
        {
            for (int i = 0; i < ConstructionQueue.Count; ++i)
                if (ConstructionQueue[i] is { isBuilding: true, Building.IsTerraformer: true })
                    return true;
            return false;
        }

        // spends what is left on up to `count` items right behind a finished one, stopping at one about to be cancelled or at the first it does not finish
        void SpendOnItemsBehind(int index, float left, int count)
        {
            int troopRoom = TroopRoom() - TroopRoomTakenBy(ConstructionQueue[index]);
            for (int i = index + 1; i <= index + count && i < ConstructionQueue.Count && left > 0f; ++i)
            {
                QueueItem next = ConstructionQueue[i];
                if (next.IsCancelled)
                    return;
                if (next.isTroop && troopRoom <= 0)
                    return; // no room left for it once the items ahead of it are finished

                float spentBefore = next.ProductionSpent;
                SpendProduction(next, left, chargeFees: true);
                left -= next.ProductionSpent - spentBefore;
                if (!next.IsComplete)
                    return;
                troopRoom -= TroopRoomTakenBy(next);
            }
        }

        // the troop slots a finished item takes: one for a troop, and for a combat building the slots left on its tile
        static int TroopRoomTakenBy(QueueItem q)
        {
            if (q.isTroop)
                return 1;
            if (q.isBuilding && q.Building.CombatStrength > 0 && q.pgs != null && TroopsCanStandOn(q.pgs))
                return Math.Max(0, q.pgs.MaxAllowedTroops - q.pgs.TroopsHere.Count);
            return 0;
        }

        void ProcessCompleteQueueItem(QueueItem q)
        {
            bool ok = false;

            if (q.isBuilding)   ok = OnBuildingComplete(q);
            else if (q.isShip)  ok = OnShipComplete(q);
            else if (q.isTroop) ok = TrySpawnTroop(q);

            Finish(q, success: ok);
        }

        bool HasRoomForTroops()
        {
            foreach (PlanetGridSquare tile in P.TilesList)
            {
                if (tile.TroopsHere.Count < tile.MaxAllowedTroops && TroopsCanStandOn(tile))
                    return true;
            }
            return false;
        }

        // the troop slots left on the surface, as HasRoomForTroops counts them
        int TroopRoom()
        {
            int room = 0;
            foreach (PlanetGridSquare tile in P.TilesList)
            {
                if (TroopsCanStandOn(tile))
                    room += Math.Max(0, tile.MaxAllowedTroops - tile.TroopsHere.Count);
            }
            return room;
        }

        static bool TroopsCanStandOn(PlanetGridSquare tile) => tile.Building == null || tile.Building.CombatStrength == 0;

        bool OnBuildingComplete(QueueItem q)
        {
            // we can't place it...
            if (q.Building.Unique && P.BuildingBuilt(q.Building.BID))
            {
                Log.Warning($"Unique building {q.Building} already exists on planet {P}");
                return false;
            }
            if (!q.pgs.CanPlaceBuildingHere(q.Building))
            {
                Log.Warning($"We can no longer build {q.Building} at tile {q.pgs}");
                return false;
            }

            Building b = ResourceManager.CreateBuilding(P, q.Building.Name);
            b.IsPlayerAdded = q.IsPlayerAdded;
            q.pgs.PlaceBuilding(b, P);
            if (!P.Universe.P.SuppressOnBuildNotifications
                && !P.Universe.Screen.IsViewingColonyScreen(P)
                && P.OwnerIsPlayer
                && (q.IsPlayerAdded || q.Building.IsCapital))
            {
                P.Universe.Notifications.AddBuildingConstructed(P, b);
            }

            return true;
        }

        bool TrySpawnTroop(QueueItem q)
        {
            if (q.RefitTroop != null)
                return FinishTroopRefit(q);
            if (!ResourceManager.TryCreateTroop(Owner.QueuedTroopDesign(q.TroopType, q.TroopDesignName), Owner, out Troop troop))
                return false;
            if (!troop.PlaceNewTroop(P) && troop.Launch(P) == null)
                return false; // Could not find a place to the troop or launch it to space
            q.Goal?.NotifyMainGoalCompleted();
            return true;
        }

        bool FinishTroopRefit(QueueItem q)
        {
            if (!ResourceManager.TryCreateTroop(Owner.QueuedTroopDesign(q.TroopType, q.TroopDesignName), Owner, out Troop troop))
                return false;
            troop.Level = Math.Max(troop.Level, q.RefitTroop.Level);
            troop.HealTroop(troop.MaxHP);
            if (!BoardWaitingShip(q.Goal, troop) && !SendHome(q.RefitTroop.RefitHome, troop)
                && !troop.PlaceNewTroop(P) && troop.Launch(P) == null)
                return false;
            q.RefitTroop = null;
            return true;
        }

        public void LaunchRefittingSquads(Array<Ship> launched)
        {
            QueueItem[] items;
            lock (ConstructionQueue)
                items = ConstructionQueue.ToArray();
            for (int i = 0; i < items.Length; ++i)
            {
                Troop squad = items[i].RefitTroop;
                if (squad == null)
                    continue;
                items[i].RefitTroop = null;
                squad.RefitTo = null;
                if (squad.Launch(P) is Ship ship)
                    launched.Add(ship);
            }
        }

        void ReturnRefitSquad(Troop squad, Goal trip)
        {
            squad.RefitTo = null;
            if (Owner == null)
                return;
            if (squad.Loyalty != Owner)
                squad.ChangeLoyalty(Owner);
            if (!BoardWaitingShip(trip, squad) && !SendHome(squad.RefitHome, squad) && !squad.PlaceNewTroop(P))
                squad.Launch(P);
        }

        bool SendHome(Ship home, Troop squad)
        {
            if (home is not { Active: true, Dying: false } || home.Loyalty != Owner || home.TroopCount >= home.TroopCapacity)
                return false;
            if (squad.Launch(P) is not { } shuttle)
                return false;
            squad.RefitHome = home;
            shuttle.AI.OrderRebaseToShip(home);
            return true;
        }

        bool BoardWaitingShip(Goal trip, Troop squad)
        {
            if (trip is not RefitShipSquads { TakesSquadsBack: true } refit || refit.OldShip.TroopCount >= refit.OldShip.TroopCapacity)
                return false;
            if (refit.ShipNear)
            {
                squad.LandOnShip(refit.OldShip);
                return true;
            }
            if (squad.Launch(P) is not { } shuttle)
                return false;
            squad.RefitHome = refit.OldShip;
            shuttle.AI.OrderRebaseToShip(refit.OldShip);
            return true;
        }

        public bool BuildsTroopDesign(string designName)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                    if (ConstructionQueue[i].isTroop
                        && string.Equals(ConstructionQueue[i].TroopDesignName, designName, StringComparison.OrdinalIgnoreCase))
                        return true;
            return false;
        }

        public void RepriceTroopDesign(string designName)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                {
                    QueueItem q = ConstructionQueue[i];
                    if (!q.isTroop || !string.Equals(q.TroopDesignName, designName, StringComparison.OrdinalIgnoreCase)
                        || Owner.QueuedTroopDesign(q.TroopType, q.TroopDesignName) is not { } built)
                        continue;
                    q.Cost = q.RefitTroop != null ? Owner.TroopRefitCost(q.RefitTroop, built) : Owner.TroopDesignActualCost(built);
                }
        }

        public void MoveRefitSquadStrengthsWithMax(Empire owner, float before)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                    if (ConstructionQueue[i].RefitTroop is { } squad && squad.Loyalty == owner)
                        squad.MoveStrengthWithMax(before);
        }

        public int SquadsRefittingFor(Goal trip)
        {
            int count = 0;
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                    if (ConstructionQueue[i].RefitTroop != null && ConstructionQueue[i].Goal == trip)
                        ++count;
            return count;
        }

        public int SquadsRefitting => CountRefittingSquads(forGarrison: false);

        public int GarrisonSquadsRefitting => CountRefittingSquads(forGarrison: true);

        int CountRefittingSquads(bool forGarrison)
        {
            int count = 0;
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                {
                    QueueItem q = ConstructionQueue[i];
                    if (q.RefitTroop != null && (!forGarrison || q.TroopStaysHere))
                        ++count;
                }
            return count;
        }

        public void HoldRefitHomes(HashSet<Ship> holds, Predicate<Ship> live)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                {
                    Troop squad = ConstructionQueue[i].RefitTroop;
                    if (squad?.RefitHome == null)
                        continue;
                    if (live(squad.RefitHome))
                        holds.Add(squad.RefitHome);
                    else
                        squad.RefitHome = null;
                }
        }

        public void ReleaseSquadsOf(Goal trip)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                    if (ConstructionQueue[i].RefitTroop != null && ConstructionQueue[i].Goal == trip)
                        ConstructionQueue[i].Goal = null;
        }

        bool OnShipComplete(QueueItem q)
        {
            if (!ResourceManager.ShipTemplateExists(q.ShipData.Name))
                return false;

            Vector2 launchPos = GetLaunchPos(q, out bool fromShipyard);

            Ship shipAt = fromShipyard ? Ship.CreateShipAtShipyard(P.Universe, q.ShipData.Name, Owner, launchPos, P)
                                       : Ship.CreateShipNearPlanet(P.Universe, q.ShipData.Name, Owner, P, true);

            q.Goal?.ReportShipComplete(shipAt);
            if (q.Goal is BuildConstructionShip || q.Goal is BuildOrbital)
            {
                shipAt.VanityName = q.ShipData.Name;
                shipAt.AI.SetPriorityOrder(true);
            }

            if (shipAt.IsFreighter)
            {
                shipAt.DownloadTradeRoutes(q.TradeRoutes);
                shipAt.TransportingFood        = true;
                shipAt.TransportingProduction  = true;
                shipAt.TransportingColonists   = true;
                shipAt.AllowInterEmpireTrade   = true; 
                shipAt.AreaOfOperation         = q.AreaOfOperation;
                shipAt.TransportingColonists  &= q.TransportingColonists;
                shipAt.TransportingFood       &= q.TransportingFood;
                shipAt.TransportingProduction &= q.TransportingProduction;
                shipAt.AllowInterEmpireTrade  &= q.AllowInterEmpireTrade;
                Owner.LoadFreighterAtColony(shipAt, P);
            }

            if (shipAt.ShipData.IsColonyShip)
            {
                float amount = shipAt.CargoSpaceFree.UpperBound(P.Population / 10);
                P.Population -= shipAt.LoadColonists(amount);
            }

            return true;
        }

        Vector2 GetLaunchPos(QueueItem q, out bool fromShipyard)
        {
            if (q.LaunchShipyard is { Active: true, Dying: false, Dismantling: false } shipyard && shipyard.Loyalty == Owner && shipyard.GetTether() == P)
            {
                fromShipyard = true;
                return shipyard.Position.GenerateRandomPointInsideCircle(50, Owner.Random);
            }

            if (q.LaunchFromPlanet)
            {
                fromShipyard = false;
                return P.Position;
            }

            return P.GetLaunchPosition(out fromShipyard);
        }

        // Applies available production to production queue
        public void AutoApplyProduction(float surplusFromPlanet)
        {
            // surplus will be reset every turn and consumed at first opportunity
            SurplusThisTurn = surplusFromPlanet;
            DropTerraformersPastTheLimit(); // so the head of the queue that gets the turn's production is an item that stays
            if (ConstructionQueue.IsEmpty || P.IsSabotaged)
                return; // Massive sabotage to planetary facilities or no items

            float percentToApply = P.RecentCombat ? 0.1f : 1f; // Ongoing combat is hindering logistics
            float limitSpentProd = P.LimitedProductionExpenditure(P.CurrentProductionToQueue);
            ApplyProductionToQueue(maxAmount: limitSpentProd * percentToApply, 0, rushFees: false, immediate: false, itemsAlongside: ItemsFinishedPerTurn - 1);
            TryPlayerRush();
        }

        // a colony finishes up to its infrastructure in queue items each turn, at least one
        int ItemsFinishedPerTurn => Math.Max(1, (int)P.InfraStructure);

        void TryPlayerRush() // Apply rush if player marked items as continuous rush
        {
            if (!P.OwnerIsPlayer || Count == 0 || P.IsCrippled)
                return;

            QueueItem item = ConstructionQueue[0];
            if (item.Rush || Owner.RushAllConstruction)
            {
                float prodToRush = item.ProductionNeeded.UpperBound(P.ProdHere);
                if (prodToRush * GlobalStats.Defaults.RushCostPercentage + 1000 < P.Universe.Player.Money)
                    RushProduction(0, prodToRush);
            }
        }

        // @return TRUE if building was added to CQ,
        //         FALSE if `where` is occupied or if there is no free random tiles
        public bool Enqueue(Building b, PlanetGridSquare where = null, bool playerAdded = false)
        {
            if ((b.Unique || b.BuildOnlyOnce) && P.BuildingBuiltOrQueued(b))
                return false; // unique building already built

            var qi = new QueueItem(P)
            {
                IsPlayerAdded   = playerAdded,
                isBuilding      = true,
                IsMilitary      = b.IsMilitary,
                IsTerraformer   = b.IsTerraformer,
                Building        = b,
                pgs             = where,
                Cost            = b.ActualCost(P.Owner),
                ProductionSpent = 0.0f,
                NotifyOnEmpty   = false,
                Rush            = P.Owner.RushAllConstruction,
                QType           = QueueItemType.Building
            };

            if (b.AssignBuildingToTile(b, ref where, P))
            {
                where.SetQueueItem(qi);
                qi.pgs = where; // reset PGS if we got a new one
                AddToQueueAndPrioritize(qi);
                if (b.BuildOnlyOnce)
                    P.Owner.OnePerEmpireQueued(b.BID);
                P.RefreshBuildingsWeCanBuildHere();
                return true;
            }

            return false;
        }

        public void Enqueue(QueueItemType type, IShipDesign orbital, IShipDesign constructor, 
            float orbitalCost, bool rush, Goal goal = null)
        {
            if (goal != null && goal.PlanetBuildingAt == null)
                throw new InvalidOperationException($"CQ.Enqueue not allowed if Goal.PlanetBuildingAt is null!");

            float constructorCost = (constructor.GetCost(Owner)
                - GlobalStats.Defaults.ConstructionShipOrbitalDiscount).LowerBound(0);

            var qi = new QueueItem(P)
            {
                isShip        = true,
                isOrbital     = true,
                Goal          = goal,
                NotifyOnEmpty = false,
                DisplayName   = $"{constructor.Name} ({orbital.Name})",
                ShipData      = constructor,
                Cost          = orbitalCost + constructorCost,
                Rush          = P.Owner.RushAllConstruction || rush,
                QType         = type
            };

            if (goal != null) 
                goal.PlanetBuildingAt = P;

            AddToQueueAndPrioritize(qi);
        }

        public void Enqueue(IShipDesign orbitalRefit, IShipDesign constructor, float refitCost, Goal goal, bool rush)
        {
            float constructorCost = (constructor.GetCost(Owner)
                - GlobalStats.Defaults.ConstructionShipOrbitalDiscount).LowerBound(0);

            var qi = new QueueItem(P)
            {
                isShip        = true,
                isOrbital     = true,
                Goal          = goal,
                NotifyOnEmpty = false,
                DisplayName   = $"{constructor.Name} ({orbitalRefit.Name})",
                ShipData      = constructor,
                Cost          = refitCost + constructorCost,
                Rush          = rush || P.Owner.RushAllConstruction,
                QType         = QueueItemType.CombatShip
            };

            AddToQueueAndPrioritize(qi);
        }

        public void Enqueue(IShipDesign ship, QueueItemType type, Goal goal = null, bool notifyOnEmpty = true, string displayName = "")
        {
            if (goal != null && goal.PlanetBuildingAt == null)
                throw new InvalidOperationException($"CQ.Enqueue not allowed if Goal.PlanetBuildingAt is null!");

            var qi = new QueueItem(P)
            {
                isShip        = true,
                isOrbital     = ship.IsPlatformOrStation,
                Goal          = goal,
                ShipData      = ship,
                Cost          = GetShipCost(),
                NotifyOnEmpty = notifyOnEmpty,
                Rush          = P.Owner.RushAllConstruction,
                QType         = type
            };  

            if (displayName.NotEmpty())
                qi.DisplayName = displayName;

            if (goal != null)
                goal.PlanetBuildingAt = P;

            AddToQueueAndPrioritize(qi);

            float GetShipCost()
            {
                if (!ship.IsSingleTroopShip)
                {
                    return ship.GetCost(Owner);
                }
                else // for when a player requisitions a single troop ship in a fleet
                {
                    Troop troopTemplate = Owner.GetUnlockedTroops().FindMax(troop => troop.SoftAttack);
                    if (troopTemplate != null)
                    {
                        return troopTemplate.ActualCost(P.Owner);
                    }
                    else
                    {
                        Log.Warning($"{Owner.Name} does not have any unlocked troops. Using troopship base cost.");
                        return ship.GetCost(Owner);
                    }
                }
            }
        }

        public void Enqueue(Troop template, QueueItemType type, Goal goal = null)
        {
            TroopDesign design = P.Owner.TroopDesignFor(template.Name);
            Enqueue(design, design.IsPlayerDesign ? design.Name : null, type, goal);
        }

        public void Enqueue(TroopDesign design, string designName, QueueItemType type, Goal goal = null)
        {
            if (goal != null && goal.PlanetBuildingAt == null)
                throw new InvalidOperationException($"CQ.Enqueue not allowed if Goal.PlanetBuildingAt is null!");

            var qi = new QueueItem(P)
            {
                isTroop     = true,
                TroopType   = design.Troop,
                TroopDesignName = designName,
                Goal        = goal,
                Cost        = P.Owner.TroopDesignActualCost(design),
                Rush        = P.Owner.RushAllConstruction,
                QType       = type
            };

            if (goal != null) 
                goal.PlanetBuildingAt = P;

            AddToQueueAndPrioritize(qi);
        }

        public void EnqueueRefitShip(QueueItem item)
        {
            AddToQueueAndPrioritize(item);
        }

        public void EnqueueTroopRefit(Troop squad, TroopDesign design, float cost, Goal trip = null)
        {
            AddToQueueAndPrioritize(new QueueItem(P)
            {
                Goal            = trip,
                isTroop         = true,
                TroopType       = design.Troop,
                TroopDesignName = design.Name,
                RefitTroop      = squad,
                Cost            = cost,
                Rush            = P.Owner.RushAllConstruction,
                QType           = QueueItemType.Troop,
            });
        }

        // Bumps a refit job to the front of the queue (for both player and AI) so the ship
        // gets back into service fast - behind the items kept first, and behind the item it
        // would go ahead of if that one is about to finish, so a nearly-complete build isn't bumped.
        // Caller must hold the ConstructionQueue lock.
        void PromoteRefitToFront(QueueItem item)
        {
            if (Count <= 1)
                return; // the refit is already the only/first item

            int refitIndex = ConstructionQueue.IndexOf(item);
            if (refitIndex < 0)
                return;

            // The "about to finish" window scales with ProductionPace, same as build costs do.
            float turnsThreshold = 5 * P.Universe.ProductionPace;
            int front = ItemsKeptFirst();
            int next = refitIndex == front ? front + 1 : front;
            int insertAt = next < Count && TurnsToComplete(next) <= turnsThreshold ? front + 1 : front;
            if (refitIndex != insertAt)
                MoveTo(insertAt, refitIndex);
        }

        // Turns the planet needs to finish the item at this index.
        // Stored production is dumped into it first, then per-turn income covers the rest.
        int TurnsToComplete(int index)
        {
            float remaining = (ConstructionQueue[index].ProductionNeeded - P.ProdHere).LowerBound(0);
            if (remaining <= 0)
                return 0; // the stockpile alone finishes it next turn

            float perTurn = P.CurrentProductionToQueue.LowerBound(0.01f);
            return (int)Math.Ceiling(remaining / perTurn);
        }

        // when the owner's colony ships go first: an Outpost or Capital, then a food or production building the governor puts first, then the colony ships that open a new system, then the rest
        static int FrontRank(QueueItem q, bool foodFirst, bool productionFirst)
        {
            if (q.isBuilding)
            {
                if (q.Building.IsCapitalOrOutpost)
                    return 0;
                return foodFirst && q.Building.ProducesFood || productionFirst && q.Building.ProducesProduction ? 1 : 3;
            }
            return q.isShip && q.Goal is MarkForColonization { OpensNewSystem: true } ? 2 : 3;
        }

        static bool IsOutpostOrCapital(QueueItem q) => q.isBuilding && q.Building.IsCapitalOrOutpost;

        // in the AI's queue the shipyards go right behind the items kept first, then the refits together, ahead of the rest
        static int AIRank(int frontRank, QueueItem q) => frontRank < 3 ? frontRank : IsShipyard(q) ? 3 : q.IsRefit ? 4 : 5;

        static bool IsShipyard(QueueItem q) => q.Goal is DeepSpaceBuildGoal { ToBuild.IsShipyard: true };

        // an Outpost or Capital in the first slot stays there, and nothing goes ahead of it
        public bool IsFirstSlotLocked => ConstructionQueue.Count > 0 && IsOutpostOrCapital(ConstructionQueue[0]);

        int FirstFreeSlot => IsFirstSlotLocked ? 1 : 0;

        // how many items at the front of the queue nothing else may go ahead of
        public int ItemsKeptFirst()
        {
            if (!Owner.ColonyShipsGoFirst)
                return FirstFreeSlot;

            bool foodFirst = P.FoodBuildingsFirst;
            bool productionFirst = P.ProductionBuildingsFirst;
            int n = 0;
            while (n < ConstructionQueue.Count && FrontRank(ConstructionQueue[n], foodFirst, productionFirst) < 3)
                ++n;
            return n;
        }

        // at war with a major empire, the AI's new bomber goes ahead of the warships waiting in the queue, not of those being built or of earlier bombers
        void PutBomberAheadOfWarships(QueueItem item)
        {
            if (P.OwnerIsPlayer || item.QType != QueueItemType.CombatShip || item.ShipData?.Role != RoleName.bomber || !Owner.IsAtWarWithMajorEmpire)
                return;

            float ahead = 0f, behind = float.MaxValue;
            for (int i = 0; i < ConstructionQueue.Count; ++i)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.QType != QueueItemType.CombatShip || q.IsRefit != item.IsRefit)
                    continue;
                if (q.ProductionSpent > 0f || q.ShipData?.Role == RoleName.bomber)
                    behind = Math.Min(behind, q.PriorityBonus);
                else
                    ahead = Math.Max(ahead, q.PriorityBonus);
            }
            item.RaisePriorityBonus(Math.Min(ahead + 1f, behind - 0.01f));
        }

        void AddToQueueAndPrioritize(QueueItem item)
        {
            lock (ConstructionQueue)
            {
                PutBomberAheadOfWarships(item);
                ConstructionQueue.Add(item);
                QueueSnapshotDirty = true;
                if (!P.OwnerIsPlayer)
                {
                    int totalFreighters = Owner.TotalFreighters;
                    if (Owner.ColonyShipsGoFirst)
                    {
                        bool foodFirst = P.FoodBuildingsFirst;
                        bool productionFirst = P.ProductionBuildingsFirst;
                        ConstructionQueue.Sort(q => (AIRank(FrontRank(q, foodFirst, productionFirst), q), q.GetAndUpdatePriorityForAI(P, totalFreighters)));
                    }
                    else
                        ConstructionQueue.Sort(q => (AIRank(IsOutpostOrCapital(q) ? 0 : 3, q), q.GetAndUpdatePriorityForAI(P, totalFreighters)));
                }
                else
                {
                    if (P.Owner.AutoBuildTerraformers && P.Owner.data.Traits.TerraformingLevel > 0 && !item.IsPlayerAdded
                        && !(P.HasBlueprints && P.Blueprints.OkToBuildTerraformers))
                        DePrioritizeTerraformer();

                    if (item.Rush && item.QType == QueueItemType.OrbitalUrgent)
                    {
                        MoveTo(0, Count - 1);
                    }
                    else if (P.Universe.P.PrioitizeProjectors && item.QType == QueueItemType.RoadNode)
                    {
                        // prioritize projector bridges for the player, below the projectors
                        // already leading the queue so a road completes segment by segment
                        int insertAt = FirstFreeSlot;
                        while (insertAt < Count - 1 && ConstructionQueue[insertAt].QType == QueueItemType.RoadNode)
                            ++insertAt;
                        MoveTo(insertAt, Count - 1);
                    }
                }

                // Ship and orbital refits jump the queue so the ship returns to service fast; the AI's sort puts them right behind its shipyards.
                if (item.IsRefit && P.OwnerIsPlayer)
                    PromoteRefitToFront(item);
            }
        }

        void Finish(QueueItem q, bool success)
        {
            if (success) Finish(q);
            else         Cancel(q);
        }

        void Finish(QueueItem q)
        {
            lock (ConstructionQueue)
            {
                ConstructionQueue.Remove(q);
                QueueSnapshotDirty = true;
            }
        }

        public void RemoveMovedItem(QueueItem q) => Finish(q);

        public bool Cancel(Goal g)
        {
            lock (ConstructionQueue)
            {
                QueueItem item = ConstructionQueue.Find(q => q.Goal == g);
                item?.SetCanceled();
                return item != null;
            }
        }

        // cancels the goal's queued item but not the goal, which goes on with a ship it found elsewhere
        public bool CancelWithoutGoal(Goal g)
        {
            lock (ConstructionQueue)
            {
                QueueItem item = ConstructionQueue.Find(q => q.Goal == g);
                if (item == null)
                    return false;
                item.Goal = null;
                item.SetCanceled();
                return true;
            }
        }

        public void Cancel(QueueItem q, bool refund = true)
        {
            if (refund)
                P.ProdHere += q.ProductionSpent / 2;

            q.pgs?.RemoveQueueItem();
            if (q.RefitTroop != null)
            {
                ReturnRefitSquad(q.RefitTroop, q.Goal);
                q.RefitTroop = null;
            }
            if (q.Goal != null)
            {
                if (q.Goal is BuildConstructionShip || q.Goal is BuildOrbital)
                    Owner.AI.RemoveGoal(q.Goal);

                if (q.Goal is FleetGoal fg)
                {
                    fg.Fleet?.RemoveGoal(q.Goal);
                    Owner.AI.RemoveGoal(q.Goal);
                }

                if (q.Goal is RefitOrbital)
                {
                    q.Goal.OldShip?.AI.ClearOrders();
                    Owner.AI.RemoveGoal(q.Goal);
                }
            }

            lock (ConstructionQueue)
            {
                ConstructionQueue.Remove(q);
                QueueSnapshotDirty = true;
            }
            if (q.isBuilding)
                P.RefreshBuildingsWeCanBuildHere();
        }

        public void PrioritizeProjector(Vector2 buildPos)
        {
            for (int i = 0; i < ConstructionQueue.Count; ++i)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.isShip 
                    && q.DisplayName != null
                    && q.DisplayName.Contains("Subspace Projector")
                    && q.Goal.BuildPosition == buildPos)
                {
                    MoveTo(ItemsKeptFirst(), i);
                    break;
                }
            }
        }

        /// <summary>
        /// Relevant for player who is using Governor, since there is no prioritization ofr buildings
        /// but we need to prefer buildings which are not terraformers.
        /// </summary>
        public void DePrioritizeTerraformer()
        {
            for (int i = 0; i < ConstructionQueue.Count; ++i)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.IsTerraformer)
                {
                    MoveTo(Count-1, i);
                    break;
                }
            }
        }

        // Make sure Governors prioritize buildings again after a new relevant building was unlocked
        // TODO - adjust this for ColonyBlueprints
        public void RemoveGovernorQueuedBuildingsTechnUnlock()
        {
            if (P.GovernorOff)
                return;

            for (int i = ConstructionQueue.Count - 1; i >= 0; --i)
            {
                QueueItem q = ConstructionQueue[i];
                if (q.IsCivilianBuilding 
                    && !(q.IsPlayerAdded && P.PlayerBuiltIsProtected)
                    && q.ProductionSpent < q.ProductionNeeded * 0.9f
                    && P.BestCivilianBuildingToBuildDifferentThen(P.GetBuildingsCanBuild(), q.Building))
                {
                    q.SetCanceled();
                }
            }
        }

        public void RefitShipsBeingBuilt(Ship oldShip, IShipDesign newShip)
        {
            float refitCost = oldShip.RefitCost(newShip);
            foreach (QueueItem q in ConstructionQueue)
            {
                if (q.isShip && q.ShipData.Name == oldShip.Name)
                {
                    q.ShipData = newShip;
                    q.Cost = q.ProductionSpent <= 10 && q.Goal is not RefitShip
                           ? newShip.GetCost(Owner)
                           : q.Cost + refitCost;
                }
            }
        }

        public bool ContainsShipDesignName(string name) => ConstructionQueue.Any(q => q.isShip && q.ShipData.Name == name);
        public bool ContainsTroopWithGoal(Goal g) => ConstructionQueue.Any(q => q.isTroop && q.Goal == g);

        public bool CancelShipyard()
        {
            QueueItem shipyard = ConstructionQueue.LastOrDefault(q => q.isShip && q.ShipData.IsShipyard);
            if (shipyard != null)
            {
                Cancel(shipyard);
                return true;
            }
            return false;
        }

        // moves a dragged item to the row the drag left it at, as the list's own row keeps later drag steps in line
        public void Reorder(QueueItem item, int newIndex)
        {
            lock (ConstructionQueue)
            {
                // When dragging an item, some items could be removed or moved
                // while the dragging is in process and before the scroll list is updated.
                // So we always need to double-check the itemIndex and newIndex
                int oldIndex = ConstructionQueue.IndexOf(item);
                int front = FirstFreeSlot;
                if (oldIndex < front)
                    return;

                newIndex = newIndex.Clamped(front, ConstructionQueue.Count - 1);
                if (newIndex != oldIndex)
                {
                    ConstructionQueue.Reorder(oldIndex, newIndex);
                    QueueSnapshotDirty = true;
                }
            }
        }

        // @return FALSE if nothing moved
        public bool Swap(int swapTo, int currentIndex)
        {
            var cq = ConstructionQueue;
            lock (cq)
            {
                swapTo = swapTo.Clamped(0, cq.Count - 1);
                currentIndex = currentIndex.Clamped(0, cq.Count - 1);
                if (swapTo == currentIndex || Math.Min(swapTo, currentIndex) < FirstFreeSlot)
                    return false;

                (cq[swapTo], cq[currentIndex]) = (cq[currentIndex], cq[swapTo]);
                QueueSnapshotDirty = true;
                return true;
            }
        }

        // @return FALSE if nothing moved
        public bool MoveTo(int moveTo, int currentIndex)
        {
            lock (ConstructionQueue)
            {
                int front = FirstFreeSlot;
                moveTo = Math.Max(moveTo, front);
                if (currentIndex < front || moveTo == currentIndex)
                    return false;

                QueueItem item = ConstructionQueue[currentIndex];
                ConstructionQueue.RemoveAt(currentIndex);
                ConstructionQueue.Insert(moveTo, item);
                QueueSnapshotDirty = true;
                return true;
            }
        }

        // the goal's item goes first in the queue, behind an Outpost or Capital
        public void MoveToFront(Goal goal)
        {
            lock (ConstructionQueue)
            {
                for (int i = 1; i < ConstructionQueue.Count; ++i)
                {
                    if (ConstructionQueue[i].Goal == goal)
                    {
                        MoveTo(0, i);
                        return;
                    }
                }
            }
        }

        public void MoveToAndContinuousRushFirstItem()
        {
            if (Empty)
                return;

            lock (ConstructionQueue)
            {
                QueueItem last = ConstructionQueue[Count - 1];
                if (Count > 1)
                    MoveTo(0, Count - 1);

                last.Rush = true;
            }
        }

        public void SwitchRushAllConstruction(bool rush)
        {
            lock (ConstructionQueue)
                for (int i = 0; i < ConstructionQueue.Count; ++i)
                     ConstructionQueue[i].Rush = rush;
        }

        public void ClearQueue()
        {
            lock (ConstructionQueue)
            {
                ConstructionQueue.Clear();
                QueueSnapshotDirty = true;
            }
            foreach (PlanetGridSquare tile in P.TilesList)
                tile.RemoveQueueItem(); // Clear all planned buildings from tiles
        }

        public bool FirstItemCanFeedUs()
        {
            lock (ConstructionQueue)
            {
                if (ConstructionQueue.Count == 0 || !ConstructionQueue[0].isBuilding)
                    return false;

                QueueItem first = ConstructionQueue[0];
                return P.NonCybernetic && first.Building.ProducesFood
                    || P.IsCybernetic && first.Building.ProducesProduction;
            }
        }
    }
}
