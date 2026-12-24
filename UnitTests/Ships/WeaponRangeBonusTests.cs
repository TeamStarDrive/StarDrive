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

    // a LaserBeam on one of the troopship's weapon modules, with an enemy 1.3 times its base range ahead of it
    (Weapon laser, Ship enemy) LaserAndEnemyAtBonusRange()
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        ShipModule emitter = ship.Modules.First(m => m.InstalledWeapon != null);
        emitter.FieldOfFire = 360f.ToRadians();
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", ship, emitter);
        Assert.IsTrue(laser.Tag_Beam, "setup: a beam weapon");
        Ship enemy = SpawnShip("TEST_Vulcan Scout", Enemy, emitter.Position + new Vector2(0f, -laser.BaseRange * 1.3f));
        return (laser, enemy);
    }

    [TestMethod]
    public void ATargetInReachOnlyWithTheRangeBonusIsFiredAt()
    {
        Player.data.WeaponTags[WeaponTag.Beam].Range = 0.5f; // +50% range for beams
        (Weapon laser, Ship enemy) = LaserAndEnemyAtBonusRange();
        // its whole hull, not only its center, lies inside the bonus range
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
}
