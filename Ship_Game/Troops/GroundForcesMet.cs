using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    public enum MetGroundForce
    {
        Soldiers,
        Vehicles,
        Building,
    }

    [StarDataType]
    public sealed class GroundForceMet
    {
        [StarData] public MetGroundForce Kind;
        [StarData] public float Armor;
    }

    [StarDataType]
    public sealed class EnemyGroundForcesMet
    {
        [StarData] public Empire Enemy;
        [StarData] public Array<GroundForceMet> Met = new();
    }
}
