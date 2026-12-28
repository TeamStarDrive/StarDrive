using System;
using System.Collections.Generic;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Ships
{
    public partial class Ship
    {
        [StarData] Array<Troop> OurTroops = new();
        [StarData] Array<Troop> HostileTroops = new();
        [StarData] public bool OnSquadRefitTrip;

        // OUR troops count
        public int TroopCount => OurTroops.Count;

        float TroopUpdateTimer;
        float SickbayPointsLeft;

        public const float InfantryHealAboard = 4f / Troop.BaseHPPerStrength;
        public const float VehicleHealAboard = 10f / Troop.BaseHPPerStrength;

        bool HealsItsFleet => Fleet != null && HealPerTurn >= 1f;

        // TRUE once a heal found none of our troops wounded, until a troop arrives, is hurt, levels up or changes sides
        internal bool TroopsAllHealthy { get; private set; }

        // a troop aboard arrived, was hurt, leveled up or changed sides: the next heal looks at the troops again
        public void TroopsChanged() => TroopsAllHealthy = false;

        // TRUE if we have any troops present on this ship
        // @warning Some of these MAY be enemy troops!
        public bool HasOurTroops => OurTroops.NotEmpty;

        // lands its troops when ordered to: a single troop ship or an assault shuttle, or a ship with a working troop bay, or a troop transporter
        public bool CanLandTroops => IsSingleTroopShip || IsDefaultAssaultShuttle || Carrier.AnyAssaultOpsAvailable;

        // TRUE if we have own troops or if we launched these troops on to operations
        public bool HasTroopsPresentOrLaunched => HasOurTroops || Carrier.LaunchedAssaultShuttlesWithTroops > 0;

        public bool TroopsAreBoardingShip => HostileTroops.Count > 0;
        // only pirates board a salvage platform
        public bool CanBeBoardedBy(Empire boarder) => !IsSalvagePlatform || boarder.WeArePirates;
        public int NumPlayerTroopsOnShip  => Loyalty.isPlayer ? OurTroops.Count : HostileTroops.Count;
        public int NumAiTroopsOnShip      => Loyalty.isPlayer ? HostileTroops.Count : OurTroops.Count;

        // TRUE if this ship is an Idle troop shuttle with at least 1 space marine (or spider tank etc)
        public bool IsIdleSingleTroopship => Name == Loyalty.data.DefaultTroopShip
                                             && HasOurTroops
                                             && AI.State is AIState.AwaitingOrders or AIState.Orbit or AIState.HoldPosition
                                             && Fleet == null && !InCombat && !IsLanding;

        // NOTE: could be an enemy troop or a friendly one
        public void AddTroop(Troop troop)
        {
            if (troop.Loyalty == Loyalty)
                OurTroops.Add(troop);
            else
                HostileTroops.Add(troop);

            troop.SetShip(this);
            TroopsChanged();
        }

        public void RemoveAnyTroop(Troop troop)
        {
            if (troop.Loyalty == Loyalty)
                OurTroops.RemoveRef(troop);
            else
                HostileTroops.RemoveRef(troop);
        }

        public void SettleTroopShields()
        {
            for (int i = 0; i < OurTroops.Count; ++i)
                OurTroops[i].SettleShields();
            for (int i = 0; i < HostileTroops.Count; ++i)
                HostileTroops[i].SettleShields();
        }

        // the empire's troop strength bonus changed: its troops aboard, crew or boarders, move with their max
        public void MoveTroopStrengthsWithMax(Empire empire, float groundCombatModifierBefore)
        {
            MoveStrengthsWithMax(OurTroops, empire, groundCombatModifierBefore);
            MoveStrengthsWithMax(HostileTroops, empire, groundCombatModifierBefore);
        }

        static void MoveStrengthsWithMax(Array<Troop> troops, Empire empire, float groundCombatModifierBefore)
        {
            if (troops == null)
                return;

            foreach (Troop troop in troops.AsSpan())
            {
                if (troop != null && troop.Loyalty == empire)
                    troop.MoveStrengthWithMax(groundCombatModifierBefore);
            }
        }

        public void KillOneOfOurTroops()
        {
            if (OurTroops.IsEmpty)
                return;

            Troop troop = Loyalty.Random.Item(OurTroops);
            RemoveAnyTroop(troop);
        }

        public void KillAllTroops()
        {
            for (int i = OurTroops.Count - 1; i >= 0; i--)
                OurTroops.RemoveAt(i);
        }

        public float GetOurTroopStrength(int maxTroops)
        {
            float strength = 0;
            for (int i = 0; i < maxTroops && i < OurTroops.Count; ++i)
                strength += OurTroops[i].Strength;
            return strength;
        }

        public float OurStrengthThatMayLandOn(Planet planet, int maxTroops = int.MaxValue)
        {
            float strength = 0;
            int counted = 0;
            for (int i = 0; i < OurTroops.Count && counted < maxTroops; ++i)
            {
                Troop troop = OurTroops[i];
                if (troop.MayLandOn(planet))
                {
                    strength += troop.Strength;
                    ++counted;
                }
            }
            return strength;
        }

        public Troop[] OurTroopsSafeToRead(out int count)
        {
            Troop[] items = OurTroops.GetInternalArrayItems();
            count = Math.Min(OurTroops.Count, items.Length);
            return items;
        }

        public int NumTroopsRebasingHere
        {
            get
            {
                var ships = Loyalty.OwnedShips;
                return ships.Count(s => s.AI.State == AIState.RebaseToShip
                                     && s.AI.EscortTarget == this);
            }
        }

        public bool HasFreeTroopBay => FreeTroopBays > 0;

        public int FreeTroopBays => Carrier.HasTroopBays ? Math.Max(0, NumWorkingTroopBays() - NumVehicleSquadsAboardOrOut() - NumVehicleSquadsComing()) : 0;

        public bool TakesVehicleSquadNow => Carrier.HasTroopBays && NumVehicleSquadsAboardOrOut() < NumWorkingTroopBays();

        public bool CarriesVehicleSquad => NumVehicleSquadsAboard() > 0;

        int NumWorkingTroopBays()
        {
            int working = 0;
            ShipModule[] bays = Carrier.AllTroopBays;
            for (int i = 0; i < bays.Length; ++i)
                if (bays[i].Active)
                    ++working;
            return working;
        }

        int NumVehicleSquadsAboardOrOut()
        {
            int vehicles = NumVehicleSquadsAboard();
            ShipModule[] bays = Carrier.AllTroopBays;
            for (int i = 0; i < bays.Length; ++i)
                if (bays[i].TryGetHangarShipActive(out Ship shuttle))
                    vehicles += shuttle.NumVehicleSquadsAboard();
            return vehicles;
        }

        int NumVehicleSquadsComing()
        {
            int vehicles = 0;
            Ship[] ships = Loyalty.EmpireShips.OwnedShips;
            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (ship.AI.State == AIState.RebaseToShip && ship.AI.EscortTarget == this)
                    vehicles += ship.NumVehicleSquadsAboard();
            }
            return vehicles;
        }

        int NumVehicleSquadsAboard()
        {
            int vehicles = 0;
            var ourTroops = OurTroops.AsSpan();
            for (int i = 0; i < ourTroops.Length; ++i)
                if (ourTroops[i] is { IsVehicle: true })
                    ++vehicles;
            return vehicles;
        }

        public void TryLandSingleBoarderOnShip(Ship targetShip)
        {
            if (GetOurFirstBoarder(out Troop first))
                first.LandOnShip(targetShip);
        }

        public bool GetOurFirstTroop(out Troop troop)
        {
            // TODO: replace `OurTroops` with Troop[] to get better immutability
            var ourTroops = OurTroops.AsSpan();
            if (ourTroops.Length > 0)
            {
                troop = ourTroops[0];
                return troop != null; // this can still be null if something modified the internal array
            }
            troop = null;
            return false;
        }

        public bool GetOurFirstBoarder(out Troop troop)
        {
            var ourTroops = OurTroops.AsSpan();
            for (int i = 0; i < ourTroops.Length; ++i)
            {
                troop = ourTroops[i];
                if (troop is { CanBoard: true })
                    return true;
            }
            troop = null;
            return false;
        }

        public bool HasOurBoarders => GetOurFirstBoarder(out _);

        public bool GetOurFirstSquadThatMayLandOn(Planet planet, out Troop troop)
        {
            var ourTroops = OurTroops.AsSpan();
            for (int i = 0; i < ourTroops.Length; ++i)
            {
                troop = ourTroops[i];
                if (troop != null && troop.MayLandOn(planet))
                    return true;
            }
            troop = null;
            return false;
        }

        public bool HasSquadThatMayLandOn(Planet planet) => GetOurFirstSquadThatMayLandOn(planet, out _);

        public bool AllOurSquadsMayNotLandOn(Planet planet) => HasOurTroops && !HasSquadThatMayLandOn(planet);

        public int NumSquadsThatMayLandOn(Planet planet)
        {
            int count = 0;
            var ourTroops = OurTroops.AsSpan();
            for (int i = 0; i < ourTroops.Length; ++i)
                if (ourTroops[i] != null && ourTroops[i].MayLandOn(planet))
                    ++count;
            return count;
        }

        public float GetOurBoardingStrength(int maxBoarders)
        {
            float strength = 0;
            int boarders = 0;
            var ourTroops = OurTroops.AsSpan();
            for (int i = 0; i < ourTroops.Length && boarders < maxBoarders; ++i)
            {
                if (ourTroops[i] is { CanBoard: true } troop)
                {
                    strength += troop.Strength;
                    ++boarders;
                }
            }
            return strength;
        }

        public IReadOnlyList<Troop> GetOurTroops(int maxTroops = 0)
        {
            if (maxTroops == 0 || maxTroops >= OurTroops.Count)
                return OurTroops;

            var troops = new Array<Troop>(maxTroops);
            for (int i = 0; i < maxTroops; ++i)
                troops.Add(OurTroops[i]);
            return troops;
        }

        // NOTE: This will move the hostile troop list to our troops after successful board
        public void ReCalculateTroopsAfterBoard()
        {
            for (int i = HostileTroops.Count - 1; i >= 0;  i--)
            {
                Troop troop = HostileTroops[i];
                if (troop.Loyalty == Loyalty)
                {
                    HostileTroops.RemoveAtSwapLast(i);
                    AddTroop(troop);
                }
            }
        }

        // NOTE: In case of a rebellion, usually
        public void SwitchTroopLoyalty(Empire oldLoyalty, Empire newLoyalty)
        {
            for (int i = 0; i < OurTroops.Count; i++)
            {
                Troop troop = OurTroops[i];
                if (troop.Loyalty == oldLoyalty)
                    troop.ChangeLoyalty(newLoyalty);
            }
        }

        public int LandTroopsOnShip(Ship targetShip, int maxTroopsToLand = 0)
            => LandOnShip(targetShip, maxTroopsToLand, boardersOnly: false);

        public int LandBoardersOnShip(Ship targetShip, int maxBoardersToLand = 0)
            => LandOnShip(targetShip, maxBoardersToLand, boardersOnly: true);

        int LandOnShip(Ship targetShip, int maxTroopsToLand, bool boardersOnly)
        {
            int landed = 0;
            // NOTE: Need to create a copy of TroopList here,
            // because `LandOnShip` will modify TroopList
            Troop[] troopsToLand = OurTroops.ToArray();
            for (int i = 0; i < troopsToLand.Length; ++i)
            {
                if (maxTroopsToLand != 0 && landed >= maxTroopsToLand)
                    break;
                if (boardersOnly && !troopsToLand[i].CanBoard)
                    continue;

                troopsToLand[i].LandOnShip(targetShip);
                ++landed;
            }
            return landed;
        }

        public bool LandTroopsAfterTouchdown(Planet planet)
        {
            Empire owner = planet.Owner;
            if (owner != null && owner != Loyalty && !Loyalty.IsAtWarWith(owner))
                return false;

            return LandTroopsOnPlanet(planet) > 0;
        }

        public void SendTroopShuttlesToShip(Planet planet)
        {
            if (CargoShuttlesShown(planet))
                Universe.Screen.CargoShuttles.SendToShip(planet, this, Loyalty.EmpireColor, CargoShuttles.TroopShuttles, CargoShuttles.TroopShuttleSeconds);
        }

        public void SendTroopShuttlesFromPort(Planet planet)
        {
            if (planet.HasSpacePort && CargoShuttlesShown(planet))
                Universe.Screen.CargoShuttles.Send(planet, Loyalty.EmpireColor, CargoShuttles.TroopShuttles, CargoShuttles.TroopShuttleSeconds, toPort: false);
        }

        public void SendTroopShuttlesDown(Planet planet, float posZ)
        {
            if (CargoShuttlesShown(planet))
                Universe.Screen.CargoShuttles.SendDown(planet, Position.ToVec3(posZ), Loyalty.EmpireColor, CargoShuttles.TroopShuttles, CargoShuttles.TroopShuttleSeconds);
        }

        // This will launch troops without having issues with modifying it's own TroopsHere
        public int LandTroopsOnPlanet(Planet planet, int maxTroopsToLand = 0)
        {
            int landed = 0;
            // @note: Need to create a copy of TroopList here,
            // because `TryLandTroop` will modify TroopList if landing is successful
            Troop[] troopsToLand = OurTroops.ToArray();
            for (int i = 0; i < troopsToLand.Length; ++i)
            {
                if (maxTroopsToLand != 0 && landed >= maxTroopsToLand)
                    break;
                if (!troopsToLand[i].MayLandOn(planet))
                    continue;

                if (troopsToLand[i].TryLandTroop(planet))
                    ++landed;
                else break; // no more room, probably
            }

            if (landed > 0 && (IsHangarShip ? Mothership : this)?.Fleet?.FleetTask is { } task && task.TargetPlanet == planet)
                task.TroopsLanded = true;
            return landed;
        }

        void SpawnTroopsForNewShip()
        {
            if (Loyalty == null)
                return;
            Array<TroopDesign> designs = Loyalty.SquadDesignsFor(this);
            for (int i = 0; i < designs.Count; ++i)
                if (ResourceManager.TryCreateTroop(designs[i], Loyalty, out Troop troop))
                    troop.LandOnShip(this);
        }

        public void DisengageExcessTroops(int troopsToRemove) // excess troops will leave the ship, usually after successful boarding
        {
            Troop[] toRemove = OurTroops.ToArray();
            for (int i = 0; i < troopsToRemove && i < toRemove.Length; ++i)
                DisengageTroop(toRemove[i]);
        }

        // false if no assault shuttle could be made for the troop
        bool DisengageTroop(Troop troop)
        {
            if (LaunchTroopToRebase(troop) is not { } assaultShip)
                return false;
            if (assaultShip.AI.State == AIState.AwaitingOrders) // nowhere to rebase
                assaultShip.DoEscort(this);
            return true;
        }

        public bool LaunchSquadTo(Troop troop, Planet colony)
        {
            Ship shuttle = CreateTroopShipAtPoint(Universe, Loyalty.GetAssaultShuttleName(), Loyalty, Position, troop, LaunchPlan.Hangar);
            if (shuttle == null)
                return false;
            shuttle.AI.OrderRebase(colony, clearOrders: true);
            return true;
        }

        // a refit takes our troops off the old ship as they are, to put them aboard the new one; null with none
        public Array<Troop> TakeOurTroopsForRefit()
        {
            Array<Troop> troops = null;
            for (int i = 0; i < OurTroops.Count; i++)
            {
                Troop troop = OurTroops[i];
                if (troop == null)
                    continue;
                troop.SetShip(null);
                (troops ??= new()).Add(troop);
            }
            OurTroops.Clear();
            return troops;
        }

        public void TakeOverTroopsAfterRefit(Array<Troop> troops)
        {
            if (troops == null || troops.Count == 0)
                return;

            Troop[] veteransFirst = troops.ToArray();
            Array.Sort(veteransFirst, (a, b) => b.Level.CompareTo(a.Level));
            Troop[] fresh = OurTroops.ToArray();
            var taken = new bool[fresh.Length];
            int kept = Math.Min(fresh.Length, veteransFirst.Length);
            var otherBody = new Array<Troop>();
            for (int i = 0; i < kept; i++)
                if (!PassLevel(veteransFirst[i], fresh, taken, sameBody: true))
                    otherBody.Add(veteransFirst[i]);
            for (int i = 0; i < otherBody.Count; i++)
                PassLevel(otherBody[i], fresh, taken, sameBody: false);

            // a troop with no room whose shuttle cannot be made stays aboard, as an excess troop does
            int freeRoom = Math.Max(0, TroopCapacity - OurTroops.Count);
            for (int i = kept; i < veteransFirst.Length; i++)
            {
                if (i - kept < freeRoom || !DisengageTroop(veteransFirst[i]))
                    veteransFirst[i].LandOnShip(this);
            }
        }

        static bool PassLevel(Troop veteran, Troop[] fresh, bool[] taken, bool sameBody)
        {
            for (int i = 0; i < fresh.Length; i++)
            {
                if (taken[i] || sameBody && fresh[i].Name != veteran.Name)
                    continue;
                taken[i] = true;
                if (veteran.Level > fresh[i].Level)
                {
                    fresh[i].Level = veteran.Level;
                    fresh[i].HealTroop(fresh[i].MaxHP);
                }
                return true;
            }
            return false;
        }

        // an orbital refitted in place hands its troops to the one replacing it
        public void TransferTroopsUponRefit(Ship newShip) => newShip.TakeOverTroopsAfterRefit(TakeOurTroopsForRefit());

        // a non-aggression pact or peace signed with them: their troops boarding this ship leave it
        public void SendBoardersHome(Empire them)
        {
            if (HostileTroops is not { Count: > 0 } || LoyaltyTracker.ChangesTo(them))
                return; // a capture won before the treaty stands
            Troop[] boarders = HostileTroops.ToArray();
            for (int i = 0; i < boarders.Length; ++i)
                if (boarders[i].Loyalty == them)
                    LaunchTroopToRebase(boarders[i]);
        }

        // the troop leaves in an assault shuttle of its empire, which rebases to a troop ship with room nearby, else to the nearest it can
        Ship LaunchTroopToRebase(Troop troop)
        {
            Empire owner = troop.Loyalty;
            Ship assaultShip = CreateTroopShipAtPoint(Universe, owner.GetAssaultShuttleName(), owner, Position, troop, LaunchPlan.Hangar);
            if (assaultShip == null)
                return null;

            assaultShip.Velocity = Velocity + owner.Random.Direction2D() * assaultShip.MaxSTLSpeed;
            Ship friendlyTroopShipToRebase = FindClosestAllyToRebase(assaultShip);
            if (friendlyTroopShipToRebase?.Carrier.RebaseAssaultShip(assaultShip) != true)
                assaultShip.AI.OrderRebaseToNearest();
            return assaultShip;
        }

        Ship FindClosestAllyToRebase(Ship ship)
        {
            bool vehicle = ship.CarriesVehicleSquad;
            ship.AI.ScanForFriendlies(ship, ship.SensorRange);
            return ship.AI.FriendliesNearby.FindMinFiltered(
                troopShip => troopShip.Carrier.NumTroopsInShipAndInSpace < troopShip.TroopCapacity &&
                             troopShip.Carrier.HasActiveTroopBays && (!vehicle || troopShip.HasFreeTroopBay),
                troopShip => ship.Position.SqDist(troopShip.Position));
        }
        
        void UpdateTroops(FixedSimTime timeSinceLastUpdate)
        {
            CalcTroopBoardingDefense();
            FollowBoardingDefenseMax();
            if (OurTroops.Count == 0 && HostileTroops.Count == 0 && !HealsItsFleet)
            {
                TroopUpdateTimer = Universe.P.TurnTimer;
                return;
            }

            TroopUpdateTimer -= timeSinceLastUpdate.FixedTime;
            if (TroopUpdateTimer > 0)
                return;

            TroopUpdateTimer = Universe.P.TurnTimer;
            if (OurTroops.Count > 0 && !Loyalty.WeArePirates)
            {
                // leave a garrison of 1 if a ship without barracks was boarded and not remnants
                int troopThreshold = TroopCapacity + (TroopCapacity > 0 || Loyalty.WeAreRemnants ? 0 : 1);
                if (!InCombat && HostileTroops.Count == 0 && OurTroops.Count > troopThreshold)
                {
                    DisengageExcessTroops(OurTroops.Count - troopThreshold);
                }
            }

            float left = HealTroopsAboard(HealPerTurn);
            if (left >= 1f && HealsItsFleet)
            {
                SickbayPointsLeft = left;
                Universe.Objects.QueueFleetHeal(this);
            }
        }

        internal void HealFleetSquads()
        {
            float left = SickbayPointsLeft;
            SickbayPointsLeft = 0f;
            if (!Active || TroopsAreBoardingShip || Fleet is not { } fleet)
                return;

            foreach (Ship ship in fleet.Ships.AsSpan())
            {
                if (left < 1f)
                    return;
                if (ship is { Active: true, TroopsAllHealthy: false } && ship != this && ship.OurTroops.Count > 0
                    && Position.InRadius(ship.Position, SensorRange))
                {
                    left = ship.HealTroops(left, infantryOnly: true);
                }
            }
        }

        float HealTroopsAboard(float sickbayPoints)
        {
            if (TroopsAreBoardingShip || TroopsAllHealthy)
                return sickbayPoints;

            TroopsAllHealthy = true;
            for (int i = 0; i < OurTroops.Count; i++)
            {
                Troop troop = OurTroops[i];
                if (troop == null || !troop.IsWounded)
                    continue;

                if (troop.IsVehicle)
                {
                    troop.HealTroop(VehicleHealAboard);
                }
                else if (sickbayPoints >= 1f)
                {
                    troop.HealTroop(1);
                    sickbayPoints -= 1;
                }
                else
                {
                    troop.HealTroop(InfantryHealAboard);
                }

                if (troop.IsWounded)
                    TroopsAllHealthy = false;
            }
            return sickbayPoints;
        }

        public float HealTroops(float totalHealPoints) => HealTroops(totalHealPoints, infantryOnly: false);

        float HealTroops(float totalHealPoints, bool infantryOnly)
        {
            if (TroopsAreBoardingShip || totalHealPoints < 1 || TroopsAllHealthy)
                return totalHealPoints;

            // set before the look, so a troop that arrives or is hurt meanwhile clears it again
            TroopsAllHealthy = true;
            float currentHealPoints = totalHealPoints;
            for (int i = 0; i < OurTroops.Count; i++)
            {
                // OurTroops can be torn-read while another thread clears/removes troops
                // (e.g. the ship dies during this planet-supply heal); skip null slots,
                // matching the ship==null guard in GeodeticManager.AffectNearbyShips.
                Troop troop = OurTroops[i];
                if (troop == null || !troop.IsWounded)
                    continue;

                if (infantryOnly && troop.IsVehicle)
                {
                    TroopsAllHealthy = false;
                    continue;
                }

                if (currentHealPoints < 1f)
                {
                    TroopsAllHealthy = false;
                    return currentHealPoints;
                }

                troop.HealTroop(1);
                currentHealPoints -= 1;
                if (troop.IsWounded)
                    TroopsAllHealthy = false;
            }
            return currentHealPoints;
        }

        public const float VehicleBoardingDefenseShare = 0.5f;

        void CalcTroopBoardingDefense()
        {
            float infantry = 0f, vehicles = 0f;
            for (int i = 0; i < OurTroops.Count; i++)
            {
                Troop troop = OurTroops[i];
                if (troop == null)
                    continue;
                if (troop.CanBoard)
                    infantry += troop.Strength;
                else
                    vehicles += troop.Strength;
            }
            TroopBoardingDefense = infantry;
            VehicleBoardingDefense = vehicles * VehicleBoardingDefenseShare;
        }

        void FollowBoardingDefenseMax()
        {
            float max = BoardingDefenseMax;
            float left = CurrentMechanicalBoardingDefense;
            if (max < BoardingDefenseMaxSeen)
                left -= BoardingDefenseMaxSeen - max;
            BoardingDefenseMaxSeen = max;
            CurrentMechanicalBoardingDefense = left.Clamped(0f, max);
        }

        void StartBoardingDefenseFull()
        {
            CalcTroopBoardingDefense();
            CurrentMechanicalBoardingDefense = BoardingDefenseMax;
            BoardingDefenseMaxSeen = CurrentMechanicalBoardingDefense;
        }
    }
}