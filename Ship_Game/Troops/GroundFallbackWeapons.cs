using Ship_Game.Gameplay;

namespace Ship_Game
{
    public static class GroundFallbackWeapons
    {
        public const float RangePerOldRange = 40f;
        public const float CritChance = 5f;
        public const int BuildingShotsPerAttack = 5;

        public static string TroopUID(string troopName) => "Troop:" + troopName;
        public static string BuildingUID(string buildingName) => "Building:" + buildingName;

        public static WeaponTemplate ForTroop(Troop t)
        {
            return Create(TroopUID(t.Name), t.Strength / t.SquadSize, t.AttackTimerBase,
                          t.SoftAttack, t.HardAttack, t.Range);
        }

        public static WeaponTemplate ForBuilding(Building b, int slots)
        {
            float fireDelay = Building.AttackTimerBase * slots / (float)BuildingShotsPerAttack;
            return Create(BuildingUID(b.Name), b.Strength / (float)BuildingShotsPerAttack, fireDelay,
                          b.SoftAttack, b.HardAttack, oldRange: 1);
        }

        static WeaponTemplate Create(string uid, float damage, float fireDelay, int softAttack, int hardAttack, int oldRange)
        {
            return new()
            {
                UID = uid,
                Name = uid,
                DamageAmount = damage,
                FireDelay = fireDelay,
                HitChance = (softAttack + hardAttack) * 0.5f,
                CritChance = CritChance,
                BaseRange = RangePerOldRange * oldRange,
                Tag_Ground = true,
            };
        }
    }
}
