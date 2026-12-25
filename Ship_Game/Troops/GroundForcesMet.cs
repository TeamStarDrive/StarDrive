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

    public readonly record struct ArmorAndResist(float Armor, float Resist, float AirShare = 0f);

    public sealed record MetDefenses(bool Soldiers, float SoldierArmor, float SoldierResist, float SoldierShield,
                                     bool Vehicles, float VehicleArmor, float VehicleResist, float VehicleShield)
    {
        public static readonly MetDefenses None = new(false, 0f, 0f, 0f, false, 0f, 0f, 0f);
    }

    [StarDataType]
    public sealed class GroundForceMet
    {
        [StarData] public MetGroundForce Kind;
        [StarData] public float Armor;
        [StarData] public float Resist;
        [StarData] public float Shield;
        [StarData] public bool Airborne;
    }

    [StarDataType]
    public sealed class EnemyGroundForcesMet
    {
        [StarData] public Empire Enemy;
        [StarData] public Array<GroundForceMet> Met = new();
    }
}
