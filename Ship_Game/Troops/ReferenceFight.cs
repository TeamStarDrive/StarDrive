using System;
using SDUtils;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public sealed class FightTeam
    {
        public int Units;
        public float UnitHP;
        public float Armor;
        public float Resist;
        public float Shield;
        public float ShieldRate;
        public float ShieldCombatRate;
        public float ShieldDelay;
        public float Heal;
        public float Speed;
        public bool KeepsRange;
        public bool Stabilized;
        public float HitBonus;
        public IWeaponTemplate[] Weapons = Empty<IWeaponTemplate>.Array;
        public GroundMount Kind = GroundMount.Infantry;
        public bool Building;
        public float DelayFactor = 1f;

        internal float X;
        internal float NextX;
        internal float HP;
        internal float ShieldLeft;
        internal bool Moving;
        internal float Taken;
        internal float ShieldTaken;
        internal float ShieldThrough;
        internal float Hits;
        internal FightTeam Target;
        internal FightGun[] Guns;

        public FightTeam Copy() => (FightTeam)MemberwiseClone();

        public float MaxHP => Units * UnitHP;
        public bool Alive => HP > 0f;
        internal float Living => UnitHP > 0f ? Math.Min(HP / UnitHP, Units) : 0f;
        internal bool Airborne => Kind == GroundMount.Airborne;
        internal bool Hard => Building || Kind != GroundMount.Infantry;
        internal bool CanWalk => !Building && Speed > 0f && Weapons.Length > 0 && Weapons[0] != null;

        internal bool CanHit(IWeaponTemplate weapon, FightTeam target)
        {
            if (weapon == null)
                return false;
            GroundMount kind = target.Building ? GroundMount.GroundVehicle : target.Kind;
            return GroundFight.Hits(weapon, kind) && (!target.Airborne || GroundFight.ReachesAirborne(weapon, Airborne));
        }

        internal float SpanTo(FightTeam other)
        {
            float span = Math.Abs(other.X - X);
            return other.Building || Building ? Math.Max(span - GroundFight.BuildingRadius, 0f) : span;
        }
    }

    // a weapon's numbers in the reference fight, worked out once for its side
    internal struct FightGun
    {
        public float Cycle;
        public float Shots;
        public float Soft;
        public float Hard;
        public float Seconds;
        public float Critical;
        public int Piercing;
        public float Pen;
        public bool Steady;
        public float Burst;
    }

    public sealed class FightSide
    {
        public FightTeam[] Teams = Empty<FightTeam>.Array;
        public EmpireData Data;
        public Empire Owner;
        public int Level;

        public float DamageMultiplier => 1f + Troop.LevelBonus * Level;

        public FightSide Copy()
        {
            var teams = new FightTeam[Teams.Length];
            for (int i = 0; i < teams.Length; ++i)
                teams[i] = Teams[i].Copy();
            return new FightSide { Teams = teams, Data = Data, Owner = Owner, Level = Level };
        }

        internal float HP
        {
            get
            {
                float hp = 0f;
                for (int i = 0; i < Teams.Length; ++i)
                    hp += Math.Max(Teams[i].HP, 0f);
                return hp;
            }
        }

        public float MaxHP
        {
            get
            {
                float hp = 0f;
                for (int i = 0; i < Teams.Length; ++i)
                    hp += Teams[i].MaxHP;
                return hp;
            }
        }

        internal bool Alive
        {
            get
            {
                for (int i = 0; i < Teams.Length; ++i)
                    if (Teams[i].Alive)
                        return true;
                return false;
            }
        }

        internal float Suffered;
    }

    // a squad or a building against a reference enemy on a line, worked out with average damage and no dice: both start
    // ReferenceFightDistance apart, each team walks to where it stops and backs away from a nearer enemy as on the field,
    // firing with its falloff, moving penalty, armor and shields, until one side falls or the time runs out
    public static class ReferenceFight
    {
        public const float Step = 0.2f;
        public static float Longest => 6f * GroundFight.ReferenceFightTime * Math.Max(Troop.HPScale, 1f);
        public const float Room = (GroundFight.BattleWidth - GroundFight.ReferenceFightDistance) / 2f;
        public const float MostRatio = 4f;

        public const float LeastLoss = 1e-4f;

        // the strength ratio the outcome gives, at most MostRatio either way, and out its score
        public static float Ratio(FightSide side, FightSide enemy, out float score)
        {
            Run(side, enemy, out float left, out float enemyLeft, out float seconds, out float dealt, out float suffered);
            score = ScoreOf(left, enemyLeft, seconds, dealt, suffered);
            return RatioOf(left, enemyLeft);
        }

        // the log of the uncapped ratio, then, for a fight one side won untouched, the damage each got through before healing
        // and how soon the fight was over, a quick win and a slow defeat scoring higher
        public static float ScoreOf(float left, float enemyLeft, float seconds, float dealt, float suffered)
        {
            float score = 0.5f * (float)(Math.Log(Math.Max(1f - enemyLeft * enemyLeft, LeastLoss)) - Math.Log(Math.Max(1f - left * left, LeastLoss)));
            score += 0.1f * (Math.Min(dealt, 2f) - Math.Min(suffered, 2f));
            float won = !(enemyLeft > 0f) ? 1f : !(left > 0f) ? -1f : 0f;
            return score + 0.01f * won * (1f - seconds / Longest);
        }

        public const float LossFloor = 0.01f;

        // the square law's ratio, each side's loss raised by LossFloor
        public static float RatioOf(float left, float enemyLeft)
        {
            float lost = 1f - left * left + LossFloor;
            float enemyLost = 1f - enemyLeft * enemyLeft + LossFloor;
            return Math.Clamp((float)Math.Sqrt(enemyLost / lost), 1f / MostRatio, MostRatio);
        }

        public static void Run(FightSide a, FightSide b, out float aLeft, out float bLeft)
            => Run(a, b, out aLeft, out bLeft, out _, out _, out _);

        // out the share of each side's HP left, how long it lasted and the damage each got through as a share of the other's HP
        public static void Run(FightSide a, FightSide b, out float aLeft, out float bLeft, out float seconds, out float aDealt, out float bDealt)
        {
            Place(a, 0f);
            Place(b, GroundFight.ReferenceFightDistance);
            float aMax = a.MaxHP, bMax = b.MaxHP;
            float t = 0f, longest = Longest;
            for (; t < longest && a.Alive && b.Alive; t += Step)
            {
                Aim(a, b);
                Aim(b, a);
                Move(a, -1f, -Room);
                Move(b, 1f, GroundFight.ReferenceFightDistance + Room);
                Apply(a);
                Apply(b);
                Fire(a, b);
                Fire(b, a);
                Settle(a);
                Settle(b);
            }
            aLeft = aMax > 0f ? a.HP / aMax : 0f;
            bLeft = bMax > 0f ? b.HP / bMax : 0f;
            seconds = t;
            aDealt = bMax > 0f ? b.Suffered / bMax : 0f;
            bDealt = aMax > 0f ? a.Suffered / aMax : 0f;
        }

        static void Place(FightSide side, float x)
        {
            side.Suffered = 0f;
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                team.X = x;
                team.HP = team.MaxHP;
                team.ShieldLeft = team.Shield * team.Units;
                team.Moving = false;
                team.Target = null;
                team.Taken = 0f;
                team.ShieldTaken = 0f;
                team.ShieldThrough = 0f;
                team.Hits = 0f;
            }
        }

        // each team of the squad, its units at full health with the rater's troop bonus
        public static FightSide SideOf(Troop squad, Empire rater)
        {
            if (squad.Units == null)
            {
                squad = squad.Clone();
                squad.FillUnits(ResourceManager.PremadeTroopDesign(squad.Name));
            }
            float unitHP = squad.UnitMaxHPWith(rater?.data.Traits.GroundCombatModifier ?? 0f);
            var teams = new Array<FightTeam>();
            for (int i = 0; i < squad.Units.Count; ++i)
            {
                TroopUnit unit = squad.Units[i];
                if (i > 0 && squad.FigureOf(i) == squad.FigureOf(i - 1))
                {
                    ++teams[teams.Count - 1].Units;
                    continue;
                }
                var weapons = new IWeaponTemplate[unit.WeaponSlots];
                for (int s = 0; s < weapons.Length; ++s)
                    weapons[s] = squad.UnitWeapon(unit, s);
                Troop.AimStats aim = Troop.AimOfPieces(unit);
                Troop.ShieldStats shield = Troop.ShieldOfPieces(unit);
                teams.Add(new FightTeam
                {
                    Units = 1, UnitHP = unitHP, Armor = squad.ArmorOf(unit), Resist = squad.ResistOf(unit),
                    Shield = shield.Max, ShieldRate = shield.Rate, ShieldCombatRate = shield.CombatRate, ShieldDelay = shield.Delay, Heal = Troop.HealRateOf(unit), Speed = squad.SpeedOf(unit),
                    KeepsRange = unit.KeepsRange, Stabilized = aim.Stabilized, HitBonus = aim.HitChanceBonus,
                    Weapons = weapons, Kind = squad.MountKind,
                });
            }
            var side = new FightSide { Teams = teams.ToArray(), Data = rater?.data, Owner = rater, Level = squad.Level };
            Prepare(side);
            return side;
        }

        // the building at full health firing from each of its slots, at its planet's pace
        public static FightSide SideOf(Building b, Empire owner, int planetLevel)
        {
            var weapons = new IWeaponTemplate[b.GroundSlots];
            for (int s = 0; s < weapons.Length; ++s)
                weapons[s] = b.GroundWeapon(s, owner);
            var team = new FightTeam
            {
                Units = 1, UnitHP = ResourceManager.GetBuildingTemplate(b.BID).GroundHP, Armor = b.ActualGroundArmor,
                Resist = b.ActualAPResist, Weapons = weapons, Kind = GroundMount.GroundVehicle, Building = true,
                DelayFactor = Building.FullHealthFireDelayFactor(planetLevel),
            };
            var side = new FightSide { Teams = new[] { team }, Data = owner?.data, Owner = owner };
            Prepare(side);
            return side;
        }

        static void Aim(FightSide side, FightSide enemy)
        {
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                team.Target = null;
                if (!team.Alive || team.Weapons.Length == 0)
                    continue;
                float nearest = float.MaxValue;
                for (int j = 0; j < enemy.Teams.Length; ++j)
                {
                    FightTeam other = enemy.Teams[j];
                    if (!other.Alive || !team.CanHit(team.Weapons[0], other))
                        continue;
                    float span = team.SpanTo(other);
                    if (span < nearest)
                    {
                        nearest = span;
                        team.Target = other;
                    }
                }
            }
        }

        // back is the way the side backs away, wall how far it may go; every team moves from where the others stood
        static void Move(FightSide side, float back, float wall)
        {
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                team.Moving = false;
                team.NextX = team.X;
                FightTeam target = team.Target;
                if (!team.Alive || target == null || team.Building || !(team.Speed > 0f))
                    continue;
                IWeaponTemplate weapon = team.Weapons[0];
                float distance = team.SpanTo(target);
                float range = weapon.GroundMaxRange;
                float effective = weapon.GroundEffectiveRange;
                float stopAt = team.KeepsRange ? range : Math.Min(effective, range);
                float step = team.Speed * Step;
                if (distance > range)
                {
                    Shift(team, -back, Math.Min(step, distance - stopAt), wall, back);
                }
                else if (!team.KeepsRange && distance > effective)
                {
                    Shift(team, -back, Math.Min(step, distance - effective), wall, back);
                }
                else if (!target.Building && distance >= GroundFight.MeleeRange && distance < stopAt && target.CanWalk)
                {
                    Shift(team, back, Math.Min(step * GroundFight.BackOffSpeedShare, stopAt - distance), wall, back);
                }
            }
        }

        static void Shift(FightTeam team, float way, float move, float wall, float back)
        {
            float x = team.X + way * move;
            x = back < 0f ? Math.Max(x, wall) : Math.Min(x, wall);
            team.Moving = x != team.X;
            team.NextX = x;
        }

        static void Apply(FightSide side)
        {
            for (int i = 0; i < side.Teams.Length; ++i)
                side.Teams[i].X = side.Teams[i].NextX;
        }

        static void Fire(FightSide side, FightSide enemy)
        {
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                float living = team.Living;
                if (!(living > 0f))
                    continue;
                for (int s = 0; s < team.Weapons.Length; ++s)
                {
                    IWeaponTemplate weapon = team.Weapons[s];
                    if (weapon == null)
                        continue;
                    FightTeam target = s == 0 ? team.Target : NearestInReach(team, weapon, enemy);
                    if (target == null || !target.Alive)
                        continue;
                    float distance = team.SpanTo(target);
                    if (!team.Building && distance > weapon.GroundMaxRange)
                        continue;
                    Shoot(side, enemy, team, s, weapon, target, distance, living);
                }
            }
        }

        static FightTeam NearestInReach(FightTeam team, IWeaponTemplate weapon, FightSide enemy)
        {
            FightTeam nearest = null;
            float best = float.MaxValue;
            for (int j = 0; j < enemy.Teams.Length; ++j)
            {
                FightTeam other = enemy.Teams[j];
                if (!other.Alive || !team.CanHit(weapon, other))
                    continue;
                float span = team.SpanTo(other);
                if ((team.Building || span <= weapon.GroundMaxRange) && span < best)
                {
                    best = span;
                    nearest = other;
                }
            }
            return nearest;
        }

        internal static void Prepare(FightSide side)
        {
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                var guns = new FightGun[team.Weapons.Length];
                for (int s = 0; s < guns.Length; ++s)
                {
                    IWeaponTemplate w = team.Weapons[s];
                    if (w == null)
                        continue;
                    float multiplier = side.DamageMultiplier;
                    guns[s] = new FightGun
                    {
                        Cycle = WeaponTemplate.GroundFiringCycle(w, team.DelayFactor)
                              + (team.Building ? Building.GroundFireJitterMax(w, team.DelayFactor) / 2f : 0f),
                        Shots = WeaponTemplate.GroundShotsPerFiring(w),
                        Soft = (side.Data != null ? WeaponTemplate.GroundDamageWithTechs(w, side.Data, hard: false) : w.GroundDamageSoft) * multiplier,
                        Hard = (side.Data != null ? WeaponTemplate.GroundDamageWithTechs(w, side.Data, hard: true) : w.GroundDamageHard) * multiplier,
                        Seconds = w.IsBeam ? w.BeamDuration : 1f,
                        Critical = Math.Clamp((w.CritChance + side.Level) / 100f, 0f, 1f),
                        Piercing = GroundFight.ArmorPiercingOf(w, side.Owner),
                        Pen = Math.Clamp(GroundFight.ShieldPenChanceOf(w, side.Owner) / 100f, 0f, 1f),
                        Steady = team.Stabilized || w.Tag_Guided,
                        Burst = GroundFight.BurstReachShare(w, side.Owner),
                    };
                }
                team.Guns = guns;
            }
        }

        static void Shoot(FightSide side, FightSide enemy, FightTeam team, int slot, IWeaponTemplate weapon, FightTeam target,
                          float distance, float living)
        {
            ref FightGun gun = ref team.Guns[slot];
            if (!(gun.Cycle > 0f))
                return;
            float targetSpeed = target.Building || distance <= GroundFight.MeleeRange ? 0f : target.Speed;
            float chance = GroundFight.AtLeastLeastChance(GroundFight.HitChanceAt(weapon, distance, team.HitBonus, targetSpeed), out _) / 100f;
            if (team.Moving && !gun.Steady)
                chance *= 1f - GroundFight.MovingFirePenaltyAt(side.Level);
            float shots = living * Step / gun.Cycle * gun.Shots;
            float hits = shots * chance;
            if (gun.Burst > 0f)
                Burst(enemy, target, gun, hits, shots - hits);
            float damage = target.Hard ? gun.Hard : gun.Soft;
            float seconds = gun.Seconds;
            float raw = hits * damage * seconds;
            float armor = target.Armor * seconds;
            float through = gun.Piercing > target.Resist ? damage * seconds
                          : gun.Critical * damage * seconds + (1f - gun.Critical) * Math.Max(damage * seconds - armor, 0f);
            float throughShare = damage > 0f ? through / (damage * seconds) : 0f;
            float pen = target.Shield > 0f ? gun.Pen : 1f;
            target.Taken += raw * pen * throughShare;
            target.ShieldTaken += raw * (1f - pen);
            target.ShieldThrough += raw * (1f - pen) * throughShare;
            target.Hits += hits;
        }

        // a hit also reaches its share of the other units on the target's ground or in its air, and a miss its share of the
        // units on the ground but its target, each taking its level's share of the shot's damage through its armor, never critical
        static void Burst(FightSide enemy, FightTeam target, in FightGun gun, float hits, float misses)
        {
            bool airborne = target.Airborne && !target.Building;
            float layer = 0f;
            for (int i = 0; i < enemy.Teams.Length; ++i)
            {
                FightTeam team = enemy.Teams[i];
                if (team.Alive && !team.Building && team.Airborne == airborne)
                    layer += team.Living;
            }
            float share = GroundFight.BurstDamageShare(enemy.Level);
            for (int i = 0; i < enemy.Teams.Length; ++i)
            {
                FightTeam team = enemy.Teams[i];
                if (!team.Alive || team.Building)
                    continue;
                float living = team.Living;
                float others = layer > 0f ? Math.Max(layer - 1f, 0f) * living / layer : 0f;
                float reached = 0f;
                if (team.Airborne == airborne)
                    reached += hits * gun.Burst * others;
                if (!team.Airborne)
                    reached += misses * gun.Burst * (airborne ? living : others);
                float damage = (team.Hard ? gun.Hard : gun.Soft) * share;
                if (!(reached > 0f) || !(damage > 0f))
                    continue;
                float through = gun.Piercing > team.Resist ? damage : Math.Max(damage - team.Armor, 0f);
                float raw = reached * damage;
                float pen = team.Shield > 0f ? gun.Pen : 1f;
                team.Taken += raw * pen * (through / damage);
                team.ShieldTaken += raw * (1f - pen);
                team.ShieldThrough += raw * (1f - pen) * (through / damage);
                team.Hits += reached;
            }
        }

        static void Settle(FightSide side)
        {
            float heal = 0f;
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                if (team.ShieldTaken > 0f)
                {
                    float soaked = Math.Min(team.ShieldLeft, team.ShieldTaken);
                    team.ShieldLeft -= soaked;
                    team.Taken += team.ShieldThrough * (1f - soaked / team.ShieldTaken);
                }
                side.Suffered += Math.Min(team.Taken, Math.Max(team.HP, 0f));
                team.HP -= team.Taken;
                team.Taken = 0f;
                team.ShieldTaken = 0f;
                team.ShieldThrough = 0f;
                if (team.HP < 0f)
                    team.HP = 0f;
                float living = team.Living;
                float shieldMax = team.Shield * (float)Math.Ceiling(living);
                if (team.Shield > 0f && living > 0f)
                {
                    float idle = (float)Math.Exp(-team.Hits / Step / living * team.ShieldDelay);
                    float rate = team.ShieldCombatRate * (1f - idle) + team.ShieldRate * idle;
                    team.ShieldLeft += rate * living * Step;
                }
                team.Hits = 0f;
                team.ShieldLeft = Math.Min(team.ShieldLeft, shieldMax);
                heal += team.Heal * team.Living * Step;
            }
            if (!(heal > 0f))
                return;
            FightTeam wounded = null;
            float most = 0f;
            for (int i = 0; i < side.Teams.Length; ++i)
            {
                FightTeam team = side.Teams[i];
                float missing = (float)Math.Ceiling(team.Living) * team.UnitHP - team.HP;
                if (team.Alive && missing > most)
                {
                    most = missing;
                    wounded = team;
                }
            }
            if (wounded != null)
                wounded.HP += Math.Min(heal, most);
        }
    }
}
