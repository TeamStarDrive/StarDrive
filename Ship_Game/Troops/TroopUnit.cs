using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class TroopUnit
    {
        [StarData] public float HP;

        public bool Alive => HP > 0f;
    }
}
