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
/// A beam fires only at a point it can reach: the ship's range check measures to the target's center with 50 to spare,
/// while the beam aims at one of its modules and stops at its own range.
/// </summary>
[TestClass]
public class BeamReachTests : StarDriveTest
{
    static readonly Projectile[] NoProjectiles = Empty<Projectile>.Array;

    public BeamReachTests()
    {
        LoadStarterShips("Proton Troopship  Mk1");
        CreateUniverseAndPlayerEmpire();
    }

    // a LaserBeam on one of the troopship's weapon modules, aiming without error
    (Ship ship, Weapon laser, float range) BeamShip()
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        ShipModule emitter = ship.Modules.First(m => m.InstalledWeapon != null);
        emitter.FieldOfFire = 360f.ToRadians();
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", ship, emitter);
        Assert.IsTrue(laser.IsBeam, "setup: a beam weapon");
        return (ship, laser, laser.GetActualRange(Player));
    }

    // a small enemy ship whose center lies `distance` ahead of the beam's module
    Ship EnemyAt(Weapon laser, float distance) =>
        SpawnShip("TEST_Vulcan Scout", Enemy, laser.Module.Position + new Vector2(0f, -distance));

    bool Fire(Weapon laser, Ship main, params Ship[] others) =>
        laser.UpdateAndFireAtTarget(main, NoProjectiles, others, TestSimStep.FixedTime);

    [TestMethod]
    public void ASmallEnemyJustBeyondABeamsRangeIsNotFiredAt()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, range + 45f); // the scout's modules lie within 40 of its center
        Assert.IsTrue(enemy.Position.InRadius(laser.Module.Position, range + 50f), "setup: the ship's range check, center plus 50, takes it");
        Assert.IsTrue(enemy.Modules.All(m => m.Position.Distance(laser.Module.Position) > range), "setup: no module is in reach");
        Assert.IsFalse(Fire(laser, enemy), "a beam does not fire at a ship it cannot reach");
        Assert.IsNull(laser.FireTarget, "and keeps no aim on it");
    }

    [TestMethod]
    public void ABeamFiresAtAnEnemyItCanReach()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, range - 400f);
        Assert.IsTrue(Fire(laser, enemy), "an enemy well inside the beam's range is fired at");
    }

    [TestMethod]
    public void ABeamPicksATargetItCanReachOverOneItCannot()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship beyond = EnemyAt(laser, range + 45f);
        Ship near = SpawnShip("TEST_Vulcan Scout", Enemy, laser.Module.Position + new Vector2(300f, -(range - 400f)));
        Assert.IsTrue(near.Modules.All(m => m.Position.Distance(laser.Module.Position) < range), "setup: every module of the near enemy is in reach");
        Assert.IsTrue(Fire(laser, beyond, near), "the beam fires at the enemy it can reach");
        AssertEqual(near, ((ShipModule)laser.FireTarget).GetParent(), "not at the main target beyond its reach");
    }

    [TestMethod]
    public void ABeamHoldsFireWhenItsTargetMovesOutOfReach()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, range - 400f);
        Assert.IsTrue(Fire(laser, enemy), "setup: the beam fires while the enemy is in reach");

        enemy.Position = laser.Module.Position + new Vector2(0f, -(range + 45f));
        enemy.UpdateModulePositions(TestSimStep, forceUpdate: true);
        Assert.IsTrue(enemy.Modules.All(m => m.Position.Distance(laser.Module.Position) > range), "setup: the enemy moved out of reach");
        laser.CooldownTimer = 0f; // one step later its target-change timer has not run out, so it keeps its aim
        Assert.IsFalse(Fire(laser, enemy), "a beam whose target moved out of reach since it was picked holds fire");
        Assert.IsNull(laser.FireTarget, "and drops that aim till its next pick");
    }

    [TestMethod]
    public void ABeamAimsOnlyAtTheModulesInReachOfAShipPartlyInRange()
    {
        Ship big = null;
        for (int shot = 0; shot < 20; ++shot)
        {
            (_, Weapon laser, float range) = BeamShip(); // each shot from a fresh beam, which picks at once
            big ??= SpawnShip("Proton Troopship  Mk1", Enemy, laser.Module.Position + new Vector2(0f, -(range + 20f)));
            if (shot == 0)
            {
                Assert.IsTrue(big.Modules.Any(m => m.Position.Distance(laser.Module.Position) < range)
                           && big.Modules.Any(m => m.Position.Distance(laser.Module.Position) > range + 20f),
                              "setup: the enemy is partly in reach and partly beyond it");
            }
            Assert.IsTrue(Fire(laser, big), $"shot {shot}: a beam fires at a ship part of which it can reach");
            Assert.IsTrue(laser.FireTarget.Position.Distance(laser.Module.Position) <= range, $"shot {shot}: at a module in reach");
        }
    }
}
