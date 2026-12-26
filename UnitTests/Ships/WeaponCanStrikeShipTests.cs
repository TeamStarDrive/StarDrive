using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// Weapon.CanStrikeShip: the shared rules for what a shot may strike on its own,
/// used by missile retargeting; chain lightning uses CanChainStrike, which adds the per-ship rules.
/// </summary>
[TestClass]
public class WeaponCanStrikeShipTests : StarDriveTest
{
    readonly Ship Shooter;
    readonly Weapon Laser;

    public WeaponCanStrikeShipTests()
    {
        LoadStarterShips("Proton Troopship  Mk1", "Basic Research Station");
        CreateUniverseAndPlayerEmpire();
        Shooter = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(1000f, 1000f));
        Laser = ResourceManager.CreateWeapon(UState, "LaserBeam", Shooter, Shooter.Modules[0]);
    }

    // the relationship as war's absence or presence makes it, both ways
    void Relations(bool canAttack, bool atWar)
    {
        foreach (Relationship rel in new[] { Player.GetRelations(Enemy), Enemy.GetRelations(Player) })
        {
            rel.CanAttack = canAttack;
            rel.AtWar = atWar;
        }
    }

    [TestMethod]
    public void ChainLightningSparesAResearchStationOfAnEmpireWeAreNotAtWarWith()
    {
        Relations(canAttack: true, atWar: false);
        Ship station = SpawnShip("Basic Research Station", Enemy, new Vector2(1500f, 1000f));
        Assert.IsTrue(station.IsResearchStation, "setup: a research station");
        Assert.IsFalse(Laser.CanChainStrike(station, Player), "the per-ship rule protects it, as for every other weapon's target scan");
        Assert.IsTrue(Laser.CanStrikeShip(station, Player), "missile retargeting keeps the shared empire-only rule");
    }

    [TestMethod]
    public void ChainLightningMayStrikeAShipAttackingOursWithNoWar()
    {
        Relations(canAttack: false, atWar: false);
        Ship attacker = Spawn(Enemy);
        attacker.AI.Target = Shooter;
        Assert.IsTrue(Laser.CanChainStrike(attacker, Player), "a ship attacking ours is a valid target through the per-ship rule");
        Assert.IsFalse(Laser.CanStrikeShip(attacker, Player), "setup: the empire-only rule would not allow it");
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

    [TestMethod]
    public void AShipInWarpCanNotBeStruck()
    {
        Ship warping = Spawn(Enemy);
        warping.engineState = Ship.MoveState.Warp;
        Assert.IsFalse(Laser.CanStrikeShip(warping, Player), "not by a missile retargeting");
        Assert.IsFalse(Laser.CanChainStrike(warping, Player), "nor by chain lightning");
    }
}
