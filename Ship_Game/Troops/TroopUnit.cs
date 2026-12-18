using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class TroopUnit
    {
        [StarData] public float HP;
        [StarData] public string Armor;
        [StarData] public string Equipment;
        [StarData] public string Weapon;
        [StarData] public float X;
        [StarData] public float Y;
        [StarData] public float Cooldown;
        [StarData] public int SalvoLeft;
        [StarData] public TroopUnit Target;
        [StarData] public bool TargetsBuilding;
        [StarData] public bool KeepsRange;
        [StarData] public int Figure;
        [StarData] public float ShieldSpent;
        [StarData] public string[] MoreWeapons;
        [StarData] public float[] MoreCooldowns;
        [StarData] public int[] MoreSalvoLeft;
        [StarData] public TroopUnit[] MoreTargets;
        [StarData] public bool[] MoreTargetsBuilding;
        [StarData] public string[] MoreGear;
        [StarData] public float ShieldHitAgo;
        public double ShieldHitAt;
        public int ShotsFired;
        public bool Moving;

        public bool Alive => HP > 0f;

        [StarDataDeserialized]
        void OnDeserialized() => ShieldHitAt = -ShieldHitAgo;

        public int WeaponSlots => 1 + (MoreWeapons?.Length ?? 0);

        public string WeaponIn(int slot) => slot == 0 ? Weapon : MoreWeapons[slot - 1];

        public int Pieces => 2 + (MoreGear?.Length ?? 0);

        public string PieceAt(int index) => index == 0 ? Armor : index == 1 ? Equipment : MoreGear[index - 2];

        public void SetMoreSlots(int weaponSlots, int gearSlots)
        {
            int more = weaponSlots - 1;
            MoreWeapons = more > 0 ? new string[more] : null;
            MoreCooldowns = more > 0 ? new float[more] : null;
            MoreSalvoLeft = more > 0 ? new int[more] : null;
            MoreTargets = more > 0 ? new TroopUnit[more] : null;
            MoreTargetsBuilding = more > 0 ? new bool[more] : null;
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
                && MoreTargetsBuilding?.Length == more)
                return;
            MoreCooldowns = new float[more];
            MoreSalvoLeft = new int[more];
            MoreTargets = new TroopUnit[more];
            MoreTargetsBuilding = new bool[more];
        }

        public void ClearTarget()
        {
            Target = null;
            TargetsBuilding = false;
            if (MoreTargets == null)
                return;
            for (int i = 0; i < MoreTargets.Length; ++i)
                MoreTargets[i] = null;
            if (MoreTargetsBuilding == null)
                return;
            for (int i = 0; i < MoreTargetsBuilding.Length; ++i)
                MoreTargetsBuilding[i] = false;
        }
    }
}
