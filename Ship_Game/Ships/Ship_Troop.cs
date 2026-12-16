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

        public int NumTroopsRebasingHere
        {
            get
            {
                var ships = Loyalty.OwnedShips;
                return ships.Count(s => s.AI.State == AIState.RebaseToShip
                                     && s.AI.EscortTarget == this);
            }
        }

        public void TryLandSingleTroopOnShip(Ship targetShip)
        {
            if (GetOurFirstTroop(out Troop first))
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
        {
            int landed = 0;
            // NOTE: Need to create a copy of TroopList here,
            // because `LandOnShip` will modify TroopList
            Troop[] troopsToLand = OurTroops.ToArray();
            for (int i = 0; i < troopsToLand.Length; ++i)
            {
                if (maxTroopsToLand != 0 && landed >= maxTroopsToLand)
                    break;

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

                if (troopsToLand[i].TryLandTroop(planet))
                    ++landed;
                else break; // no more free tiles, probably
            }

            if (landed > 0 && (IsHangarShip ? Mothership : this)?.Fleet?.FleetTask is { } task && task.TargetPlanet == planet)
                task.TroopsLanded = true;
            return landed;
        }

        void SpawnTroopsForNewShip()
        {
            int squads = 0;
            for (int i = 0; i < ModuleSlotList.Length; ++i)
                squads += ModuleSlotList[i].TroopsSupplied;
            if (squads <= 0)
                return;

            int bays = Carrier.AllTroopBays.Length;
            int chosenVehicles = 0, dynamicSquads = 0, overBays = 0;
            for (int i = 0; i < ModuleSlotList.Length; ++i)
            {
                ShipModule module = ModuleSlotList[i];
                if (module.TroopsSupplied <= 0)
                    continue;
                TroopDesign design = TroopModuleChoice.Takes(module) ? TroopModuleChoice.DesignFor(module.HangarShipUID, Loyalty) : null;
                bool vehicle = design != null && ResourceManager.GetTroopTemplate(design.Troop, out Troop body) && body.IsVehicle;
                for (int n = 0; n < module.TroopsSupplied; ++n)
                {
                    if (design == null)
                    {
                        ++dynamicSquads;
                    }
                    else if (vehicle && chosenVehicles >= bays)
                    {
                        ++overBays;
                    }
                    else
                    {
                        if (vehicle)
                            ++chosenVehicles;
                        if (ResourceManager.TryCreateTroop(design, Loyalty, out Troop troop))
                            troop.LandOnShip(this);
                    }
                }
            }

            IReadOnlyList<Troop> unlocked = Loyalty?.GetUnlockedTroops();
            string infantry = BestTroopBody(unlocked, vehicles: false) ?? "Wyvern";
            string vehicles = BestTroopBody(unlocked, vehicles: true);
            int dynamicVehicles = vehicles == null ? 0 : Math.Clamp(Math.Min(bays, squads - bays) - chosenVehicles, 0, dynamicSquads);
            for (int n = 0; n < dynamicSquads + overBays; ++n)
            {
                bool vehicle = n >= dynamicSquads - dynamicVehicles && n < dynamicSquads;
                if (ResourceManager.TryCreateTroop(vehicle ? vehicles : infantry, Loyalty, out Troop troop))
                    troop.LandOnShip(this);
            }
        }

        static string BestTroopBody(IReadOnlyList<Troop> unlocked, bool vehicles)
        {
            if (unlocked == null)
                return null;
            Troop best = null, anyBest = null;
            for (int i = 0; i < unlocked.Count; ++i)
            {
                Troop body = unlocked[i];
                if (anyBest == null || body.SoftAttack > anyBest.SoftAttack)
                    anyBest = body;
                if (body.IsVehicle != vehicles || ResourceManager.PremadeTroopDesign(body.Name)?.IsCreature == true)
                    continue;
                if (best == null || (vehicles ? body.HardAttack > best.HardAttack : body.SoftAttack > best.SoftAttack))
                    best = body;
            }
            return (best ?? (vehicles ? null : anyBest))?.Name;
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
            ship.AI.ScanForFriendlies(ship, ship.SensorRange);
            return ship.AI.FriendliesNearby.FindMinFiltered(
                troopShip => troopShip.Carrier.NumTroopsInShipAndInSpace < troopShip.TroopCapacity &&
                             troopShip.Carrier.HasActiveTroopBays,
                troopShip => ship.Position.SqDist(troopShip.Position));
        }
        
        void UpdateTroops(FixedSimTime timeSinceLastUpdate)
        {
            if (OurTroops.Count == 0 && HostileTroops.Count == 0)
            {
                TroopBoardingDefense = 0f;
                TroopUpdateTimer = Universe.P.TurnTimer;
                return;
            }

            CalcTroopBoardingDefense();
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

            if (HostileTroops.Count > 0) // Combat!!
            {
                float hostilesAvgLevel = HostileTroops.Sum(t => t.Level) / (float)HostileTroops.Count;
                float ourAvgLevel      = OurTroops.Count == 0 ? 0 : OurTroops.Sum(t => t.Level) / (float)(OurTroops.Count);

                if (hostilesAvgLevel.Less(ourAvgLevel)) // We attack first 
                {
                    TroopCombatDefenseTurn(hostilesAvgLevel);
                    TroopCombatHostilesAttackingTurn();
                }
                else // Hostiles attack first
                {
                    TroopCombatHostilesAttackingTurn();
                    TroopCombatDefenseTurn(hostilesAvgLevel);
                }

                if (OurTroops.Count == 0 &&
                    CurrentMechanicalBoardingDefense <= 0f &&
                    HostileTroops.Count > 0) // enemy troops won:
                {
                    LoyaltyChangeFromBoarding(HostileTroops[0].Loyalty);
                }
            }

            HealTroops(HealPerTurn);
        }

        public void HealTroops(float totalHealPoints)
        {
            if (InCombat || totalHealPoints < 1 || TroopsAllHealthy)
                return;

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

                if (currentHealPoints <= 0)
                {
                    TroopsAllHealthy = false;
                    return;
                }

                troop.HealTroop(1);
                currentHealPoints -= 1;
                if (troop.IsWounded)
                    TroopsAllHealthy = false;
            }
        }

        void CalcTroopBoardingDefense()
        {
            TroopBoardingDefense = 0f;
            for (int i = 0; i < OurTroops.Count; i++)
            {
                Troop troop = OurTroops[i];
                TroopBoardingDefense += troop.Strength;
            }
        }

            void TroopCombatDefenseTurn(float hostilesAvgLevel)
        {

            if (OurTroops.Count == 0 && CurrentMechanicalBoardingDefense.AlmostEqual(0))
                return;

            float ourCombinedDefense      = 0f;
            float mechanicalDefenseChance = EMPDisabled ? 20 : 50; // 50% or 20% if EMPed
            for (int i = 0; i < CurrentMechanicalBoardingDefense; ++i)
                if (Loyalty.Random.RollDice(mechanicalDefenseChance - hostilesAvgLevel)) 
                    ourCombinedDefense += 1f;

            foreach (Troop troop in OurTroops)
            {
                float strength = troop.Strength;
                for (int i = 0; i < strength; ++i)
                    if (Loyalty.Random.RollDice(troop.BoardingStrength))
                        ourCombinedDefense += 1f;
            }

            foreach (Troop badBoy in HostileTroops.ToArray()) // BadBoys will be modified
            {
                if (ourCombinedDefense > 0)
                    badBoy.DamageTroop(this, ref ourCombinedDefense);
                else break;
            }
        }

        void TroopCombatHostilesAttackingTurn()
        {
            if (HostileTroops.Count == 0)
                return;

            float enemyAttackPower = 0;
            foreach (Troop troop in HostileTroops)
            {
                float strength = troop.Strength;
                for (int i = 0; i < strength; ++i)
                    if (Loyalty.Random.RollDice(troop.BoardingStrength))
                        enemyAttackPower += 1f;
            }

            // Deal with mechanical defense first
            CurrentMechanicalBoardingDefense -= enemyAttackPower;
            float remainingAttack            = CurrentMechanicalBoardingDefense < 0 ? Math.Abs(CurrentMechanicalBoardingDefense) : 0;
            CurrentMechanicalBoardingDefense = CurrentMechanicalBoardingDefense.LowerBound(0);

            // spend rest of the attack strength to damage defending troops
            foreach (Troop goodGuy in OurTroops.ToArray()) // OurTroops will be modified
            {
                if (remainingAttack > 0)
                    goodGuy.DamageTroop(this, ref remainingAttack);
                else 
                    break;
            }
        }
    }
}