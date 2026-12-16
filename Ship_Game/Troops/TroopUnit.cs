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
        public double ShieldHitAt;
        public int ShotsFired;

        public bool Alive => HP > 0f;

        public void ClearTarget()
        {
            Target = null;
            TargetsBuilding = false;
        }
    }
}
