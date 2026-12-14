using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public readonly struct GroundShot
    {
        public readonly PlanetGridSquare Tile;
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
        public readonly GroundShotInFlight Flight;
        public readonly float ShooterX;
        public readonly float ShooterY;
        public readonly float TargetX;
        public readonly float TargetY;

        public GroundShot(PlanetGridSquare tile, Troop shooterTroop, TroopUnit shooterUnit, Building shooterBuilding,
                          Troop targetTroop, TroopUnit targetUnit, Building targetBuilding, IWeaponTemplate weapon,
                          bool hit, bool critical, bool killed, GroundShotInFlight flight = null,
                          float shooterX = 0f, float shooterY = 0f, float targetX = 0f, float targetY = 0f)
        {
            Flight = flight;
            ShooterX = shooterX;
            ShooterY = shooterY;
            TargetX = targetX;
            TargetY = targetY;
            Tile = tile;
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

    public enum GroundMount
    {
        Both,
        Infantry,
        Vehicle,
        Creature,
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
    }

    public static class TileFight
    {
        public const float FieldWidth = 200f;
        public const float FieldDepth = 120f;
        public const float MiddleX = FieldWidth / 2f;
        public const float MiddleY = FieldDepth / 2f;
        const float RangeTolerance = 0.01f;
        public const float LeastHitShare = 0.25f;
        public const float FullChanceRangeShare = 0.5f;
        public const float ClosingSpeedShare = 0.5f;
        public const float SlowestFieldCrossing = 10f;
        public const float BuildingPickDistance = 30f;
        public const float BuildingRadius = 8f;
        public const float BuildingClearance = 2f;
        public const float StartSpread = 15f;

        public static bool AtWar(Empire a, Empire b)
        {
            return a != null && b != null && a != b && (a.IsAtWarWith(b) || b.IsAtWarWith(a));
        }

        public static bool AreHostile(Troop a, Troop b)
        {
            return a != b && AtWar(a.Loyalty, b.Loyalty);
        }

        public static bool BuildingFights(PlanetGridSquare tile, Planet planet, Troop troop)
        {
            return tile.CombatBuildingOnTile && AtWar(troop.Loyalty, planet.Owner);
        }

        public static bool HasFight(PlanetGridSquare tile, Planet planet, Troop ignoring = null)
        {
            Troop[] troops = tile.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop a = troops[i];
                if (a == null || a == ignoring || a.IsDead)
                    continue;
                if (BuildingFights(tile, planet, a))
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

        public static bool IsOnlyBetween(PlanetGridSquare tile, Planet planet, Empire a, Empire b)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.IsDead)
                    continue;

                bool fightsBuilding = BuildingFights(tile, planet, troop);
                if (!fightsBuilding && !FightsATroop(tile, troop))
                    continue;
                if (troop.Loyalty != a && troop.Loyalty != b)
                    return false;
                if (fightsBuilding && planet.Owner != a && planet.Owner != b)
                    return false;
            }
            return true;
        }

        static bool FightsATroop(PlanetGridSquare tile, Troop troop)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                if (!troops[i].IsDead && AreHostile(troop, troops[i]))
                    return true;
            }
            return false;
        }

        public static bool OnOwnersSide(Troop troop, Planet planet) => OnOwnersSide(troop.Loyalty, planet);

        public static bool OnOwnersSide(Empire empire, Planet planet)
        {
            return planet.Owner != null && empire != null && (empire == planet.Owner || empire.IsAlliedWith(planet.Owner));
        }

        public static void OnTroopEntered(PlanetGridSquare tile, Troop troop, Planet planet)
        {
            if (troop.Units == null)
                return;

            if (!HasFight(tile, planet))
                ClearFightState(troop);
            else if (!tile.Fighting || !HasFight(tile, planet, ignoring: troop))
                StartFight(tile, planet, troop);
            else
                StartFighting(troop, EntrySide(troop, planet), planet);
        }

        static float EntrySide(Troop troop, Planet planet) => OnOwnersSide(troop, planet) ? FieldWidth : 0f;

        static void StartFight(PlanetGridSquare tile, Planet planet, Troop entering)
        {
            Array<Troop> troops = tile.TroopsHere;
            float nearest = StartNearest(tile.CombatBuildingOnTile);
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop == entering)
                    StartFighting(troop, EntrySide(troop, planet), planet);
                else
                    StartFightingNearMiddle(troop, nearest, planet);
            }

            if (tile.CombatBuildingOnTile)
                StartBuildingFight(tile.Building, planet);
            tile.Fighting = true;
        }

        static void EndFight(PlanetGridSquare tile, Planet planet)
        {
            tile.Fighting = false;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                ClearFightState(troops[i]);

            if (tile.Building != null)
            {
                tile.Building.GroundSlotCooldowns = null;
                tile.Building.GroundSlotSalvoLeft = null;
                tile.Building.GroundSlotTargets = null;
            }
            tile.ShotsInFlight = null;
            tile.LastActsFirst = false;
            planet.Troops.TakeTileFromSurvivors(tile);
        }

        public static void ClearFightState(Troop troop)
        {
            if (troop.Units == null)
                return;

            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                unit.X = 0f;
                unit.Y = 0f;
                unit.Cooldown = 0f;
                unit.SalvoLeft = 0;
                unit.ClearTarget();
                TroopMount[] extra = unit.ExtraMounts;
                if (extra != null)
                {
                    for (int m = 0; m < extra.Length; ++m)
                    {
                        extra[m].Cooldown = 0f;
                        extra[m].SalvoLeft = 0;
                    }
                }
            }
        }

        static void PlaceUnits(Troop troop, float x)
        {
            int count = troop.Units.Count;
            for (int i = 0; i < count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                unit.X = x;
                unit.Y = FieldDepth * (i + 0.5f) / count;
                unit.ClearTarget();
            }
        }

        public static float StartNearest(bool aroundBuilding) => aroundBuilding ? BuildingRadius + BuildingClearance : 0f;

        static void PlaceNearMiddle(Troop troop, float nearest, Planet planet)
        {
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                float angle = planet.Random.Float(0f, 2f * MathF.PI);
                float distance = MathF.Sqrt(planet.Random.Float(nearest * nearest, StartSpread * StartSpread));
                unit.X = MiddleX + MathF.Cos(angle) * distance;
                unit.Y = MiddleY + MathF.Sin(angle) * distance;
                unit.ClearTarget();
            }
        }

        static void StartFighting(Troop troop, float x, Planet planet)
        {
            if (troop.Units == null)
                return;

            PlaceUnits(troop, x);
            StaggerCooldowns(troop, planet);
        }

        static void StartFightingNearMiddle(Troop troop, float nearest, Planet planet)
        {
            if (troop.Units == null)
                return;

            PlaceNearMiddle(troop, nearest, planet);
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
                TroopMount[] extra = unit.ExtraMounts;
                if (extra == null)
                    continue;
                for (int m = 0; m < extra.Length; ++m)
                {
                    IWeaponTemplate mounted = ResourceManager.GetGroundWeaponOrNull(extra[m].Weapon);
                    extra[m].Cooldown = mounted != null ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(mounted)) : 0f;
                    extra[m].SalvoLeft = 0;
                }
            }
        }

        static void StartBuildingFight(Building b, Planet planet)
        {
            int slots = b.GroundSlots;
            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                b.GroundSlotCooldowns[slot] = weapon != null ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(weapon)) : 0f;
                b.GroundSlotSalvoLeft[slot] = 0;
                b.GroundSlotTargets[slot] = null;
            }
        }

        public static bool Update(PlanetGridSquare tile, Planet planet, float dt)
        {
            if (!HasFight(tile, planet))
            {
                if (tile.ShotsInFlight != null)
                {
                    UpdateShotsInFlight(tile, planet, dt);
                    RemoveDeadTroops(tile, planet);
                    if (tile.ShotsInFlight != null)
                        return false;
                }
                if (tile.Fighting)
                    EndFight(tile, planet);
                return false;
            }

            if (!tile.Fighting)
                StartFight(tile, planet, entering: null);

            UpdateShotsInFlight(tile, planet, dt);

            bool lastFirst = tile.LastActsFirst;
            tile.LastActsFirst = !lastFirst;
            if (lastFirst)
                UpdateBuildingOn(tile, planet, dt);

            Array<Troop> troops = tile.TroopsHere;
            int count = troops.Count;
            for (int i = 0; i < count; ++i)
            {
                int index = lastFirst ? count - 1 - i : i;
                if (index >= troops.Count)
                    continue;
                Troop troop = troops[index];
                if (troop.Units == null || troop.IsDead)
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    if (unit.Alive)
                        UpdateUnit(tile, planet, troop, unit, dt);
                }
            }

            if (!lastFirst)
                UpdateBuildingOn(tile, planet, dt);

            RemoveDeadTroops(tile, planet);
            if (!HasFight(tile, planet) && tile.ShotsInFlight == null)
                EndFight(tile, planet);
            return true;
        }

        static void UpdateBuildingOn(PlanetGridSquare tile, Planet planet, float dt)
        {
            if (tile.CombatBuildingOnTile && planet.Owner != null)
                UpdateBuilding(tile, planet, tile.Building, dt);
        }

        static void UpdateShotsInFlight(PlanetGridSquare tile, Planet planet, float dt)
        {
            Array<GroundShotInFlight> shots = tile.ShotsInFlight;
            if (shots == null)
                return;

            for (int i = 0; i < shots.Count; ++i)
            {
                GroundShotInFlight shot = shots[i];
                shot.TimeLeft -= dt;
                if (shot.TimeLeft > 0f)
                    continue;

                shots.RemoveAt(i--);
                Land(tile, planet, ResourceManager.GetGroundWeaponOrNull(shot.Weapon), shot.Owner, shot.ShooterTroop,
                     shot.ShooterUnit, shot.ShooterBuilding, shot.TargetUnit, shot.TargetBuilding, shot.Damage, shot.Hit,
                     shot.Critical, shot);
            }

            if (shots.Count == 0 && tile.ShotsInFlight == shots)
                tile.ShotsInFlight = null;
        }

        static void RemoveDeadTroops(PlanetGridSquare tile, Planet planet)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Troop troop = troops[i];
                if (troop.IsDead)
                    planet.Troops.TryRemoveTroop(tile, troop, quiet: true);
            }
        }

        static void UpdateUnit(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            UpdateFirstMount(tile, planet, troop, unit, dt);
            TroopMount[] extra = unit.ExtraMounts;
            if (extra != null)
                for (int i = 0; i < extra.Length; ++i)
                    UpdateExtraMount(tile, planet, troop, unit, extra[i], dt);
        }

        static void UpdateFirstMount(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);

            IWeaponTemplate weapon = troop.UnitWeapon(unit);
            if (weapon == null)
                return;

            if (!HasValidTarget(tile, planet, troop, unit.Target, unit.TargetsBuilding, weapon)
                && !PickTarget(tile, planet, troop, weapon, out unit.Target, out unit.TargetsBuilding))
                return;

            bool targetsBuilding = unit.TargetsBuilding;
            TroopUnit target = unit.Target;
            if (!targetsBuilding && target == null)
                return;

            float targetX = targetsBuilding ? MiddleX : target.X;
            float targetY = targetsBuilding ? MiddleY : target.Y;
            float dx = targetX - unit.X;
            float dy = targetY - unit.Y;
            float span = (float)Math.Sqrt(dx*dx + dy*dy);
            float distance = targetsBuilding ? Math.Max(span - BuildingRadius, 0f) : span;
            float range = weapon.BaseRange;
            if (distance > range + RangeTolerance)
            {
                MoveTowards(unit, dx, dy, span, Math.Min(troop.UnitSpeed * dt, distance - range));
                return;
            }

            float fullChance = FullChanceDistance(weapon);
            if (distance > fullChance + RangeTolerance)
            {
                float move = Math.Min(troop.UnitSpeed * ClosingSpeedShare * dt, distance - fullChance);
                MoveTowards(unit, dx, dy, span, move);
                distance -= move;
            }

            int shots = ShotsDue(weapon, ref unit.Cooldown, ref unit.SalvoLeft);
            if (shots == 0)
                return;

            FireShots(tile, planet, troop, unit, weapon, shots, targetsBuilding ? null : target, distance);
        }

        static void UpdateExtraMount(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, TroopMount mount, float dt)
        {
            mount.Cooldown = CooledDown(mount.Cooldown, mount.SalvoLeft, dt);

            IWeaponTemplate weapon = ResourceManager.GetGroundWeaponOrNull(mount.Weapon);
            if (weapon == null)
                return;

            if (!HasValidTarget(tile, planet, troop, mount.Target, mount.TargetsBuilding, weapon)
                && !PickTarget(tile, planet, troop, weapon, out mount.Target, out mount.TargetsBuilding))
                return;

            TroopUnit target = mount.TargetsBuilding ? null : mount.Target;
            if (!mount.TargetsBuilding && target == null)
                return;

            float reach = weapon.BaseRange + RangeTolerance;
            float distance = DistanceTo(unit, target);
            if (distance > reach)
            {
                if (!PickTargetInReach(tile, planet, troop, unit, weapon, reach, out TroopUnit near, out bool nearBuilding))
                    return;
                mount.Target = near;
                mount.TargetsBuilding = nearBuilding;
                target = near;
                distance = DistanceTo(unit, target);
            }

            int shots = ShotsDue(weapon, ref mount.Cooldown, ref mount.SalvoLeft);
            if (shots > 0)
                FireShots(tile, planet, troop, unit, weapon, shots, target, distance);
        }

        static float DistanceTo(TroopUnit unit, TroopUnit target)
        {
            float targetX = target != null ? target.X : MiddleX;
            float targetY = target != null ? target.Y : MiddleY;
            float dx = targetX - unit.X;
            float dy = targetY - unit.Y;
            float span = (float)Math.Sqrt(dx*dx + dy*dy);
            return target != null ? span : Math.Max(span - BuildingRadius, 0f);
        }

        static void FireShots(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon,
                              int shots, TroopUnit target, float distance)
        {
            unit.ShotsFired += shots;
            int projectiles = shots * weapon.ProjectileCount;
            for (int i = 0; i < projectiles; ++i)
                Fire(tile, planet, troop, unit, null, weapon, troop.Loyalty, troop.LevelDamageMultiplier, troop.Level,
                     target, target == null ? tile.Building : null, distance);
        }

        static float CooledDown(float cooldown, int salvoLeft, float dt)
        {
            return Math.Max(cooldown - dt, salvoLeft > 0 ? -dt : 0f);
        }

        static int ShotsDue(IWeaponTemplate weapon, ref float cooldown, ref int salvoLeft)
        {
            int shots = 0;
            salvoLeft = Math.Min(salvoLeft, weapon.SalvoCount - 1);
            float gap = weapon.SalvoDuration / weapon.SalvoCount;
            while (cooldown <= 0f)
            {
                if (salvoLeft <= 0)
                    salvoLeft = weapon.SalvoCount;
                --salvoLeft;
                ++shots;
                cooldown += salvoLeft > 0 ? gap : weapon.FireDelay + gap;
            }
            return shots;
        }

        static void MoveTowards(TroopUnit unit, float dx, float dy, float distance, float move)
        {
            unit.X = (unit.X + dx / distance * move).Clamped(0f, FieldWidth);
            unit.Y = (unit.Y + dy / distance * move).Clamped(0f, FieldDepth);
        }

        public static float FullChanceDistance(IWeaponTemplate weapon) => weapon.BaseRange * FullChanceRangeShare;

        public static float HitChanceAt(IWeaponTemplate weapon, float distance)
        {
            float fullChance = FullChanceDistance(weapon);
            if (distance <= fullChance || fullChance <= 0f)
                return weapon.HitChance;
            float share = 1f - weapon.GroundHitFalloff * (distance - fullChance) / fullChance;
            if (!(share >= LeastHitShare))
                share = LeastHitShare;
            else if (share > 1f)
                share = 1f;
            return weapon.HitChance * share;
        }

        static void UpdateBuilding(PlanetGridSquare tile, Planet planet, Building b, float dt)
        {
            int slots = b.GroundSlots;
            if (slots <= 0)
                return;

            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                b.GroundSlotCooldowns[slot] = CooledDown(b.GroundSlotCooldowns[slot], b.GroundSlotSalvoLeft[slot], dt);

                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                if (weapon == null)
                    continue;

                TroopUnit target = b.GroundSlotTargets[slot];
                if (!IsBuildingTarget(tile, planet, target))
                {
                    target = PickBuildingTarget(tile, planet);
                    b.GroundSlotTargets[slot] = target;
                }

                if (target == null)
                    continue;

                int projectiles = ShotsDue(weapon, ref b.GroundSlotCooldowns[slot], ref b.GroundSlotSalvoLeft[slot])
                                * weapon.ProjectileCount;
                float distance = DistanceFromBuilding(target);
                for (int i = 0; i < projectiles; ++i)
                    Fire(tile, planet, null, null, b, weapon, planet.Owner, 1f, 0f, target, null, distance);
            }
        }

        static bool TryGetTroopOf(PlanetGridSquare tile, TroopUnit unit, out Troop owner)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units != null && troop.Units.ContainsRef(unit))
                {
                    owner = troop;
                    return true;
                }
            }
            owner = null;
            return false;
        }

        static bool HasValidTarget(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit target, bool targetsBuilding,
                                   IWeaponTemplate weapon)
        {
            if (targetsBuilding)
                return BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed
                    && (weapon.GroundTarget != GroundTarget.Units || HostileUnitsOn(tile, troop) == 0);

            return target != null && target.Alive
                && TryGetTroopOf(tile, target, out Troop targetTroop) && AreHostile(troop, targetTroop);
        }

        static int HostileUnitsOn(PlanetGridSquare tile, Troop troop)
        {
            int units = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                if (AreHostile(troop, troops[i]))
                    units += troops[i].LivingUnits;
            return units;
        }

        static bool PickTarget(PlanetGridSquare tile, Planet planet, Troop troop, IWeaponTemplate weapon,
                               out TroopUnit target, out bool targetsBuilding)
        {
            target = null;
            targetsBuilding = false;
            bool building = BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed;
            int units = HostileUnitsOn(tile, troop);
            GroundTarget prefers = weapon.GroundTarget;
            if (building && (prefers == GroundTarget.Buildings || prefers == GroundTarget.Units && units == 0))
            {
                targetsBuilding = true;
                return true;
            }

            bool buildingCandidate = building && prefers == GroundTarget.Any;
            int candidates = units + (buildingCandidate ? 1 : 0);
            if (candidates == 0)
                return false;

            int pick = planet.Random.Int(0, candidates - 1);
            if (buildingCandidate && pick-- == 0)
            {
                targetsBuilding = true;
                return true;
            }

            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (!AreHostile(troop, enemy))
                    continue;
                for (int u = 0; u < enemy.Units.Count; ++u)
                {
                    TroopUnit candidate = enemy.Units[u];
                    if (candidate.Alive && pick-- == 0)
                    {
                        target = candidate;
                        return true;
                    }
                }
            }
            return false;
        }

        static bool PickTargetInReach(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon,
                                      float reach, out TroopUnit target, out bool targetsBuilding)
        {
            target = null;
            targetsBuilding = false;
            GroundTarget prefers = weapon.GroundTarget;
            bool building = BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed
                && DistanceFromBuilding(unit) <= reach
                && (prefers != GroundTarget.Units || HostileUnitsOn(tile, troop) == 0);
            if (building && prefers == GroundTarget.Buildings)
            {
                targetsBuilding = true;
                return true;
            }

            int units = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (!AreHostile(troop, enemy))
                    continue;
                for (int u = 0; u < enemy.Units.Count; ++u)
                    if (enemy.Units[u].Alive && DistanceTo(unit, enemy.Units[u]) <= reach)
                        ++units;
            }

            int candidates = units + (building ? 1 : 0);
            if (candidates == 0)
                return false;

            int pick = planet.Random.Int(0, candidates - 1);
            if (building && pick-- == 0)
            {
                targetsBuilding = true;
                return true;
            }

            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (!AreHostile(troop, enemy))
                    continue;
                for (int u = 0; u < enemy.Units.Count; ++u)
                {
                    TroopUnit candidate = enemy.Units[u];
                    if (candidate.Alive && DistanceTo(unit, candidate) <= reach && pick-- == 0)
                    {
                        target = candidate;
                        return true;
                    }
                }
            }
            return false;
        }

        static float DistanceFromBuilding(TroopUnit unit)
        {
            float dx = unit.X - MiddleX;
            float dy = unit.Y - MiddleY;
            return Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
        }

        static bool IsBuildingTarget(PlanetGridSquare tile, Planet planet, TroopUnit unit)
        {
            return unit != null && unit.Alive
                && TryGetTroopOf(tile, unit, out Troop owner) && BuildingFights(tile, planet, owner);
        }

        static TroopUnit PickBuildingTarget(PlanetGridSquare tile, Planet planet)
        {
            int candidates = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || !BuildingFights(tile, planet, troop))
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                    if (troop.Units[u].Alive)
                        ++candidates;
            }

            if (candidates == 0)
                return null;

            int pick = planet.Random.Int(0, candidates - 1);
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || !BuildingFights(tile, planet, troop))
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    if (unit.Alive && pick-- == 0)
                        return unit;
                }
            }
            return null;
        }

        public static float ShotDamage(IWeaponTemplate weapon, Empire empire, float damageMultiplier)
        {
            return WeaponTemplate.DamageWithTechs(weapon, empire.data) * damageMultiplier;
        }

        public static float DamageThroughArmor(float damage, float armor, bool critical)
        {
            return critical ? damage : damage - armor;
        }

        public static float FlightTime(IWeaponTemplate weapon, float distance)
        {
            return weapon.ProjectileSpeed > 0f ? distance / weapon.ProjectileSpeed : 0f;
        }

        public static void BuildingEdgeToward(float towardX, float towardY, out float x, out float y)
        {
            x = MiddleX;
            y = MiddleY;
            float dx = towardX - MiddleX;
            float dy = towardY - MiddleY;
            float distance = (float)Math.Sqrt(dx*dx + dy*dy);
            if (distance > 0f)
            {
                float edge = Math.Min(BuildingRadius, distance) / distance;
                x += dx * edge;
                y += dy * edge;
            }
        }

        public static void ShotStart(TroopUnit shooterUnit, TroopUnit targetUnit, out float x, out float y)
        {
            if (shooterUnit != null)
            {
                x = shooterUnit.X;
                y = shooterUnit.Y;
            }
            else if (targetUnit != null)
            {
                BuildingEdgeToward(targetUnit.X, targetUnit.Y, out x, out y);
            }
            else
            {
                x = MiddleX;
                y = MiddleY;
            }
        }

        static void Fire(PlanetGridSquare tile, Planet planet, Troop shooterTroop, TroopUnit shooterUnit,
                         Building shooterBuilding, IWeaponTemplate weapon, Empire empire, float damageMultiplier,
                         float critBonus, TroopUnit targetUnit, Building targetBuilding, float distance)
        {
            bool hit = planet.Random.RollDice(HitChanceAt(weapon, distance));
            bool critical = hit && planet.Random.RollDice(weapon.CritChance + critBonus);
            float damage = hit ? ShotDamage(weapon, empire, damageMultiplier) : 0f;
            float flightTime = FlightTime(weapon, distance);
            if (flightTime <= 0f)
            {
                Land(tile, planet, weapon, empire, shooterTroop, shooterUnit, shooterBuilding, targetUnit,
                     targetBuilding, damage, hit, critical);
                return;
            }

            ShotStart(shooterUnit, targetUnit, out float fromX, out float fromY);
            (tile.ShotsInFlight ??= new()).Add(new GroundShotInFlight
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
            });
        }

        static void Land(PlanetGridSquare tile, Planet planet, IWeaponTemplate weapon, Empire owner,
                         Troop shooterTroop, TroopUnit shooterUnit, Building shooterBuilding, TroopUnit targetUnit,
                         Building targetBuilding, float damage, bool hit, bool critical, GroundShotInFlight flight = null)
        {
            float shooterX, shooterY, targetX, targetY;
            if (flight != null)
            {
                shooterX = flight.FromX;
                shooterY = flight.FromY;
            }
            else
            {
                ShotStart(shooterUnit, targetUnit, out shooterX, out shooterY);
            }
            if (targetUnit != null)
            {
                targetX = targetUnit.X;
                targetY = targetUnit.Y;
            }
            else
            {
                BuildingEdgeToward(shooterX, shooterY, out targetX, out targetY);
            }

            Troop targetTroop = null;
            bool onTarget = targetBuilding != null
                ? tile.Building == targetBuilding && tile.CombatBuildingOnTile && !targetBuilding.IsDestroyed
                  && AtWar(owner, planet.Owner)
                : targetUnit != null && targetUnit.Alive && TryGetTroopOf(tile, targetUnit, out targetTroop)
                  && AtWar(owner, targetTroop.Loyalty);
            if (!onTarget)
            {
                targetTroop = null;
                targetBuilding = null;
                hit = false;
                critical = false;
            }

            if (shooterTroop != null && !tile.TroopsHere.ContainsRef(shooterTroop))
                shooterTroop = null;
            if (shooterTroop == null)
                shooterUnit = null;

            bool killed = false;
            if (hit)
            {
                if (targetBuilding != null)
                {
                    float dealt = DamageThroughArmor(damage, targetBuilding.ActualGroundArmor, critical);
                    if (dealt > 0f)
                    {
                        targetBuilding.ApplyGroundDamage(planet, dealt);
                        killed = targetBuilding.IsDestroyed;
                    }
                }
                else
                {
                    float dealt = DamageThroughArmor(damage, targetTroop.ArmorOf(targetUnit), critical);
                    if (dealt > 0f)
                    {
                        killed = targetTroop.DamageUnit(targetUnit, dealt);
                        if (killed && targetTroop.IsDead)
                            shooterTroop?.LevelUp();
                    }
                }
            }

            if (weapon != null)
                planet.RaiseGroundShot(new GroundShot(tile, shooterTroop, shooterUnit, shooterBuilding, targetTroop,
                                                      targetUnit, targetBuilding, weapon, hit, critical, killed,
                                                      flight, shooterX, shooterY, targetX, targetY));
        }
    }
}
