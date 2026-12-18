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
        public readonly bool Shielded;
        public readonly GroundShotInFlight Flight;
        public readonly float ShooterX;
        public readonly float ShooterY;
        public readonly float TargetX;
        public readonly float TargetY;

        public GroundShot(PlanetGridSquare tile, Troop shooterTroop, TroopUnit shooterUnit, Building shooterBuilding,
                          Troop targetTroop, TroopUnit targetUnit, Building targetBuilding, IWeaponTemplate weapon,
                          bool hit, bool critical, bool killed, GroundShotInFlight flight = null,
                          float shooterX = 0f, float shooterY = 0f, float targetX = 0f, float targetY = 0f, bool shielded = false)
        {
            Shielded = shielded;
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
        None,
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
        [StarData] public float DamagePerSecond;
        [StarData] public bool Hit;
        [StarData] public bool Critical;
        [StarData] public float TimeLeft;
        [StarData] public float Duration;
        [StarData] public float EndX;
        [StarData] public float EndY;
        public bool Shielded;
        public double SparkAt;
    }

    public static class TileFight
    {
        public const float FieldWidth = 200f;
        public const float FieldDepth = 120f;
        public const float MiddleX = FieldWidth / 2f;
        public const float MiddleY = FieldDepth / 2f;
        const float RangeTolerance = 0.01f;
        public const float LeastHitShare = 0.25f;
        public const float MaxRangeHitShare = 0.5f;
        public const float MovingFirePenalty = 0.15f;
        public const float MovingFirePenaltyPerLevel = 0.015f;
        public const float ReferenceFightDistance = FieldWidth / 2f;
        public const float ReferenceFightTime = 60f;
        public const float ReferenceEffectiveRange = 20f;
        public const float ReferenceMaxRange = 40f;
        public const float SlowestFieldCrossing = 10f;
        public const float BuildingPickDistance = 30f;
        public const float BuildingRadius = 8f;
        public const float BuildingClearance = 2f;
        public const float BuildingInset = 20f;
        public const float BuildingX = FieldWidth - BuildingInset;
        public const float BuildingY = MiddleY;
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
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop == entering)
                    StartFighting(troop, EntrySide(troop, planet), planet);
                else
                    StartFightingWhereItStands(troop, tile, planet);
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
                tile.Building.GroundSlotWeapons = null;
            }
            tile.ShotsInFlight = null;
            tile.Beams = null;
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
                unit.ResetMoreWeapons();
                unit.ClearTarget();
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

        public static Vector2 StartSpot(Troop troop, PlanetGridSquare tile, Planet planet)
        {
            if (tile.CombatBuildingOnTile && OnOwnersSide(troop, planet))
                return new Vector2(BuildingX - BuildingRadius - BuildingClearance - StartSpread, BuildingY);
            return new Vector2(MiddleX, MiddleY);
        }

        static void PlaceNear(Troop troop, Vector2 spot, Planet planet)
        {
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                float angle = planet.Random.Float(0f, 2f * MathF.PI);
                float distance = MathF.Sqrt(planet.Random.Float(0f, StartSpread * StartSpread));
                unit.X = spot.X + MathF.Cos(angle) * distance;
                unit.Y = spot.Y + MathF.Sin(angle) * distance;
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

        static void StartFightingWhereItStands(Troop troop, PlanetGridSquare tile, Planet planet)
        {
            if (troop.Units == null)
                return;

            PlaceNear(troop, StartSpot(troop, tile, planet), planet);
            StaggerCooldowns(troop, planet);
        }

        static void StaggerCooldowns(Troop troop, Planet planet)
        {
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                IWeaponTemplate weapon = troop.UnitWeapon(unit);
                unit.Cooldown = weapon != null ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(weapon) / troop.SoldierShare) : 0f;
                unit.SalvoLeft = 0;
                if (unit.MoreWeapons == null)
                    continue;
                unit.EnsureMoreWeaponState();
                for (int s = 1; s < unit.WeaponSlots; ++s)
                {
                    IWeaponTemplate more = troop.UnitWeapon(unit, s);
                    unit.MoreCooldowns[s - 1] = more != null
                        ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(more) / troop.SoldierShare) : 0f;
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
                b.GroundSlotCooldowns[slot] = weapon != null ? planet.Random.Float(0f, WeaponTemplate.GroundFiringCycle(weapon)) : 0f;
                b.GroundSlotSalvoLeft[slot] = 0;
                b.GroundSlotTargets[slot] = null;
            }
        }

        public static bool Update(PlanetGridSquare tile, Planet planet, float dt)
        {
            if (!HasFight(tile, planet))
            {
                tile.Beams = null;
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
            UpdateBeams(tile, planet, dt);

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
                troop.HealInFight(dt);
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
            UpdateFirstWeapon(tile, planet, troop, unit, dt);
            if (unit.MoreWeapons != null)
                UpdateMoreWeapons(tile, planet, troop, unit, dt);
        }

        static void UpdateMoreWeapons(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, float dt)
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
                if (!(HasValidTarget(tile, planet, troop, unit.MoreTargets[i], unit.MoreTargetsBuilding[i], weapon)
                      && InReach(unit, unit.MoreTargets[i], unit.MoreTargetsBuilding[i], weapon, out distance))
                    && !PickTargetInReach(tile, planet, troop, unit, weapon, out unit.MoreTargets[i], out unit.MoreTargetsBuilding[i],
                                          out distance))
                    continue;

                int shots = ShotsDue(weapon, ref unit.MoreCooldowns[i], ref unit.MoreSalvoLeft[i], troop.SoldierShare);
                if (shots == 0)
                    continue;

                TroopUnit target = unit.MoreTargetsBuilding[i] ? null : unit.MoreTargets[i];
                FireShots(tile, planet, troop, unit, s, weapon, shots, target, distance);
            }
        }

        static bool InReach(TroopUnit unit, TroopUnit target, bool targetsBuilding, IWeaponTemplate weapon, out float distance)
        {
            distance = targetsBuilding ? DistanceFromBuilding(unit) : Distance(unit, target.X, target.Y);
            return distance <= weapon.GroundMaxRange + RangeTolerance;
        }

        static bool PickTargetInReach(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon,
                                      out TroopUnit target, out bool targetsBuilding, out float distance)
        {
            target = null;
            targetsBuilding = false;
            distance = 0f;
            float reach = weapon.GroundMaxRange + RangeTolerance;
            float toBuilding = DistanceFromBuilding(unit);
            bool building = BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed && toBuilding <= reach;

            int units = 0;
            float weight = 0f;
            Array<Troop> troops = tile.TroopsHere;
            for (int t = 0; t < troops.Count; ++t)
            {
                if (troops[t].Units == null || !AreHostile(troop, troops[t]) || !CanHit(weapon, troops[t]))
                    continue;
                for (int u = 0; u < troops[t].Units.Count; ++u)
                {
                    TroopUnit candidate = troops[t].Units[u];
                    if (candidate.Alive && Distance(unit, candidate.X, candidate.Y) <= reach)
                    {
                        ++units;
                        weight += troops[t].SoldierShare;
                    }
                }
            }

            GroundTarget prefers = weapon.GroundTarget;
            if (building && (prefers == GroundTarget.Buildings || units == 0
                             || prefers == GroundTarget.Any && planet.Random.Float(0f, weight + 1f) < 1f))
            {
                targetsBuilding = true;
                distance = toBuilding;
                return true;
            }
            if (units == 0)
                return false;

            int pick = planet.Random.Int(0, units - 1);
            for (int t = 0; t < troops.Count; ++t)
            {
                if (troops[t].Units == null || !AreHostile(troop, troops[t]) || !CanHit(weapon, troops[t]))
                    continue;
                for (int u = 0; u < troops[t].Units.Count; ++u)
                {
                    TroopUnit candidate = troops[t].Units[u];
                    if (!candidate.Alive)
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
            return false;
        }

        static void UpdateFirstWeapon(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            unit.Moving = false;
            unit.Cooldown = CooledDown(unit.Cooldown, unit.SalvoLeft, dt);

            IWeaponTemplate weapon = troop.UnitWeapon(unit);
            if (weapon == null)
                return;

            float speed = troop.SpeedOf(unit);
            if (!(speed > 0f))
            {
                FireStanding(tile, planet, troop, unit, weapon);
                return;
            }

            if (!HasValidTarget(tile, planet, troop, unit.Target, unit.TargetsBuilding, weapon)
                && !PickTarget(tile, planet, troop, weapon, out unit.Target, out unit.TargetsBuilding))
                return;

            bool targetsBuilding = unit.TargetsBuilding;
            TroopUnit target = unit.Target;
            if (!targetsBuilding && target == null)
                return;

            float targetX = targetsBuilding ? BuildingX : target.X;
            float targetY = targetsBuilding ? BuildingY : target.Y;
            float dx = targetX - unit.X;
            float dy = targetY - unit.Y;
            float span = (float)Math.Sqrt(dx*dx + dy*dy);
            float distance = targetsBuilding ? Math.Max(span - BuildingRadius, 0f) : span;
            float range = weapon.GroundMaxRange;
            if (distance > range + RangeTolerance)
            {
                MoveTowards(unit, dx, dy, span, Math.Min(speed * dt, distance - range));
                unit.Moving = true;
                return;
            }

            float fullChance = weapon.GroundEffectiveRange;
            if (!unit.KeepsRange && distance > fullChance + RangeTolerance)
            {
                float move = Math.Min(speed * dt, distance - fullChance);
                MoveTowards(unit, dx, dy, span, move);
                unit.Moving = true;
                distance -= move;
            }

            int shots = ShotsDue(weapon, ref unit.Cooldown, ref unit.SalvoLeft, troop.SoldierShare);
            if (shots == 0)
                return;

            FireShots(tile, planet, troop, unit, 0, weapon, shots, targetsBuilding ? null : target, distance);
        }

        static void FireStanding(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, IWeaponTemplate weapon)
        {
            float distance = 0f;
            if (!(HasValidTarget(tile, planet, troop, unit.Target, unit.TargetsBuilding, weapon)
                  && InReach(unit, unit.Target, unit.TargetsBuilding, weapon, out distance))
                && !PickTargetInReach(tile, planet, troop, unit, weapon, out unit.Target, out unit.TargetsBuilding, out distance))
                return;

            int shots = ShotsDue(weapon, ref unit.Cooldown, ref unit.SalvoLeft, troop.SoldierShare);
            if (shots > 0)
                FireShots(tile, planet, troop, unit, 0, weapon, shots, unit.TargetsBuilding ? null : unit.Target, distance);
        }

        static void FireShots(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, int slot, IWeaponTemplate weapon,
                              int shots, TroopUnit target, float distance)
        {
            unit.ShotsFired += shots;
            int projectiles = shots * weapon.ProjectileCount;
            for (int i = 0; i < projectiles; ++i)
            {
                if (weapon.IsBeam)
                    StartBeam(tile, planet, troop, unit, null, slot, weapon, troop.Loyalty, troop.LevelDamageMultiplier, troop.Level,
                              target, target == null ? tile.Building : null, distance);
                else
                    Fire(tile, planet, troop, unit, null, weapon, troop.Loyalty, troop.LevelDamageMultiplier, troop.Level,
                         target, target == null ? tile.Building : null, distance);
            }
        }

        static float CooledDown(float cooldown, int salvoLeft, float dt)
        {
            return Math.Max(cooldown - dt, salvoLeft > 0 ? -dt : 0f);
        }

        static int ShotsDue(IWeaponTemplate weapon, ref float cooldown, ref int salvoLeft, float pace)
        {
            int shots = 0;
            int salvo = weapon.IsBeam ? 1 : weapon.SalvoCount;
            salvoLeft = Math.Min(salvoLeft, salvo - 1);
            float gap = weapon.IsBeam ? 0f : weapon.SalvoDuration / salvo;
            float rest = weapon.IsBeam ? weapon.FireDelay + weapon.BeamDuration : weapon.FireDelay + gap;
            while (cooldown <= 0f)
            {
                if (salvoLeft <= 0)
                    salvoLeft = salvo;
                --salvoLeft;
                ++shots;
                cooldown += (salvoLeft > 0 ? gap : rest) / pace;
            }
            return shots;
        }

        static void MoveTowards(TroopUnit unit, float dx, float dy, float distance, float move)
        {
            unit.X = (unit.X + dx / distance * move).Clamped(0f, FieldWidth);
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

        public const float AirborneMissShare = 0.25f;
        public const float LeastAirborneReach = 10f;

        public static bool CanHit(IWeaponTemplate weapon, Troop target)
            => !target.IsAirborne || weapon.GroundMaxRange >= LeastAirborneReach;

        public static bool SwingLands(IWeaponTemplate weapon, Troop target, RandomBase random)
            => !target.IsAirborne || weapon.Tag_Guided || random.RollDice(100f * (1f - AirborneMissShare));

        public static float TargetHitShare(PlanetGridSquare tile, IWeaponTemplate weapon, TroopUnit target)
            => target != null && !weapon.Tag_Guided && TryGetTroopOf(tile, target, out Troop troop) && troop.IsAirborne
                ? 1f - AirborneMissShare : 1f;

        public static float ShotChance(IWeaponTemplate weapon, float distance, Troop troop, TroopUnit unit)
        {
            Troop.AimStats aim = Troop.AimOfPieces(unit);
            return HitChanceAt(weapon, distance, aim.HitChanceBonus) * MovingFireShare(troop, unit, weapon, aim.Stabilized);
        }

        public static float HitChanceAt(IWeaponTemplate weapon, float distance) => HitChanceAt(weapon, distance, 0f);

        public static float HitChanceAt(IWeaponTemplate weapon, float distance, float hitChanceBonus)
        {
            float chance = HitChanceWith(weapon, hitChanceBonus);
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

        public static float HitChanceWith(IWeaponTemplate weapon, float hitChanceBonus)
        {
            if (weapon.HitChance >= 100f || !(hitChanceBonus > 0f))
                return weapon.HitChance;
            return Math.Min(weapon.HitChance * (1f + hitChanceBonus), 100f);
        }

        public static float HitChanceFactor(IWeaponTemplate weapon, float hitChanceBonus)
            => weapon.HitChance > 0f ? HitChanceWith(weapon, hitChanceBonus) / weapon.HitChance : 1f;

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

        static void UpdateBuilding(PlanetGridSquare tile, Planet planet, Building b, float dt)
        {
            int slots = b.GroundSlots;
            if (slots <= 0)
                return;
            if (b.GroundSlotWeapons == null)
                b.LockGroundWeapons(planet.Owner);

            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                b.GroundSlotCooldowns[slot] = CooledDown(b.GroundSlotCooldowns[slot], b.GroundSlotSalvoLeft[slot], dt);

                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                if (weapon == null)
                    continue;

                TroopUnit target = b.GroundSlotTargets[slot];
                if (!IsBuildingTarget(tile, planet, target, weapon))
                {
                    target = PickBuildingTarget(tile, planet, weapon);
                    b.GroundSlotTargets[slot] = target;
                }

                if (target == null)
                    continue;

                int projectiles = ShotsDue(weapon, ref b.GroundSlotCooldowns[slot], ref b.GroundSlotSalvoLeft[slot], 1f)
                                * weapon.ProjectileCount;
                float distance = DistanceFromBuilding(target);
                for (int i = 0; i < projectiles; ++i)
                {
                    if (weapon.IsBeam)
                        StartBeam(tile, planet, null, null, b, slot, weapon, planet.Owner, 1f, 0f, target, null, distance);
                    else
                        Fire(tile, planet, null, null, b, weapon, planet.Owner, 1f, 0f, target, null, distance);
                }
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
                    && (weapon.GroundTarget != GroundTarget.Units || HittableUnitsOn(tile, troop, weapon) == 0);

            return target != null && target.Alive
                && TryGetTroopOf(tile, target, out Troop targetTroop) && AreHostile(troop, targetTroop) && CanHit(weapon, targetTroop);
        }

        static int HittableUnitsOn(PlanetGridSquare tile, Troop troop, IWeaponTemplate weapon)
        {
            int units = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                if (AreHostile(troop, troops[i]) && CanHit(weapon, troops[i]))
                    units += troops[i].LivingUnits;
            return units;
        }

        static float HittableWeightOn(PlanetGridSquare tile, Troop troop, IWeaponTemplate weapon)
        {
            float weight = 0f;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                if (AreHostile(troop, troops[i]) && CanHit(weapon, troops[i]))
                    weight += troops[i].LivingUnits * troops[i].SoldierShare;
            return weight;
        }

        static bool PickTarget(PlanetGridSquare tile, Planet planet, Troop troop, IWeaponTemplate weapon,
                               out TroopUnit target, out bool targetsBuilding)
        {
            target = null;
            targetsBuilding = false;
            bool building = BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed;
            int units = HittableUnitsOn(tile, troop, weapon);
            GroundTarget prefers = weapon.GroundTarget;
            if (building && (prefers == GroundTarget.Buildings || prefers == GroundTarget.Units && units == 0))
            {
                targetsBuilding = true;
                return true;
            }

            if (building && prefers == GroundTarget.Any
                && planet.Random.Float(0f, HittableWeightOn(tile, troop, weapon) + 1f) < 1f)
            {
                targetsBuilding = true;
                return true;
            }
            if (units == 0)
                return false;

            int pick = planet.Random.Int(0, units - 1);

            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (!AreHostile(troop, enemy) || !CanHit(weapon, enemy))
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

        static float DistanceFromBuilding(TroopUnit unit)
        {
            float dx = unit.X - BuildingX;
            float dy = unit.Y - BuildingY;
            return Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
        }

        static bool IsBuildingTarget(PlanetGridSquare tile, Planet planet, TroopUnit unit, IWeaponTemplate weapon)
        {
            return unit != null && unit.Alive
                && TryGetTroopOf(tile, unit, out Troop owner) && BuildingFights(tile, planet, owner) && CanHit(weapon, owner);
        }

        static TroopUnit PickBuildingTarget(PlanetGridSquare tile, Planet planet, IWeaponTemplate weapon)
        {
            int candidates = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || !BuildingFights(tile, planet, troop) || !CanHit(weapon, troop))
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
                if (troop.Units == null || !BuildingFights(tile, planet, troop) || !CanHit(weapon, troop))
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

        public static float ArmorPiercingOf(IWeaponTemplate weapon, Empire empire)
        {
            if (weapon == null)
                return 0f;
            int bonus = weapon.Tag_Kinetic && empire != null ? empire.data.ArmorPiercingBonus : 0;
            return weapon.GroundArmorPiercing + bonus;
        }

        public static float DamageThroughArmor(float damage, float armor, float armorPiercing, bool critical)
        {
            return critical ? damage : damage - Math.Max(armor - armorPiercing, 0f);
        }

        public static float FlightTime(IWeaponTemplate weapon, float distance)
        {
            return weapon.ProjectileSpeed > 0f ? distance / weapon.ProjectileSpeed : 0f;
        }

        public static void BuildingEdgeToward(float towardX, float towardY, out float x, out float y)
        {
            x = BuildingX;
            y = BuildingY;
            float dx = towardX - BuildingX;
            float dy = towardY - BuildingY;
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
                x = BuildingX;
                y = BuildingY;
            }
        }

        static void Fire(PlanetGridSquare tile, Planet planet, Troop shooterTroop, TroopUnit shooterUnit,
                         Building shooterBuilding, IWeaponTemplate weapon, Empire empire, float damageMultiplier,
                         float critBonus, TroopUnit targetUnit, Building targetBuilding, float distance)
        {
            bool hit = planet.Random.RollDice(ShotChance(weapon, distance, shooterTroop, shooterUnit) * TargetHitShare(tile, weapon, targetUnit));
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

        static void StartBeam(PlanetGridSquare tile, Planet planet, Troop shooterTroop, TroopUnit shooterUnit,
                              Building shooterBuilding, int slot, IWeaponTemplate weapon, Empire empire, float damageMultiplier,
                              float critBonus, TroopUnit targetUnit, Building targetBuilding, float distance)
        {
            bool hit = planet.Random.RollDice(ShotChance(weapon, distance, shooterTroop, shooterUnit) * TargetHitShare(tile, weapon, targetUnit));
            bool critical = hit && planet.Random.RollDice(weapon.CritChance + critBonus);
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
                DamagePerSecond = ShotDamage(weapon, empire, damageMultiplier),
                Hit = hit,
                Critical = critical,
                TimeLeft = weapon.BeamDuration,
                Duration = weapon.BeamDuration,
            };
            BeamSpan(beam, out float fromX, out float fromY, out float toX, out float toY, out _);
            beam.EndX = toX;
            beam.EndY = toY;
            (tile.Beams ??= new()).Add(beam);

            Troop targetTroop = null;
            if (targetUnit != null)
                TryGetTroopOf(tile, targetUnit, out targetTroop);
            planet.RaiseGroundShot(new GroundShot(tile, shooterTroop, shooterUnit, shooterBuilding, targetTroop, targetUnit,
                                                  targetBuilding, weapon, hit, critical, killed: false, flight: null,
                                                  fromX, fromY, toX, toY));
        }

        static void UpdateBeams(PlanetGridSquare tile, Planet planet, float dt)
        {
            Array<GroundBeam> beams = tile.Beams;
            if (beams == null)
                return;

            for (int i = 0; i < beams.Count; ++i)
            {
                if (!UpdateBeam(tile, planet, beams[i], dt))
                    beams.RemoveAt(i--);
            }

            if (beams.Count == 0 && tile.Beams == beams)
                tile.Beams = null;
        }

        static bool UpdateBeam(PlanetGridSquare tile, Planet planet, GroundBeam beam, float dt)
        {
            IWeaponTemplate weapon = ResourceManager.GetGroundWeaponOrNull(beam.Weapon);
            if (weapon == null || !BeamShooterStands(tile, planet, beam))
                return false;
            if (dt <= 0f)
                return true;

            float seconds = Math.Min(dt, beam.TimeLeft);
            beam.TimeLeft -= dt;
            if (seconds <= 0f)
                return false;

            if (!BeamOnTarget(tile, planet, beam, out Troop targetTroop)
                && !(beam.Hit && SwingBeam(tile, planet, beam, weapon, out targetTroop)))
                return false;

            BeamSpan(beam, out float fromX, out float fromY, out float toX, out float toY, out float distance);
            if (beam.ShooterBuilding == null && distance > weapon.GroundMaxRange + RangeTolerance)
                return false;
            beam.EndX = toX;
            beam.EndY = toY;

            if (beam.Hit)
                Burn(tile, planet, beam, weapon, targetTroop, seconds, fromX, fromY, toX, toY);
            return beam.TimeLeft > 0f;
        }

        static bool BeamShooterStands(PlanetGridSquare tile, Planet planet, GroundBeam beam)
        {
            if (beam.ShooterBuilding != null)
                return tile.Building == beam.ShooterBuilding && tile.CombatBuildingOnTile && !beam.ShooterBuilding.IsDestroyed
                    && planet.Owner == beam.Owner;

            return beam.ShooterUnit != null && beam.ShooterUnit.Alive && beam.ShooterTroop != null
                && !beam.ShooterTroop.IsDead && beam.ShooterTroop.Loyalty == beam.Owner
                && tile.TroopsHere.ContainsRef(beam.ShooterTroop);
        }

        static bool BeamOnTarget(PlanetGridSquare tile, Planet planet, GroundBeam beam, out Troop targetTroop)
        {
            targetTroop = null;
            if (beam.TargetBuilding != null)
                return tile.Building == beam.TargetBuilding && tile.CombatBuildingOnTile && !beam.TargetBuilding.IsDestroyed
                    && AtWar(beam.Owner, planet.Owner);

            return beam.TargetUnit != null && beam.TargetUnit.Alive && TryGetTroopOf(tile, beam.TargetUnit, out targetTroop)
                && AtWar(beam.Owner, targetTroop.Loyalty);
        }

        static bool SwingBeam(PlanetGridSquare tile, Planet planet, GroundBeam beam, IWeaponTemplate weapon, out Troop targetTroop)
        {
            targetTroop = null;
            TroopUnit nearest = null;
            float nearestSq = float.MaxValue;
            float reach = weapon.GroundMaxRange + RangeTolerance;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop enemy = troops[i];
                if (enemy.Units == null || enemy.IsDead)
                    continue;
                bool hostile = beam.ShooterBuilding != null ? BuildingFights(tile, planet, enemy) : AreHostile(beam.ShooterTroop, enemy);
                if (!hostile || !CanHit(weapon, enemy))
                    continue;
                for (int u = 0; u < enemy.Units.Count; ++u)
                {
                    TroopUnit candidate = enemy.Units[u];
                    if (!candidate.Alive || candidate == beam.TargetUnit)
                        continue;
                    if (beam.ShooterBuilding == null && Distance(beam.ShooterUnit, candidate.X, candidate.Y) > reach)
                        continue;
                    float dx = candidate.X - beam.EndX;
                    float dy = candidate.Y - beam.EndY;
                    float sq = dx*dx + dy*dy;
                    if (sq < nearestSq)
                    {
                        nearestSq = sq;
                        nearest = candidate;
                        targetTroop = enemy;
                    }
                }
            }

            if (nearest == null)
                return false;
            if (!SwingLands(weapon, targetTroop, planet.Random))
                return false;

            beam.TargetUnit = nearest;
            beam.TargetBuilding = null;
            if (beam.ShooterUnit != null)
            {
                TroopUnit shooter = beam.ShooterUnit;
                int more = beam.ShooterSlot - 1;
                if (more >= 0 && shooter.MoreTargets != null && more < shooter.MoreTargets.Length
                    && shooter.MoreTargetsBuilding != null && more < shooter.MoreTargetsBuilding.Length)
                {
                    shooter.MoreTargets[more] = nearest;
                    shooter.MoreTargetsBuilding[more] = false;
                }
                else
                {
                    shooter.Target = nearest;
                    shooter.TargetsBuilding = false;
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
            ShotStart(beam.ShooterUnit, target, out fromX, out fromY);
            if (target != null)
            {
                toX = target.X;
                toY = target.Y;
                distance = beam.ShooterUnit != null ? Distance(beam.ShooterUnit, toX, toY) : DistanceFromBuilding(target);
            }
            else
            {
                BuildingEdgeToward(fromX, fromY, out toX, out toY);
                float dx = BuildingX - fromX;
                float dy = BuildingY - fromY;
                distance = Math.Max((float)Math.Sqrt(dx*dx + dy*dy) - BuildingRadius, 0f);
            }
        }

        public static float BeamDamageThroughArmor(float damage, float armor, float armorPiercing, bool critical, float seconds)
        {
            return critical ? damage : damage - Math.Max(armor - armorPiercing, 0f) * seconds;
        }

        static void Burn(PlanetGridSquare tile, Planet planet, GroundBeam beam, IWeaponTemplate weapon, Troop targetTroop,
                         float seconds, float fromX, float fromY, float toX, float toY)
        {
            float damage = beam.DamagePerSecond * seconds;
            float armorPiercing = ArmorPiercingOf(weapon, beam.Owner);
            bool killed = false;
            if (beam.TargetBuilding != null)
            {
                float dealt = BeamDamageThroughArmor(damage, beam.TargetBuilding.ActualGroundArmor, armorPiercing, beam.Critical, seconds);
                if (dealt > 0f)
                {
                    beam.TargetBuilding.ApplyGroundDamage(planet, dealt);
                    killed = beam.TargetBuilding.IsDestroyed;
                }
            }
            else
            {
                float rest = targetTroop.SoakWithShield(beam.TargetUnit, damage);
                beam.Shielded = rest < damage;
                float dealt = BeamDamageThroughArmor(rest, targetTroop.ArmorOf(beam.TargetUnit), armorPiercing, beam.Critical, seconds);
                if (dealt > 0f)
                {
                    killed = targetTroop.DamageUnit(beam.TargetUnit, dealt);
                    if (killed && targetTroop.IsDead)
                        beam.ShooterTroop?.LevelUp();
                }
            }

            if (killed)
                planet.RaiseGroundShot(new GroundShot(tile, beam.ShooterTroop, beam.ShooterUnit, beam.ShooterBuilding, targetTroop,
                                                      beam.TargetUnit, beam.TargetBuilding, weapon, hit: true, beam.Critical,
                                                      killed: true, flight: null, fromX, fromY, toX, toY));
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
            bool shielded = false;
            if (hit)
            {
                float armorPiercing = ArmorPiercingOf(weapon, owner);
                if (targetBuilding != null)
                {
                    float dealt = DamageThroughArmor(damage, targetBuilding.ActualGroundArmor, armorPiercing, critical);
                    if (dealt > 0f)
                    {
                        targetBuilding.ApplyGroundDamage(planet, dealt);
                        killed = targetBuilding.IsDestroyed;
                    }
                }
                else
                {
                    float rest = targetTroop.SoakWithShield(targetUnit, damage);
                    shielded = rest < damage;
                    float dealt = DamageThroughArmor(rest, targetTroop.ArmorOf(targetUnit), armorPiercing, critical);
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
                                                      flight, shooterX, shooterY, targetX, targetY, shielded));
        }
    }
}
