using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A building has HP only, its GroundHP, in place of a Strength and a CombatStrength (3459, 3460): a bomb takes its hard
/// damage less the building's armor off it (3688, 3691), a turn's repair gives back 40 HP a point, the pace repair had
/// (3462), and the AI counts a combat building's HP in strength points of 40 HP each.
/// </summary>
[TestClass]
public class BuildingGroundHPTests : StarDriveTest
{
    readonly Planet Homeworld;

    public BuildingGroundHPTests()
    {
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    Building PlainBuildingOnAnEmptyTile(out PlanetGridSquare tile)
    {
        tile = Homeworld.TilesList.Find(t => t.NoBuildingOnTile && t.Habitable);
        Building b = FieldSetup.PlaceBuilding(Homeworld, tile).Building;
        Assert.IsFalse(b.CannotBeBombed, "setup: the building can be bombed");
        return b;
    }

    [TestMethod]
    public void ABombTakesItsHardDamageLessTheBuildingsArmorOffABuilding()
    {
        Building b = PlainBuildingOnAnEmptyTile(out PlanetGridSquare tile);
        b.Defense = 0;
        b.GroundHP = 1000f;
        int armor = b.ActualGroundArmor;
        Assert.IsTrue(armor > 0, "setup: the building has armor");
        var drop = new OrbitalDrop { TargetTile = tile, Surface = Homeworld };
        for (int i = 0; i < 100 && b.GroundHP >= 1000f; ++i)
            drop.DamageBuildings(100f, shipLevel: 9);
        AssertEqual(0.001f, 1000f - (100f - armor), b.GroundHP, "a bomb of 100 hard damage takes 100 less the building's armor");
        for (int i = 0; i < 20; ++i)
            drop.DamageBuildings(armor, shipLevel: 9);
        AssertEqual(0.001f, 1000f - (100f - armor), b.GroundHP, "one no stronger than the armor takes nothing");
    }

    [TestMethod]
    public void RepairGivesBackFortyHPAPointUpToTheBuildingsHP()
    {
        Building b = PlainBuildingOnAnEmptyTile(out _);
        float max = b.GroundHPMax;
        b.GroundHP = max - 100f;
        Homeworld.RepairBuildings(1);
        AssertEqual(0.001f, max - 60f, b.GroundHP, "a point of repair gives back 40 HP");
        b.GroundHP = max - 10f;
        Homeworld.RepairBuildings(1);
        AssertEqual(0.001f, max, b.GroundHP, "and never more than the building's GroundHP");
    }

    [TestMethod]
    public void TheAICountsACombatBuildingsHPAtFortyHPAStrengthPoint()
    {
        Building b = FieldSetup.OnlyArmedBuilding(Homeworld);
        b.GroundHP = 400f;
        float at400 = Homeworld.GetGroundStrength(Player);
        b.GroundHP = 800f;
        AssertEqual(0.001f, at400 + 10f, Homeworld.GetGroundStrength(Player), "400 HP more are 10 strength points");
        b.Attackable = false;
        AssertEqual(0.001f, at400 - 10f, Homeworld.GetGroundStrength(Player), "a building troops do not fight counts no HP");
    }
}
