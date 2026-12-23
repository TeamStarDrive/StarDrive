using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class TroopDoctrine
    {
        public const int Slots = 5;
        public const int DefaultGarrisonVehiclePercent = 25;
        public const int GarrisonVehiclePercentStep = 5;

        [StarData] public string[] Infantry = Empty<string>.Array;
        [StarData] public string[] Vehicles = Empty<string>.Array;
        [StarData] public string GarrisonInfantry;
        [StarData] public string GarrisonVehicles;
        [StarData(DefaultValue = DefaultGarrisonVehiclePercent)] public int GarrisonVehiclePercent = DefaultGarrisonVehiclePercent;

        public string[] Column(bool vehicles) => vehicles ? Vehicles : Infantry;

        public string Garrison(bool vehicles) => vehicles ? GarrisonVehicles : GarrisonInfantry;

        public TroopDoctrine Clone() => new()
        {
            Infantry = (string[])Infantry.Clone(),
            Vehicles = (string[])Vehicles.Clone(),
            GarrisonInfantry = GarrisonInfantry,
            GarrisonVehicles = GarrisonVehicles,
            GarrisonVehiclePercent = GarrisonVehiclePercent,
        };

        public bool SameShipSlotsAs(TroopDoctrine other)
            => Empire.SameSettings(Infantry, other.Infantry) && Empire.SameSettings(Vehicles, other.Vehicles);

        public bool SameGarrisonAs(TroopDoctrine other)
            => GarrisonInfantry == other.GarrisonInfantry && GarrisonVehicles == other.GarrisonVehicles
               && GarrisonVehiclePercent == other.GarrisonVehiclePercent;

        public bool SameAs(TroopDoctrine other) => SameShipSlotsAs(other) && SameGarrisonAs(other);
    }
}
