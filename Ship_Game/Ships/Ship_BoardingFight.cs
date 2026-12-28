using System;
using SDUtils;
using Ship_Game.Gameplay;
using Ship_Game.Utils;
using Vector3 = SDGraphics.Vector3;

namespace Ship_Game.Ships
{
    public partial class Ship
    {
        public const float BoardingDefenseShotsPerPoint = 0.1f;
        public const float BoardingDefenseEMPFireShare = 0.4f;
        public const float LeastBoardingHit = 1f;
        const float LeastBoardingDefenseHitChance = 1f;
        const float LeastBoardingDefenseHPPerPoint = 0.1f;

        float BoardingDefenseShotsDue;

        public static float BoardingDefenseShotDamage => AtLeast(GlobalStats.Defaults.BoardingDefenseShotDamage, LeastBoardingHit);
        public static float BoardingDefenseHitChance => Math.Min(AtLeast(GlobalStats.Defaults.BoardingDefenseHitChance, LeastBoardingDefenseHitChance), 100f);
        public static float BoardingDefenseCritChance => Math.Min(AtLeast(GlobalStats.Defaults.BoardingDefenseCritChance, 0f), 100f);
        public static float BoardingDefenseHPPerPoint
            => AtLeast(GlobalStats.Defaults.BoardingDefenseHPPerPoint, LeastBoardingDefenseHPPerPoint) * Troop.HPScale;
        public static float BoardingDefenseArmor => AtLeast(GlobalStats.Defaults.BoardingDefenseArmor, 0f);
        public static int BoardingDefenseAPResist => Math.Max(GlobalStats.Defaults.BoardingDefenseAPResist, 0);

        static float AtLeast(float value, float least) => value >= least ? value : least;
        static float AtLeastAHit(float damage) => AtLeast(damage, LeastBoardingHit);

        public static void WarnOfBoardingDefenseSettings(GamePlayGlobals settings, string file)
        {
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseShotDamage), settings.BoardingDefenseShotDamage, LeastBoardingHit, file);
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseHitChance), settings.BoardingDefenseHitChance, LeastBoardingDefenseHitChance, file);
            WarnIfOver100(nameof(GamePlayGlobals.BoardingDefenseHitChance), settings.BoardingDefenseHitChance, file);
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseCritChance), settings.BoardingDefenseCritChance, 0f, file);
            WarnIfOver100(nameof(GamePlayGlobals.BoardingDefenseCritChance), settings.BoardingDefenseCritChance, file);
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseHPPerPoint), settings.BoardingDefenseHPPerPoint, LeastBoardingDefenseHPPerPoint, file);
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseArmor), settings.BoardingDefenseArmor, 0f, file);
            WarnIfUnder(nameof(GamePlayGlobals.BoardingDefenseAPResist), settings.BoardingDefenseAPResist, 0f, file);
        }

        static void WarnIfUnder(string knob, float value, float least, string file)
        {
            if (!(value >= least))
                Log.Warning($"{file}: {knob}={value} is under {least}, so {least} is used");
        }

        static void WarnIfOver100(string knob, float value, string file)
        {
            if (value > 100f)
                Log.Warning($"{file}: {knob}={value} is over 100, so 100 is used");
        }

        public float BoardingDefenseShotsPerSecond
            => CurrentMechanicalBoardingDefense * BoardingDefenseShotsPerPoint * (EMPDisabled ? BoardingDefenseEMPFireShare : 1f);

        const float BoardingFlashesPerSecond = 3f;
        const float BoardingFlashScale = 0.12f;
        const int BoardingFlashSparks = 6;

        public float BoardersStrength { get; private set; }
        public float CrewStrength { get; private set; }
        public Empire BoardersEmpire { get; private set; }
        public int BoarderSquads => HostileTroops.Count;

        float BoardingCountTimer;

        internal void UpdateBoardingCount(float dt)
        {
            if (!TroopsAreBoardingShip)
            {
                BoardingCountTimer = 0f;
                return;
            }
            BoardingCountTimer -= dt;
            if (BoardingCountTimer > 0f)
                return;
            BoardingCountTimer = 1f;
            CountBoardingSides();
        }

        internal void CountBoardingSides()
        {
            float boarders = 0f, crew = 0f;
            Empire boardersEmpire = null;
            for (int i = 0; i < HostileTroops.Count; ++i)
            {
                if (HostileTroops[i] is { CanBoard: true } troop)
                {
                    boarders += troop.Strength;
                    boardersEmpire ??= troop.Loyalty;
                }
            }
            for (int i = 0; i < OurTroops.Count; ++i)
                if (OurTroops[i] is { CanBoard: true } troop)
                    crew += troop.Strength;
            BoardersStrength = boarders;
            CrewStrength = crew;
            BoardersEmpire = boardersEmpire;
        }

        void FlashBoardingFight(float dt)
        {
            if (!IsVisibleToPlayer || !Universe.IsShipViewOrCloser || ModuleSlotList.Length == 0)
                return;
            var particles = Universe.Screen.Particles;
            if (!particles.Random.RollDice(BoardingFlashesPerSecond * dt * 100f))
                return;
            Vector3 center = particles.Random.Item(ModuleSlotList).Center3D;
            particles.Flash.AddParticle(center, BoardingFlashScale);
            for (int i = 0; i < BoardingFlashSparks; ++i)
                particles.Sparks.AddParticle(center);
        }

        void UpdateBoardingFight(float dt)
        {
            if (HostileTroops.Count == 0 || LoyaltyTracker.ChangesFrom(Loyalty))
            {
                BoardingDefenseShotsDue = 0f;
                return;
            }

            RandomBase random = Loyalty.Random;
            for (int i = 0; i < HostileTroops.Count; ++i)
                if (HostileTroops[i] is { CanBoard: true, IsDead: false } boarders)
                    SquadFires(boarders, boarding: true, dt, random);
            for (int i = 0; i < OurTroops.Count; ++i)
                if (OurTroops[i] is { CanBoard: true, IsDead: false } crew)
                    SquadFires(crew, boarding: false, dt, random);
            DefensesFire(dt, random);
            HealInBoardingFight(dt);
            RemoveFallenSquads();
            TroopsChanged();
            FlashBoardingFight(dt);

            if (!HasOurBoarders && CurrentMechanicalBoardingDefense <= 0f && FirstSoldier(HostileTroops, out Troop winners, out _))
            {
                KillAllTroops();
                LoyaltyChangeFromBoarding(winners.Loyalty);
            }
        }

        void SquadFires(Troop squad, bool boarding, float dt, RandomBase random)
        {
            for (int u = 0; u < squad.Units.Count; ++u)
            {
                TroopUnit unit = squad.Units[u];
                if (!unit.Alive)
                    continue;
                unit.Moving = false;
                unit.Cooldown = GroundFight.CooledDown(unit.Cooldown, unit.SalvoLeft, dt);
                FireWeapon(squad, unit, squad.UnitWeapon(unit), ref unit.Cooldown, ref unit.SalvoLeft, boarding, random);
                if (unit.MoreWeapons == null)
                    continue;
                unit.EnsureMoreWeaponState();
                for (int s = 1; s < unit.WeaponSlots; ++s)
                {
                    int i = s - 1;
                    unit.MoreCooldowns[i] = GroundFight.CooledDown(unit.MoreCooldowns[i], unit.MoreSalvoLeft[i], dt);
                    FireWeapon(squad, unit, squad.UnitWeapon(unit, s), ref unit.MoreCooldowns[i], ref unit.MoreSalvoLeft[i], boarding, random);
                }
            }
        }

        void FireWeapon(Troop squad, TroopUnit unit, IWeaponTemplate weapon, ref float cooldown, ref int salvoLeft,
                        bool boarding, RandomBase random)
        {
            if (weapon == null || !CanHit(weapon, AtDefenses(boarding)))
                return;

            int shots = GroundFight.ShotsDue(weapon, ref cooldown, ref salvoLeft, out _);
            for (int s = 0; s < shots; ++s)
                for (int p = 0; p < weapon.ProjectileCount; ++p)
                    Shoot(squad, unit, weapon, boarding, random);
        }

        bool AtDefenses(bool boarding) => boarding && CurrentMechanicalBoardingDefense > 0f;

        static bool CanHit(IWeaponTemplate weapon, bool atDefenses)
            => atDefenses ? GroundFight.HitsBuildings(weapon) : GroundFight.Hits(weapon, GroundMount.Infantry);

        void Shoot(Troop squad, TroopUnit unit, IWeaponTemplate weapon, bool boarding, RandomBase random)
        {
            bool atDefenses = AtDefenses(boarding);
            if (!CanHit(weapon, atDefenses))
                return;
            Troop targetSquad = null;
            TroopUnit target = null;
            if (!atDefenses && !PickSoldier(boarding ? OurTroops : HostileTroops, random, out targetSquad, out target))
                return;
            if (!GroundFight.RollShot(random, weapon, squad.Level, GroundFight.ShotChance(weapon, 0f, squad, unit), out bool critical))
                return;

            Empire owner = squad.Loyalty;
            if (atDefenses)
            {
                CurrentMechanicalBoardingDefense = Math.Max(CurrentMechanicalBoardingDefense
                    - DefensePointsLost(weapon, owner, squad.LevelDamageMultiplier, critical), 0f);
                return;
            }

            int armorPiercing = GroundFight.ArmorPiercingOf(weapon, owner);
            float seconds = ShotSeconds(weapon);
            float damage = AtLeastAHit(GroundFight.ShotDamage(weapon, owner, squad.LevelDamageMultiplier, hard: false) * seconds);
            bool pastShield = Troop.ShieldOfPieces(target).Max > 0f && GroundFight.RollsPastShield(random, weapon, owner);
            float rest = pastShield ? damage : targetSquad.SoakWithShield(target, damage);
            float wound = rest > 0f ? AtLeastAHit(ThroughArmor(weapon, rest, targetSquad.ArmorOf(target), targetSquad.ResistOf(target), armorPiercing, critical, seconds)) : 0f;
            if (wound > 0f && targetSquad.DamageUnit(target, wound) && targetSquad.IsDead)
                squad.LevelUp();
        }

        static float ShotSeconds(IWeaponTemplate weapon) => weapon.IsBeam ? weapon.BeamDuration : 1f;

        internal static float DefensePointsLost(IWeaponTemplate weapon, Empire owner, float damageMultiplier, bool critical)
        {
            float seconds = ShotSeconds(weapon);
            float damage = GroundFight.ShotDamage(weapon, owner, damageMultiplier, hard: true) * seconds;
            float dealt = AtLeastAHit(ThroughArmor(weapon, damage, BoardingDefenseArmor, BoardingDefenseAPResist,
                                                   GroundFight.ArmorPiercingOf(weapon, owner), critical, seconds));
            return dealt / BoardingDefenseHPPerPoint;
        }

        static float ThroughArmor(IWeaponTemplate weapon, float damage, float armor, int resist, int armorPiercing, bool critical, float seconds)
            => weapon.IsBeam ? GroundFight.BeamDamageThroughArmor(damage, armor, resist, armorPiercing, critical, seconds)
                             : GroundFight.DamageThroughArmor(damage, armor, resist, armorPiercing, critical);

        void DefensesFire(float dt, RandomBase random)
        {
            float rate = BoardingDefenseShotsPerSecond;
            if (!(rate > 0f))
            {
                BoardingDefenseShotsDue = 0f;
                return;
            }

            BoardingDefenseShotsDue += rate * dt;
            while (BoardingDefenseShotsDue >= 1f)
            {
                BoardingDefenseShotsDue -= 1f;
                if (!PickSoldier(HostileTroops, random, out Troop squad, out TroopUnit target))
                {
                    BoardingDefenseShotsDue = 0f;
                    return;
                }
                if (!random.RollDice(BoardingDefenseHitChance))
                    continue;
                bool critical = random.RollDice(BoardingDefenseCritChance);
                float rest = squad.SoakWithShield(target, BoardingDefenseShotDamage);
                if (rest > 0f)
                    squad.DamageUnit(target, AtLeastAHit(GroundFight.DamageThroughArmor(rest, squad.ArmorOf(target), squad.ResistOf(target), armorPiercing: 0, critical)));
            }
        }

        void HealInBoardingFight(float dt)
        {
            for (int i = 0; i < HostileTroops.Count; ++i)
                if (HostileTroops[i] is { CanBoard: true, IsDead: false } boarders)
                    boarders.HealInFight(dt);
            for (int i = 0; i < OurTroops.Count; ++i)
                if (OurTroops[i] is { CanBoard: true, IsDead: false } crew)
                    crew.HealInFight(dt);

            float heal = HealPerTurn * Troop.HPPerStrength / Math.Max(Universe.P.TurnTimer, 1) * dt;
            while (heal > 0f && MostWoundedCrewSoldier(out TroopUnit soldier, out float missing))
            {
                float given = Math.Min(heal, missing);
                soldier.HP += given;
                heal -= given;
            }
        }

        bool MostWoundedCrewSoldier(out TroopUnit soldier, out float missing)
        {
            soldier = null;
            missing = 0f;
            for (int i = 0; i < OurTroops.Count; ++i)
            {
                if (OurTroops[i] is not { CanBoard: true, Units: { } units } crew)
                    continue;
                float max = crew.UnitMaxHP;
                for (int u = 0; u < units.Count; ++u)
                {
                    TroopUnit unit = units[u];
                    if (unit.Alive && unit.HP < max && (soldier == null || unit.HP < soldier.HP))
                    {
                        soldier = unit;
                        missing = max - unit.HP;
                    }
                }
            }
            return soldier != null;
        }

        static bool PickSoldier(Array<Troop> squads, RandomBase random, out Troop squad, out TroopUnit soldier)
            => random.RollDice(50f) ? FirstSoldier(squads, out squad, out soldier) : LastSoldier(squads, out squad, out soldier);

        static bool FirstSoldier(Array<Troop> squads, out Troop squad, out TroopUnit soldier)
        {
            for (int i = 0; i < squads.Count; ++i)
            {
                if (squads[i] is not { CanBoard: true, Units: { } units } candidate)
                    continue;
                for (int u = 0; u < units.Count; ++u)
                {
                    if (units[u].Alive)
                    {
                        squad = candidate;
                        soldier = units[u];
                        return true;
                    }
                }
            }
            squad = null;
            soldier = null;
            return false;
        }

        static bool LastSoldier(Array<Troop> squads, out Troop squad, out TroopUnit soldier)
        {
            for (int i = squads.Count - 1; i >= 0; --i)
            {
                if (squads[i] is not { CanBoard: true, Units: { } units } candidate)
                    continue;
                for (int u = units.Count - 1; u >= 0; --u)
                {
                    if (units[u].Alive)
                    {
                        squad = candidate;
                        soldier = units[u];
                        return true;
                    }
                }
            }
            squad = null;
            soldier = null;
            return false;
        }

        void RemoveFallenSquads()
        {
            for (int i = HostileTroops.Count - 1; i >= 0; --i)
                if (HostileTroops[i] is { IsDead: true })
                    HostileTroops.RemoveAt(i);
            for (int i = OurTroops.Count - 1; i >= 0; --i)
                if (OurTroops[i] is { IsDead: true })
                    OurTroops.RemoveAt(i);
        }
    }
}
