using System;
using System.Threading;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public partial class Empire
    {
        public const float DefaultEnemyVehicleArmor = 5f;
        public const int MostBuildingSlotSettings = 5;
        public const float BuildingSwitchTurns = 25f;
        public const string BalancedAutomatic = "@BalancedAutomatic";
        public const string InfantryAutomatic = "@InfantryAutomatic";
        public const string VehicleAutomatic = "@VehicleAutomatic";
        public static readonly string[] AutomaticSettings = { BalancedAutomatic, InfantryAutomatic, VehicleAutomatic };

        [StarData] string[] BuildingSlotSettings = Empty<string>.Array;
        [StarData] string[] PendingBuildingSlotSettings;
        [StarData] float BuildingSwitchStarDate;
        bool EnemiesAtWar;
        ArmorAndResist EnemyVehicleArmor = new(DefaultEnemyVehicleArmor, 0f);

        sealed record AutomaticBuildingPicks(string[] Unlocked, int BonusVersion, int Bodies, bool AtWar, ArmorAndResist Armor,
                                             IWeaponTemplate Strongest, IWeaponTemplate[] Weapons);

        AutomaticBuildingPicks AutomaticBuilding;

        static int SlotSettingsContentId = -1;
        static int SlotSettingsCount = 1;
        static int DefaultWeaponContentId = -1;
        static IWeaponTemplate DefaultWeapon;

        public ArmorAndResist BuildingPickArmor => EnemiesAtWar ? EnemyVehicleArmor : default;

        public float EnemyAirShare => EnemiesAtWar ? EnemyVehicleArmor.AirShare : 0f;

        public static bool FitsBuildings(IWeaponTemplate w)
            => WeaponTemplate.DealsGroundDamage(w) && w.HitChance > 0f && (w.GroundMount & GroundMount.GroundVehicle) != 0;

        public bool CanArmBuildings(IWeaponTemplate w) => w != null && FitsBuildings(w) && IsGroundWeaponAvailableForDesigns(w.UID);

        public Array<IWeaponTemplate> BuildingWeapons()
        {
            var weapons = new Array<IWeaponTemplate>();
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (CanArmBuildings(w))
                    weapons.Add(w);
            }
            weapons.Sort(w => w.GroundCost);
            return weapons;
        }

        public static int BuildingSlotSettingCount()
        {
            if (SlotSettingsContentId != ResourceManager.ContentId)
            {
                int most = 1;
                foreach (Building b in ResourceManager.BuildingsDict.Values)
                    most = Math.Max(most, Building.GroundSlotsOf(b));
                SlotSettingsCount = Math.Min(most, MostBuildingSlotSettings);
                SlotSettingsContentId = ResourceManager.ContentId;
            }
            return SlotSettingsCount;
        }

        internal static void RecountBuildingSlotSettingsForTesting() => SlotSettingsContentId = -1;

        public static string DefaultSlotSetting(int slot)
            => slot == 0 ? BalancedAutomatic : slot % 2 == 1 ? InfantryAutomatic : VehicleAutomatic;

        public static bool IsAutomaticSetting(string setting) => Array.IndexOf(AutomaticSettings, setting) >= 0;

        public bool IsBuildingSettingValid(string setting)
            => IsAutomaticSetting(setting) || CanArmBuildings(ResourceManager.GetGroundWeaponOrNull(setting));

        public string[] CurrentBuildingSlotSettings() => FilledBuildingSettings(BuildingSlotSettings);

        public string[] PendingBuildingSlotSettingsCopy()
        {
            string[] pending = Volatile.Read(ref PendingBuildingSlotSettings);
            return pending != null ? FilledBuildingSettings(pending) : null;
        }

        string[] FilledBuildingSettings(string[] settings)
        {
            var filled = new string[BuildingSlotSettingCount()];
            for (int slot = 0; slot < filled.Length; ++slot)
                filled[slot] = slot < settings.Length && IsBuildingSettingValid(settings[slot]) ? settings[slot] : DefaultSlotSetting(slot);
            return filled;
        }

        public int BuildingSwitchTurnsLeft
        {
            get
            {
                if (Volatile.Read(ref PendingBuildingSlotSettings) == null)
                    return 0;
                return Math.Max(1, (int)Math.Round((BuildingSwitchStarDate - Universe.StarDate) * 10f));
            }
        }

        public int BuildingSwitchTurnsFromNow => Math.Max(1, (int)Math.Ceiling(BuildingSwitchTurns * Universe.ProductionPace));

        public bool CanOrderBuildingSwitch(string[] settings)
        {
            if (settings == null || settings.Length != BuildingSlotSettingCount())
                return false;
            for (int slot = 0; slot < settings.Length; ++slot)
                if (!IsBuildingSettingValid(settings[slot]))
                    return false;
            return true;
        }

        public bool OrderBuildingSwitch(string[] settings)
        {
            if (!CanOrderBuildingSwitch(settings))
                return false;
            if (SameSettings(settings, CurrentBuildingSlotSettings()))
            {
                CancelBuildingSwitch();
                return true;
            }
            BuildingSwitchStarDate = Universe.StarDate + BuildingSwitchTurnsFromNow * 0.1f;
            Volatile.Write(ref PendingBuildingSlotSettings, (string[])settings.Clone());
            return true;
        }

        public void CancelBuildingSwitch() => Volatile.Write(ref PendingBuildingSlotSettings, null);

        public static bool SameSettings(string[] a, string[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; ++i)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        void UpdateBuildingSwitch()
        {
            string[] pending = Volatile.Read(ref PendingBuildingSlotSettings);
            if (pending == null || Universe.StarDate < BuildingSwitchStarDate - 0.05f)
                return;
            if (Interlocked.CompareExchange(ref PendingBuildingSlotSettings, null, pending) == pending)
                BuildingSlotSettings = pending;
        }

        internal void UpdateBuildingSwitchForTesting() => UpdateBuildingSwitch();

        public string BuildingSlotSetting(int slot)
        {
            int count = BuildingSlotSettingCount();
            int index = slot % count;
            string[] settings = BuildingSlotSettings;
            return index < settings.Length && IsBuildingSettingValid(settings[index]) ? settings[index] : DefaultSlotSetting(index);
        }

        public IWeaponTemplate GroundWeaponForSlot(int slot) => slot < 0 ? null : BuildingSettingWeapon(BuildingSlotSetting(slot));

        public IWeaponTemplate BuildingSettingWeapon(string setting)
        {
            int focus = Array.IndexOf(AutomaticSettings, setting);
            if (focus >= 0)
                return AutomaticBuildingWeapon(focus);
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(setting);
            return CanArmBuildings(w) ? w : AutomaticBuildingWeapon(0);
        }

        public IWeaponTemplate AutomaticBuildingWeapon(int focus) => AutomaticBuildingPicksNow().Weapons[focus];

        public IWeaponTemplate ShownBuildingSettingWeapon(string setting) => BuildingSettingWeapon(setting) ?? BuildingsDefaultWeapon();

        public static IWeaponTemplate BuildingsDefaultWeapon()
        {
            if (DefaultWeaponContentId != ResourceManager.ContentId)
            {
                var counts = new Map<string, int>();
                IWeaponTemplate most = null;
                int mostCount = 0;
                foreach (Building b in ResourceManager.BuildingsDict.Values)
                {
                    IWeaponTemplate w = Building.GroundSlotsOf(b) > 0 ? ResourceManager.GetGroundWeaponOrNull(b.DefaultGroundWeapon) : null;
                    if (w == null)
                        continue;
                    counts.TryGetValue(w.UID, out int count);
                    counts[w.UID] = ++count;
                    if (count > mostCount || count == mostCount && string.CompareOrdinal(w.UID, most.UID) < 0)
                    {
                        most = w;
                        mostCount = count;
                    }
                }
                DefaultWeapon = most;
                DefaultWeaponContentId = ResourceManager.ContentId;
            }
            return DefaultWeapon;
        }

        public IWeaponTemplate StrongestGroundWeapon() => AutomaticBuildingPicksNow().Strongest;

        AutomaticBuildingPicks AutomaticBuildingPicksNow()
        {
            string[] unlocked = GroundWeaponsSnapshot;
            int bonusVersion = Volatile.Read(ref GroundWeaponBonusVersion);
            int bodies = UnlockedTroops.Count;
            bool atWar = EnemiesAtWar;
            ArmorAndResist armor = EnemyVehicleArmor;
            AutomaticBuildingPicks current = AutomaticBuilding;
            if (current != null && current.Unlocked == unlocked && current.BonusVersion == bonusVersion
                && current.Bodies == bodies && current.AtWar == atWar && current.Armor == armor)
                return current;

            IWeaponTemplate strongest = BestBuildingWeapon(0.5f, default);
            ArmorAndResist pickArmor = atWar ? armor : default;
            var weapons = new IWeaponTemplate[AutomaticSettings.Length];
            weapons[0] = AllRoundBuildingWeapon(pickArmor) ?? strongest;
            weapons[1] = BestBuildingWeapon(0f, pickArmor) ?? strongest;
            weapons[2] = BestBuildingWeapon(1f, pickArmor) ?? strongest;
            current = new(unlocked, bonusVersion, bodies, atWar, armor, strongest, weapons);
            AutomaticBuilding = current;
            return current;
        }

        IWeaponTemplate BestBuildingWeapon(float vehicleShare, ArmorAndResist armor)
        {
            IWeaponTemplate best = null;
            float bestScore = 0f;
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (w.GroundTarget == GroundTarget.Units || !CanArmBuildings(w))
                    continue;
                float score = (1f - vehicleShare) * BuildingPickDamagePerSecond(w)
                            + vehicleShare * BuildingPickDamagePerSecond(w, armor);
                if (score > bestScore || score == bestScore && best != null && string.CompareOrdinal(w.UID, best.UID) < 0)
                {
                    best = w;
                    bestScore = score;
                }
            }
            return best;
        }

        IWeaponTemplate AllRoundBuildingWeapon(ArmorAndResist armor)
        {
            IWeaponTemplate best = null;
            float bestWeaker = 0f, bestAverage = 0f;
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (w.GroundTarget == GroundTarget.Units || !CanArmBuildings(w))
                    continue;
                float soft = BuildingPickDamagePerSecond(w);
                float hard = BuildingPickDamagePerSecond(w, armor);
                float weaker = Math.Min(soft, hard);
                float average = (soft + hard) / 2f;
                if (best == null || weaker > bestWeaker
                    || weaker == bestWeaker && (average > bestAverage || average == bestAverage && string.CompareOrdinal(w.UID, best.UID) < 0))
                {
                    best = w;
                    bestWeaker = weaker;
                    bestAverage = average;
                }
            }
            return best;
        }

        void SetEnemyVehicles(bool atWar, int vehicles, float vehicleArmor, float vehicleResist, int airborne)
        {
            EnemiesAtWar = atWar;
            EnemyVehicleArmor = vehicles > 0 ? new(vehicleArmor / vehicles, vehicleResist / vehicles, airborne / (float)vehicles)
                                             : new(DefaultEnemyVehicleArmor, 0f);
        }

        internal void SetEnemyVehiclesForTesting(bool atWar, float armor)
        {
            EnemiesAtWar = atWar;
            EnemyVehicleArmor = new(armor, 0f);
        }

        internal void SetBuildingSlotSettingsForTesting(string[] settings) => BuildingSlotSettings = settings;
    }
}
