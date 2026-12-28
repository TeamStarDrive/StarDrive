using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using SDUtils;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public readonly record struct RatedForce(float VsSoldiers, float VsVehicles, float VsAirborne, float Score = 0f);

    public partial class Empire
    {
        MetDefenses EnemyDefenses = MetDefenses.None;

        sealed record GroundRatingInputs(string[] Unlocked, string[] Gear, int BonusVersion, int Bodies, int Heavy, MetDefenses Met,
                                         float AirShare, float Modifier, int Level, int Content);

        // a squad or building is rated by its reference fight against an enemy of this empire's own tech for each kind of
        // squad, its soldiers, ground vehicles and airborne vehicles, in the empire's strongest loadout for it, with the
        // armor and shields of the enemies it has met at war in their place; each loadout rated once while these hold
        sealed class GroundRatings
        {
            public GroundRatingInputs Inputs;
            public FightSide[] Enemies;
            public Troop[] Squads;
            public float[] Anchors;
            public readonly ConcurrentDictionary<ulong, RatedForce> Rated = new();
        }

        static readonly GroundMount[] ReferenceKinds = { GroundMount.Infantry, GroundMount.GroundVehicle, GroundMount.Airborne };

        GroundRatings Ratings;

        // the share of the enemy vehicles met that fly, to a tenth
        public float RatedAirShare => System.MathF.Round(EnemyAirShare * 10f) / 10f;

        int RebuildingRatings;

        GroundRatings RatingsNow()
        {
            GroundRatings current = Ratings;
            if (current != null && Holds(current.Inputs))
                return current;
            bool claimed = current != null;
            if (claimed && Interlocked.CompareExchange(ref RebuildingRatings, 1, 0) != 0)
                return current;
            try
            {
                var inputs = new GroundRatingInputs(GroundWeaponsSnapshot, GroundGearSnapshot, Volatile.Read(ref GroundWeaponBonusVersion),
                                                    UnlockedTroops.Count, HeavyTeamsWanted, EnemyDefenses, RatedAirShare,
                                                    data.Traits.GroundCombatModifier, data.MinimumTroopLevel, ResourceManager.GroundContentVersion);
                current = BuildRatings(inputs);
                Ratings = current;
                return current;
            }
            finally
            {
                if (claimed)
                    Volatile.Write(ref RebuildingRatings, 0);
            }
        }

        bool Holds(GroundRatingInputs inputs)
            => inputs.Unlocked == GroundWeaponsSnapshot && inputs.Gear == GroundGearSnapshot
            && inputs.BonusVersion == Volatile.Read(ref GroundWeaponBonusVersion) && inputs.Bodies == UnlockedTroops.Count
            && inputs.Heavy == HeavyTeamsWanted && inputs.Met == EnemyDefenses && inputs.AirShare == RatedAirShare
            && inputs.Modifier == data.Traits.GroundCombatModifier && inputs.Level == data.MinimumTroopLevel
            && inputs.Content == ResourceManager.GroundContentVersion;

        // the reference enemies in two rounds: the reference picks' squads, then each of their bodies in the automatic design
        // that rates strongest against those
        GroundRatings BuildRatings(GroundRatingInputs inputs)
        {
            Troop[] set = ReferenceSquadsSetForTesting;
            if (set != null)
            {
                GroundRatings given = NewRatings(inputs);
                for (int k = 0; k < ReferenceKinds.Length; ++k)
                    SetReference(given, k, set[k]);
                return given;
            }
            GroundRatings picks = NewRatings(inputs);
            for (int k = 0; k < ReferenceKinds.Length; ++k)
                SetReference(picks, k, ReferenceSquad(ReferenceKinds[k], inputs.Heavy, inputs.AirShare));
            GroundRatings ratings = NewRatings(inputs);
            for (int k = 0; k < ReferenceKinds.Length; ++k)
            {
                Troop pick = picks.Squads[k];
                if (pick == null)
                    continue;
                Troop body = ResourceManager.GetTroopTemplate(pick.Name);
                TroopDesign best = BuildAutomaticDesign(body, inputs.Heavy, picks);
                Troop squad = pick;
                if (best != null)
                {
                    squad = body.Clone();
                    squad.FillUnits(best);
                    squad.Level = data.MinimumTroopLevel;
                }
                SetReference(ratings, k, squad);
            }
            return ratings;
        }

        static GroundRatings NewRatings(GroundRatingInputs inputs) => new()
        {
            Inputs = inputs, Enemies = new FightSide[ReferenceKinds.Length], Squads = new Troop[ReferenceKinds.Length],
            Anchors = new float[ReferenceKinds.Length],
        };

        void SetReference(GroundRatings ratings, int kind, Troop squad)
        {
            if (squad == null)
                return;
            FightSide side = ReferenceFight.SideOf(squad, this);
            MetDefenses met = ratings.Inputs.Met;
            bool soldiers = ReferenceKinds[kind] == GroundMount.Infantry;
            if (soldiers ? met.Soldiers : met.Vehicles)
            {
                for (int i = 0; i < side.Teams.Length; ++i)
                {
                    FightTeam team = side.Teams[i];
                    team.Armor = soldiers ? met.SoldierArmor : met.VehicleArmor;
                    team.Resist = soldiers ? met.SoldierResist : met.VehicleResist;
                    team.Shield = soldiers ? met.SoldierShield : met.VehicleShield;
                }
            }
            ratings.Enemies[kind] = side;
            ratings.Squads[kind] = squad;
            ratings.Anchors[kind] = squad.FormulaStrengthFor(this);
        }

        internal Troop ReferenceSquadForTesting(GroundMount kind) => RatingsNow().Squads[System.Array.IndexOf(ReferenceKinds, kind)];

        Troop[] ReferenceSquadsSetForTesting;

        // squads that stand in for the empire's reference enemies of each kind, the enemy defenses it has met still worn
        internal void SetReferenceSquadsForTesting(Troop soldiers, Troop vehicles, Troop airborne)
        {
            ReferenceSquadsSetForTesting = new[] { soldiers, vehicles, airborne };
            Ratings = null;
        }

        // the strongest of this empire's bodies of that kind in its reference loadout, or the first such body of any race
        Troop ReferenceSquad(GroundMount kind, int heavy, float airShare)
        {
            Troop best = null;
            float bestStrength = 0f;
            for (int i = 0; i < UnlockedTroops.Count; ++i)
            {
                Troop squad = ReferenceSquadOf(UnlockedTroops[i], kind, heavy, airShare);
                float strength = squad?.FormulaStrengthFor(this) ?? 0f;
                if (squad != null && (best == null || strength > bestStrength
                                      || strength == bestStrength && string.CompareOrdinal(squad.Name, best.Name) < 0))
                {
                    best = squad;
                    bestStrength = strength;
                }
            }
            if (best != null)
                return best;
            IReadOnlyList<string> names = ResourceManager.TroopTypes;
            string own = null, any = null;
            for (int i = 0; i < names.Count; ++i)
            {
                if (!ResourceManager.GetTroopTemplate(names[i], out Troop body) || !FitsReference(body, kind)
                    || !ResourceManager.AnyTechUnlocksTroop(names[i]))
                    continue;
                if (any == null || string.CompareOrdinal(names[i], any) < 0)
                    any = names[i];
                if (OwnTechUnlocksTroop(names[i]) && (own == null || string.CompareOrdinal(names[i], own) < 0))
                    own = names[i];
            }
            string first = own ?? any;
            return first != null ? ReferenceSquadOf(ResourceManager.GetTroopTemplate(first), kind, heavy, airShare) : null;
        }

        bool OwnTechUnlocksTroop(string troop)
        {
            foreach (Technology tech in ResourceManager.TechsList)
                foreach (Technology.UnlockedTroop unlock in tech.TroopsUnlocked)
                    if (unlock.Name == troop && Technology.IsTypeUnlockableBy(unlock.Type, this))
                        return true;
            return false;
        }

        static bool FitsReference(Troop body, GroundMount kind)
            => body.MountKind == kind && !body.IsCreature && ResourceManager.PremadeTroopDesign(body.Name) != null;

        Troop ReferenceSquadOf(Troop body, GroundMount kind, int heavy, float airShare)
        {
            if (!FitsReference(body, kind))
                return null;
            TroopDesign design = BuildReferenceDesign(body, heavy, airShare) ?? ResourceManager.PremadeTroopDesign(body.Name);
            Troop squad = body.Clone();
            squad.FillUnits(design);
            squad.Level = data.MinimumTroopLevel;
            return squad;
        }

        public RatedForce RateSquad(Troop squad) => RateSquad(squad, RatingsNow());

        RatedForce RateSquad(Troop squad, GroundRatings ratings)
        {
            ulong key = squad.LoadoutKey();
            if (ratings.Rated.TryGetValue(key, out RatedForce rated))
                return rated;
            rated = squad.FormulaStrengthFor(this) > 0f
                ? RateSide(ratings, ReferenceFight.SideOf(squad, this), () => squad.FormulaStrengthsFor(this))
                : default;
            ratings.Rated[key] = rated;
            return rated;
        }

        public RatedForce RateBuilding(Building b, int planetLevel)
        {
            GroundRatings ratings = RatingsNow();
            ulong key = b.LoadoutKey(this, planetLevel);
            if (ratings.Rated.TryGetValue(key, out RatedForce rated))
                return rated;
            float formula = b.FormulaGroundStrength(this, planetLevel, fullHealth: true);
            rated = RateSide(ratings, ReferenceFight.SideOf(b, this, planetLevel), () => new RatedForce(formula, formula, formula));
            ratings.Rated[key] = rated;
            return rated;
        }

        sealed record BuildingStats(int ContentId, float HP, float Armor, float Resist);

        static BuildingStats ReferenceBuildingStats;

        // the median health, armor and AP resist of the game's armed combat buildings
        static BuildingStats ReferenceBuilding()
        {
            BuildingStats stats = ReferenceBuildingStats;
            if (stats != null && stats.ContentId == ResourceManager.ContentId)
                return stats;
            var hp = new Array<float>();
            var armor = new Array<float>();
            var resist = new Array<float>();
            foreach (Building b in ResourceManager.BuildingsDict.Values)
            {
                if (Building.GroundSlotsOf(b) <= 0)
                    continue;
                hp.Add(b.GroundHP);
                armor.Add(b.GroundArmor);
                resist.Add(b.APResist);
            }
            stats = hp.Count > 0 ? new BuildingStats(ResourceManager.ContentId, Median(hp), Median(armor), Median(resist))
                                 : new BuildingStats(ResourceManager.ContentId, Troop.ReferenceSquadHP, 0f, 0f);
            ReferenceBuildingStats = stats;
            return stats;
        }

        static float Median(Array<float> values)
        {
            values.Sort(v => v);
            return values[values.Count / 2];
        }

        // a building of the reference building's health and armor, armed with the weapon alone, in its reference fights:
        // its score against soldiers, and against vehicles with the flying ones weighed by their share
        void BuildingWeaponScores(IWeaponTemplate weapon, GroundRatings ratings, out float vsSoldiers, out float vsVehicles)
        {
            BuildingStats stats = ReferenceBuilding();
            var team = new FightTeam
            {
                Units = 1, UnitHP = stats.HP, Armor = stats.Armor, Resist = stats.Resist, Weapons = new[] { weapon },
                Kind = GroundMount.GroundVehicle, Building = true,
            };
            var side = new FightSide { Teams = new[] { team }, Data = data, Owner = this };
            ReferenceFight.Prepare(side);
            vsSoldiers = ScoreAgainst(side, ratings, 0);
            float vehicles = ScoreAgainst(side, ratings, 1);
            float air = ratings.Inputs.AirShare;
            vsVehicles = air > 0f ? (1f - air) * vehicles + air * ScoreAgainst(side, ratings, 2) : vehicles;
        }

        static float ScoreAgainst(FightSide side, GroundRatings ratings, int kind)
        {
            FightSide enemy = ratings.Enemies[kind];
            if (enemy == null)
                return 0f;
            ReferenceFight.Ratio(side, enemy.Copy(), out float score);
            return score;
        }

        static RatedForce RateSide(GroundRatings ratings, FightSide side, System.Func<RatedForce> formula)
        {
            var values = new float[ReferenceKinds.Length];
            var scores = new float[ReferenceKinds.Length];
            RatedForce fallback = default;
            bool fellBack = false;
            for (int k = 0; k < ReferenceKinds.Length; ++k)
            {
                FightSide enemy = ratings.Enemies[k];
                if (k == 2 && !(ratings.Inputs.AirShare > 0f))
                {
                    values[k] = values[1];
                    scores[k] = scores[1];
                    continue;
                }
                if (enemy == null)
                {
                    if (!fellBack)
                    {
                        fallback = formula();
                        fellBack = true;
                    }
                    values[k] = k == 0 ? fallback.VsSoldiers : k == 1 ? fallback.VsVehicles : values[1];
                    continue;
                }
                values[k] = ratings.Anchors[k] * ReferenceFight.Ratio(side, enemy.Copy(), out scores[k]);
            }
            float air = ratings.Inputs.AirShare;
            return new RatedForce(values[0], values[1], values[2], (scores[0] + (1f - air) * scores[1] + air * scores[2]) / 2f);
        }

        public float StrengthOf(in RatedForce rated) => StrengthOf(rated, RatingsNow());

        static float StrengthOf(in RatedForce rated, GroundRatings ratings)
        {
            float air = ratings.Inputs.AirShare;
            return (rated.VsSoldiers + (1f - air) * rated.VsVehicles + air * rated.VsAirborne) / 2f;
        }

        public float VehicleStrengthOf(in RatedForce rated)
        {
            float air = RatingsNow().Inputs.AirShare;
            return (1f - air) * rated.VsVehicles + air * rated.VsAirborne;
        }

        public float RatedStrength(Troop squad) => StrengthOf(RateSquad(squad));
    }
}
