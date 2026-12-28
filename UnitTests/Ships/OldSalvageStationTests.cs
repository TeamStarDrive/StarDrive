using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A salvage station is a station with a salvage module, as the release before salvage ships had. No empire builds
/// one, though it can build its hull and modules. A station whose design is gone loads from the save's own copy of
/// it. The player can refit one to another station on its hull.
/// </summary>
[TestClass]
public class OldSalvageStationTests : StarDriveTest
{
    const string OldStation = "TEST_Old Salvage Station";
    const string PatrolStation = "Terran Small Patrol Station 1";
    const string ResearchStation = "Terran Small Research Station Mk1";

    public OldSalvageStationTests()
    {
        LoadStarterShips(OldStation, PatrolStation, ResearchStation);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(200_000f), Player, new Vector2(205_000f), explored: true);
        AddDummyPlanetToEmpire(new Vector2(900_000f, 200_000f), Enemy); // the loader needs a colony of each major empire
    }

    static IShipDesign Design(string name)
    {
        Assert.IsTrue(ResourceManager.Ships.GetDesign(name, out IShipDesign design), $"setup: {name} is loaded");
        return design;
    }

    [TestMethod]
    public void NoEmpireCanBuildASalvageStationThoughItCanBuildItsHullAndModules()
    {
        IShipDesign station = Design(OldStation);
        Assert.IsTrue(station.IsSalvageStation && station.IsValidDesign, "setup: a salvage station");
        UnlockAllTechsForShip(Player, OldStation);
        UnlockAllTechsForShip(Player, PatrolStation);
        Assert.IsTrue(Player.WeCanBuildThis(station), "setup: the player has its hull and modules");

        Player.UpdateShipsWeCanBuild();
        Assert.IsTrue(Player.CanBuildShip(PatrolStation), "setup: another station on its hull is buildable");
        Assert.IsFalse(Player.CanBuildShip(station), "but the salvage station is not");
        Assert.IsFalse(Player.CanBuildStation(station), "so the deep space build list leaves it out");
        Assert.IsFalse(station.CanBeAddedToBuildableShips(Enemy), "and no AI empire builds one either");
    }

    [TestMethod]
    public void AStationWhoseDesignIsGoneLoadsFromTheSavesOwnCopyOfIt()
    {
        Ship station = SpawnShip(OldStation, Player, new Vector2(600_000f));
        station.LoadProduction(30f);
        UState.StarDate = 1001f; // the loader needs a stardate past 1000
        SavedGame save = Universe.Save("UnitTest.OldSalvageStationDesign", throwOnError: true);
        ResourceManager.Ships.Delete(OldStation);
        try
        {
            Assert.IsFalse(ResourceManager.Ships.GetDesign(OldStation, out _), "setup: no content has the design");
            UniverseScreen game = LoadSave(save.SaveFile);
            Assert.IsNotNull(game, "setup: the save loads");
            Ship loaded = game.UState.Objects.FindShip(station.Id);
            Assert.IsNotNull(loaded, "the station loads");
            Assert.IsTrue(loaded.IsSalvageStation && loaded.ShipData.IsFromSave, "on the save's copy of its design");
            AssertEqual(30f, loaded.GetProduction(), "with what it holds");
            Assert.IsFalse(game.UState.Player.AI.HasGoal(g => g.TargetShip == loaded || g.OldShip == loaded), "and no order works it");
        }
        finally
        {
            ResourceManager.Ships.Delete(OldStation);
            LoadStarterShips(OldStation);
        }
    }

    [TestMethod]
    public void ThePlayerCanRefitASalvageStationToAnotherStationOnItsHull()
    {
        Ship station = SpawnShip(OldStation, Player, new Vector2(600_000f));
        IShipDesign patrol = Design(PatrolStation);
        IShipDesign research = Design(ResearchStation);
        AssertEqual(station.ShipData.Hull, patrol.Hull, "setup: a patrol station on its hull");
        AssertEqual(station.ShipData.Hull, research.Hull, "setup: and a research station");

        Assert.IsTrue(RefitToWindow.CanRefitTo(station, patrol), "the refit list offers the patrol station");
        Assert.IsFalse(RefitToWindow.CanRefitTo(station, research), "but no research station, as for any station that is none");
        Assert.IsFalse(RefitToWindow.CanRefitTo(station, station.ShipData), "nor its own design");
    }
}
