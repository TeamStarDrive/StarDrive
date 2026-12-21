using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Universe;

/// <summary>
/// What Ctrl, or Ctrl Shift, and a fleet key do to that key's fleet: the player's selected ships that can join a fleet
/// become the fleet or join it, and a selection with none of them leaves every fleet as it is.
/// </summary>
[TestClass]
public class FleetHotKeyTests : StarDriveTest
{
    const string WarshipName = "Missileboat mk1-a";
    const string ProjectorName = "Subspace Projector";
    const int FleetKey = 3;

    public FleetHotKeyTests()
    {
        LoadStarterShips(WarshipName);
        CreateUniverseAndPlayerEmpire();
        Universe.ShipInfoUIElement ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Universe.shipListInfoUI ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
    }

    Ship Spawn(string name, float x, Empire owner = null) => SpawnShip(name, owner ?? Player, new Vector2(x, 0));

    // two warships of another empire in a fleet of theirs
    Fleet AlienFleet(out Ship e1, out Ship e2)
    {
        e1 = Spawn(WarshipName, 4000, Enemy);
        e2 = Spawn(WarshipName, 4500, Enemy);
        Fleet fleet = Enemy.CreateFleet(1, null);
        fleet.AddShips(new[] { e1, e2 });
        return fleet;
    }

    static void AssertStillIn(Fleet fleet, params Ship[] ships)
    {
        Assert.AreEqual(ships.Length, fleet.Ships.Count, $"{fleet.Name} keeps its ships");
        foreach (Ship ship in ships)
            Assert.AreSame(fleet, ship.Fleet, $"{ship} is still in {fleet.Name}");
    }

    Fleet FleetOfTwoWarships(out Ship a, out Ship b)
    {
        a = Spawn(WarshipName, 0);
        b = Spawn(WarshipName, 500);
        Fleet fleet = Player.CreateFleet(FleetKey, null);
        fleet.AddShips(new[] { a, b });
        Assert.AreSame(fleet, Player.GetFleetOrNull(FleetKey), "setup: the fleet is on its key");
        return fleet;
    }

    void CtrlAndTheFleetKey(params Ship[] selected)
    {
        Universe.SetSelectedShipList(selected, fleet: null);
        Universe.CreateNewFleet(Player.GetFleetOrNull(FleetKey), FleetKey);
    }

    [TestMethod]
    public void CtrlAndAKeyWithOnlyShipsThatCannotJoinAFleetLeaveItsFleetAsItIs()
    {
        Fleet fleet = FleetOfTwoWarships(out Ship a, out Ship b);
        Ship p1 = Spawn(ProjectorName, 2000), p2 = Spawn(ProjectorName, 3000);
        CtrlAndTheFleetKey(p1, p2);

        Assert.AreSame(fleet, Player.GetFleetOrNull(FleetKey), "the key keeps its fleet");
        Assert.AreEqual(2, fleet.Ships.Count, "and the fleet keeps its ships");
        Assert.IsTrue(a.Fleet == fleet && b.Fleet == fleet, "each still in it");
        Assert.IsTrue(p1.Fleet == null && p2.Fleet == null, "the projectors join no fleet");
    }

    [TestMethod]
    public void CtrlAndAKeyMakeTheSelectedShipsThatKeysFleet()
    {
        FleetOfTwoWarships(out Ship a, out Ship b);
        Ship c = Spawn(WarshipName, 1000), p = Spawn(ProjectorName, 2000);
        CtrlAndTheFleetKey(c, p);

        Fleet fleet = Player.GetFleetOrNull(FleetKey);
        Assert.IsTrue(fleet != null && fleet.Ships.Count == 1 && c.Fleet == fleet, "the selected warship is the key's fleet");
        Assert.IsTrue(a.Fleet == null && b.Fleet == null, "and the old fleet's ships left it");
        Assert.IsNull(p.Fleet, "the projector joins no fleet");
    }

    [TestMethod]
    public void CtrlAndAKeyWithOnlyAlienShipsLeaveEveryFleetAsItIs()
    {
        Fleet ours = FleetOfTwoWarships(out Ship a, out Ship b);
        Fleet theirs = AlienFleet(out Ship e1, out Ship e2);
        CtrlAndTheFleetKey(e1, e2);

        Assert.AreSame(ours, Player.GetFleetOrNull(FleetKey), "the key keeps its fleet");
        AssertStillIn(ours, a, b);
        AssertStillIn(theirs, e1, e2);
    }

    [TestMethod]
    public void CtrlShiftAndAKeyAddNoAlienShipToAFleet()
    {
        Fleet ours = FleetOfTwoWarships(out Ship a, out Ship b);
        Fleet theirs = AlienFleet(out Ship e1, out Ship e2);
        Universe.SetSelectedShipList(new[] { e1, e2 }, fleet: null);

        Universe.AddShipsToExistingFleet(ours, FleetKey);
        AssertStillIn(ours, a, b);
        AssertStillIn(theirs, e1, e2);

        const int emptyKey = FleetKey + 1;
        Universe.AddShipsToExistingFleet(Player.GetFleetOrNull(emptyKey), emptyKey);
        Assert.AreEqual(0, Player.GetFleetOrNull(emptyKey)?.Ships.Count ?? 0, "an empty key makes no fleet of them");
        AssertStillIn(theirs, e1, e2);
    }
}
