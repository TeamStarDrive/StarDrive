using Ship_Game.ExtensionMethods;
using Ship_Game.Ships;
using System;
using SDGraphics;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.Universe.SolarBodies // Fat Bastard - Refactored March 21, 2019
{
    public class GeodeticManager
    {
        readonly Planet P;
        float SystemCombatTimer;
        float ChanceToLaunchTroopsVsBombers;
        public float RepairRatePerSecond { get; private set; }

        float Population  => P.Population;
        Empire Owner      => P.Owner;
        Shield Shield     => P.Shield;
        Vector2 Position  => P.Position;
        bool HasSpacePort => P.HasSpacePort;
        int Level         => P.Level;
        int NumShipYards  => P.OrbitalStations.Count(s => s.ShipData.IsShipyard);
        SolarSystem ParentSystem     => P.System;
        int TurnsSinceTurnover       => P.TurnsSinceTurnover;
        float ShieldStrengthCurrent  => P.ShieldStrengthCurrent;
        float ShieldStrengthPercent  => P.ShieldStrengthMax > 0.01f ? P.ShieldStrengthCurrent / P.ShieldStrengthMax : 0;
        Array<PlanetGridSquare> TilesList => P.TilesList;

        public GeodeticManager(Planet planet)
        {
            P = planet;
            //AllNearShips = new BasicSensors(this,P.Owner);
        }

        public void Update(FixedSimTime timeStep)
        {
            if (P.System.DangerousForcesPresent(Owner))
                SystemCombatTimer += timeStep.FixedTime;
            else
                SystemCombatTimer = 0f;
        }

        public void DropBomb(Bomb bomb)
        {
            if (bomb.Owner == Owner)
                return; // No friendly_fire

            DeclareWarOnBombingEmpire(bomb);
            P.SetInGroundCombat(Owner);

            if (ShieldStrengthCurrent > 0f)
            {
                DamageColonyShields(bomb);
            }
            else
            {
                OrbitalDrop orbitalDrop = Aim(bomb);
                if (orbitalDrop != null)
                {
                    orbitalDrop.DamageColonySurface(bomb);
                    bomb.PlayCombatScreenEffects(P, orbitalDrop);
                }

                if (Population <= 0f)
                {
                    P.WipeOutColony(bomb.Owner);
                    return;
                }

                bomb.ResolveSpecialBombActions(P); // This is for "Free Owlwoks" bomb
            }

            TryLaunchTroopsVsBombers(bomb.Owner);
        }

        void TryLaunchTroopsVsBombers(Empire enemy)
        {
            if (Owner == null || Owner.isPlayer || !enemy.isPlayer)
                return;

            if (ShieldStrengthPercent > 0 && ShieldStrengthPercent < 0.25f)
            {
                // Start increasing the chance to launch assault vs bombers
                float assaultBombersChance = 100 - (ShieldStrengthPercent*100 * 4f);
                if (Owner.Random.RollDice(assaultBombersChance))
                    Owner.TryCreateAssaultBombersGoal(enemy, P);
            }
            else if (P.ShieldStrengthMax <= 0)
            {
                if (Owner.Random.RollDice(GetTroopLaunchChance()))
                    Owner.TryCreateAssaultBombersGoal(enemy, P);
            }

            // Local Method
            float GetTroopLaunchChance()
            {
                if (ChanceToLaunchTroopsVsBombers > 0)
                    return ChanceToLaunchTroopsVsBombers;

                // Recalculate chance since it is reset every turn
                var enemyBombers = P.System.ShipList.Filter(s => s.Loyalty == enemy && s.HasBombs
                                                                    && s.Position.Distance(P.Position) < P.GravityWellRadius);
                if (enemyBombers.Length == 0)
                    return 0;

                int totalBombs = enemyBombers.Sum(s => s.BombBays.Count);
                return totalBombs * 2;
            }
        }

        internal OrbitalDrop Aim(Bomb bomb)
        {
            if (TilesList.IsEmpty)
                return null;

            if (!P.Troops.Field.Fighting)
            {
                PlanetGridSquare tile = SelectTargetTile(bomb);
                return tile != null ? new OrbitalDrop { TargetTile = tile, Surface = P } : null;
            }

            Vector2 spot = BurstSpot(bomb);
            Building covered = CoveredBuilding(spot, bomb.BurstRadius);
            PlanetGridSquare target = covered != null ? TileOf(covered) : null;
            target ??= bomb.Owner.Random.ItemFilter(TilesList, t => !t.CombatBuildingOnTile) ?? P.Random.Item(TilesList);
            return new OrbitalDrop { TargetTile = target, Surface = P, OnField = true, FieldSpot = spot };
        }

        internal PlanetGridSquare SelectTargetTile(Bomb bomb)
        {
            if (TilesList.IsEmpty)
                return null;

            Empire bomber = bomb.Owner;
            if (!P.Random.RollDice(bomb.HitChance))
                return P.Random.Item(TilesList);

            PlanetGridSquare priorityTarget = !bomber.isPlayer && bomber.AI.PlansInvasionOf(P)
                ? bomber.Random.ItemFilter(TilesList, t => AirDefense.Intercepts(t.Building)) : null;
            priorityTarget ??= P.Troops.TroopsHereAreEnemies(bomber)
                ? null : bomber.Random.ItemFilter(TilesList, t => t.CombatBuildingOnTile);
            return priorityTarget ?? bomber.Random.ItemFilter(TilesList, t => !t.CombatBuildingOnTile) ?? P.Random.Item(TilesList);
        }

        Vector2 BurstSpot(Bomb bomb)
        {
            if (P.Random.RollDice(bomb.HitChance) && AimPoint(bomb.Owner, out Vector2 aim))
            {
                Vector2 spot = aim.GenerateRandomPointInsideCircle(OrbitalDrop.AimScatter, P.Random);
                return new Vector2(spot.X.Clamped(GroundFight.StagingWidth, GroundFight.FieldWidth),
                                   spot.Y.Clamped(0f, GroundFight.FieldDepth));
            }
            return new Vector2(P.Random.Float(GroundFight.StagingWidth, GroundFight.FieldWidth),
                               P.Random.Float(0f, GroundFight.FieldDepth));
        }

        bool AimPoint(Empire bomber, out Vector2 aim)
        {
            Troop[] troops = P.Troops.TroopsSafeToRead(out int count);
            int targets = 0;
            for (int i = 0; i < count; ++i)
                targets += GroundTargets(troops[i], bomber);

            if (targets > 0)
            {
                int pick = P.Random.Int(0, targets - 1);
                for (int i = 0; i < count; ++i)
                {
                    Troop troop = troops[i];
                    if (!OrbitalDrop.Bombable(troop, bomber))
                        continue;
                    Array<TroopUnit> units = troop.Units;
                    for (int u = 0; u < units.Count; ++u)
                    {
                        TroopUnit unit = units[u];
                        if (unit.Alive && !GroundFight.InStaging(unit) && pick-- == 0)
                        {
                            aim = new Vector2(unit.X, unit.Y);
                            return true;
                        }
                    }
                }
            }

            ReadOnlySpan<Building> buildings = P.Buildings;
            int standing = 0;
            for (int i = 0; i < buildings.Length; ++i)
                if (StandsOnField(buildings[i]))
                    ++standing;
            if (standing > 0)
            {
                int pick = P.Random.Int(0, standing - 1);
                for (int i = 0; i < buildings.Length; ++i)
                {
                    Building b = buildings[i];
                    if (StandsOnField(b) && pick-- == 0)
                    {
                        aim = new Vector2(b.FieldX, b.FieldY);
                        return true;
                    }
                }
            }

            aim = default;
            return false;
        }

        static int GroundTargets(Troop troop, Empire bomber)
        {
            if (!OrbitalDrop.Bombable(troop, bomber))
                return 0;
            int targets = 0;
            Array<TroopUnit> units = troop.Units;
            for (int u = 0; u < units.Count; ++u)
                if (units[u].Alive && !GroundFight.InStaging(units[u]))
                    ++targets;
            return targets;
        }

        static bool StandsOnField(Building b) => GroundFight.StandsInFight(b) && b.FieldX > 0f;

        internal Building CoveredBuilding(Vector2 spot, float radius)
        {
            ReadOnlySpan<Building> buildings = P.Buildings;
            Building nearest = null;
            float nearestDistance = radius + GroundFight.BuildingRadius;
            for (int i = 0; i < buildings.Length; ++i)
            {
                Building b = buildings[i];
                if (!StandsOnField(b))
                    continue;
                float distance = spot.Distance(new Vector2(b.FieldX, b.FieldY));
                if (distance <= nearestDistance)
                {
                    nearest = b;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        PlanetGridSquare TileOf(Building b)
        {
            for (int i = 0; i < TilesList.Count; ++i)
                if (TilesList[i].Building == b)
                    return TilesList[i];
            return null;
        }

        private void DeclareWarOnBombingEmpire(Bomb bomb)
        {
            if (Owner != null && !Owner.IsAtWarWith(bomb.Owner)
                              && TurnsSinceTurnover > 10
                              && bomb.Owner.isPlayer)
            {
                Owner.AI.DeclareWarOn(bomb.Owner, WarType.DefensiveWar);
            }
        }

        private void DamageColonyShields(Bomb bomb)
        {
            if (P.Universe.IsSystemViewOrCloser
                && P.Universe.Screen.IsInFrustum(P.Position, P.OrbitalRadius * 2))
            {
                Shield.HitShield(P, bomb, Position, P.Radius + 100f);
            }

            P.ChangeCurrentplanetaryShield(-bomb.PlanetDamage);
        }

        void AssignPlanetarySupply()
        {
            int remainingSupplyShuttles = P.NumSupplyShuttlesCanLaunch();
            if (remainingSupplyShuttles <= 0)
                return; // Maximum supply ships launched

            if (!P.TryGetShipsNeedRearm(out Ship[] ourShipsNeedRearm, Owner))
                return;

            for (int i = 0; i < ourShipsNeedRearm.Length && remainingSupplyShuttles-- > 0; i++)
               Owner.AI.AddPlanetaryRearmGoal(ourShipsNeedRearm[i], P);
        }

        public void AffectNearbyShips() // Refactored by Fat Bastard - 23, July 2018
        {
            if (Owner == null) 
                return;

            RepairRatePerSecond = GetPlanetRepairRatePerSecond();
            ChanceToLaunchTroopsVsBombers = 0; // Reset
            AssignPlanetarySupply();
            bool spaceCombat = P.SpaceCombatNearPlanet;

            for (int i = 0; i < ParentSystem.ShipList.Count; i++)
            {
                Ship ship = ParentSystem.ShipList[i];
                // skip dead ships still lingering in ShipList: Active flips false in
                // QueueTotalRemoval before their troops/modules are torn down
                // (OurTroops.Clear / = null), which would NRE in SupplyShip below.
                if (ship == null || !ship.Active)
                    continue;

                bool loyaltyMatch = ship.Loyalty == Owner || ship.Loyalty.IsAlliedWith(Owner);
                if (ship.Loyalty.IsFaction)
                    AddTroopsForFactions(ship);

                if (loyaltyMatch && !ship.Dismantling && (ship.Position.InRadius(Position, 7000f) ||
                                     ship.IsOrbiting(P) || ship.GetTether() == P))
                {
                    SupplyShip(ship, spaceCombat);
                    ship.AI.TerminateResupplyIfDone(SupplyType.All, terminateIfEnemiesNear: true);

                    if (!spaceCombat && ship.Loyalty == Owner) // dont do this for allies
                    {
                        LoadTroops(ship, P.NumTroopsCanLaunch);
                        DisengageTroopsFromCapturedShips(ship);
                    }
                }
            }
        }

        private void SupplyShip(Ship ship, bool spaceCombat)
        {
            if (ship.ShipData.Role == RoleName.platform) // platforms always get max ordnance to retain platforms Vanilla functionality
            {
                ship.ChangeOrdnance(ship.OrdinanceMax);
                ship.AddPower(ship.PowerStoreMax);
            }
            else
            {
                float supply = Level;
                supply *= HasSpacePort ? 5f : 2f;
                supply *= spaceCombat ? 0.1f : 10f;
                supply = Math.Max(.1f, supply);
                ship.AddPower(supply*10);
                ship.ChangeOrdnance(supply);
            }

            if (!spaceCombat && !ship.IsInRecentCombat) // the same charge for every shield, however far amplifiers raised it
                ship.ChargeShields(Level * 100f * P.Universe.P.TurnTimer);

            if (!ship.InCombat)
                ship.HealTroops(Level.LowerBound(1));
        }

        /// <summary>
        /// Maximum amount of Repair that this planet can give each ship which is in Orbit
        /// </summary>
        public float GetPlanetRepairRatePerSecond()
        {
            float baseRepairRate = P.TotalRepair * GlobalStats.Defaults.BaseShipyardRepair;
            float levelBasedBonus = P.Level * GlobalStats.Defaults.BonusRepairPerColonyLevel; // P.level is minimum 1
            float inCombatMod = P.SpaceCombatNearPlanet ? GlobalStats.Defaults.InCombatRepairModifier : 1f;
            float buildRate = 1f / P.ShipCostModifier; // build rate is inverse to the cost modifier
            float repairPool = baseRepairRate * levelBasedBonus * inCombatMod * buildRate;
            return repairPool;
        }

        private void LoadTroops(Ship ship, int garrisonSize)
        {
            if (ship.TroopCapacity == 0 || ship.TroopCapacity <= ship.TroopCount || ship.OnSquadRefitTrip)
                return;

            // a troop launched here joins the empire's OwnedShips only on the next update, so count our launches down ourselves
            int room = ship.TroopCapacity - ship.Carrier.NumTroopsInShipAndInSpace - ship.NumTroopsRebasingHere;
            int freeBays = ship.FreeTroopBays;
            foreach (Troop troop in P.Troops.GetTroopsOf(ship.Loyalty))
            {
                if (room <= 0 || garrisonSize == 0)
                    break;
                if (troop.IsVehicle && freeBays <= 0)
                    continue;

                Ship troopShip = troop.Launch();
                if (troopShip != null)
                {
                    garrisonSize--;
                    room--;
                    if (troop.IsVehicle)
                        freeBays--;
                    troopShip.AI.OrderRebaseToShip(ship);
                }
            }
        }

        void DisengageTroopsFromCapturedShips(Ship ship)
        {
            if (ship.TroopCount == 0 || ship.IsSingleTroopShip || ship.IsDefaultAssaultShuttle)
                return;

            // If we left garrisoned troops on a captured ship
            // remove them now as they are replaced with regular ship crew
            int troopsToTRemove = (ship.GetOurTroops().Count - ship.TroopCapacity).LowerBound(0);
            if (troopsToTRemove > 0)
                ship.DisengageExcessTroops(ship.GetOurTroops().Count - ship.TroopCapacity);
        }

        private void AddTroopsForFactions(Ship ship)
        {
            // @todo FB - need to separate this to a method which will return a troop based on faction
            if ((SystemCombatTimer % 30).AlmostZero()  && ship.TroopCapacity > ship.TroopCount)
            {
                if (ResourceManager.TryCreateTroop("Wyvern", ship.Loyalty, out Troop troop))
                {
                    troop.LandOnShip(ship);
                }
            }
        }
    }
}