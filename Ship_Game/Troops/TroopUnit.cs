using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class TroopUnit
    {
        [StarData] public float HP;
        [StarData] public string Equipment;
        [StarData] public string Weapon;
        [StarData] public float X;
        [StarData] public float Y;
        [StarData] public float Cooldown;
        [StarData] public int SalvoLeft;
        [StarData] public TroopUnit Target;
        [StarData] public Building TargetBuilding;
        [StarData] public bool KeepsRange;
        [StarData] public bool HoldsGround; // does not back away from a nearer enemy (4107)
        [StarData] public int Figure;
        [StarData] public float ShieldSpent;
        [StarData] public string[] MoreWeapons;
        [StarData] public float[] MoreCooldowns;
        [StarData] public int[] MoreSalvoLeft;
        [StarData] public TroopUnit[] MoreTargets;
        [StarData] public Building[] MoreTargetBuildings;
        [StarData] public string[] MoreGear;
        [StarData] public float ShieldHitAgo;
        public double ShieldHitAt;
        public bool Moving;
        public Troop Squad;
        public float Incoming;

        public bool Alive => HP > 0f;

        [StarDataDeserialized]
        void OnDeserialized() => ShieldHitAt = -ShieldHitAgo;

        public int WeaponSlots => 1 + (MoreWeapons?.Length ?? 0);

        public string WeaponIn(int slot) => slot == 0 ? Weapon : MoreWeapons[slot - 1];

        public int Pieces => 1 + (MoreGear?.Length ?? 0);

        public string PieceAt(int index) => index == 0 ? Equipment : MoreGear[index - 1];

        public void SetMoreSlots(int weaponSlots, int gearSlots)
        {
            int more = weaponSlots - 1;
            MoreWeapons = more > 0 ? new string[more] : null;
            MoreCooldowns = more > 0 ? new float[more] : null;
            MoreSalvoLeft = more > 0 ? new int[more] : null;
            MoreTargets = more > 0 ? new TroopUnit[more] : null;
            MoreTargetBuildings = more > 0 ? new Building[more] : null;
            MoreGear = gearSlots > 1 ? new string[gearSlots - 1] : null;
        }

        public void ResetMoreWeapons()
        {
            if (MoreWeapons == null)
                return;
            EnsureMoreWeaponState();
            for (int i = 0; i < MoreWeapons.Length; ++i)
            {
                MoreCooldowns[i] = 0f;
                MoreSalvoLeft[i] = 0;
            }
        }

        public void EnsureMoreWeaponState()
        {
            int more = MoreWeapons?.Length ?? 0;
            if (MoreCooldowns?.Length == more && MoreSalvoLeft?.Length == more && MoreTargets?.Length == more
                && MoreTargetBuildings?.Length == more)
                return;
            MoreCooldowns = new float[more];
            MoreSalvoLeft = new int[more];
            MoreTargets = new TroopUnit[more];
            MoreTargetBuildings = new Building[more];
        }

        public void ClearTarget()
        {
            Target = null;
            TargetBuilding = null;
            if (MoreTargets == null)
                return;
            for (int i = 0; i < MoreTargets.Length; ++i)
                MoreTargets[i] = null;
            if (MoreTargetBuildings == null)
                return;
            for (int i = 0; i < MoreTargetBuildings.Length; ++i)
                MoreTargetBuildings[i] = null;
        }
    }
}
