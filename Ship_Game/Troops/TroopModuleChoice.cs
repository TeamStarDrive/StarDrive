using SDUtils;
using Ship_Game.Ships;

namespace Ship_Game
{
    public static class TroopModuleChoice
    {
        const string CurrentPrefix = "*";

        public static bool Takes(ShipModule m) => m.TroopsSupplied > 0 && m.ModuleType != ShipModuleType.Hangar;

        public static string Current(string body) => CurrentPrefix + body;

        public static string CurrentBody(string choice)
            => choice != null && choice.StartsWith(CurrentPrefix) ? choice.Substring(CurrentPrefix.Length) : null;

        public static string BodyOf(string choice)
        {
            if (choice.IsEmpty())
                return null;
            if (CurrentBody(choice) is string body)
                return ResourceManager.GetTroopTemplate(body, out Troop _) ? body : null;
            return ResourceManager.GetTroopDesign(choice, out TroopDesign design) ? design.Troop : null;
        }

        public static string Normalized(string choice) => BodyOf(choice) != null ? choice : null;

        public static bool IsVehicle(string choice)
            => BodyOf(choice) is string body && ResourceManager.GetTroopTemplate(body, out Troop template) && template.IsVehicle;

        public static int VehicleSquads(ShipModule m) => Takes(m) && IsVehicle(m.HangarShipUID) ? m.TroopsSupplied : 0;

        public static TroopDesign DesignFor(string choice, Empire empire)
        {
            if (empire == null || !empire.isPlayer || choice.IsEmpty())
                return null;
            if (CurrentBody(choice) is string body)
                return empire.WeCanBuildTroop(body) ? empire.TroopDesignFor(body) : null;
            return ResourceManager.GetTroopDesign(choice, out TroopDesign design) && empire.CanBuildTroopDesign(design) ? design : null;
        }
    }
}
