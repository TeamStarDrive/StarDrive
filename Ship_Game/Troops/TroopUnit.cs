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
        [StarData] public TroopMount[] ExtraMounts;
        public int ShotsFired;

        public bool Alive => HP > 0f;

        public int Mounts => 1 + (ExtraMounts?.Length ?? 0);

        public string WeaponOn(int mount)
        {
            if (mount == 0)
                return Weapon;
            TroopMount[] extra = ExtraMounts;
            return extra != null && mount - 1 < extra.Length ? extra[mount - 1].Weapon : null;
        }

        public void ClearTarget()
        {
            Target = null;
            TargetsBuilding = false;
            TroopMount[] extra = ExtraMounts;
            if (extra != null)
                for (int i = 0; i < extra.Length; ++i)
                    extra[i].ClearTarget();
        }
    }
}
