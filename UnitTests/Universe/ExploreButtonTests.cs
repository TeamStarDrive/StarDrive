using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Ships;
using UnitTests.Ships;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Universe;

/// <summary>
/// The Explore order is on the wheel and on the panel of one selected ship and of several alike: for a carrier, bomber,
/// support ship or troop ship as for any warship, never for a civilian ship or an orbital.
/// </summary>
[TestClass]
public class ExploreButtonTests : StarDriveTest
{
    const string Frigate = "TEST_Spearhead mk1-a";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public ExploreButtonTests()
    {
        LoadStarterShips(Frigate);
        CreateUniverseAndPlayerEmpire();
        Universe.ShipInfoUIElement ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Universe.shipListInfoUI ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        if (Universe.pieMenu == null)
            typeof(UniverseScreen).GetMethod("CreatePieMenu", Private).Invoke(Universe, null);
    }

    // a frigate of the player's, designed under this role
    Ship ShipOf(RoleName role, float x)
    {
        TestShip ship = SpawnShip(Frigate, Player, new Vector2(x, 0f));
        ShipDesign design = ship.ShipData.GetClone(null);
        typeof(ShipDesign).GetProperty(nameof(ShipDesign.Role)).SetValue(design, role);
        ship.ShipData = design;
        return ship;
    }

    static bool HasExplore(Array<OrdersButton> orders) => orders.Any(b => b.Tooltip == GameText.OrdersThisShipToExplore);

    bool OneShipCanExplore(RoleName role)
    {
        Universe.ShipInfoUIElement.SetShip(ShipOf(role, 0f));
        return HasExplore(Universe.ShipInfoUIElement.Orders);
    }

    bool ShipsCanExplore(RoleName role)
    {
        Universe.shipListInfoUI.SetShipList(new[] { ShipOf(role, 0f), ShipOf(role, 500f) }, isFleet: false);
        return HasExplore(Universe.shipListInfoUI.Orders);
    }

    bool WheelCanExplore(RoleName role)
    {
        typeof(UniverseScreen).GetMethod("LoadPieMenuShipNodes", Private).Invoke(Universe, new object[] { ShipOf(role, 0f) });
        var wheel = (PieMenuNode)typeof(UniverseScreen).GetField("shipMenu", Private).GetValue(Universe);
        return wheel.Children.Any(n => n.Children?.Any(c => c.Text == GameText.GoExploring) == true);
    }

    [TestMethod]
    [DataRow(RoleName.carrier)]
    [DataRow(RoleName.bomber)]
    [DataRow(RoleName.support)]
    [DataRow(RoleName.troopShip)]
    [DataRow(RoleName.frigate)]
    public void WarshipsCanExplore(RoleName role)
    {
        Assert.IsTrue(OneShipCanExplore(role), $"one {role} selected can be sent to explore");
        Assert.IsTrue(ShipsCanExplore(role), $"and so can several");
        Assert.IsTrue(WheelCanExplore(role), $"and the wheel offers Go Exploring");
    }

    [TestMethod]
    [DataRow(RoleName.freighter)]
    [DataRow(RoleName.colony)]
    [DataRow(RoleName.station)]
    public void CivilianShipsAndOrbitalsCannotExplore(RoleName role)
    {
        Assert.IsFalse(OneShipCanExplore(role), $"one {role} selected has no Explore order");
        Assert.IsFalse(ShipsCanExplore(role), "nor have several");
        Assert.IsFalse(WheelCanExplore(role), "nor does the wheel offer Go Exploring");
    }
}
