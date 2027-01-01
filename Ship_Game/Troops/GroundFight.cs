using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Ship_Game.Utils;

namespace Ship_Game
{
    public readonly struct GroundShot
    {
        public readonly Planet Planet;
        public readonly Troop ShooterTroop;
        public readonly TroopUnit ShooterUnit;
        public readonly Building ShooterBuilding;
        public readonly Troop TargetTroop;
        public readonly TroopUnit TargetUnit;
        public readonly Building TargetBuilding;
        public readonly IWeaponTemplate Weapon;
        public readonly bool Hit;
        public readonly bool Critical;
        public readonly bool Killed;
        public readonly bool Shielded;
        public readonly bool Silent;
        public readonly GroundShotInFlight Flight;
        public readonly float ShooterX;
        public readonly float ShooterY;
        public readonly float TargetX;
        public readonly float TargetY;
        public readonly bool MissLeft;
        public readonly float BurstRadius;

        public GroundShot(Planet planet, Troop shooterTroop, TroopUnit shooterUnit, Building shooterBuilding,
                          Troop targetTroop, TroopUnit targetUnit, Building targetBuilding, IWeaponTemplate weapon,
                          bool hit, bool critical, bool killed, GroundShotInFlight flight = null,
                          float shooterX = 0f, float shooterY = 0f, float targetX = 0f, float targetY = 0f, bool shielded = false,
                          bool silent = false, bool missLeft = false, float burstRadius = 0f)
        {
            Planet = planet;
            Shielded = shielded;
            Silent = silent;
            MissLeft = missLeft;
            BurstRadius = burstRadius;
            Flight = flight;
            ShooterX = shooterX;
            ShooterY = shooterY;
            TargetX = targetX;
            TargetY = targetY;
            ShooterTroop = shooterTroop;
            ShooterUnit = shooterUnit;
            ShooterBuilding = shooterBuilding;
            TargetTroop = targetTroop;
            TargetUnit = targetUnit;
            TargetBuilding = targetBuilding;
            Weapon = weapon;
            Hit = hit;
            Critical = critical;
            Killed = killed;
        }
    }

    public enum GroundTarget
    {
        Any,
        Buildings,
        Units,
    }

    [Flags]
    public enum GroundMount
    {
        None = 0,
        Infantry = 1,
        GroundVehicle = 2,
        Airborne = 4,
        Vehicle = GroundVehicle | Airborne,
        Any = Infantry | Vehicle,
    }

    [StarDataType]
    public sealed class GroundShotInFlight
    {
        [StarData] public Empire Owner;
        [StarData] public Troop ShooterTroop;
        [StarData] public Building ShooterBuilding;
        [StarData] public TroopUnit TargetUnit;
        [StarData] public Building TargetBuilding;
        [StarData] public string Weapon;
        [StarData] public float Damage;
        [StarData] public bool Hit;
        [StarData] public bool Critical;
        [StarData] public float TimeLeft;
        [StarData] public TroopUnit ShooterUnit;
        [StarData] public float FromX;
        [StarData] public float FromY;
        [StarData] public float FlightTime;
        [StarData] public bool Silent;
        [StarData(DefaultValue = 1f)] public float DamageMultiplier = 1f;
        [StarData] public bool MissLeft;
        [StarData] public float Doom;
    }

    [StarDataType]
    public sealed class GroundBeam
    {
        [StarData] public Empire Owner;
        [StarData] public Troop ShooterTroop;
        [StarData] public TroopUnit ShooterUnit;
        [StarData] public Building ShooterBuilding;
        [StarData] public int ShooterSlot;
        [StarData] public TroopUnit TargetUnit;
        [StarData] public Building TargetBuilding;
        [StarData] public string Weapon;
        [StarData] public float SoftDamagePerSecond;
        [StarData] public float HardDamagePerSecond;
        [StarData] public bool Hit;
        [StarData] public bool Critical;
        [StarData] public float TimeLeft;
        [StarData] public float Duration;
        [StarData] public float EndX;
        [StarData] public float EndY;
        [StarData] public bool PastShield;
        public bool Shielded;
        public double SparkAt;
    }

    public static class GroundFight
    {
        public const float StagingWidth = 50f;
        public const float BattleWidth = 200f;
        public const float FieldWidth = StagingWidth + BattleWidth;
        public const float FieldDepth = 120f;
        public const float MiddleX = StagingWidth + BattleWidth / 2f;
        public const float MiddleY = FieldDepth / 2f;
        const float RangeTolerance = 0.01f;
        public const float LeastHitShare = 0.25f;
        public const float MaxRangeHitShare = 0.5f;
        public const float MovingFirePenalty = 0.15f;
        public const float MovingFirePenaltyPerLevel = 0.015f;
        public const float BackOffSpeedShare = 0.75f;
        public const float MeleeRange = 5f;
        public const float BurstShare = 0.3f;
        public const float BurstCutPerLevel = 0.02f;
        public const float MissOffset = 5f;
        public const float BurstMissClearance = 1f;
        public const float ReferenceFightDistance = BattleWidth / 2f;
        public const float ReferenceFightTime = 60f;
        public const float ReferenceEffectiveRange = 20f;
        public const float ReferenceMaxRange = 40f;
        public const float SlowestFieldCrossing = 10f;
        public const float BuildingPickDistance = 30f;
        public const float BuildingRadius = 6f;
        public const float BuildingClearance = 2f;
        public const float StartSpread = 8f;
        public const float EntrySpread = 8f;
        public const float GarrisonGap = 12f;
        public const int NearestPicks = 3;
        public const int ReachScanSteps = 4;
        public const float MeetInterval = 5f;

        public static bool AtWar(Empire a, Empire b)
        {
            return a != null && b != null && a != b && (a.IsAtWarWith(b) || b.IsAtWarWith(a));
        }

        public static bool AreHostile(Troop a, Troop b)
        {
            return a != b && AtWar(a.Loyalty, b.Loyalty);
        }

        public static bool OnOwnersSide(Troop troop, Planet planet) => OnOwnersSide(troop.Loyalty, planet);

        public static bool OnOwnersSide(Empire empire, Planet planet)
        {
            return planet.Owner != null && empire != null && (empire == planet.Owner || empire.IsAlliedWith(planet.Owner));
        }

        public static bool InStaging(TroopUnit unit) => unit.X < StagingWidth;

        public static bool StandsInFight(Building b) => b != null && b.IsAttackable && !b.IsDestroyed;

        static bool Stands(Planet planet, Building b) => StandsInFight(b) && planet.HoldsBuilding(b);

        public static bool BuildingFights(Building b, Planet planet, Troop troop)
            => StandsInFight(b) && AtWar(troop.Loyalty, planet.Owner);

        public static bool AnyCombatBuilding(Planet planet)
        {
            if (planet.Owner == null)
                return false;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
                if (StandsInFight(buildings[i]))
                    return true;
            return false;
        }

        public static int CombatBuildings(Planet planet)
        {
            int count = 0;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
                if (StandsInFight(buildings[i]))
                    ++count;
            return count;
        }

        public static bool HasFight(Planet planet, Troop ignoring = null)
        {
            Troop[] troops = planet.Troops.TroopsSafeToRead(out int count);
            bool building = AnyCombatBuilding(planet);
            for (int i = 0; i < count; ++i)
            {
                Troop a = troops[i];
                if (a == null || a == ignoring || a.IsDead)
                    continue;
                if (building && AtWar(a.Loyalty, planet.Owner))
                    return true;
                for (int j = i + 1; j < count; ++j)
                {
                    Troop b = troops[j];
                    if (b != null && b != ignoring && !b.IsDead && AreHostile(a, b))
                        return true;
                }
            }
            return false;
        }

        public static bool Fights(Planet planet, Troop troop)
        {
            if (troop.IsDead)
                return false;
            if (AtWar(troop.Loyalty, planet.Owner) && AnyCombatBuilding(planet))
                return true;
            Troop[] troops = planet.Troops.TroopsSafeToRead(out int count);
            return FightsATroop(troops, count, troop);
        }

        public static bool IsOnlyBetween(Planet planet, Empire a, Empire b)
        {
            Troop[] troops = planet.Troops.TroopsSafeToRead(out int count);
            bool building = AnyCombatBuilding(planet);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop == null || troop.IsDead)
                    continue;

                bool fightsBuilding = building && AtWar(troop.Loyalty, planet.Owner);
                if (!fightsBuilding && !FightsATroop(troops, count, troop))
                    continue;
                if (troop.Loyalty != a && troop.Loyalty != b)
                    return false;
                if (fightsBuilding && planet.Owner != a && planet.Owner != b)
                    return false;
            }
            return true;
        }

        static bool FightsATroop(Troop[] troops, int count, Troop troop)
        {
            for (int i = 0; i < count; ++i)
            {
                Troop other = troops[i];
                if (other != null && !other.IsDead && AreHostile(troop, other))
                    return true;
            }
            return false;
        }

        public static void OnTroopEntered(Planet planet, Troop troop)
        {
            if (troop.Units == null)
                return;

            GroundField field = planet.Troops.Field;
            troop.MetByEmpires = null;
            field.MeetPending = true;
            if (!HasFight(planet))
                ClearFightState(troop);
            else if (!field.Fighting || !HasFight(planet, ignoring: troop) && !AirDefense.HostileComingIn(planet))
                StartFight(planet, troop);
            else
                Enter(troop, planet);
        }

        internal static void StartForApproach(Planet planet, Troop squad)
        {
            if (!planet.Troops.Field.Fighting && Fights(planet, squad))
                StartFight(planet, entering: null);
        }

        static void StartFight(Planet planet, Troop entering)
        {
            if (!planet.Troops.Field.Fighting)
                GroundField.PlaceBuildings(planet);
            Array<Troop> troops = planet.Troops.FieldTroops;
            int ours = 0;
            int theirs = 0;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop == entering || troop.Units == null)
                    continue;
                if (OnOwnersSide(troop, planet))
                    ++ours;
                else
                    ++theirs;
            }

            float front = GroundField.FrontOfBuildings(planet);
            int ourIndex = 0;
            int theirIndex = 0;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null)
                    continue;
                if (troop == entering)
                    Enter(troop, planet);
                else if (OnOwnersSide(troop, planet))
                    StartWhereItStands(troop, planet, GarrisonSpot(front, ourIndex++, ours));
                else
                    StartWhereItStands(troop, planet, InvaderSpot(theirIndex++, theirs));
            }

            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
                if (StandsInFight(buildings[i]))
                    StartBuildingFight(buildings[i], planet);
            planet.Troops.Field.Fighting = true;
            planet.Troops.Field.MeetPending = true;
            planet.Troops.Field.Record = GroundFightRecord.Start(planet);
        }

        static void MeetEnemies(Planet planet)
        {
            Array<Troop> troops = planet.Troops.FieldTroops;
            Empire owner = planet.Owner;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            bool buildingsFight = false;
            for (int i = 0; owner != null && i < buildings.Length && !buildingsFight; ++i)
                buildingsFight = StandsInFight(buildings[i]);

            for (int i = 0; i < troops.Count; ++i)
            {
                Troop seen = troops[i];
                if (seen.Units == null || seen.IsDead)
                    continue;
                for (int j = 0; j < troops.Count; ++j)
                {
                    Troop seer = troops[j];
                    if (seer.Units != null && !seer.IsDead && AreHostile(seer, seen))
                        Meet(seer.Loyalty, seen);
                }
                if (buildingsFight && AtWar(owner, seen.Loyalty))
                {
                    Meet(owner, seen);
                    for (int b = 0; b < buildings.Length; ++b)
                        if (StandsInFight(buildings[b]))
                            Meet(seen.Loyalty, owner, buildings[b]);
                }
            }
        }

        static void Meet(Empire seer, Troop seen)
        {
            if (seer.IsFaction || seen.Loyalty.IsFaction || seen.MetByEmpires?.Contains(seer.Id) == true)
                return;
            (seen.MetByEmpires ??= new()).Add(seer.Id);
            bool vehicle = seen.IsVehicle;
            seer.NoteGroundForceMet(seen.Loyalty, vehicle ? MetGroundForce.Vehicles : MetGroundForce.Soldiers,
                                    seen.AverageArmor(livingOnly: false), seen.AverageResist(livingOnly: false), vehicle && seen.IsAirborne,
                                    seen.TotalShields(livingOnly: false) / Math.Max(seen.TotalUnits, 1));
        }

        static void Meet(Empire seer, Empire owner, Building seen)
        {
            if (seer.IsFaction || owner.IsFaction || seen.MetByEmpires?.Contains(seer.Id) == true)
                return;
            (seen.MetByEmpires ??= new()).Add(seer.Id);
            seer.NoteGroundForceMet(owner, MetGroundForce.Building, 0f, 0f);
        }

        static void EndFight(Planet planet)
        {
            GroundField field = planet.Troops.Field;
            field.Record?.End(planet);
            field.Fighting = false;
            field.ClearRuins();
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                ClearFightState(troops[i]);
                troops[i].MetByEmpires = null;
            }

            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
            {
                Building b = buildings[i];
                b.GroundSlotCooldowns = null;
                b.GroundSlotSalvoLeft = null;
                b.GroundSlotTargets = null;
                b.GroundSlotWeapons = null;
                b.MetByEmpires = null;
            }
            field.ShotsInFlight = null;
            field.Beams = null;
            field.LastActsFirst = false;
        }

        public static void ClearFightState(Troop troop)
        {
            troop.FallingBack = false;
            if (troop.Units == null)
                return;

            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                unit.X = 0f;
                unit.Y = 0f;
                unit.Cooldown = 0f;
                unit.SalvoLeft = 0;
                unit.ResetMoreWeapons();
                unit.ClearTarget();
            }
        }

        static bool Placed(Troop troop)
        {
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                if (unit.X != 0f || unit.Y != 0f)
                    return true;
            }
            return false;
        }

        public static Vector2 GarrisonSpot(float front, int index, int count)
        {
            float x = front - BuildingClearance - StartSpread - (index % 2) * GarrisonGap;
            float y = FieldDepth * (index + 0.5f) / Math.Max(count, 1);
            return new Vector2(Math.Max(x, StagingWidth + StartSpread), y);
        }

        public static Vector2 InvaderSpot(int index, int count)
        {
            float x = StagingWidth + StartSpread + (index % 2) * GarrisonGap;
            float y = FieldDepth * (index + 0.5f) / Math.Max(count, 1);
            return new Vector2(x, y);
        }

        static void Enter(Troop troop, Planet planet)
        {
            bool ours = OnOwnersSide(troop, planet);
            Vector2? spot = planet.Troops.Field.EntrySpot;
            float lane = spot?.Y ?? planet.Random.Float(EntrySpread, FieldDepth - EntrySpread);
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                float inward = planet.Random.Float(0f, EntrySpread);
                if (ours)
                    unit.X = FieldWidth - inward;
                else if (!(troop.SpeedOf(unit) > 0f))
                    unit.X = StagingWidth;
                else
                    unit.X = spot.HasValue ? spot.Value.X + inward - EntrySpread / 2f : inward;
                unit.Y = (lane + planet.Random.Float(-EntrySpread, EntrySpread)).Clamped(0f, FieldDepth);
                unit.ClearTarget();
            }
            StaggerCooldowns(troop, planet);
        }

        static void StartWhereItStands(Troop troop, Planet planet, Vector2 spot)
        {
            if (Placed(troop))
                return;

            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                float angle = planet.Random.Float(0f, 2f * MathF.PI);
                float distance = MathF.Sqrt(planet.Random.Float(0f, StartSpread * StartSpread));
                unit.X = (spot.X + MathF.Cos(angle) * distance).Clamped(StagingWidth, FieldWidth);
                unit.Y = (spot.Y + MathF.Sin(angle) * distance).Clamped(0f, FieldDepth);
                unit.ClearTarget();
            }
            StaggerCooldowns(troop, planet);
        }

        static void StaggerCooldowns(Troop troop, Planet planet)
        {
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                IWeaponTemplate weapon = troop.UnitWeapon(unit);
                unit.Cooldown = weapon != null ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(weapon)) : 0f;
                unit.SalvoLeft = 0;
                if (unit.MoreWeapons == null)
                    continue;
                unit.EnsureMoreWeaponState();
                for (int s = 1; s < unit.WeaponSlots; ++s)
                {
                    IWeaponTemplate more = troop.UnitWeapon(unit, s);
                    unit.MoreCooldowns[s - 1] = more != null
                        ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(more)) : 0f;
                    unit.MoreSalvoLeft[s - 1] = 0;
                }
            }
        }

        static void StartBuildingFight(Building b, Planet planet)
        {
            int slots = b.GroundSlots;
            b.LockGroundWeapons(planet.Owner);
            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                b.GroundSlotCooldowns[slot] = weapon != null
                    ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(weapon, b.GroundFireDelayFactor(planet.Level))) : 0f;
                b.GroundSlotSalvoLeft[slot] = 0;
                b.GroundSlotTargets[slot] = null;
            }
        }

        public static bool Update(Planet planet, float dt)
        {
            GroundField field = planet.Troops.Field;
            bool comingIn = AirDefense.HostileComingIn(planet);
            if (!HasFight(planet) && !comingIn)
            {
                field.Beams = null;
                if (field.ShotsInFlight != null)
                {
                    field.Grid.Rebuild(planet.Troops.FieldTroops);
                    UpdateShotsInFlight(planet, dt);
                    RemoveDeadTroops(planet);
                    if (field.ShotsInFlight != null)
                        return false;
                }
                if (field.Fighting)
                    EndFight(planet);
                return false;
            }

            if (!field.Fighting)
                StartFight(planet, entering: null);
            GroundField.PlaceLateBuildings(planet);
            PlaceLateSquads(planet);
            field.MeetTimer -= dt;
            if (field.MeetPending || field.MeetTimer <= 0f)
            {
                field.MeetPending = false;
                field.MeetTimer = MeetInterval;
                MeetEnemies(planet);
            }

            Array<Troop> troops = planet.Troops.FieldTroops;
            ++field.Steps;
            field.Grid.Rebuild(troops);
            UpdateShotsInFlight(planet, dt);
            CountIncoming(planet);
            UpdateBeams(planet, dt);

            bool lastFirst = field.LastActsFirst;
            field.LastActsFirst = !lastFirst;
            if (lastFirst)
                UpdateBuildings(planet, dt);

            int count = troops.Count;
            for (int i = 0; i < count; ++i)
            {
                int index = lastFirst ? count - 1 - i : i;
                if (index >= troops.Count)
                    continue;
                Troop troop = troops[index];
                if (troop.Units == null || troop.IsDead)
                    continue;
                CheckFallBack(planet, troop);
                Formation formation = FormationOf(planet, troop);
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    if (unit.Alive)
                        UpdateUnit(planet, troop, unit, dt, formation);
                }
                troop.HealInFight(dt);
            }

            if (!lastFirst)
                UpdateBuildings(planet, dt);

            RemoveDeadTroops(planet);
            bool fight = HasFight(planet);
            if (fight && LaunchFallenBack(planet))
                fight = HasFight(planet);
            (field.Record ??= GroundFightRecord.Start(planet)).Advance(planet, dt);
            if (!fight && !comingIn && field.ShotsInFlight == null)
                EndFight(planet);
            return true;
        }

        public const float FallBackDepth = 10f;
        public const float FormationLeash = 10f;

        // how far and how fast a squad that keeps formation lets its teams walk this step (4106)
        readonly struct Formation
        {
            public readonly bool Keeps;
            readonly float Pace;
            readonly float Forward;
            readonly float Front;

            public Formation(float pace, float forward, float front)
            {
                Keeps = true;
                Pace = pace;
                Forward = forward;
                Front = front;
            }

            public float PaceOf(float speed) => Keeps ? Math.Min(speed, Pace) : speed;

            public float Held(float x, float next)
            {
                if (!Keeps)
                    return next;
                float most = Math.Max(Forward * x, Front);
                return Forward * next > most ? Forward * most : next;
            }
        }

        static Formation FormationOf(Planet planet, Troop troop)
        {
            if (!troop.KeepsFormation || troop.FallingBack)
                return default;
            float forward = OnOwnersSide(troop, planet) ? -1f : 1f;
            float pace = float.MaxValue, rear = float.MaxValue;
            for (int u = 0; u < troop.Units.Count; ++u)
            {
                TroopUnit unit = troop.Units[u];
                float speed = troop.SpeedOf(unit);
                if (!unit.Alive || !(speed > 0f) || troop.UnitWeapon(unit) == null)
                    continue;
                pace = Math.Min(pace, speed);
                rear = Math.Min(rear, forward * unit.X);
            }
            return pace < float.MaxValue ? new Formation(pace, forward, rear + FormationLeash) : default;
        }

        static bool CanFallBack(Planet planet, Troop troop)
        {
            if (!OnOwnersSide(troop, planet) && !ResourceManager.ShipTemplateExists(troop.Loyalty.data.DefaultTroopShip))
                return false;
            for (int u = 0; u < troop.Units.Count; ++u)
            {
                TroopUnit unit = troop.Units[u];
                if (unit.Alive && !(troop.SpeedOf(unit) > 0f))
                    return false;
            }
            return true;
        }

        static void CheckFallBack(Planet planet, Troop troop)
        {
            if (troop.FallingBack || !troop.BelowFallBackShare(OnOwnersSide(troop, planet)))
                return;
            if (Fights(planet, troop) && CanFallBack(planet, troop))
                troop.FallingBack = true;
        }

        static bool LaunchFallenBack(Planet planet)
        {
            bool launched = false;
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Troop troop = troops[i];
                if (troop.FallingBack && AllInStaging(troop))
                {
                    if (launched && !HasFight(planet))
                        break;
                    troop.LaunchFallenBack();
                    launched = true;
                }
            }
            return launched;
        }

        static bool AllInStaging(Troop troop)
        {
            for (int u = 0; u < troop.Units.Count; ++u)
            {
                TroopUnit unit = troop.Units[u];
                if (unit.Alive && !InStaging(unit))
                    return false;
            }
            return true;
        }

        static void FallBack(Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);
            float x = unit.X;
            float stop = StagingWidth - FallBackDepth;
            if (x > stop)
                unit.X = Math.Max(x - troop.SpeedOf(unit) * dt, stop);
            unit.Moving = unit.X < x;

            if (InStaging(unit))
            {
                if (unit.MoreWeapons != null)
                {
                    unit.EnsureMoreWeaponState();
                    for (int i = 0; i < unit.MoreWeapons.Length; ++i)
                        unit.MoreCooldowns[i] = CooledDown(unit.MoreCooldowns[i], unit.MoreSalvoLeft[i], dt);
                }
                return;
            }
            FireInReach(planet, troop, unit, dt);
        }

        static void BackAway(Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);
            float x = unit.X;
            if (x < GroundField.BuildingBackX)
                unit.X = Math.Min(x + troop.SpeedOf(unit) * BackOffSpeedShare * dt, GroundField.BuildingBackX);
            unit.Moving = unit.X > x;
            FireInReach(planet, troop, unit, dt);
        }

        static void FireInReach(Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            if (troop.UnitWeapon(unit) is { } weapon)
                FireStanding(planet, troop, unit, weapon);
            if (unit.MoreWeapons != null)
                UpdateMoreWeapons(planet, troop, unit, dt);
        }

        static void PlaceLateSquads(Planet planet)
        {
            Array<Troop> troops = planet.Troops.FieldTroops;
            float front = -1f;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || Placed(troop))
                    continue;
                if (front < 0f)
                    front = GroundField.FrontOfBuildings(planet);
                StartWhereItStands(troop, planet, OnOwnersSide(troop, planet)
                    ? GarrisonSpot(front, i, troops.Count) : InvaderSpot(i, troops.Count));
            }
        }

        static void UpdateBuildings(Planet planet, float dt)
        {
            if (planet.Owner == null)
                return;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
                if (StandsInFight(buildings[i]))
                    UpdateBuilding(planet, buildings[i], dt);
        }

        static void UpdateShotsInFlight(Planet planet, float dt)
        {
            GroundField field = planet.Troops.Field;
            Array<GroundShotInFlight> shots = field.ShotsInFlight;
            if (shots == null)
                return;

            for (int i = 0; i < shots.Count; ++i)
            {
                GroundShotInFlight shot = shots[i];
                shot.TimeLeft -= dt;
                if (shot.TimeLeft > 0f)
                    continue;

                shots.RemoveAt(i--);
                Land(planet, ResourceManager.GetGroundWeaponOrNull(shot.Weapon), shot.Owner, shot.ShooterTroop,
                     shot.ShooterUnit, shot.ShooterBuilding, shot.TargetUnit, shot.TargetBuilding, shot.Damage, shot.Hit,
                     shot.Critical, shot);
            }

            if (shots.Count == 0 && field.ShotsInFlight == shots)
                field.ShotsInFlight = null;
        }

        static void CountIncoming(Planet planet)
        {
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                Array<TroopUnit> units = troops[i].Units;
                if (units != null)
                    for (int u = 0; u < units.Count; ++u)
                        units[u].Incoming = 0f;
            }
            Array<GroundShotInFlight> shots = planet.Troops.Field.ShotsInFlight;
            if (shots != null)
                for (int i = 0; i < shots.Count; ++i)
                    if (shots[i].TargetUnit is { } target)
                        target.Incoming += shots[i].Doom;
        }

        public static bool Doomed(TroopUnit unit)
            => unit != null && unit.Incoming > 0f && unit.Incoming >= unit.HP
               && unit.Incoming >= unit.HP + (unit.Squad?.ShieldOf(unit) ?? 0f);

        static bool DropsDoomed(TroopUnit target, float cooldown) => cooldown <= 0f && Doomed(target);

        static float DoomOf(Planet planet, IWeaponTemplate weapon, Empire owner, TroopUnit target, float damage, bool critical)
            => SquadOf(planet, target, out Troop squad)
                ? Math.Max(DamageThroughArmor(damage, squad.ArmorOf(target), squad.ResistOf(target), ArmorPiercingOf(weapon, owner), critical), 0f)
                : 0f;

        static void RemoveDeadTroops(Planet planet)
        {
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Troop troop = troops[i];
                if (troop.IsDead)
                    planet.Troops.TryRemoveTroop(troop, quiet: true);
            }
        }

        static void UpdateUnit(Planet planet, Troop troop, TroopUnit unit, float dt, in Formation formation)
        {
            if (troop.FallingBack)
            {
                if (OnOwnersSide(troop, planet))
                    BackAway(planet, troop, unit, dt);
                else
                    FallBack(planet, troop, unit, dt);
                return;
            }
            if (InStaging(unit))
            {
                CrossStaging(troop, unit, dt, formation);
                return;
            }
            UpdateFirstWeapon(planet, troop, unit, dt, formation);
            if (unit.MoreWeapons != null)
                UpdateMoreWeapons(planet, troop, unit, dt);
        }

        static void CrossStaging(Troop troop, TroopUnit unit, float dt, in Formation formation)
        {
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);
            if (unit.MoreWeapons != null)
            {
                unit.EnsureMoreWeaponState();
                for (int i = 0; i < unit.MoreWeapons.Length; ++i)
                    unit.MoreCooldowns[i] = CooledDown(unit.MoreCooldowns[i], unit.MoreSalvoLeft[i], dt);
            }
            float speed = troop.SpeedOf(unit);
            float x = unit.X;
            unit.X = speed > 0f ? formation.Held(x, Math.Min(x + formation.PaceOf(speed) * dt, FieldWidth)) : StagingWidth;
            unit.Moving = !formation.Keeps || unit.X != x;
        }

        static void UpdateMoreWeapons(Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            unit.EnsureMoreWeaponState();
            for (int s = 1; s < unit.WeaponSlots; ++s)
            {
                int i = s - 1;
                unit.MoreCooldowns[i] = CooledDown(unit.MoreCooldowns[i], unit.MoreSalvoLeft[i], dt);
                IWeaponTemplate weapon = troop.UnitWeapon(unit, s);
                if (weapon == null)
                    continue;

                float distance = 0f;
                if (!(HasValidTarget(planet, troop, unit.MoreTargets[i], unit.MoreTargetBuildings[i], weapon)
                      && InReach(unit, unit.MoreTargets[i], unit.MoreTargetBuildings[i], weapon, out distance)
                      && !DropsDoomed(unit.MoreTargets[i], unit.MoreCooldowns[i]))
                    && !PickTargetInReach(planet, troop, unit, weapon, out unit.MoreTargets[i], out unit.MoreTargetBuildings[i],
                                          out distance))
                    continue;

                int shots = ShotsDue(weapon, ref unit.MoreCooldowns[i], ref unit.MoreSalvoLeft[i], out int firstShot);
                if (shots == 0)
                    continue;

                FireShots(planet, troop, unit, s, weapon, shots, firstShot, unit.MoreTargets[i], unit.MoreTargetBuildings[i], distance);
            }
        }

        static bool InReach(TroopUnit unit, TroopUnit target, Building building, IWeaponTemplate weapon, out float distance)
        {
            distance = building != null ? DistanceFromBuilding(unit, building) : Distance(unit, target.X, target.Y);
            return distance <= weapon.GroundMaxRange + RangeTolerance;
        }

        static bool Targetable(Troop troop, TroopUnit candidate, IWeaponTemplate weapon)
        {
            Troop squad = candidate.Squad;
            return candidate.Alive && squad != null && AreHostile(troop, squad) && !squad.IsDead && CanHit(weapon, troop, squad);
        }

        public const float VehiclesFirstRatio = Troop.ReferenceHardShot / Troop.ReferenceSoftShot;

        public static bool? PrefersVehicles(IWeaponTemplate weapon)
        {
            float soldiersAt = weapon.GroundDamageSoft * VehiclesFirstRatio;
            return weapon.GroundDamageHard > soldiersAt ? true
                 : weapon.GroundDamageHard < soldiersAt ? false : (bool?)null;
        }

        static bool OfKind(TroopUnit candidate, bool? vehicles) => vehicles == null || candidate.Squad.IsVehicle == vehicles.Value;

        static bool PickTargetInReach(Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon,
                                      out TroopUnit target, out Building building, out float distance)
        {
            target = null;
            building = null;
            distance = 0f;
            float reach = weapon.GroundMaxRange + RangeTolerance;
            Building nearest = NearestBuilding(planet, troop, weapon, unit.X, unit.Y, out float toBuilding);
            bool canBuilding = nearest != null && toBuilding <= reach;

            UnitGrid grid = planet.Troops.Field.Grid;
            int left = UnitGrid.Column(unit.X - reach), right = UnitGrid.Column(unit.X + reach);
            int top = UnitGrid.Row(unit.Y - reach), bottom = UnitGrid.Row(unit.Y + reach);
            bool? vehicles = PrefersVehicles(weapon);
            int units = 0, kindUnits = 0, live = 0, liveKind = 0;
            ulong hostile = grid.AtWarWith(troop.Loyalty);
            for (int r = top; hostile != 0UL && r <= bottom; ++r)
            {
                for (int c = left; c <= right; ++c)
                {
                    if (!grid.Holds(c, r, hostile))
                        continue;
                    Array<TroopUnit> cell = grid.At(c, r);
                    if (cell == null)
                        continue;
                    for (int i = 0; i < cell.Count; ++i)
                    {
                        TroopUnit candidate = cell[i];
                        if (Targetable(troop, candidate, weapon) && Distance(unit, candidate.X, candidate.Y) <= reach)
                        {
                            bool isKind = OfKind(candidate, vehicles);
                            ++units;
                            if (isKind)
                                ++kindUnits;
                            if (!Doomed(candidate))
                            {
                                ++live;
                                if (isKind)
                                    ++liveKind;
                            }
                        }
                    }
                }
            }

            GroundTarget prefers = weapon.GroundTarget;
            if (canBuilding && (prefers == GroundTarget.Buildings || units == 0
                                || prefers == GroundTarget.Any && planet.Random.Float(0f, units + 1f) < 1f))
            {
                building = nearest;
                distance = toBuilding;
                return true;
            }
            if (units == 0)
                return false;

            bool liveOnly = live > 0;
            int ofKind = liveOnly ? liveKind : kindUnits;
            bool? kind = ofKind > 0 ? vehicles : null;
            int pick = planet.Random.Int(0, (ofKind > 0 ? ofKind : liveOnly ? live : units) - 1);
            for (int r = top; r <= bottom; ++r)
            {
                for (int c = left; c <= right; ++c)
                {
                    if (!grid.Holds(c, r, hostile))
                        continue;
                    Array<TroopUnit> cell = grid.At(c, r);
                    if (cell == null)
                        continue;
                    for (int i = 0; i < cell.Count; ++i)
                    {
                        TroopUnit candidate = cell[i];
                        if (!Targetable(troop, candidate, weapon) || !OfKind(candidate, kind) || liveOnly && Doomed(candidate))
                            continue;
                        float span = Distance(unit, candidate.X, candidate.Y);
                        if (span <= reach && pick-- == 0)
                        {
                            target = candidate;
                            distance = span;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        static void UpdateFirstWeapon(Planet planet, Troop troop, TroopUnit unit, float dt, in Formation formation)
        {
            unit.Moving = false;
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);

            IWeaponTemplate weapon = troop.UnitWeapon(unit);
            if (weapon == null)
                return;

            float speed = troop.SpeedOf(unit);
            if (!(speed > 0f))
            {
                FireStanding(planet, troop, unit, weapon);
                return;
            }

            if (!(HasValidTarget(planet, troop, unit.Target, unit.TargetBuilding, weapon)
                  && (InReach(unit, unit.Target, unit.TargetBuilding, weapon, out _)
                      ? !DropsDoomed(unit.Target, unit.Cooldown)
                      : (planet.Troops.Field.Steps + unit.Figure) % ReachScanSteps != 0)))
            {
                if (PickTargetInReach(planet, troop, unit, weapon, out TroopUnit inReach, out Building buildingInReach, out _)
                    && HasValidTarget(planet, troop, inReach, buildingInReach, weapon))
                {
                    unit.Target = inReach;
                    unit.TargetBuilding = buildingInReach;
                }
                else if (!HasValidTarget(planet, troop, unit.Target, unit.TargetBuilding, weapon)
                         && !PickTarget(planet, troop, unit, weapon, out unit.Target, out unit.TargetBuilding))
                {
                    return;
                }
            }

            Building building = unit.TargetBuilding;
            TroopUnit target = unit.Target;
            if (building == null && target == null)
                return;

            float targetX = building?.FieldX ?? target.X;
            float targetY = building?.FieldY ?? target.Y;
            float dx = targetX - unit.X;
            float dy = targetY - unit.Y;
            float span = (float)Math.Sqrt(dx*dx + dy*dy);
            float distance = building != null ? Math.Max(span - BuildingRadius, 0f) : span;
            float range = weapon.GroundMaxRange;
            float fullChance = weapon.GroundEffectiveRange;
            float stopAt = unit.KeepsRange ? range : Math.Min(fullChance, range);
            float pace = formation.PaceOf(speed);
            if (distance > range + RangeTolerance)
            {
                float closing = Math.Min(pace * dt, distance - stopAt);
                distance = Advance(unit, dx, dy, span, closing, distance, building, target, formation);
                if (distance > range + RangeTolerance)
                    return;
            }
            else if (!unit.KeepsRange && distance > fullChance + RangeTolerance)
            {
                float move = Math.Min(pace * dt, distance - fullChance);
                distance = Advance(unit, dx, dy, span, move, distance, building, target, formation);
            }
            else if (building == null && !unit.HoldsGround && distance >= MeleeRange && distance < stopAt - RangeTolerance && CanWalk(target))
            {
                float x = unit.X, y = unit.Y;
                MoveTowards(unit, dx, dy, span, -Math.Min(pace * BackOffSpeedShare * dt, stopAt - distance));
                KeepInFormation(unit, x, y, formation);
                unit.Moving = Distance(unit, x, y) > 0f;
                distance = Distance(unit, target.X, target.Y);
            }

            int shots = ShotsDue(weapon, ref unit.Cooldown, ref unit.SalvoLeft, out int firstShot);
            if (shots == 0)
                return;

            FireShots(planet, troop, unit, 0, weapon, shots, firstShot, building != null ? null : target, building, distance);
        }

        static bool CanWalk(TroopUnit unit)
            => unit.Squad is Troop squad && squad.UnitWeapon(unit) != null && squad.SpeedOf(unit) > 0f;

        // walks towards its target, no farther than its formation lets it, and returns its distance from it
        static float Advance(TroopUnit unit, float dx, float dy, float span, float move, float distance,
                             Building building, TroopUnit target, in Formation formation)
        {
            float x = unit.X, y = unit.Y;
            MoveTowards(unit, dx, dy, span, move);
            if (!KeepInFormation(unit, x, y, formation))
            {
                unit.Moving = true;
                return distance - move;
            }
            unit.Moving = Distance(unit, x, y) > 0f;
            return building != null ? DistanceFromBuilding(unit, building) : Distance(unit, target.X, target.Y);
        }

        // shortens a step that would carry the unit past its formation's front, sideways as much as forward
        static bool KeepInFormation(TroopUnit unit, float x, float y, in Formation formation)
        {
            float held = formation.Held(x, unit.X);
            if (held == unit.X)
                return false;
            float share = (held - x) / (unit.X - x);
            unit.X = held;
            unit.Y = y + (unit.Y - y) * share;
            return true;
        }

        static void FireStanding(Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon)
        {
            float distance = 0f;
            if (!(HasValidTarget(planet, troop, unit.Target, unit.TargetBuilding, weapon)
                  && InReach(unit, unit.Target, unit.TargetBuilding, weapon, out distance) && !DropsDoomed(unit.Target, unit.Cooldown))
                && !PickTargetInReach(planet, troop, unit, weapon, out unit.Target, out unit.TargetBuilding, out distance))
                return;

            int shots = ShotsDue(weapon, ref unit.Cooldown, ref unit.SalvoLeft, out int firstShot);
            if (shots > 0)
                FireShots(planet, troop, unit, 0, weapon, shots, firstShot, unit.TargetBuilding != null ? null : unit.Target,
                          unit.TargetBuilding, distance);
        }

        static void FireShots(Planet planet, Troop troop, TroopUnit unit, int slot, IWeaponTemplate weapon,
                              int shots, int firstShot, TroopUnit target, Building building, float distance)
        {
            for (int s = 0; s < shots; ++s)
            {
                bool silent = SilentShot(weapon, firstShot + s);
                for (int p = 0; p < weapon.ProjectileCount; ++p)
                {
                    if (weapon.IsBeam)
                        StartBeam(planet, troop, unit, null, slot, weapon, troop.Loyalty, troop.LevelDamageMultiplier, troop.Level,
                                  target, building, distance);
                    else
                        Fire(planet, troop, unit, null, weapon, troop.Loyalty, troop.LevelDamageMultiplier, troop.Level,
                             target, building, distance, silent);
                }
            }
        }

        public static bool SilentShot(IWeaponTemplate weapon, int salvoShot)
        {
            int salvo = weapon.IsBeam ? 1 : Math.Max(weapon.SalvoCount, 1);
            return salvoShot % salvo % Math.Max(weapon.SalvoSoundInterval, 1) != 0;
        }

        internal static float CooledDown(float cooldown, int salvoLeft, float dt)
        {
            return Math.Max(cooldown - dt, salvoLeft > 0 ? -dt : 0f);
        }

        internal static int ShotsDue(IWeaponTemplate weapon, ref float cooldown, ref int salvoLeft, out int firstShot, float delayFactor = 1f)
        {
            int shots = 0;
            int salvo = weapon.IsBeam ? 1 : weapon.SalvoCount;
            salvoLeft = Math.Min(salvoLeft, salvo - 1);
            firstShot = salvoLeft > 0 ? salvo - salvoLeft : 0;
            float gap = weapon.IsBeam ? 0f : weapon.SalvoDuration / salvo;
            float rest = weapon.IsBeam ? weapon.FireDelay * delayFactor + weapon.BeamDuration : weapon.FireDelay * delayFactor + gap;
            while (cooldown <= 0f)
            {
                if (salvoLeft <= 0)
                    salvoLeft = salvo;
                --salvoLeft;
                ++shots;
                cooldown += salvoLeft > 0 ? gap : rest;
            }
            return shots;
        }

        static void MoveTowards(TroopUnit unit, float dx, float dy, float distance, float move)
        {
            unit.X = (unit.X + dx / distance * move).Clamped(StagingWidth, FieldWidth);
            unit.Y = (unit.Y + dy / distance * move).Clamped(0f, FieldDepth);
        }

        public static float MovingFireShare(Troop troop, TroopUnit unit, IWeaponTemplate weapon)
            => MovingFireShare(troop, unit, weapon, unit != null && Troop.IsStabilized(unit));

        static float MovingFireShare(Troop troop, TroopUnit unit, IWeaponTemplate weapon, bool stabilized)
        {
            if (troop == null || unit == null || !unit.Moving || weapon.Tag_Guided || stabilized)
                return 1f;
            return 1f - MovingFirePenaltyAt(troop.Level);
        }

        public static float MovingFirePenaltyAt(int level) => Math.Max(MovingFirePenalty - MovingFirePenaltyPerLevel * level, 0f);

        public const float LeastAirborneReach = 10f;
        public const float LeastHitChance = 1f;
        public const float ReferenceSoldierSpeed = 5f;
        public const float ReferenceVehicleSpeed = 10f;
        public const float ReferenceHitChance = 50f;

        public static bool CanHit(IWeaponTemplate weapon, Troop shooter, Troop target)
        {
            bool airborne = target.IsAirborne;
            GroundMount kind = airborne ? GroundMount.Airborne : target.IsVehicle ? GroundMount.GroundVehicle : GroundMount.Infantry;
            return Hits(weapon, kind) && (!airborne || ReachesAirborne(weapon, shooter?.IsAirborne == true));
        }

        public static bool Hits(IWeaponTemplate weapon, GroundMount kind) => (weapon.Hits & kind) != 0;

        public static bool HitsBuildings(IWeaponTemplate weapon) => Hits(weapon, GroundMount.GroundVehicle);

        public static bool ReachesAirborne(IWeaponTemplate weapon, bool airborneShooter)
            => airborneShooter || weapon.GroundMaxRange >= LeastAirborneReach;

        public static GroundMount HitsFrom(IWeaponTemplate weapon, bool airborneShooter)
            => ReachesAirborne(weapon, airborneShooter) ? weapon.Hits : weapon.Hits & ~GroundMount.Airborne;

        public static float SoldierHitShare(IWeaponTemplate weapon) => Hits(weapon, GroundMount.Infantry) ? 1f : 0f;

        public static float VehicleHitShare(IWeaponTemplate weapon, bool airborneShooter, float airShare)
        {
            float share = Hits(weapon, GroundMount.GroundVehicle) ? 1f - airShare : 0f;
            if (Hits(weapon, GroundMount.Airborne) && ReachesAirborne(weapon, airborneShooter))
                share += airShare;
            return share;
        }

        public static bool TryParseGroundKinds(string letters, out GroundMount kinds)
        {
            kinds = GroundMount.None;
            if (letters == null)
                return false;
            string text = letters.Trim();
            for (int i = 0; i < text.Length; ++i)
            {
                if (text[i] == ' ' || text[i] == ',')
                    continue;
                GroundMount kind = char.ToUpperInvariant(text[i]) switch
                {
                    'I' => GroundMount.Infantry,
                    'V' => GroundMount.GroundVehicle,
                    'A' => GroundMount.Airborne,
                    'X' => GroundMount.Any,
                    _ => GroundMount.None,
                };
                if (kind == GroundMount.None)
                {
                    kinds = GroundMount.None;
                    return false;
                }
                kinds |= kind;
            }
            return kinds != GroundMount.None;
        }

        public static string GroundKindLetters(GroundMount kinds)
        {
            if (kinds == GroundMount.Any)
                return "x";
            return ((kinds & GroundMount.Infantry) != 0 ? "I" : "") + ((kinds & GroundMount.GroundVehicle) != 0 ? "V" : "")
                 + ((kinds & GroundMount.Airborne) != 0 ? "A" : "");
        }

        public static float TargetSpeed(Planet planet, TroopUnit target, float distance)
            => target == null || distance <= MeleeRange || !SquadOf(planet, target, out Troop squad) ? 0f : squad.SpeedOf(target);

        public static float AtLeastLeastChance(float chance, out bool raised)
        {
            raised = !(chance >= LeastHitChance);
            return raised ? LeastHitChance : chance;
        }

        public static bool SwingLands(IWeaponTemplate weapon, Troop target, TroopUnit unit, float distance, RandomBase random)
            => random.RollDice(100f * HitChanceFactor(weapon, 0f, distance <= MeleeRange ? 0f : target.SpeedOf(unit)));

        static bool RollShot(Planet planet, IWeaponTemplate weapon, float critBonus, float chance, out bool critical)
            => RollShot(planet.Random, weapon, critBonus, chance, out critical);

        internal static bool RollShot(RandomBase random, IWeaponTemplate weapon, float critBonus, float chance, out bool critical)
        {
            bool hit = random.RollDice(AtLeastLeastChance(chance, out bool raised));
            critical = hit && !raised && random.RollDice(weapon.CritChance + critBonus);
            return hit;
        }

        public static float ShotChance(IWeaponTemplate weapon, float distance, Troop troop, TroopUnit unit, float targetSpeed = 0f)
        {
            Troop.AimStats aim = Troop.AimOfPieces(unit);
            return HitChanceAt(weapon, distance, aim.HitChanceBonus, targetSpeed) * MovingFireShare(troop, unit, weapon, aim.Stabilized);
        }

        public static float HitChanceAt(IWeaponTemplate weapon, float distance) => HitChanceAt(weapon, distance, 0f);

        public static float HitChanceAt(IWeaponTemplate weapon, float distance, float hitChanceBonus, float targetSpeed = 0f)
        {
            float chance = HitChanceWith(weapon, hitChanceBonus, targetSpeed);
            float effective = weapon.GroundEffectiveRange;
            float falloff = weapon.GroundMaxRange - effective;
            if (distance <= effective || !(falloff > 0f))
                return chance;
            float share = 1f - (1f - MaxRangeHitShare) * (distance - effective) / falloff;
            if (!(share >= LeastHitShare))
                share = LeastHitShare;
            else if (share > 1f)
                share = 1f;
            return chance * share;
        }

        public static float HitChanceWith(IWeaponTemplate weapon, float hitChanceBonus, float targetSpeed = 0f)
        {
            float chance = weapon.Tag_Guided || !(targetSpeed > 0f) ? weapon.HitChance : weapon.HitChance - targetSpeed;
            if (chance >= 100f || !(chance > 0f) || !(hitChanceBonus > 0f))
                return chance;
            return Math.Min(chance * (1f + hitChanceBonus), 100f);
        }

        public static float HitChanceFactor(IWeaponTemplate weapon, float hitChanceBonus, float targetSpeed = 0f)
            => weapon.HitChance > 0f ? AtLeastLeastChance(HitChanceWith(weapon, hitChanceBonus, targetSpeed), out _) / weapon.HitChance : 1f;

        static readonly float ReferenceLandedShare = LandedShare(ReferenceEffectiveRange, ReferenceMaxRange, steady: false,
                                                                 Troop.DefaultUnitSpeed, 0, ReferenceMaxRange, ReferenceEffectiveRange);

        public static float AimFactor(IWeaponTemplate weapon, IWeaponTemplate lead, bool keepsRange, float speed, int level, bool stabilized)
        {
            if (lead == null)
            {
                lead = weapon;
                speed = 0f;
            }
            float leadMax = Math.Max(lead.GroundMaxRange, lead.GroundEffectiveRange);
            float stopAt = keepsRange ? leadMax : lead.GroundEffectiveRange;
            return LandedShare(weapon.GroundEffectiveRange, weapon.GroundMaxRange, weapon.Tag_Guided || stabilized, speed, level,
                               leadMax, stopAt) / ReferenceLandedShare;
        }

        public static float LandedShare(float effective, float max, bool steady, float speed, int level, float leadMax, float stopAt)
        {
            max = Math.Max(max, effective);
            bool moves = speed > 0f;
            float walk = moves ? speed : Troop.DefaultUnitSpeed;
            float start = ReferenceFightDistance;
            float window = Math.Max(start - leadMax, 0f) / walk + ReferenceFightTime;
            float end = Math.Max(Math.Min(start, stopAt), start - walk * window);
            float onTheMove = moves && !steady ? 1f - MovingFirePenaltyAt(level) : 1f;
            float hits = onTheMove * ShareOverDistance(effective, max, end, start) / walk;
            if (end <= max)
                hits += (window - (start - end) / walk) * ShareAt(effective, max, end);
            return hits / window;
        }

        static float ShareAt(float effective, float max, float distance)
            => distance <= effective || !(max > effective) ? 1f : 1f - (1f - MaxRangeHitShare) * (distance - effective) / (max - effective);

        static float ShareOverDistance(float effective, float max, float near, float far)
        {
            float top = Math.Min(far, max);
            if (!(top > near))
                return 0f;
            float full = Math.Max(Math.Min(top, effective) - near, 0f);
            float bandNear = Math.Max(near, effective);
            float band = Math.Max(top - bandNear, 0f);
            return full + (band > 0f ? band * ShareAt(effective, max, (top + bandNear) / 2f) : 0f);
        }

        static void UpdateBuilding(Planet planet, Building b, float dt)
        {
            int slots = b.GroundSlots;
            if (slots <= 0)
                return;
            if (b.GroundSlotWeapons == null)
                b.LockGroundWeapons(planet.Owner);

            b.EnsureGroundSlotState(slots);
            float delayFactor = b.GroundFireDelayFactor(planet.Level);
            for (int slot = 0; slot < slots; ++slot)
            {
                b.GroundSlotCooldowns[slot] = CooledDown(b.GroundSlotCooldowns[slot], b.GroundSlotSalvoLeft[slot], dt);

                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                if (weapon == null)
                    continue;

                TroopUnit target = b.GroundSlotTargets[slot];
                if (!IsBuildingTarget(planet, b, target, weapon) || DropsDoomed(target, b.GroundSlotCooldowns[slot]))
                {
                    target = PickBuildingTarget(planet, b, weapon);
                    b.GroundSlotTargets[slot] = target;
                }

                if (target == null)
                    continue;

                int shots = ShotsDue(weapon, ref b.GroundSlotCooldowns[slot], ref b.GroundSlotSalvoLeft[slot], out int firstShot,
                                     delayFactor);
                if (shots > 0 && b.GroundSlotSalvoLeft[slot] == 0)
                    b.GroundSlotCooldowns[slot] += planet.Random.Float(0f, Building.GroundFireJitterMax(weapon, delayFactor));
                float distance = DistanceFromBuilding(target, b);
                for (int s = 0; s < shots; ++s)
                {
                    bool silent = SilentShot(weapon, firstShot + s);
                    for (int p = 0; p < weapon.ProjectileCount; ++p)
                    {
                        if (weapon.IsBeam)
                            StartBeam(planet, null, null, b, slot, weapon, planet.Owner, 1f, 0f, target, null, distance);
                        else
                            Fire(planet, null, null, b, weapon, planet.Owner, 1f, 0f, target, null, distance, silent);
                    }
                }
            }
        }

        public static bool SquadOf(Planet planet, TroopUnit unit, out Troop squad)
        {
            squad = unit?.Squad;
            if (squad != null && squad.Units != null && squad.Units.ContainsRef(unit) && planet.Troops.Contains(squad))
                return true;

            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units != null && troop.Units.ContainsRef(unit))
                {
                    unit.Squad = troop;
                    squad = troop;
                    return true;
                }
            }
            squad = null;
            return false;
        }

        static bool HasValidTarget(Planet planet, Troop troop, TroopUnit target, Building building, IWeaponTemplate weapon)
        {
            if (building != null)
                return Stands(planet, building) && AtWar(troop.Loyalty, planet.Owner) && HitsBuildings(weapon)
                    && (weapon.GroundTarget != GroundTarget.Units || !AnyHittableUnit(planet, troop, weapon));

            return target != null && target.Alive && !InStaging(target)
                && SquadOf(planet, target, out Troop targetTroop) && AreHostile(troop, targetTroop) && CanHit(weapon, troop, targetTroop);
        }

        static bool AnyHittableUnit(Planet planet, Troop troop, IWeaponTemplate weapon)
        {
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (enemy.Units == null || !AreHostile(troop, enemy) || enemy.IsDead || !CanHit(weapon, troop, enemy))
                    continue;
                for (int u = 0; u < enemy.Units.Count; ++u)
                    if (enemy.Units[u].Alive && !InStaging(enemy.Units[u]))
                        return true;
            }
            return false;
        }

        static Building NearestBuilding(Planet planet, Troop troop, IWeaponTemplate weapon, float x, float y, out float distance)
        {
            distance = float.MaxValue;
            if (!AtWar(troop.Loyalty, planet.Owner) || !HitsBuildings(weapon))
                return null;

            Building nearest = null;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
            {
                Building b = buildings[i];
                if (!StandsInFight(b))
                    continue;
                float dx = x - b.FieldX;
                float dy = y - b.FieldY;
                float span = Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
                if (span < distance)
                {
                    distance = span;
                    nearest = b;
                }
            }
            return nearest;
        }

        static bool PickTarget(Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon,
                               out TroopUnit target, out Building building)
        {
            target = null;
            building = null;
            Building nearestBuilding = NearestBuilding(planet, troop, weapon, unit.X, unit.Y, out float toBuilding);
            GroundTarget prefers = weapon.GroundTarget;
            if (nearestBuilding != null && prefers == GroundTarget.Buildings)
            {
                building = nearestBuilding;
                return true;
            }

            TroopUnit nearUnit = PickNearUnit(planet, troop, weapon, unit.X, unit.Y, out float toUnit);
            if (nearestBuilding != null && (nearUnit == null || prefers == GroundTarget.Any && toBuilding < toUnit))
            {
                building = nearestBuilding;
                return true;
            }
            if (nearUnit == null)
                return false;

            target = nearUnit;
            return true;
        }

        static TroopUnit PickNearUnit(Planet planet, Troop troop, IWeaponTemplate weapon, float x, float y, out float distance)
        {
            bool? vehicles = PrefersVehicles(weapon);
            if (vehicles != null)
            {
                TroopUnit preferred = NearUnitOfKind(planet, troop, weapon, x, y, vehicles, out distance);
                if (preferred != null)
                    return preferred;
            }
            return NearUnitOfKind(planet, troop, weapon, x, y, null, out distance);
        }

        static TroopUnit NearUnitOfKind(Planet planet, Troop troop, IWeaponTemplate weapon, float x, float y, bool? vehicles,
                                        out float distance)
        {
            UnitGrid grid = planet.Troops.Field.Grid;
            distance = 0f;
            if (!grid.AnyAtWarWith(troop.Loyalty))
                return null;

            TroopUnit u0 = null, u1 = null, u2 = null;
            float d0 = float.MaxValue, d1 = float.MaxValue, d2 = float.MaxValue;
            int found = 0;
            int column = UnitGrid.Column(x);
            int row = UnitGrid.Row(y);
            int rings = Math.Max(UnitGrid.Columns, UnitGrid.Rows);
            for (int ring = 0; ring <= rings; ++ring)
            {
                if (found >= NearestPicks && (ring - 1) * UnitGrid.CellSize > d2)
                    break;
                int left = column - ring, right = column + ring;
                if (left < 0 && right >= UnitGrid.Columns && row - ring < 0 && row + ring >= UnitGrid.Rows)
                    break;
                int top = Math.Max(row - ring, 0), bottom = Math.Min(row + ring, UnitGrid.Rows - 1);
                for (int r = top; r <= bottom; ++r)
                {
                    bool edgeRow = r == row - ring || r == row + ring;
                    int first = edgeRow ? Math.Max(left, 0) : left;
                    int last = edgeRow ? Math.Min(right, UnitGrid.Columns - 1) : right;
                    int step = edgeRow ? 1 : right - left;
                    for (int c = first; c <= last; c += step)
                    {
                        if (c < 0 || c >= UnitGrid.Columns)
                            continue;
                        Array<TroopUnit> cell = grid.At(c, r);
                        if (cell == null)
                            continue;
                        for (int i = 0; i < cell.Count; ++i)
                        {
                            TroopUnit candidate = cell[i];
                            if (!Targetable(troop, candidate, weapon) || !OfKind(candidate, vehicles))
                                continue;
                            float dx = candidate.X - x;
                            float dy = candidate.Y - y;
                            float span = (float)Math.Sqrt(dx*dx + dy*dy);
                            if (span >= d2)
                                continue;
                            ++found;
                            if (span < d0)
                            {
                                u2 = u1; d2 = d1;
                                u1 = u0; d1 = d0;
                                u0 = candidate; d0 = span;
                            }
                            else if (span < d1)
                            {
                                u2 = u1; d2 = d1;
                                u1 = candidate; d1 = span;
                            }
                            else
                            {
                                u2 = candidate; d2 = span;
                            }
                        }
                    }
                }
            }

            int kept = Math.Min(found, NearestPicks);
            if (kept == 0)
            {
                distance = 0f;
                return null;
            }
            int pick = planet.Random.Int(0, kept - 1);
            distance = pick == 0 ? d0 : pick == 1 ? d1 : d2;
            return pick == 0 ? u0 : pick == 1 ? u1 : u2;
        }

        public static float DistanceFromBuilding(TroopUnit unit, Building b)
        {
            float dx = unit.X - b.FieldX;
            float dy = unit.Y - b.FieldY;
            return Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
        }

        static bool IsBuildingTarget(Planet planet, Building b, TroopUnit unit, IWeaponTemplate weapon)
        {
            return unit != null && unit.Alive && !InStaging(unit)
                && SquadOf(planet, unit, out Troop owner) && BuildingFights(b, planet, owner) && CanHit(weapon, null, owner)
                && DistanceFromBuilding(unit, b) <= weapon.GroundMaxRange + RangeTolerance;
        }

        static TroopUnit PickBuildingTarget(Planet planet, Building b, IWeaponTemplate weapon)
        {
            float reach = weapon.GroundMaxRange + RangeTolerance;
            float box = reach + BuildingRadius;
            UnitGrid grid = planet.Troops.Field.Grid;
            if (!grid.AnyAtWarWith(planet.Owner))
                return null;
            int left = UnitGrid.Column(b.FieldX - box), right = UnitGrid.Column(b.FieldX + box);
            int top = UnitGrid.Row(b.FieldY - box), bottom = UnitGrid.Row(b.FieldY + box);
            bool? vehicles = PrefersVehicles(weapon);
            int candidates = 0, kindCandidates = 0, live = 0, liveKind = 0;
            for (int pass = 0; pass < 2; ++pass)
            {
                bool liveOnly = live > 0;
                int ofKind = liveOnly ? liveKind : kindCandidates;
                bool? kind = ofKind > 0 ? vehicles : null;
                int pick = pass == 1 ? planet.Random.Int(0, (ofKind > 0 ? ofKind : liveOnly ? live : candidates) - 1) : -1;
                for (int r = top; r <= bottom; ++r)
                {
                    for (int c = left; c <= right; ++c)
                    {
                        Array<TroopUnit> cell = grid.At(c, r);
                        if (cell == null)
                            continue;
                        for (int i = 0; i < cell.Count; ++i)
                        {
                            TroopUnit unit = cell[i];
                            Troop squad = unit.Squad;
                            if (!unit.Alive || squad == null || !BuildingFights(b, planet, squad) || squad.IsDead
                                || !CanHit(weapon, null, squad) || DistanceFromBuilding(unit, b) > reach)
                                continue;
                            if (pass == 0)
                            {
                                bool isKind = OfKind(unit, vehicles);
                                ++candidates;
                                if (isKind)
                                    ++kindCandidates;
                                if (!Doomed(unit))
                                {
                                    ++live;
                                    if (isKind)
                                        ++liveKind;
                                }
                            }
                            else if (OfKind(unit, kind) && !(liveOnly && Doomed(unit)) && pick-- == 0)
                            {
                                return unit;
                            }
                        }
                    }
                }
                if (candidates == 0)
                    return null;
            }
            return null;
        }

        public static float ShotDamage(IWeaponTemplate weapon, Empire empire, float damageMultiplier, bool hard)
        {
            return WeaponTemplate.GroundDamageWithTechs(weapon, empire.data, hard) * damageMultiplier;
        }

        public static bool HitsHard(Planet planet, TroopUnit targetUnit, Building targetBuilding)
            => targetBuilding != null || targetUnit != null && SquadOf(planet, targetUnit, out Troop squad) && squad.IsVehicle;

        public static int ArmorPiercingOf(IWeaponTemplate weapon, Empire empire)
        {
            if (weapon == null)
                return 0;
            int bonus = weapon.Tag_Kinetic && empire != null ? empire.data.ArmorPiercingBonus : 0;
            return weapon.GroundArmorPiercing + bonus;
        }

        public static float DamageThroughArmor(float damage, float armor, float resist, int armorPiercing, bool critical)
        {
            return critical || armorPiercing > resist ? damage : damage - armor;
        }

        public static bool Bursts(IWeaponTemplate weapon) => weapon != null && weapon.ExplosionRadius > 0f && !weapon.IsBeam;

        public static float BurstDamageShare(int level) => Math.Max(BurstShare - BurstCutPerLevel * level, 0f);

        public static float BurstRadiusOf(IWeaponTemplate weapon, Empire empire)
        {
            if (!Bursts(weapon))
                return 0f;
            float radius = weapon.ExplosionRadius;
            if (empire != null)
            {
                WeaponTag[] tags = weapon.ActiveWeaponTags;
                for (int i = 0; i < tags.Length; ++i)
                    if (empire.data.WeaponTags.TryGetValue(tags[i], out WeaponTagModifier mod))
                        radius += mod.ExplosionRadius * weapon.ExplosionRadius;
            }
            return Math.Max(radius, 0f);
        }

        public static float MissOffsetFor(float burstRadius) => burstRadius > 0f ? burstRadius + BurstMissClearance : MissOffset;

        public static float MissOffsetOf(IWeaponTemplate weapon, Empire empire) => MissOffsetFor(BurstRadiusOf(weapon, empire));

        public static float BurstReachShare(IWeaponTemplate weapon, Empire empire)
        {
            float radius = BurstRadiusOf(weapon, empire);
            return Math.Min(radius * radius / (StartSpread * StartSpread), 1f);
        }

        public static void MissSpot(float fromX, float fromY, float targetX, float targetY, bool left, float offset, out float x, out float y)
        {
            float dx = targetX - fromX, dy = targetY - fromY;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            float side = left ? -offset : offset;
            x = length > 0f ? targetX - dy / length * side : targetX;
            y = length > 0f ? targetY + dx / length * side : targetY;
        }

        static void Burst(Planet planet, IWeaponTemplate weapon, Empire owner, Troop shooterTroop, float damageMultiplier,
                          float x, float y, bool airborne, TroopUnit spared)
        {
            float radius = BurstRadiusOf(weapon, owner);
            float reach = radius * radius;
            int armorPiercing = ArmorPiercingOf(weapon, owner);
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop?.Units == null || troop.IsDead || troop.IsAirborne != airborne || !AtWar(owner, troop.Loyalty))
                    continue;
                float damage = ShotDamage(weapon, owner, damageMultiplier, troop.IsVehicle) * BurstDamageShare(troop.Level);
                if (!(damage > 0f))
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    if (unit == spared || !unit.Alive || InStaging(unit))
                        continue;
                    float dx = unit.X - x, dy = unit.Y - y;
                    if (dx * dx + dy * dy > reach)
                        continue;
                    bool pastShield = Troop.ShieldOfPieces(unit).Max > 0f && RollsPastShield(planet, weapon, owner);
                    float rest = pastShield ? damage : troop.SoakWithShield(unit, damage);
                    float dealt = DamageThroughArmor(rest, troop.ArmorOf(unit), troop.ResistOf(unit), armorPiercing, critical: false);
                    if (dealt > 0f && troop.DamageUnit(unit, dealt) && troop.IsDead)
                        shooterTroop?.LevelUp();
                }
            }
        }

        public static float FlightTime(IWeaponTemplate weapon, float distance)
        {
            return weapon.ProjectileSpeed > 0f ? distance / weapon.ProjectileSpeed : 0f;
        }

        public static void BuildingEdgeToward(Building b, float towardX, float towardY, out float x, out float y)
        {
            x = b.FieldX;
            y = b.FieldY;
            float dx = towardX - b.FieldX;
            float dy = towardY - b.FieldY;
            float distance = (float)Math.Sqrt(dx*dx + dy*dy);
            if (distance > 0f)
            {
                float edge = Math.Min(BuildingRadius, distance) / distance;
                x += dx * edge;
                y += dy * edge;
            }
        }

        public static void ShotStart(TroopUnit shooterUnit, Building shooterBuilding, TroopUnit targetUnit, out float x, out float y)
        {
            if (shooterUnit != null)
            {
                x = shooterUnit.X;
                y = shooterUnit.Y;
            }
            else if (shooterBuilding != null && targetUnit != null)
            {
                BuildingEdgeToward(shooterBuilding, targetUnit.X, targetUnit.Y, out x, out y);
            }
            else if (shooterBuilding != null)
            {
                x = shooterBuilding.FieldX;
                y = shooterBuilding.FieldY;
            }
            else
            {
                x = 0f;
                y = 0f;
            }
        }

        static void Fire(Planet planet, Troop shooterTroop, TroopUnit shooterUnit,
                         Building shooterBuilding, IWeaponTemplate weapon, Empire empire, float damageMultiplier,
                         float critBonus, TroopUnit targetUnit, Building targetBuilding, float distance, bool silent)
        {
            bool hit = RollShot(planet, weapon, critBonus, ShotChance(weapon, distance, shooterTroop, shooterUnit, TargetSpeed(planet, targetUnit, distance)),
                                out bool critical);
            float damage = hit ? ShotDamage(weapon, empire, damageMultiplier, HitsHard(planet, targetUnit, targetBuilding)) : 0f;
            bool missLeft = Bursts(weapon) && planet.Random.Int(0, 1) == 0;
            float flightTime = FlightTime(weapon, distance);
            if (flightTime <= 0f)
            {
                Land(planet, weapon, empire, shooterTroop, shooterUnit, shooterBuilding, targetUnit,
                     targetBuilding, damage, hit, critical, silent: silent, damageMultiplier: damageMultiplier, missLeft: missLeft);
                return;
            }

            ShotStart(shooterUnit, shooterBuilding, targetUnit, out float fromX, out float fromY);
            float doom = hit && targetUnit != null ? DoomOf(planet, weapon, empire, targetUnit, damage, critical) : 0f;
            if (targetUnit != null)
                targetUnit.Incoming += doom;
            GroundField field = planet.Troops.Field;
            (field.ShotsInFlight ??= new()).Add(new GroundShotInFlight
            {
                Owner = empire,
                ShooterTroop = shooterTroop,
                ShooterUnit = shooterUnit,
                ShooterBuilding = shooterBuilding,
                TargetUnit = targetUnit,
                TargetBuilding = targetBuilding,
                Weapon = weapon.UID,
                Damage = damage,
                Hit = hit,
                Critical = critical,
                TimeLeft = flightTime,
                FromX = fromX,
                FromY = fromY,
                FlightTime = flightTime,
                Silent = silent,
                DamageMultiplier = damageMultiplier,
                MissLeft = missLeft,
                Doom = doom,
            });
        }

        public static float ShieldPenChanceOf(IWeaponTemplate weapon, Empire owner)
            => owner != null ? WeaponTemplate.ActualShieldPenChance(weapon, owner.data) : weapon.ShieldPenChance;

        static bool RollsPastShield(Planet planet, IWeaponTemplate weapon, Empire owner)
            => RollsPastShield(planet.Random, weapon, owner);

        internal static bool RollsPastShield(RandomBase random, IWeaponTemplate weapon, Empire owner)
        {
            float chance = weapon != null ? ShieldPenChanceOf(weapon, owner) : 0f;
            return chance > 0f && random.RollDice(chance);
        }

        static void StartBeam(Planet planet, Troop shooterTroop, TroopUnit shooterUnit,
                              Building shooterBuilding, int slot, IWeaponTemplate weapon, Empire empire, float damageMultiplier,
                              float critBonus, TroopUnit targetUnit, Building targetBuilding, float distance)
        {
            bool hit = RollShot(planet, weapon, critBonus, ShotChance(weapon, distance, shooterTroop, shooterUnit, TargetSpeed(planet, targetUnit, distance)),
                                out bool critical);
            var beam = new GroundBeam
            {
                Owner = empire,
                ShooterTroop = shooterTroop,
                ShooterUnit = shooterUnit,
                ShooterBuilding = shooterBuilding,
                ShooterSlot = slot,
                TargetUnit = targetUnit,
                TargetBuilding = targetBuilding,
                Weapon = weapon.UID,
                SoftDamagePerSecond = ShotDamage(weapon, empire, damageMultiplier, hard: false),
                HardDamagePerSecond = ShotDamage(weapon, empire, damageMultiplier, hard: true),
                Hit = hit,
                Critical = critical,
                TimeLeft = weapon.BeamDuration,
                Duration = weapon.BeamDuration,
                PastShield = hit && RollsPastShield(planet, weapon, empire),
            };
            BeamSpan(beam, out float fromX, out float fromY, out float toX, out float toY, out _);
            beam.EndX = toX;
            beam.EndY = toY;
            GroundField field = planet.Troops.Field;
            (field.Beams ??= new()).Add(beam);

            Troop targetTroop = null;
            if (targetUnit != null)
                SquadOf(planet, targetUnit, out targetTroop);
            planet.RaiseGroundShot(new GroundShot(planet, shooterTroop, shooterUnit, shooterBuilding, targetTroop, targetUnit,
                                                  targetBuilding, weapon, hit, critical, killed: false, flight: null,
                                                  fromX, fromY, toX, toY));
        }

        static void UpdateBeams(Planet planet, float dt)
        {
            GroundField field = planet.Troops.Field;
            Array<GroundBeam> beams = field.Beams;
            if (beams == null)
                return;

            for (int i = 0; i < beams.Count; ++i)
            {
                if (!UpdateBeam(planet, beams[i], dt))
                    beams.RemoveAt(i--);
            }

            if (beams.Count == 0 && field.Beams == beams)
                field.Beams = null;
        }

        static bool UpdateBeam(Planet planet, GroundBeam beam, float dt)
        {
            IWeaponTemplate weapon = ResourceManager.GetGroundWeaponOrNull(beam.Weapon);
            if (weapon == null || !BeamShooterStands(planet, beam))
                return false;
            if (dt <= 0f)
                return true;

            float seconds = Math.Min(dt, beam.TimeLeft);
            beam.TimeLeft -= dt;
            if (seconds <= 0f)
                return false;

            if (!BeamOnTarget(planet, beam, out Troop targetTroop)
                && !(beam.Hit && SwingBeam(planet, beam, weapon, out targetTroop)))
                return false;

            BeamSpan(beam, out float fromX, out float fromY, out float toX, out float toY, out float distance);
            if (distance > weapon.GroundMaxRange + RangeTolerance)
                return false;
            beam.EndX = toX;
            beam.EndY = toY;

            if (beam.Hit)
                Burn(planet, beam, weapon, targetTroop, seconds, fromX, fromY, toX, toY);
            return beam.TimeLeft > 0f;
        }

        static bool BeamShooterStands(Planet planet, GroundBeam beam)
        {
            if (beam.ShooterBuilding != null)
                return Stands(planet, beam.ShooterBuilding) && planet.Owner == beam.Owner;

            return beam.ShooterUnit != null && beam.ShooterUnit.Alive && !InStaging(beam.ShooterUnit) && beam.ShooterTroop != null
                && !beam.ShooterTroop.IsDead && beam.ShooterTroop.Loyalty == beam.Owner
                && planet.Troops.Contains(beam.ShooterTroop);
        }

        static bool BeamOnTarget(Planet planet, GroundBeam beam, out Troop targetTroop)
        {
            targetTroop = null;
            if (beam.TargetBuilding != null)
                return Stands(planet, beam.TargetBuilding) && AtWar(beam.Owner, planet.Owner);

            return beam.TargetUnit != null && beam.TargetUnit.Alive && !InStaging(beam.TargetUnit)
                && SquadOf(planet, beam.TargetUnit, out targetTroop) && AtWar(beam.Owner, targetTroop.Loyalty);
        }

        static bool SwingBeam(Planet planet, GroundBeam beam, IWeaponTemplate weapon, out Troop targetTroop)
        {
            targetTroop = null;
            TroopUnit nearest = null;
            float nearestSq = float.MaxValue;
            float nearestFromShooter = 0f;
            float reach = weapon.GroundMaxRange + RangeTolerance;
            UnitGrid grid = planet.Troops.Field.Grid;
            int left = UnitGrid.Column(beam.EndX - reach * 2f), right = UnitGrid.Column(beam.EndX + reach * 2f);
            int top = UnitGrid.Row(beam.EndY - reach * 2f), bottom = UnitGrid.Row(beam.EndY + reach * 2f);
            for (int r = top; r <= bottom; ++r)
            {
                for (int c = left; c <= right; ++c)
                {
                    Array<TroopUnit> cell = grid.At(c, r);
                    if (cell == null)
                        continue;
                    for (int i = 0; i < cell.Count; ++i)
                    {
                        TroopUnit candidate = cell[i];
                        Troop enemy = candidate.Squad;
                        if (!candidate.Alive || candidate == beam.TargetUnit || enemy == null || enemy.IsDead)
                            continue;
                        bool hostile = beam.ShooterBuilding != null
                            ? BuildingFights(beam.ShooterBuilding, planet, enemy)
                            : AreHostile(beam.ShooterTroop, enemy);
                        if (!hostile || !CanHit(weapon, beam.ShooterTroop, enemy))
                            continue;
                        float fromShooter = beam.ShooterBuilding != null
                            ? DistanceFromBuilding(candidate, beam.ShooterBuilding)
                            : Distance(beam.ShooterUnit, candidate.X, candidate.Y);
                        if (fromShooter > reach)
                            continue;
                        float dx = candidate.X - beam.EndX;
                        float dy = candidate.Y - beam.EndY;
                        float sq = dx*dx + dy*dy;
                        if (sq < nearestSq)
                        {
                            nearestSq = sq;
                            nearest = candidate;
                            nearestFromShooter = fromShooter;
                            targetTroop = enemy;
                        }
                    }
                }
            }

            if (nearest == null || !SwingLands(weapon, targetTroop, nearest, nearestFromShooter, planet.Random))
                return false;

            beam.TargetUnit = nearest;
            beam.TargetBuilding = null;
            if (beam.ShooterUnit != null)
            {
                TroopUnit shooter = beam.ShooterUnit;
                int more = beam.ShooterSlot - 1;
                if (more >= 0 && shooter.MoreTargets != null && more < shooter.MoreTargets.Length
                    && shooter.MoreTargetBuildings != null && more < shooter.MoreTargetBuildings.Length)
                {
                    shooter.MoreTargets[more] = nearest;
                    shooter.MoreTargetBuildings[more] = null;
                }
                else
                {
                    shooter.Target = nearest;
                    shooter.TargetBuilding = null;
                }
            }
            else if (beam.ShooterBuilding.GroundSlotTargets != null && beam.ShooterSlot >= 0
                     && beam.ShooterSlot < beam.ShooterBuilding.GroundSlotTargets.Length)
            {
                beam.ShooterBuilding.GroundSlotTargets[beam.ShooterSlot] = nearest;
            }
            return true;
        }

        static float Distance(TroopUnit unit, float x, float y)
        {
            float dx = x - unit.X;
            float dy = y - unit.Y;
            return (float)Math.Sqrt(dx*dx + dy*dy);
        }

        public static void BeamSpan(GroundBeam beam, out float fromX, out float fromY, out float toX, out float toY, out float distance)
        {
            TroopUnit target = beam.TargetUnit;
            ShotStart(beam.ShooterUnit, beam.ShooterBuilding, target, out fromX, out fromY);
            if (target != null)
            {
                toX = target.X;
                toY = target.Y;
                distance = beam.ShooterUnit != null ? Distance(beam.ShooterUnit, toX, toY)
                         : beam.ShooterBuilding != null ? DistanceFromBuilding(target, beam.ShooterBuilding) : 0f;
            }
            else if (beam.TargetBuilding != null)
            {
                Building b = beam.TargetBuilding;
                BuildingEdgeToward(b, fromX, fromY, out toX, out toY);
                float dx = b.FieldX - fromX;
                float dy = b.FieldY - fromY;
                distance = Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
            }
            else
            {
                toX = fromX;
                toY = fromY;
                distance = 0f;
            }
        }

        public static float BeamDamageThroughArmor(float damage, float armor, float resist, int armorPiercing, bool critical, float seconds)
        {
            return critical || armorPiercing > resist ? damage : damage - armor * seconds;
        }

        static void Burn(Planet planet, GroundBeam beam, IWeaponTemplate weapon, Troop targetTroop,
                         float seconds, float fromX, float fromY, float toX, float toY)
        {
            float damage = (beam.TargetBuilding != null || targetTroop.IsVehicle ? beam.HardDamagePerSecond : beam.SoftDamagePerSecond) * seconds;
            int armorPiercing = ArmorPiercingOf(weapon, beam.Owner);
            bool killed = false;
            if (beam.TargetBuilding != null)
            {
                float dealt = BeamDamageThroughArmor(damage, beam.TargetBuilding.ActualGroundArmor, beam.TargetBuilding.ActualAPResist,
                                                     armorPiercing, beam.Critical, seconds);
                if (dealt > 0f)
                {
                    beam.TargetBuilding.ApplyGroundDamage(planet, dealt);
                    killed = beam.TargetBuilding.IsDestroyed;
                }
            }
            else
            {
                float rest = beam.PastShield ? damage : targetTroop.SoakWithShield(beam.TargetUnit, damage);
                beam.Shielded = rest < damage;
                float dealt = BeamDamageThroughArmor(rest, targetTroop.ArmorOf(beam.TargetUnit), targetTroop.ResistOf(beam.TargetUnit),
                                                     armorPiercing, beam.Critical, seconds);
                if (dealt > 0f)
                {
                    killed = targetTroop.DamageUnit(beam.TargetUnit, dealt);
                    if (killed && targetTroop.IsDead)
                        beam.ShooterTroop?.LevelUp();
                }
            }

            if (killed)
                planet.RaiseGroundShot(new GroundShot(planet, beam.ShooterTroop, beam.ShooterUnit, beam.ShooterBuilding, targetTroop,
                                                      beam.TargetUnit, beam.TargetBuilding, weapon, hit: true, beam.Critical,
                                                      killed: true, flight: null, fromX, fromY, toX, toY));
        }

        static void Land(Planet planet, IWeaponTemplate weapon, Empire owner,
                         Troop shooterTroop, TroopUnit shooterUnit, Building shooterBuilding, TroopUnit targetUnit,
                         Building targetBuilding, float damage, bool hit, bool critical, GroundShotInFlight flight = null,
                         bool silent = false, float damageMultiplier = 1f, bool missLeft = false)
        {
            silent = flight?.Silent ?? silent;
            damageMultiplier = flight?.DamageMultiplier ?? damageMultiplier;
            missLeft = flight?.MissLeft ?? missLeft;
            float shooterX, shooterY, targetX, targetY;
            if (flight != null)
            {
                shooterX = flight.FromX;
                shooterY = flight.FromY;
            }
            else
            {
                ShotStart(shooterUnit, shooterBuilding, targetUnit, out shooterX, out shooterY);
            }
            if (targetUnit != null)
            {
                targetX = targetUnit.X;
                targetY = targetUnit.Y;
            }
            else if (targetBuilding != null)
            {
                BuildingEdgeToward(targetBuilding, shooterX, shooterY, out targetX, out targetY);
            }
            else
            {
                targetX = shooterX;
                targetY = shooterY;
            }

            bool aimed = targetUnit != null || targetBuilding != null;
            Troop targetTroop = null;
            bool onTarget = targetBuilding != null
                ? Stands(planet, targetBuilding) && AtWar(owner, planet.Owner)
                : targetUnit != null && targetUnit.Alive && !InStaging(targetUnit) && SquadOf(planet, targetUnit, out targetTroop)
                  && AtWar(owner, targetTroop.Loyalty);
            if (!onTarget)
            {
                targetTroop = null;
                targetBuilding = null;
                hit = false;
                critical = false;
            }

            if (shooterTroop != null && !planet.Troops.Contains(shooterTroop))
                shooterTroop = null;
            if (shooterTroop == null)
                shooterUnit = null;

            bool killed = false;
            bool shielded = false;
            if (hit)
            {
                int armorPiercing = ArmorPiercingOf(weapon, owner);
                if (targetBuilding != null)
                {
                    float dealt = DamageThroughArmor(damage, targetBuilding.ActualGroundArmor, targetBuilding.ActualAPResist, armorPiercing, critical);
                    if (dealt > 0f)
                    {
                        targetBuilding.ApplyGroundDamage(planet, dealt);
                        killed = targetBuilding.IsDestroyed;
                    }
                }
                else
                {
                    bool pastShield = Troop.ShieldOfPieces(targetUnit).Max > 0f && RollsPastShield(planet, weapon, owner);
                    float rest = pastShield ? damage : targetTroop.SoakWithShield(targetUnit, damage);
                    shielded = rest < damage;
                    float dealt = DamageThroughArmor(rest, targetTroop.ArmorOf(targetUnit), targetTroop.ResistOf(targetUnit), armorPiercing, critical);
                    if (dealt > 0f)
                    {
                        killed = targetTroop.DamageUnit(targetUnit, dealt);
                        if (killed && targetTroop.IsDead)
                            shooterTroop?.LevelUp();
                    }
                }
            }

            if (Bursts(weapon) && aimed)
            {
                float burstX = targetX, burstY = targetY;
                if (!hit)
                    MissSpot(shooterX, shooterY, targetX, targetY, missLeft, MissOffsetOf(weapon, owner), out burstX, out burstY);
                Burst(planet, weapon, owner, shooterTroop, damageMultiplier, burstX, burstY,
                      airborne: hit && targetTroop?.IsAirborne == true, spared: hit ? targetUnit : null);
            }

            if (weapon != null)
                planet.RaiseGroundShot(new GroundShot(planet, shooterTroop, shooterUnit, shooterBuilding, targetTroop,
                                                      targetUnit, targetBuilding, weapon, hit, critical, killed,
                                                      flight, shooterX, shooterY, targetX, targetY, shielded, silent, missLeft,
                                                      BurstRadiusOf(weapon, owner)));
        }
    }
}
