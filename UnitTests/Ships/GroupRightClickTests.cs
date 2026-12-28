using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A right-click with several ships selected on a ship that is not the player's attacks it, even over a planet, as it
/// does with one ship selected or a fleet; on the player's own ship over a planet the planet's order still follows (#567).
/// </summary>
[TestClass]
public class GroupRightClickTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string Station = "Basic Research Station";
    static readonly Vector2 Ours = new(200_000f, 300_000f);

    public GroupRightClickTests()
    {
        LoadStarterShips(Warship, Station);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
    }

    ShipMoveCommands Commands => new(Universe);

    Ship Spawn(string design, Ship_Game.Empire owner, Vector2 at)
    {
        Ship ship = SpawnShip(design, owner, at);
        ship.AI.OrderHoldPosition();
        return ship;
    }

    [TestMethod]
    public void SeveralShipsRightClickingAStationOverAPlanetAttackTheStation()
    {
        Planet planet = AddDummyPlanetToEmpire(new Vector2(400_000f), Enemy);
        Ship station = Spawn(Station, Enemy, planet.Position);
        var selected = new Array<Ship> { Spawn(Warship, Player, Ours), Spawn(Warship, Player, Ours + new Vector2(0f, 2000f)) };

        Commands.RightClickOnShipOrPlanet(selected, station, planet);

        foreach (Ship ship in selected)
        {
            Assert.IsTrue(ship.AI.HasPriorityTarget && ship.AI.Target == station, "each selected ship attacks the station");
            Assert.AreNotEqual(AIState.Orbit, ship.AI.State, "and does not fly to orbit the planet under it");
        }
    }
}
