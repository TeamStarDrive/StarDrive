using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens.ShipDesign;
using Ship_Game.Ships;

namespace UnitTests.Ships;

[TestClass]
public class HabitatHullTests : StarDriveTest
{
    public HabitatHullTests()
    {
        LoadStarterShips("TEST_Habitat", "Platform Base mk1-a");
    }

    [TestMethod]
    public void AHabitatShowsOnlyTheTotalsItGives()
    {
        IShipDesign habitat = ResourceManager.Ships.GetDesign("TEST_Habitat");
        Assert.IsTrue(habitat.IsHabitat, "setup: TEST_Habitat carries one TEST_HabitatModule, +1 billion max population");
        var totals = ShipDesignInfoPanel.HabitatTotals;
        AssertEqual(1f, totals[0].Value(habitat), "max population is shown in billions");
        for (int i = 1; i < totals.Length; ++i)
            AssertEqual(0f, totals[i].Value(habitat), $"{totals[i].Title} is 0, so it is not shown");

        IShipDesign platform = ResourceManager.Ships.GetDesign("Platform Base mk1-a");
        foreach (var total in totals)
            AssertEqual(0f, total.Value(platform), "a design that is not a habitat shows no totals");
    }

    static ShipHull HabitatHull()
    {
        ShipHull hull = ResourceManager.Hulls[0].GetClone();
        hull.Role = RoleName.platform;
        hull.IsHabitatHull = true;
        return hull;
    }

    [TestMethod]
    public void AHabitatHullIsReadAsAPlatformAndSavedBackAsAHabitat()
    {
        string file = Path.Combine(Path.GetTempPath(), "ZzHabitatHullTest.hull");
        try
        {
            HabitatHull().Save(new FileInfo(file));
            StringAssert.Contains(File.ReadAllText(file), "Role=Habitat");

            var loaded = new ShipHull(file);
            Assert.IsTrue(loaded.IsHabitatHull, "Role=Habitat marks a habitat hull");
            Assert.AreEqual(RoleName.platform, loaded.Role, "a habitat hull plays as a platform");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void AHabitatHullTakesPlatformAndHabitatModulesOnly()
    {
        ShipHull habitat = HabitatHull();
        ShipModule housing = ResourceManager.GetModuleTemplate("TEST_HabitatModule");
        ShipModule structure = ResourceManager.GetModuleTemplate("Structure");
        ShipModule repairDrone = ResourceManager.GetModuleTemplate("RepairDrone");
        Assert.IsFalse(repairDrone.PlatformModule, "setup: the repair drone bay is not allowed on platforms");

        Assert.IsTrue(ModuleSelectScrollList.IsModuleAvailableForHull(habitat, housing));
        Assert.IsTrue(ModuleSelectScrollList.IsModuleAvailableForHull(habitat, structure));
        Assert.IsFalse(ModuleSelectScrollList.IsModuleAvailableForHull(habitat, repairDrone), "a module platforms may not take stays off habitats");
    }

    [TestMethod]
    public void HabitatModulesAreGroupedByTheirBonus()
    {
        ShipModule housing = ResourceManager.GetModuleTemplate("TEST_HabitatModule");
        Assert.IsTrue(housing.IsHabitatModule);
        Assert.AreEqual(GameText.HabitatHousing, ModuleSelectScrollList.HabitatHeadingOf(housing));
        Assert.IsFalse(ResourceManager.GetModuleTemplate("Structure").IsHabitatModule, "a module with no habitat bonus keeps its usual heading");
    }
}
