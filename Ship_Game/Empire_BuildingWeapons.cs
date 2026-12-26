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

        sealed record AutomaticBuildingPicks(object Ratings, IWeaponTemplate[] Weapons);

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

        public static bool SameSettings(string[] a, string[] b) => a.EqualElements(b);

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

        // by each weapon's reference fights as a building's: Balanced takes the one whose weaker side, against soldiers or
        // vehicles, scores highest, Infantry the best against soldiers and Vehicle the best against vehicles, a tie going
        // to the better other side and then to the first by name
        AutomaticBuildingPicks AutomaticBuildingPicksNow()
        {
            GroundRatings ratings = RatingsNow();
            AutomaticBuildingPicks current = AutomaticBuilding;
            if (current != null && current.Ratings == ratings)
                return current;

            var balanced = new BuildingPick();
            var infantry = new BuildingPick();
            var vehicle = new BuildingPick();
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (w.GroundTarget == GroundTarget.Units || !CanArmBuildings(w))
                    continue;
                BuildingWeaponScores(w, ratings, out float soldiers, out float vehicles);
                balanced.Offer(w, Math.Min(soldiers, vehicles), (soldiers + vehicles) / 2f);
                infantry.Offer(w, soldiers, vehicles);
                vehicle.Offer(w, vehicles, soldiers);
            }
            current = new(ratings, new[] { balanced.Weapon, infantry.Weapon, vehicle.Weapon });
            AutomaticBuilding = current;
            return current;
        }

        struct BuildingPick
        {
            public IWeaponTemplate Weapon;
            float First, Second;

            public void Offer(IWeaponTemplate w, float first, float second)
            {
                if (Weapon == null || first > First || first == First
                    && (second > Second || second == Second && string.CompareOrdinal(w.UID, Weapon.UID) < 0))
                {
                    Weapon = w;
                    First = first;
                    Second = second;
                }
            }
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
