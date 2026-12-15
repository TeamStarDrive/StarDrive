using System;
using System.Threading;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;

namespace Ship_Game
{
    public partial class Empire
    {
        public const float DefaultEnemyVehicleArmor = 0.75f;
        public const int MixedBuildingSlots = 3;

        [StarData] string[] BuildingWeaponPicks = Empty<string>.Array;
        [StarData(DefaultValue = -1f)] float EnemyVehicleShare = -1f;
        [StarData(DefaultValue = DefaultEnemyVehicleArmor)] float EnemyVehicleArmor = DefaultEnemyVehicleArmor;

        sealed record AutomaticBuildingPicks(string[] Unlocked, int BonusVersion, int Bodies, float Share, float Armor,
                                             IWeaponTemplate Strongest, IWeaponTemplate[] Weapons);

        AutomaticBuildingPicks AutomaticBuilding;

        public float VehicleShareOfEnemies => EnemyVehicleShare;
        public float VehicleArmorOfEnemies => EnemyVehicleArmor;

        public static bool FitsBuildings(IWeaponTemplate w)
            => w.DamageAmount > 0f && w.HitChance > 0f && w.GroundMount is GroundMount.Vehicle or GroundMount.Both;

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

        public string[] BuildingWeaponPicksCopy() => (string[])BuildingWeaponPicks.Clone();

        public void SetBuildingWeaponPicks(string[] picks)
        {
            var kept = new string[picks.Length];
            int count = 0;
            for (int i = 0; i < picks.Length; ++i)
            {
                if (CanArmBuildings(ResourceManager.GetGroundWeaponOrNull(picks[i])))
                {
                    kept[i] = picks[i];
                    count = i + 1;
                }
            }
            Array.Resize(ref kept, count);
            BuildingWeaponPicks = kept;
        }

        public IWeaponTemplate PickedBuildingWeapon(int slot)
        {
            string[] picks = BuildingWeaponPicks;
            if (slot < 0 || slot >= picks.Length)
                return null;
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(picks[slot]);
            return CanArmBuildings(w) ? w : null;
        }

        public IWeaponTemplate GroundWeaponForSlot(int slot) => PickedBuildingWeapon(slot) ?? AutomaticBuildingWeapon(slot);

        public IWeaponTemplate AutomaticBuildingWeapon(int slot)
        {
            if (slot < 0)
                return null;
            IWeaponTemplate[] weapons = AutomaticBuildingPicksNow().Weapons;
            return weapons[slot < weapons.Length ? slot : 0];
        }

        public IWeaponTemplate StrongestGroundWeapon() => AutomaticBuildingPicksNow().Strongest;

        AutomaticBuildingPicks AutomaticBuildingPicksNow()
        {
            string[] unlocked = GroundWeaponsSnapshot;
            int bonusVersion = Volatile.Read(ref GroundWeaponBonusVersion);
            int bodies = UnlockedTroops.Count;
            float share = EnemyVehicleShare;
            float armor = EnemyVehicleArmor;
            AutomaticBuildingPicks current = AutomaticBuilding;
            if (current != null && current.Unlocked == unlocked && current.BonusVersion == bonusVersion
                && current.Bodies == bodies && current.Share == share && current.Armor == armor)
                return current;

            IWeaponTemplate strongest = BestBuildingWeapon(0f, 0f);
            var weapons = new IWeaponTemplate[MixedBuildingSlots];
            if (share < 0f)
            {
                for (int i = 0; i < weapons.Length; ++i)
                    weapons[i] = strongest;
            }
            else
            {
                weapons[0] = BestBuildingWeapon(share, armor) ?? strongest;
                weapons[1] = BestBuildingWeapon(0f, armor) ?? strongest;
                weapons[2] = BestBuildingWeapon(1f, armor) ?? strongest;
            }
            current = new(unlocked, bonusVersion, bodies, share, armor, strongest, weapons);
            AutomaticBuilding = current;
            return current;
        }

        IWeaponTemplate BestBuildingWeapon(float vehicleShare, float armor)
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

        void SetEnemySquads(bool atWar, int squads, int vehicles, float vehicleArmor)
        {
            EnemyVehicleShare = !atWar ? -1f : squads > 0 ? vehicles / (float)squads : 0f;
            EnemyVehicleArmor = vehicles > 0 ? vehicleArmor / vehicles : DefaultEnemyVehicleArmor;
        }

        internal void SetEnemySquadsForTesting(float share, float armor)
        {
            EnemyVehicleShare = share;
            EnemyVehicleArmor = armor;
        }
    }
}
