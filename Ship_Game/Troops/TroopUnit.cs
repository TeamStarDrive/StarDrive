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

        public bool Alive => HP > 0f;
    }
}
