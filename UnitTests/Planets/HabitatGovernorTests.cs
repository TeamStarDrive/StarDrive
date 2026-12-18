using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using Ship_Game.Universe.SolarBodies;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Planets;

/// <summary>
/// The governor and the AI treat orbital habitats like shipyards: they are not defense orbitals,
/// so they are never scrapped, refit or replaced as one, nor picked as a platform or station to build.
/// </summary>
[TestClass]
public class HabitatGovernorTests : StarDriveTest
{
    const string Platform = "Platform Base mk1-a";
    const string HabitatName = "TEST_Habitat";
    readonly Planet Colony;
    readonly IShipDesign Habitat;

    public HabitatGovernorTests()
    {
        LoadStarterShips(Platform, HabitatName);
        CreateUniverseAndPlayerEmpire();
        Player.ClearShipsWeCanBuild();
        UnlockAllTechsForShip(Player, Platform);
        Habitat = ResourceManager.Ships.GetDesign(HabitatName);
        Assert.IsTrue(Habitat.IsHabitat, "setup: habitat design");

        Colony = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Colony.System.Sun = SunType.FindSun("star_yellow");
        Colony.HasSpacePort = true;
        Colony.CType = Planet.ColonyType.Core;
        Colony.GovOrbitals = true;
        Colony.ManualOrbitals = true;
        Colony.SetWantedStations(0);
        Colony.SetWantedShipyards(0);
        Colony.SetManualSpaceDefBudget(1000);
        Colony.Population = Colony.MaxPopulation;
        Colony.UpdateIncomes();
        Player.UpdateRallyPoints(); // a refit needs a safe space port to be built at
    }

    Ship AddHabitat()
    {
        Ship habitat = SpawnShip(HabitatName, Player, Colony.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Colony);
        return habitat;
    }

    // a dismantle or a refit of any orbital: the habitat is the only one in orbit
    bool HasGoalFor(Ship orbital) => Player.AI.HasGoal(g => g is DismantleOrbital || g.Type == GoalType.RefitOrbital || g.OldShip == orbital);

    [TestMethod]
    public void TheGovernorNeverScrapsAHabitat()
    {
        Ship habitat = AddHabitat();
        Colony.SetWantedPlatforms(0); // the governor wants no platforms at all
        Colony.DoGoverning();
        Assert.IsFalse(HasGoalFor(habitat), "the governor scrapped a habitat as a surplus platform");
        Assert.IsTrue(Colony.OrbitalStations.Contains(habitat), "the habitat is still in orbit");
    }

    [TestMethod]
    public void TheGovernorNeverRefitsOrReplacesAHabitat()
    {
        // an unarmed habitat: far weaker than the armed platform the empire can build
        ShipDesign unarmed = ((ShipDesign)Habitat).GetClone(UnarmedHabitat);
        unarmed.SetDesignSlots(unarmed.GetOrLoadDesignSlots().Filter(s => !ResourceManager.GetModuleTemplate(s.ModuleUID).IsWeapon), updateRole: false);
        ResourceManager.AddShipTemplate(unarmed, playerDesign: false);
        Assert.IsTrue(unarmed.IsHabitat, "setup: still a habitat");
        Ship habitat = SpawnShip(UnarmedHabitat, Player, Colony.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Colony);

        Colony.SetWantedPlatforms(1); // it has its one "platform" if a habitat counted, and a much better one is buildable
        Colony.DoGoverning();
        Assert.IsFalse(HasGoalFor(habitat), "the governor refit or replaced a habitat as a defense platform");
    }

    const string UnarmedHabitat = "Unarmed Habitat Test";

    [TestCleanup]
    public void RemoveUnarmedHabitat() => ResourceManager.Ships.Delete(UnarmedHabitat);

    [TestMethod]
    public void AHabitatIsNeverPickedAsADefensePlatform()
    {
        Player.ClearShipsWeCanBuild();
        Player.AddBuildableShip(Habitat); // the only platform the empire can build is a habitat
        Assert.IsNull(ShipBuilder.BestShipWeCanBuild(RoleName.platform, Player), "the best platform is never a habitat");
        Assert.IsNull(ShipBuilder.PickCostEffectiveShipToBuild(RoleName.platform, Player, float.MaxValue, float.MaxValue),
                      "the cheapest good platform is never a habitat");
    }
}
