using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public readonly struct GroundShot
    {
        public readonly PlanetGridSquare Tile;
        public readonly Troop ShooterTroop;
        public readonly Building ShooterBuilding;
        public readonly Troop TargetTroop;
        public readonly Building TargetBuilding;
        public readonly IWeaponTemplate Weapon;
        public readonly bool Hit;
        public readonly bool Critical;
        public readonly bool Killed;

        public GroundShot(PlanetGridSquare tile, Troop shooterTroop, Building shooterBuilding,
                          Troop targetTroop, Building targetBuilding, IWeaponTemplate weapon,
                          bool hit, bool critical, bool killed)
        {
            Tile = tile;
            ShooterTroop = shooterTroop;
            ShooterBuilding = shooterBuilding;
            TargetTroop = targetTroop;
            TargetBuilding = targetBuilding;
            Weapon = weapon;
            Hit = hit;
            Critical = critical;
            Killed = killed;
        }
    }

    public static class TileFight
    {
        public const float FieldWidth = 100f;
        public const float FieldDepth = 60f;
        public const float MiddleX = FieldWidth / 2f;
        public const float MiddleY = FieldDepth / 2f;
        const float RangeTolerance = 0.01f;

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
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop a = troops[i];
                if (a == ignoring || a.Strength <= 0f)
                    continue;
                if (BuildingFights(tile, planet, a))
                    return true;
                for (int j = i + 1; j < troops.Count; ++j)
                {
                    Troop b = troops[j];
                    if (b != ignoring && b.Strength > 0f && AreHostile(a, b))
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
                if (troop.Strength <= 0f)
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
                if (troops[i].Strength > 0f && AreHostile(troop, troops[i]))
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
            else if (!tile.Fighting)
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
                StartFighting(troop, troop == entering ? EntrySide(troop, planet) : MiddleX, planet);
            }

            if (tile.CombatBuildingOnTile)
                StartBuildingFight(tile.Building, planet);
            tile.Fighting = true;
        }

        static void EndFight(PlanetGridSquare tile, Planet planet)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                ClearFightState(troops[i]);

            if (tile.Building != null)
            {
                tile.Building.GroundSlotCooldowns = null;
                tile.Building.GroundSlotTargets = null;
            }
            tile.Fighting = false;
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

        static void StartFighting(Troop troop, float x, Planet planet)
        {
            if (troop.Units == null)
                return;

            PlaceUnits(troop, x);
            for (int i = 0; i < troop.Units.Count; ++i)
            {
                TroopUnit unit = troop.Units[i];
                IWeaponTemplate weapon = troop.UnitWeapon(unit);
                unit.Cooldown = weapon != null ? planet.Random.Float(0f, weapon.FireDelay) : 0f;
            }
        }

        static void StartBuildingFight(Building b, Planet planet)
        {
            int slots = b.GroundSlots;
            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                b.GroundSlotCooldowns[slot] = weapon != null ? planet.Random.Float(0f, weapon.FireDelay) : 0f;
                b.GroundSlotTargets[slot] = null;
            }
        }

        public static bool Update(PlanetGridSquare tile, Planet planet, float dt)
        {
            if (!HasFight(tile, planet))
            {
                if (tile.Fighting)
                    EndFight(tile, planet);
                return false;
            }

            if (!tile.Fighting)
                StartFight(tile, planet, entering: null);

            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || troop.Strength <= 0f)
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    if (unit.Alive)
                        UpdateUnit(tile, planet, troop, unit, dt);
                }
            }

            if (tile.CombatBuildingOnTile && planet.Owner != null)
                UpdateBuilding(tile, planet, tile.Building, dt);

            RemoveDeadTroops(tile, planet);
            if (!HasFight(tile, planet))
                EndFight(tile, planet);
            return true;
        }

        static void RemoveDeadTroops(PlanetGridSquare tile, Planet planet)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Troop troop = troops[i];
                if (troop.Strength <= 0f)
                    planet.Troops.TryRemoveTroop(tile, troop, quiet: true);
            }
        }

        static void UpdateUnit(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit, float dt)
        {
            if (unit.Cooldown > 0f)
                unit.Cooldown = Math.Max(unit.Cooldown - dt, 0f);

            IWeaponTemplate weapon = troop.UnitWeapon(unit);
            if (weapon == null)
                return;

            if (!HasValidTarget(tile, planet, troop, unit) && !PickTarget(tile, planet, troop, unit))
                return;

            bool targetsBuilding = unit.TargetsBuilding;
            TroopUnit target = unit.Target;
            if (!targetsBuilding && target == null)
                return;

            float targetX = targetsBuilding ? MiddleX : target.X;
            float targetY = targetsBuilding ? MiddleY : target.Y;
            float dx = targetX - unit.X;
            float dy = targetY - unit.Y;
            float distance = (float)Math.Sqrt(dx*dx + dy*dy);
            float range = weapon.BaseRange;
            if (distance > range + RangeTolerance)
            {
                float move = Math.Min(troop.UnitSpeed * dt, distance - range);
                unit.X = (unit.X + dx / distance * move).Clamped(0f, FieldWidth);
                unit.Y = (unit.Y + dy / distance * move).Clamped(0f, FieldDepth);
                return;
            }

            if (unit.Cooldown > 0f)
                return;

            unit.Cooldown = weapon.FireDelay;
            if (targetsBuilding)
            {
                Fire(tile, planet, troop, null, weapon, troop.Loyalty, troop.LevelDamageMultiplier,
                     troop.Level, null, null, tile.Building);
            }
            else if (TryGetTroopOf(tile, target, out Troop targetTroop))
            {
                Fire(tile, planet, troop, null, weapon, troop.Loyalty, troop.LevelDamageMultiplier,
                     troop.Level, targetTroop, target, null);
            }
        }

        static void UpdateBuilding(PlanetGridSquare tile, Planet planet, Building b, float dt)
        {
            int slots = b.GroundSlots;
            if (slots <= 0)
                return;

            b.EnsureGroundSlotState(slots);
            for (int slot = 0; slot < slots; ++slot)
            {
                float cooldown = Math.Max(b.GroundSlotCooldowns[slot] - dt, 0f);
                b.GroundSlotCooldowns[slot] = cooldown;

                IWeaponTemplate weapon = b.GroundWeapon(slot, planet.Owner);
                if (weapon == null)
                    continue;

                float range = weapon.BaseRange;
                TroopUnit target = b.GroundSlotTargets[slot];
                if (!IsBuildingTarget(tile, planet, target, range, out Troop targetTroop))
                {
                    target = PickBuildingTarget(tile, planet, range, out targetTroop);
                    b.GroundSlotTargets[slot] = target;
                }

                if (target == null || cooldown > 0f)
                    continue;

                b.GroundSlotCooldowns[slot] = weapon.FireDelay;
                Fire(tile, planet, null, b, weapon, planet.Owner, 1f, 0f, targetTroop, target, null);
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

        static bool HasValidTarget(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit)
        {
            if (unit.TargetsBuilding)
                return BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed;

            TroopUnit target = unit.Target;
            return target != null && target.Alive
                && TryGetTroopOf(tile, target, out Troop targetTroop) && AreHostile(troop, targetTroop);
        }

        static bool PickTarget(PlanetGridSquare tile, Planet planet, Troop troop, TroopUnit unit)
        {
            unit.ClearTarget();
            bool building = BuildingFights(tile, planet, troop) && !tile.Building.IsDestroyed;
            int candidates = building ? 1 : 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
                if (AreHostile(troop, troops[i]))
                    candidates += troops[i].LivingUnits;

            if (candidates == 0)
                return false;

            int pick = planet.Random.Int(0, candidates - 1);
            if (building && pick-- == 0)
            {
                unit.TargetsBuilding = true;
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
                    if (candidate.Alive && pick-- == 0)
                    {
                        unit.Target = candidate;
                        return true;
                    }
                }
            }
            return false;
        }

        static bool InBuildingRange(TroopUnit unit, float range)
        {
            float dx = unit.X - MiddleX;
            float dy = unit.Y - MiddleY;
            return dx*dx + dy*dy <= (range + RangeTolerance) * (range + RangeTolerance);
        }

        static bool IsBuildingTarget(PlanetGridSquare tile, Planet planet, TroopUnit unit, float range, out Troop owner)
        {
            owner = null;
            return unit != null && unit.Alive && InBuildingRange(unit, range)
                && TryGetTroopOf(tile, unit, out owner) && BuildingFights(tile, planet, owner);
        }

        static TroopUnit PickBuildingTarget(PlanetGridSquare tile, Planet planet, float range, out Troop owner)
        {
            owner = null;
            int candidates = 0;
            Array<Troop> troops = tile.TroopsHere;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || !BuildingFights(tile, planet, troop))
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                    if (troop.Units[u].Alive && InBuildingRange(troop.Units[u], range))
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
                    if (unit.Alive && InBuildingRange(unit, range) && pick-- == 0)
                    {
                        owner = troop;
                        return unit;
                    }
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

        static void Fire(PlanetGridSquare tile, Planet planet, Troop shooterTroop, Building shooterBuilding,
                         IWeaponTemplate weapon, Empire empire, float damageMultiplier, float critBonus,
                         Troop targetTroop, TroopUnit targetUnit, Building targetBuilding)
        {
            bool hit = planet.Random.RollDice(weapon.HitChance);
            bool critical = hit && planet.Random.RollDice(weapon.CritChance + critBonus);
            bool killed = false;
            if (hit)
            {
                float damage = ShotDamage(weapon, empire, damageMultiplier);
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
                        if (killed && targetTroop.Strength <= 0f)
                            shooterTroop?.LevelUp();
                    }
                }
            }

            planet.RaiseGroundShot(new GroundShot(tile, shooterTroop, shooterBuilding, targetTroop, targetBuilding,
                                                  weapon, hit, critical, killed));
        }
    }
}
