using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A weapon's range check includes its empire's range bonus techs, as the shot it fires already does.
/// </summary>
[TestClass]
public class WeaponRangeBonusTests : StarDriveTest
{
    static readonly Projectile[] NoProjectiles = Empty<Projectile>.Array;
    static readonly Ship[] NoShips = Empty<Ship>.Array;

    public WeaponRangeBonusTests()
    {
        LoadStarterShips("Proton Troopship  Mk1");
        CreateUniverseAndPlayerEmpire();
    }

    // a weapon on one of the troopship's weapon modules, with an enemy 1.3 times its base range ahead of it
    (Weapon weapon, Ship enemy) WeaponAndEnemyAtBonusRange(string weaponUID)
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        ShipModule emitter = ship.Modules.First(m => m.InstalledWeapon != null);
        emitter.FieldOfFire = 360f.ToRadians();
        Weapon weapon = ResourceManager.CreateWeapon(UState, weaponUID, ship, emitter);
        Ship enemy = SpawnShip("TEST_Vulcan Scout", Enemy, emitter.Position + new Vector2(0f, -weapon.BaseRange * 1.3f));
        return (weapon, enemy);
    }

    (Weapon laser, Ship enemy) LaserAndEnemyAtBonusRange()
    {
        (Weapon laser, Ship enemy) = WeaponAndEnemyAtBonusRange("LaserBeam");
        Assert.IsTrue(laser.Tag_Beam, "setup: a beam weapon");
        return (laser, enemy);
    }

    static void GiveRangeBonus(Empire empire, Weapon weapon, float bonus)
    {
        foreach (WeaponTag tag in weapon.ActiveWeaponTags)
            empire.data.WeaponTags[tag].Range = bonus;
    }

    [TestMethod]
    public void ATargetInReachOnlyWithTheRangeBonusIsFiredAt()
    {
        Player.data.WeaponTags[WeaponTag.Beam].Range = 0.5f; // +50% range for beams
        (Weapon laser, Ship enemy) = LaserAndEnemyAtBonusRange();
        Assert.IsTrue(enemy.Position.Distance(laser.Module.Position) + enemy.Radius < laser.GetActualRange(Player),
                      "setup: the enemy is in reach of the beam with its bonus");
        Assert.IsTrue(laser.UpdateAndFireAtTarget(enemy, NoProjectiles, NoShips, TestSimStep.FixedTime),
                      "a weapon fires at a target its range bonus puts in reach");
        AssertEqual(enemy, ((ShipModule)laser.FireTarget).GetParent(), "at that target");
    }

    [TestMethod]
    public void WithoutTheBonusTheSameTargetIsOutOfRange()
    {
        (Weapon laser, Ship enemy) = LaserAndEnemyAtBonusRange();
        Assert.IsTrue(enemy.Position.Distance(laser.Module.Position) > laser.GetActualRange(Player) + 50f,
                      "setup: the enemy is beyond the weapon's range and the 50 the range check allows");
        Assert.IsFalse(laser.UpdateAndFireAtTarget(enemy, NoProjectiles, NoShips, TestSimStep.FixedTime),
                       "without the bonus the target is beyond the weapon's range");
    }

    [TestMethod]
    public void AProjectileWeaponPicksAModuleOfATargetItsRangeBonusPutsInReach()
    {
        (Weapon cannon, Ship enemy) = WeaponAndEnemyAtBonusRange("MassDriver");
        Assert.IsFalse(cannon.Tag_Beam, "setup: a projectile weapon");
        GiveRangeBonus(Player, cannon, 0.5f);
        cannon.UpdateActualRange();
        Assert.IsTrue(enemy.Position.Distance(cannon.Owner.Position) - enemy.Radius > cannon.BaseRange + 100f,
                      "setup: no module of the enemy is in the search range its base range gives");
        Assert.IsTrue(enemy.Position.Distance(cannon.Owner.Position) + enemy.Radius < cannon.ActualRange,
                      "setup: the enemy is in reach of the weapon with its bonus");
        Assert.IsTrue(cannon.UpdateAndFireAtTarget(enemy, NoProjectiles, NoShips, TestSimStep.FixedTime),
                      "a projectile weapon fires at a target its range bonus puts in reach");
        AssertEqual(enemy, ((ShipModule)cannon.FireTarget).GetParent(), "at one of that target's modules");
    }

    [TestMethod]
    public void AShipsWeaponsTakeUpARangeBonusGainedAfterTheyWereBuilt()
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        Weapon weapon = ship.Weapons.First();
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(Player.OwnedShips.ContainsRef(ship), "setup: the ship is listed as its empire's");
        AssertEqual(weapon.BaseRange, weapon.ActualRange, "setup: no range bonus yet");

        GiveRangeBonus(Player, weapon, 0.5f);
        Player.TriggerAllShipStatusUpdate();
        RunObjectsSim(1.5f); // a ship's status updates once a second

        Assert.IsTrue(weapon.ActualRange > weapon.BaseRange, "the weapon's range grows once its ship's status updates");
        AssertEqual(weapon.GetActualRange(Player), weapon.ActualRange, "to the range its shots fly");
    }

    [TestMethod]
    public void ACapturedShipsWeaponsTakeTheirNewOwnersRangeAtOnce()
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        Weapon weapon = ship.Weapons.First();
        GiveRangeBonus(Player, weapon, 0.5f);
        ship.UpdateWeaponsActualRange();
        Assert.IsTrue(weapon.ActualRange > weapon.BaseRange, "setup: its first owner's range bonus");

        ship.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);

        Assert.AreSame(Enemy, ship.Loyalty, "setup: the ship changed hands");
        Assert.IsTrue(ship.ShipStatusChanged, "setup: its status has not updated since");
        AssertEqual(weapon.BaseRange, weapon.ActualRange, "its weapons lose a range bonus their new owner does not have");
    }
}
