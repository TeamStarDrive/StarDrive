using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Ships;
using UnitTests.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Ships;

/// <summary>
/// An empire's ship with troop bays boards the ship it fights on its own: a carrier, bomber, support ship or troop
/// ship like any warship, but no small craft, assault shuttle, civilian ship or orbital.
/// </summary>
[TestClass]
public class AutomaticBoardingTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Frigate = "TEST_Spearhead mk1-a";

    public AutomaticBoardingTests()
    {
        LoadStarterShips(Carrier, Frigate, "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
    }

    // true when the enemy's carrier, fighting a frigate of the player's, designed under this role, launches its shuttles at it
    bool LaunchesAt(RoleName role)
    {
        TestShip target = SpawnShip(Frigate, Player, new Vector2(0f, 600f));
        ShipDesign design = target.ShipData.GetClone(null);
        typeof(ShipDesign).GetProperty(nameof(ShipDesign.Role)).SetValue(design, role);
        target.ShipData = design;

        TestShip carrier = SpawnShip(Carrier, Enemy, Vector2.Zero);
        for (int i = 0; i < 6; ++i)
            ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(carrier);
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(carrier, 10);
        carrier.AI.Target = target;

        carrier.Carrier.TryAssaultShipCombat();
        return carrier.Carrier.AllTroopBays.Any(b => b.HangarShip != null);
    }

    [TestMethod]
    [DataRow(RoleName.carrier)]
    [DataRow(RoleName.bomber)]
    [DataRow(RoleName.support)]
    [DataRow(RoleName.troopShip)]
    [DataRow(RoleName.frigate)]
    public void AnEmpireBoardsAWarshipOnItsOwn(RoleName role)
    {
        Assert.IsTrue(LaunchesAt(role), $"an empire's carrier launches its shuttles at a {role}");
    }

    [TestMethod]
    [DataRow(RoleName.fighter)]
    [DataRow(RoleName.drone)]
    [DataRow(RoleName.troop)]
    [DataRow(RoleName.freighter)]
    [DataRow(RoleName.station)]
    public void AnEmpireBoardsNoSmallCraftCivilianShipOrOrbitalOnItsOwn(RoleName role)
    {
        Assert.IsFalse(LaunchesAt(role), $"an empire's carrier launches no shuttles at a {role}");
    }
}
