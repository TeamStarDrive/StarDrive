using System.Collections.Generic;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public partial class Empire
    {
        public const float ShortGroundRange = 40f;
        public const int MaxHeavyTeams = 1;
        public const int GroundForcesRemembered = 30;

        int HeavyTeamsWanted = 1;
        [StarData] Array<EnemyGroundForcesMet> GroundForcesMet = new();
        [StarData] public Array<string> ObsoletePremadeTroopDesigns = new();

        sealed record AutomaticTroopDesigns(string[] Unlocked, string[] Gear, int BonusVersion, int HeavyTeams, int Bodies, float AirShare,
                                            Map<string, TroopDesign> Designs, Map<string, TroopDesign> Chosen);

        AutomaticTroopDesigns Automatic;

        public int HeavyTeams => HeavyTeamsWanted;

        public static int HeavyTeamsFor(bool atWar, int armored, int all)
        {
            if (!atWar || all <= 0)
                return 1;
            float share = armored / (float)all;
            return share < 0.1f ? 0 : MaxHeavyTeams;
        }

        public void UpdateHeavyTeams()
        {
            if (IsFaction)
                return;
            bool atWar = false;
            int armored = 0, all = 0, vehicles = 0, airborne = 0;
            float vehicleArmor = 0f;
            float vehicleResist = 0f;
            IReadOnlyList<Empire> empires = Universe.Empires;
            lock (GroundForcesMet)
            {
                for (int i = 0; i < empires.Count; ++i)
                {
                    Empire enemy = empires[i];
                    if (enemy == this || enemy.IsFaction || !IsAtWarWith(enemy))
                        continue;
                    atWar = true;
                    EnemyGroundForcesMet memory = GroundForcesMetBy(enemy);
                    for (int m = 0; memory != null && m < memory.Met.Count; ++m)
                    {
                        GroundForceMet met = memory.Met[m];
                        ++all;
                        if (met.Kind == MetGroundForce.Soldiers)
                            continue;
                        ++armored;
                        if (met.Kind == MetGroundForce.Vehicles)
                        {
                            ++vehicles;
                            vehicleArmor += met.Armor;
                            vehicleResist += met.Resist;
                            if (met.Airborne)
                                ++airborne;
                        }
                    }
                }
            }
            HeavyTeamsWanted = HeavyTeamsFor(atWar, armored, all);
            SetEnemyVehicles(atWar, vehicles, vehicleArmor, vehicleResist, airborne);
        }

        EnemyGroundForcesMet GroundForcesMetBy(Empire enemy)
        {
            for (int i = 0; i < GroundForcesMet.Count; ++i)
                if (GroundForcesMet[i].Enemy == enemy)
                    return GroundForcesMet[i];
            return null;
        }

        public void NoteGroundForceMet(Empire enemy, MetGroundForce kind, float armor, float resist, bool airborne = false)
        {
            if (IsFaction || enemy == null || enemy == this || enemy.IsFaction)
                return;
            lock (GroundForcesMet)
            {
                EnemyGroundForcesMet memory = GroundForcesMetBy(enemy);
                if (memory == null)
                {
                    memory = new EnemyGroundForcesMet { Enemy = enemy };
                    GroundForcesMet.Add(memory);
                }
                if (memory.Met.Count >= GroundForcesRemembered)
                    memory.Met.RemoveAt(0);
                memory.Met.Add(new GroundForceMet { Kind = kind, Armor = armor, Resist = resist, Airborne = airborne });
            }
        }

        internal GroundForceMet[] GroundForcesMetForTesting(Empire enemy)
        {
            lock (GroundForcesMet)
                return GroundForcesMetBy(enemy)?.Met.ToArray() ?? Empty<GroundForceMet>.Array;
        }

        internal void SetHeavyTeamsForTesting(int teams) => HeavyTeamsWanted = teams;

        public TroopDesign TroopDesignFor(string body)
        {
            if (body == null)
                return null;
            if (isPlayer)
            {
                foreach (TroopDesign design in ResourceManager.TroopDesigns)
                    if (design.IsPlayerDesign && design.IsDefault && !design.Obsolete && design.Troop == body && CanBuildTroopDesign(design))
                        return design;
                return AutomaticTroopDesign(body);
            }
            return AITroopDesign(body);
        }

        public TroopDesign QueuedTroopDesign(string body, string designName)
        {
            if (!isPlayer)
                return AITroopDesign(body);
            if (designName != null && ResourceManager.GetTroopDesign(designName, out TroopDesign named)
                && named.Troop == body && CanBuildTroopDesign(named))
                return named;
            return AutomaticTroopDesign(body);
        }

        public void RepriceQueuedTroopDesign(string designName)
        {
            for (int i = 0; i < OwnedPlanets.Count; ++i)
                OwnedPlanets[i].Construction.RepriceTroopDesign(designName);
        }

        public string PlanetsBuildingTroopDesign(string designName)
        {
            string planets = "";
            for (int i = 0; i < OwnedPlanets.Count; ++i)
                if (OwnedPlanets[i].Construction.BuildsTroopDesign(designName))
                    planets = planets.IsEmpty() ? OwnedPlanets[i].Name : $"{planets}, {OwnedPlanets[i].Name}";
            return planets;
        }

        public bool IsObsolete(TroopDesign design)
            => design.IsPlayerDesign ? design.Obsolete
             : (design.IsPremade || design.IsAIDesign) && ObsoletePremadeTroopDesigns.Contains(design.Name);

        public bool CanMarkObsolete(TroopDesign design)
            => design.IsPlayerDesign || design.IsAIDesign || design.IsPremade && design != AutomaticTroopDesign(design.Troop);

        public void SetObsolete(TroopDesign design, bool obsolete)
        {
            if (!CanMarkObsolete(design))
                return;
            if (design.IsPlayerDesign)
            {
                ResourceManager.SetTroopDesignObsolete(design, obsolete);
                return;
            }
            var marks = new Array<string>(ObsoletePremadeTroopDesigns);
            if (obsolete)
                marks.AddUnique(design.Name);
            else
                marks.Remove(design.Name);
            ObsoletePremadeTroopDesigns = marks;
        }

        public Array<TroopDesign> BuildListTroopDesigns(string body, bool withObsolete)
        {
            var designs = new Array<TroopDesign>();
            TroopDesign fallback = AutomaticTroopDesign(body);
            if (fallback == null || !WeCanBuildTroop(body))
                return designs;
            designs.Add(fallback);

            TroopDesign byDefault = TroopDesignFor(body);
            if (byDefault.IsPlayerDesign)
                designs.Add(byDefault);

            TroopDesign premade = ResourceManager.PremadeTroopDesign(body);
            if (premade != null && premade != fallback && (withObsolete || !IsObsolete(premade)))
                designs.Add(premade);

            var ready = new Array<TroopDesign>();
            foreach (TroopDesign design in ResourceManager.TroopDesigns)
                if (design.IsAIDesign && design.Troop == body && (withObsolete || !IsObsolete(design)) && IsTroopDesignUnlocked(design))
                    ready.Add(design);
            ready.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            designs.AddRange(ready);

            if (isPlayer)
            {
                var own = new Array<TroopDesign>();
                foreach (TroopDesign design in ResourceManager.TroopDesigns)
                    if (design.IsPlayerDesign && design != byDefault && design.Troop == body
                        && (withObsolete || !design.Obsolete) && IsTroopDesignUnlocked(design))
                        own.Add(design);
                own.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                designs.AddRange(own);
            }
            return designs;
        }

        public float TroopCostModifier => (1 + DifficultyModifiers.TroopCostMod) * Universe.ProductionPace;

        public float TroopDesignActualCost(TroopDesign design) => ResourceManager.TroopDesignCost(design) * TroopCostModifier;

        public float TroopBuildCost(Troop body) => TroopDesignFor(body.Name) is { } design ? TroopDesignActualCost(design) : body.ActualCost(this);

        public bool CanWear(Troop body, GroundGear piece)
            => piece != null && piece.Fits(body) && IsGroundGearUnlocked(piece.UID);

        public bool CanArm(Troop body, IWeaponTemplate w)
            => WeaponTemplate.DealsGroundDamage(w) && w.HitChance > 0f
               && ResourceManager.GroundWeaponFits(body, w) && IsGroundWeaponAvailableForDesigns(w.UID);

        public TroopDesign AutomaticTroopDesign(string body)
        {
            if (body == null)
                return null;
            AutomaticTroopDesigns automatic = AutomaticDesigns();
            if (!automatic.Designs.TryGetValue(body, out TroopDesign design))
                design = ResourceManager.PremadeTroopDesign(body);
            return design;
        }

        public TroopDesign AITroopDesign(string body)
        {
            if (body == null)
                return null;
            if (IsFaction && ResourceManager.PremadeTroopDesign(body) is { } premade)
                return premade;
            return AutomaticDesigns().Chosen.TryGetValue(body, out TroopDesign design) ? design : AutomaticTroopDesign(body);
        }

        AutomaticTroopDesigns AutomaticDesigns()
        {
            string[] unlocked = GroundWeaponsSnapshot;
            string[] gear = GroundGearSnapshot;
            int bonusVersion = System.Threading.Volatile.Read(ref GroundWeaponBonusVersion);
            int heavy = HeavyTeamsWanted;
            int bodies = UnlockedTroops.Count;
            float airShare = EnemyAirShare;
            AutomaticTroopDesigns current = Automatic;
            if (current != null && current.Unlocked == unlocked && current.Gear == gear && current.BonusVersion == bonusVersion
                && current.HeavyTeams == heavy && current.Bodies == bodies && current.AirShare == airShare)
                return current;

            var designs = new Map<string, TroopDesign>();
            var chosen = new Map<string, TroopDesign>();
            for (int i = 0; i < bodies; ++i)
            {
                Troop body = UnlockedTroops[i];
                TroopDesign design = BuildAutomaticDesign(body, heavy, airShare);
                if (design != null)
                    designs[body.Name] = design;
                TroopDesign premade = BestAIDesign(body, out float premadeStrength);
                if (premade != null)
                {
                    TroopDesign automatic = design ?? ResourceManager.PremadeTroopDesign(body.Name);
                    bool outdated = automatic != null && FreshStrength(body, automatic) >= premadeStrength * AutomaticRefitGain;
                    chosen[body.Name] = outdated ? automatic : premade;
                }
            }
            current = new AutomaticTroopDesigns(unlocked, gear, bonusVersion, heavy, bodies, airShare, designs, chosen);
            Automatic = current;
            return current;
        }

        TroopDesign BestAIDesign(Troop body, out float bestStrength)
        {
            TroopDesign best = null;
            bestStrength = 0f;
            foreach (TroopDesign design in ResourceManager.TroopDesigns)
            {
                if (!design.IsAIDesign || design.Troop != body.Name || !CanBuildTroopDesign(design))
                    continue;
                float strength = FreshStrength(body, design);
                if (best == null || strength > bestStrength || strength == bestStrength && string.CompareOrdinal(design.Name, best.Name) < 0)
                {
                    best = design;
                    bestStrength = strength;
                }
            }
            return best;
        }

        float FreshStrength(Troop body, TroopDesign design)
        {
            Troop squad = body.Clone();
            squad.FillUnits(design);
            squad.Level = data.MinimumTroopLevel;
            return squad.StrengthFor(this, new ArmorAndResist(0f, 0f, EnemyAirShare));
        }

        TroopDesign BuildAutomaticDesign(Troop body, int heavyTeams, float airShare)
        {
            TroopDesign premade = ResourceManager.PremadeTroopDesign(body.Name);
            if (premade == null || premade.IsCreature)
                return null;

            IWeaponTemplate main = BestGroundWeapon(body, body.IsVehicle ? null : GroundTarget.Units, body.UnitSpeed, airShare);
            if (main == null)
                return null;
            IWeaponTemplate heavy = body.IsVehicle || heavyTeams <= 0 ? null : BestGroundWeapon(body, GroundTarget.Buildings, body.UnitSpeed, airShare);
            int figures = body.Figures;
            int heavyCount = heavy == null ? 0 : System.Math.Min(heavyTeams, figures - 1);

            var weapons = new string[figures];
            for (int f = 0; f < figures; ++f)
                weapons[f] = f < figures - heavyCount ? main.UID : heavy.UID;

            float speed = body.UnitSpeed + (heavyCount > 0 ? System.Math.Min(SpeedOn(body, main), SpeedOn(body, heavy)) : SpeedOn(body, main));
            string[][] moreWeapons = MoreWeaponsFor(body, main, airShare, ref speed);
            var worn = new Array<GroundGear>();
            for (int s = 0; s < body.GearSlotCount; ++s)
            {
                GroundGear next = BestPiece(body, worn, speed, main);
                if (next == null)
                    break;
                worn.Add(next);
                speed += SpeedOn(body, next);
            }
            var moreGear = new string[System.Math.Max(worn.Count - 1, 0)];
            for (int i = 1; i < worn.Count; ++i)
                moreGear[i - 1] = worn[i].UID;
            return new TroopDesign
            {
                Name = string.Format(Localizer.Token(GameText.TroopBestLoadout), body.Name),
                Troop = body.Name,
                Weapons = weapons,
                Gear = worn.Count > 0 ? new[] { worn[0].UID } : Empty<string>.Array,
                MoreWeapons = moreWeapons,
                MoreGear = moreGear.Length > 0 ? new[] { moreGear } : Empty<string[]>.Array,
                IsAutomatic = true,
            };
        }

        static bool Stops(Troop body, float speed) => body.UnitSpeed > 0f && !(speed > 0f);

        static float SpeedOn(Troop body, IWeaponTemplate w) => WeaponTemplate.GroundSpeedOn(w, body.IsAirborne);

        static float SpeedOn(Troop body, GroundGear piece) => piece.SpeedOn(body.IsAirborne);

        string[][] MoreWeaponsFor(Troop body, IWeaponTemplate main, float airShare, ref float speed)
        {
            int slots = body.WeaponSlotCount;
            if (slots <= 1)
                return Empty<string[]>.Array;
            GroundTarget otherKind = main.GroundTarget == GroundTarget.Buildings ? GroundTarget.Units : GroundTarget.Buildings;
            IWeaponTemplate other = BestGroundWeapon(body, otherKind, speed, airShare, main);
            if (other == null || !(GroundFight.AimFactor(other, main, keepsRange: false, System.Math.Max(speed + SpeedOn(body, other), 0f),
                                                       data.MinimumTroopLevel, false) > 0f))
                other = main;
            var carried = new Array<IWeaponTemplate> { main };
            var more = new Array<string>();
            for (int s = 1; s < slots; ++s)
            {
                IWeaponTemplate next = s % 2 == 1 ? other : main;
                if (!AddsStrength(body, main, carried, next, speed, airShare))
                    next = next == main ? other : main;
                if (!AddsStrength(body, main, carried, next, speed, airShare))
                    break;
                carried.Add(next);
                speed += SpeedOn(body, next);
                more.Add(next.UID);
            }
            return more.Count > 0 ? new[] { more.ToArray() } : Empty<string[]>.Array;
        }

        bool AddsStrength(Troop body, IWeaponTemplate main, Array<IWeaponTemplate> carried, IWeaponTemplate next, float speed,
                          float airShare)
        {
            float after = speed + SpeedOn(body, next);
            return !Stops(body, after) && LandedDps(body, main, carried, next, after, airShare) > LandedDps(body, main, carried, null, speed, airShare);
        }

        float LandedDps(Troop body, IWeaponTemplate main, Array<IWeaponTemplate> weapons, IWeaponTemplate extra, float speed, float airShare)
        {
            float landed = extra != null ? LandedDpsOf(body, extra, main, speed, airShare) : 0f;
            for (int i = 0; i < weapons.Count; ++i)
                landed += LandedDpsOf(body, weapons[i], main, speed, airShare);
            return landed;
        }

        float LandedDpsOf(Troop body, IWeaponTemplate weapon, IWeaponTemplate main, float speed, float airShare)
            => DamagePerSecondAimedAt(body, weapon, null, airShare)
             * GroundFight.AimFactor(weapon, main, keepsRange: false, System.Math.Max(speed, 0f), data.MinimumTroopLevel, false);

        public static float EffectiveHPWith(Troop body, GroundGear piece) => EffectiveHPWith(body, null, piece);

        public static float EffectiveHPWith(Troop body, Array<GroundGear> worn, GroundGear piece)
        {
            float armor = body.UnitArmor + (piece?.Armor ?? 0f);
            float heal = piece?.HealPerSecond ?? 0f;
            float shield = piece?.ShieldPowerMax ?? 0f;
            if (worn != null)
            {
                for (int i = 0; i < worn.Count; ++i)
                {
                    armor += worn[i].Armor;
                    heal += worn[i].HealPerSecond;
                    shield += worn[i].ShieldPowerMax;
                }
            }
            float hp = body.UnitHP + heal * Troop.ReferenceHealTime;
            return hp * Troop.ReferenceShot(body.IsVehicle) / Troop.ReferenceShotThroughArmor(armor, body.IsVehicle) + shield;
        }

        static bool WearsGroupOf(Array<GroundGear> worn, GroundGear piece)
        {
            for (int i = 0; i < worn.Count; ++i)
                if (worn[i].SameGroup(piece))
                    return true;
            return false;
        }

        GroundGear BestPiece(Troop body, Array<GroundGear> worn, float speed, IWeaponTemplate main)
        {
            GroundGear best = null;
            float bestRating = EffectiveHPWith(body, worn, null) * Troop.Evasion(System.Math.Max(speed, 0f)) * AimWith(main, speed, worn, null);
            foreach (GroundGear piece in ResourceManager.AllGroundGear)
            {
                if (!CanWear(body, piece) || worn.ContainsRef(piece) || WearsGroupOf(worn, piece) || Stops(body, speed + SpeedOn(body, piece)))
                    continue;
                float after = speed + SpeedOn(body, piece);
                float rating = EffectiveHPWith(body, worn, piece) * Troop.Evasion(System.Math.Max(after, 0f)) * AimWith(main, after, worn, piece);
                if (rating > bestRating
                    || best != null && rating == bestRating && (SpeedOn(body, piece) > SpeedOn(body, best)
                                        || SpeedOn(body, piece) == SpeedOn(body, best) && (piece.GroundCost < best.GroundCost
                                                                                     || piece.GroundCost == best.GroundCost
                                                                                        && string.CompareOrdinal(piece.UID, best.UID) < 0)))
                {
                    best = piece;
                    bestRating = rating;
                }
            }
            return best;
        }

        float AimWith(IWeaponTemplate weapon, float speed, Array<GroundGear> worn, GroundGear piece)
        {
            var aim = new Troop.AimStats();
            for (int i = 0; i < worn.Count; ++i)
                aim.Add(worn[i]);
            if (piece != null)
                aim.Add(piece);
            return (GroundFight.HitChanceFactor(weapon, aim.HitChanceBonus, GroundFight.ReferenceSoldierSpeed)
                  + GroundFight.HitChanceFactor(weapon, aim.HitChanceBonus, GroundFight.ReferenceVehicleSpeed)) / 2f
                 * GroundFight.AimFactor(weapon, weapon, keepsRange: false, System.Math.Max(speed, 0f), data.MinimumTroopLevel, aim.Stabilized);
        }

        IWeaponTemplate BestGroundWeapon(Troop body, GroundTarget? aim, float speed, float airShare, IWeaponTemplate lead = null)
        {
            IWeaponTemplate bestLong = null, bestShort = null;
            float longDps = 0f, shortDps = 0f;
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (!CanArm(body, w) || Stops(body, speed + SpeedOn(body, w)))
                    continue;
                if (aim != null && w.GroundTarget != aim && w.GroundTarget != GroundTarget.Any)
                    continue;

                float dps = DamagePerSecondAimedAt(body, w, aim, airShare)
                          * GroundFight.AimFactor(w, lead ?? w, keepsRange: false, System.Math.Max(speed + SpeedOn(body, w), 0f), data.MinimumTroopLevel, false);
                if (!(dps > 0f))
                    continue;
                if (w.GroundMaxRange < ShortGroundRange)
                    KeepStronger(ref bestShort, ref shortDps, w, dps);
                else
                    KeepStronger(ref bestLong, ref longDps, w, dps);
            }
            return bestLong ?? bestShort;
        }

        float DamagePerSecondAimedAt(Troop body, IWeaponTemplate w, GroundTarget? aim, float airShare)
        {
            float soft = aim == GroundTarget.Buildings ? 0f
                       : WeaponTemplate.GroundDamagePerSecondWithTechs(w, data, hard: false) * GroundFight.SoldierHitShare(w)
                       * GroundFight.HitChanceFactor(w, 0f, GroundFight.ReferenceSoldierSpeed);
            float hard = aim == GroundTarget.Units ? 0f
                       : WeaponTemplate.GroundDamagePerSecondWithTechs(w, data, hard: true)
                       * (aim == GroundTarget.Buildings && !GroundFight.HitsBuildings(w) ? 0f : GroundFight.VehicleHitShare(w, body.IsAirborne, airShare)) * GroundFight.HitChanceFactor(w, 0f, GroundFight.ReferenceVehicleSpeed);
            return aim == null ? (soft + hard) / 2f : soft + hard;
        }

        static void KeepStronger(ref IWeaponTemplate best, ref float bestDps, IWeaponTemplate w, float dps)
        {
            if (best == null || dps > bestDps || dps == bestDps && string.CompareOrdinal(w.UID, best.UID) < 0)
            {
                best = w;
                bestDps = dps;
            }
        }
    }
}
