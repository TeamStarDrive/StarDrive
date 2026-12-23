using SDUtils;
using Ship_Game.Ships;

namespace Ship_Game
{
    public static class TroopModuleChoice
    {
        public static bool Takes(ShipModule m) => m.TroopsSupplied > 0 && m.ModuleType != ShipModuleType.Hangar;

        public static string BodyOf(string choice)
            => choice.NotEmpty() && ResourceManager.GetTroopDesign(choice, out TroopDesign design) ? design.Troop : null;

        public static string Normalized(string choice) => BodyOf(choice) != null ? choice : null;

        public static bool IsVehicle(string choice)
            => BodyOf(choice) is string body && ResourceManager.GetTroopTemplate(body, out Troop template) && template.IsVehicle;

        public static int VehicleSquads(ShipModule m) => Takes(m) && IsVehicle(m.HangarShipUID) ? m.TroopsSupplied : 0;

        public static TroopDesign DesignFor(string choice, Empire empire)
        {
            if (empire == null || !empire.isPlayer || choice.IsEmpty())
                return null;
            return ResourceManager.GetTroopDesign(choice, out TroopDesign design) && empire.CanBuildTroopDesign(design) ? design : null;
        }
    }
}
