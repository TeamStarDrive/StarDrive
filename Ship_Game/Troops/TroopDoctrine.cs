using System;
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
        public const int DefaultResolvePercent = 25;
        public const int MostResolvePercent = 50;
        public const int ResolvePercentStep = 5;

        [StarData] public string[] Infantry = Empty<string>.Array;
        [StarData] public string[] Vehicles = Empty<string>.Array;
        [StarData] public string GarrisonInfantry;
        [StarData] public string GarrisonVehicles;
        [StarData(DefaultValue = DefaultGarrisonVehiclePercent)] public int GarrisonVehiclePercent = DefaultGarrisonVehiclePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int AttackInfantryPercent = DefaultResolvePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int AttackVehiclesPercent = DefaultResolvePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int AttackAirbornePercent = DefaultResolvePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int DefendInfantryPercent = DefaultResolvePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int DefendVehiclesPercent = DefaultResolvePercent;
        [StarData(DefaultValue = DefaultResolvePercent)] public int DefendAirbornePercent = DefaultResolvePercent;

        public string[] Column(bool vehicles) => vehicles ? Vehicles : Infantry;

        public string Garrison(bool vehicles) => vehicles ? GarrisonVehicles : GarrisonInfantry;

        public int ResolvePercent(GroundMount kind, bool defending)
        {
            int percent = kind == GroundMount.Infantry ? (defending ? DefendInfantryPercent : AttackInfantryPercent)
                        : kind == GroundMount.Airborne ? (defending ? DefendAirbornePercent : AttackAirbornePercent)
                        : defending ? DefendVehiclesPercent : AttackVehiclesPercent;
            return Math.Clamp(percent, 0, MostResolvePercent);
        }

        public void SetResolvePercent(GroundMount kind, bool defending, int percent)
        {
            percent = Math.Clamp(percent, 0, MostResolvePercent);
            if (kind == GroundMount.Infantry)
            {
                if (defending) DefendInfantryPercent = percent;
                else AttackInfantryPercent = percent;
            }
            else if (kind == GroundMount.Airborne)
            {
                if (defending) DefendAirbornePercent = percent;
                else AttackAirbornePercent = percent;
            }
            else if (defending) DefendVehiclesPercent = percent;
            else AttackVehiclesPercent = percent;
        }

        public TroopDoctrine Clone() => new()
        {
            Infantry = (string[])Infantry.Clone(),
            Vehicles = (string[])Vehicles.Clone(),
            GarrisonInfantry = GarrisonInfantry,
            GarrisonVehicles = GarrisonVehicles,
            GarrisonVehiclePercent = GarrisonVehiclePercent,
            AttackInfantryPercent = AttackInfantryPercent,
            AttackVehiclesPercent = AttackVehiclesPercent,
            AttackAirbornePercent = AttackAirbornePercent,
            DefendInfantryPercent = DefendInfantryPercent,
            DefendVehiclesPercent = DefendVehiclesPercent,
            DefendAirbornePercent = DefendAirbornePercent,
        };

        public bool SameShipSlotsAs(TroopDoctrine other)
            => Empire.SameSettings(Infantry, other.Infantry) && Empire.SameSettings(Vehicles, other.Vehicles);

        public bool SameGarrisonAs(TroopDoctrine other)
            => GarrisonInfantry == other.GarrisonInfantry && GarrisonVehicles == other.GarrisonVehicles
               && GarrisonVehiclePercent == other.GarrisonVehiclePercent;

        public bool SameResolveAs(TroopDoctrine other)
            => AttackInfantryPercent == other.AttackInfantryPercent && AttackVehiclesPercent == other.AttackVehiclesPercent
               && AttackAirbornePercent == other.AttackAirbornePercent && DefendInfantryPercent == other.DefendInfantryPercent
               && DefendVehiclesPercent == other.DefendVehiclesPercent && DefendAirbornePercent == other.DefendAirbornePercent;

        public bool SameAs(TroopDoctrine other) => SameShipSlotsAs(other) && SameGarrisonAs(other) && SameResolveAs(other);
    }
}
