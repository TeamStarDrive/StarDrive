using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// Weapon.CanStrikeShip: the shared rules for what a shot may strike on its own,
/// used by missile retargeting and chain lightning jumps.
/// </summary>
[TestClass]
public class WeaponCanStrikeShipTests : StarDriveTest
{
    readonly Ship Shooter;
    readonly Weapon Laser;

    public WeaponCanStrikeShipTests()
    {
        LoadStarterShips("Proton Troopship  Mk1");
        CreateUniverseAndPlayerEmpire();
        Shooter = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(1000f, 1000f));
        Laser = ResourceManager.CreateWeapon(UState, "LaserBeam", Shooter, Shooter.Modules[0]);
    }

    Ship Spawn(Empire owner) => SpawnShip("Proton Troopship  Mk1", owner, new Vector2(1500f, 1000f));

    [TestMethod]
    public void AnEnemyAtWarCanBeStruck()
    {
        Assert.IsTrue(Laser.CanStrikeShip(Spawn(Enemy), Player), "an enemy ship we are at war with");
    }

    [TestMethod]
    public void OurOwnShipsCanNotBeStruck()
    {
        Assert.IsFalse(Laser.CanStrikeShip(Spawn(Player), Player), "never our own ships");
    }

    [TestMethod]
    public void ADyingOrRemovedShipCanNotBeStruck()
    {
        Ship dying = Spawn(Enemy);
        dying.Dying = true;
        Assert.IsFalse(Laser.CanStrikeShip(dying, Player), "a dying ship is left alone");

        Ship gone = Spawn(Enemy);
        gone.Die(null, cleanupOnly: true);
        Assert.IsFalse(Laser.CanStrikeShip(gone, Player), "a removed ship is left alone");
    }
}
