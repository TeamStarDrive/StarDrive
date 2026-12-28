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
/// A beam that does damage fires only at a part of a ship within its range of where it starts, a raised shield's bubble
/// included.
/// </summary>
[TestClass]
public class BeamReachTests : StarDriveTest
{
    static readonly Projectile[] NoProjectiles = Empty<Projectile>.Array;

    public BeamReachTests()
    {
        LoadStarterShips("Proton Troopship  Mk1", "TEST_ShipShield");
        CreateUniverseAndPlayerEmpire();
    }

    (Ship ship, Weapon laser, float range) BeamShip(ShipModule emitter = null)
    {
        Ship ship = emitter?.GetParent() ?? SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        emitter ??= ship.Modules.First(m => m.InstalledWeapon != null);
        emitter.FieldOfFire = 360f.ToRadians();
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", ship, emitter);
        Assert.IsTrue(laser.IsBeam, "setup: a beam weapon");
        return (ship, laser, laser.ActualRange);
    }

    Ship EnemyAt(Weapon laser, float distance) =>
        SpawnShip("TEST_Vulcan Scout", Enemy, laser.BeamMuzzle + new Vector2(0f, -distance));

    static void MoveTo(Ship ship, Vector2 position)
    {
        ship.Position = position;
        ship.UpdateModulePositions(new FixedSimTime(0f), forceUpdate: true);
    }

    static bool NoModuleInReach(Ship enemy, Weapon laser, float range)
        => enemy.Modules.All(m => m.Position.Distance(laser.BeamMuzzle) > range);

    bool Fire(Weapon laser, Ship main, params Ship[] others) =>
        laser.UpdateAndFireAtTarget(main, NoProjectiles, others, TestSimStep.FixedTime);

    static float RangeCheckEdge(Weapon laser, float range) => range + 50f - laser.BeamMuzzle.Distance(laser.Module.Position) - 0.5f;

    [TestMethod]
    public void ASmallEnemyJustBeyondABeamsRangeIsNotFiredAt()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, RangeCheckEdge(laser, range));
        Assert.IsTrue(enemy.Position.InRadius(laser.Module.Position, range + 50f), "setup: the ship's range check, center plus 50, takes it");
        Assert.IsTrue(NoModuleInReach(enemy, laser, range), "setup: no module is in reach");
        Assert.IsFalse(Fire(laser, enemy), "a beam does not fire at a ship it cannot reach");
        Assert.IsNull(laser.FireTarget, "and keeps no aim on it");
    }

    [TestMethod]
    public void ABeamWithARangeBonusReachesAsFarAsItsReachCheck()
    {
        Player.data.WeaponTags[WeaponTag.Beam].Range = 0.5f;
        (_, Weapon laser, float range) = BeamShip();
        Assert.IsTrue(range > laser.BaseRange * 1.4f, "setup: the beam's range includes its bonus");
        Ship enemy = EnemyAt(laser, laser.BaseRange * 1.3f);
        Assert.IsTrue(enemy.Modules.All(m => m.Position.Distance(laser.BeamMuzzle) > laser.BaseRange + 50f), "setup: the enemy is beyond its base range");

        Assert.IsTrue(Fire(laser, enemy), "a beam fires at a ship its range bonus puts in reach");
        var beam = new Beam(UState.CreateId(), laser, laser.BeamMuzzle, laser.FireTarget.Position, laser.FireTarget);
        AssertEqual(range, beam.Range, "and its beam is as long as the reach it was picked by");
    }

    [TestMethod]
    public void ABeamPicksATargetItCanReachOverOneItCannot()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship beyond = EnemyAt(laser, RangeCheckEdge(laser, range));
        Ship near = SpawnShip("TEST_Vulcan Scout", Enemy, laser.BeamMuzzle + new Vector2(300f, -(range - 400f)));
        Assert.IsTrue(NoModuleInReach(beyond, laser, range), "setup: no module of the main target is in reach");
        Assert.IsTrue(near.Modules.All(m => m.Position.Distance(laser.BeamMuzzle) < range), "setup: every module of the near enemy is in reach");
        Assert.IsTrue(Fire(laser, beyond, near), "the beam fires at the enemy it can reach");
        AssertEqual(near, ((ShipModule)laser.FireTarget).GetParent(), "not at the main target beyond its reach");
    }

    [TestMethod]
    public void ABeamLooksPastATrackedShipItCannotReachToTheNextOne()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship beyond = EnemyAt(laser, RangeCheckEdge(laser, range));
        Ship near = SpawnShip("TEST_Vulcan Scout", Enemy, laser.BeamMuzzle + new Vector2(300f, -(range - 400f)));
        Assert.IsTrue(laser.Owner.CheckRangeToTarget(laser, beyond), "setup: the first tracked ship passes the range check");
        Assert.IsTrue(NoModuleInReach(beyond, laser, range), "setup: with no module in reach");
        Assert.IsTrue(Fire(laser, null, beyond, near), "with no main target the beam fires at a tracked ship it can reach");
        AssertEqual(near, ((ShipModule)laser.FireTarget).GetParent(), "the second one, not the first beyond its reach");
    }

    [TestMethod]
    public void ABeamThatTracksOneShipStillLooksPastItsMainTargetToTheNextOne()
    {
        (Ship ship, Weapon laser, float range) = BeamShip();
        ship.Level = 0;
        ship.TrackingPower = 0;
        Ship main = EnemyAt(laser, RangeCheckEdge(laser, range));
        Ship next = SpawnShip("TEST_Vulcan Scout", Enemy, laser.BeamMuzzle + new Vector2(300f, -(range - 400f)));
        Assert.IsTrue(NoModuleInReach(main, laser, range), "setup: nothing of the main target is in reach");
        Assert.IsTrue(next.Modules.All(m => m.Position.Distance(laser.BeamMuzzle) < range), "setup: the next enemy is in reach");
        Assert.IsTrue(Fire(laser, main, main, next), "the main target, first of the tracked ships, does not use up the one it may track");
        AssertEqual(next, ((ShipModule)laser.FireTarget).GetParent());
    }

    [TestMethod]
    public void ABeamHoldsFireWhenItsTargetMovesOutOfReach()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, range - 400f);
        Assert.IsTrue(Fire(laser, enemy), "setup: the beam fires while the enemy is in reach");

        MoveTo(enemy, laser.BeamMuzzle + new Vector2(0f, -RangeCheckEdge(laser, range)));
        Assert.IsTrue(NoModuleInReach(enemy, laser, range), "setup: the enemy moved out of reach");
        laser.CooldownTimer = 0f;
        Assert.IsFalse(Fire(laser, enemy), "a beam whose target moved out of reach since it was picked holds fire");
        Assert.IsNull(laser.FireTarget, "and drops that aim till its next pick");
    }

    [TestMethod]
    public void ABeamPassesOverAShipItFoundNothingInReachOnForAShortWhile()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, RangeCheckEdge(laser, range));
        Assert.IsFalse(Fire(laser, enemy), "setup: nothing of the enemy is in reach");

        MoveTo(enemy, laser.BeamMuzzle + new Vector2(0f, -(range - 400f)));
        float time = TestSimStep.FixedTime;
        for (; time < Weapon.OutOfReachRecheckTimer - 0.05f; time += TestSimStep.FixedTime)
            Assert.IsFalse(Fire(laser, enemy), $"at {time:0.00}s the beam has not looked at that ship again");
        bool fired = false;
        for (; time < Weapon.OutOfReachRecheckTimer + 0.25f && !fired; time += TestSimStep.FixedTime)
            fired = Fire(laser, enemy);
        Assert.IsTrue(fired, "once that while is over it looks again and fires");
    }

    [TestMethod]
    public void ABeamAimsOnlyAtTheModulesInReachOfAShipPartlyInRange()
    {
        Ship big = null;
        for (int shot = 0; shot < 20; ++shot)
        {
            (_, Weapon laser, float range) = BeamShip();
            big ??= SpawnShip("Proton Troopship  Mk1", Enemy, laser.BeamMuzzle + new Vector2(0f, -(range + 20f)));
            if (shot == 0)
            {
                Assert.IsTrue(big.Modules.Any(m => m.Position.Distance(laser.BeamMuzzle) < range)
                           && big.Modules.Any(m => m.Position.Distance(laser.BeamMuzzle) > range + 20f),
                              "setup: the enemy is partly in reach and partly beyond it");
            }
            Assert.IsTrue(Fire(laser, big), $"shot {shot}: a beam fires at a ship part of which it can reach");
            var aim = (ShipModule)laser.FireTarget;
            float reach = range + (aim.ShieldsAreActive ? aim.ShieldHitRadius : 0f);
            Assert.IsTrue(aim.Position.Distance(laser.BeamMuzzle) <= reach, $"shot {shot}: at a module in reach, or a shield whose bubble is");
        }
    }

    [TestMethod]
    public void ABeamsReachIsMeasuredFromWhereItStarts()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = EnemyAt(laser, range);
        float nearest = enemy.Modules.Min(m => m.Position.Distance(laser.BeamMuzzle));
        MoveTo(enemy, enemy.Position + new Vector2(0f, nearest - (range - 2f)));
        Assert.IsTrue(laser.BeamMuzzle.Distance(laser.Module.Position) > 4f, "setup: the beam starts ahead of its module's center");
        Assert.IsTrue(enemy.Modules.Any(m => m.Position.Distance(laser.BeamMuzzle) < range), "setup: a module is in reach of where the beam starts");
        Assert.IsTrue(enemy.Modules.All(m => m.Position.Distance(laser.Module.Position) > range), "setup: none is of its module's center");

        Assert.IsTrue(Fire(laser, enemy), "a beam fires at a module it reaches from where it starts");
    }

    [TestMethod]
    public void ABeamFiresAtAShipCloseToItsEmitterButNotToItsShipsCenter()
    {
        Ship ship = SpawnShip("Proton Troopship  Mk1", Player, Vector2.Zero);
        ShipModule emitter = ship.Modules.Where(m => m.InstalledWeapon != null).OrderByDescending(m => m.Position.Distance(ship.Position)).First();
        (_, Weapon laser, _) = BeamShip(emitter);
        Ship enemy = SpawnShip("TEST_Vulcan Scout", Enemy, new Vector2(5000f, 5000f));
        Vector2 outward = (emitter.Position - ship.Position).Normalized();
        MoveTo(enemy, emitter.Position + outward * (enemy.Radius + 40f));
        Assert.IsTrue(emitter.Position.InRadius(enemy.Position, enemy.Radius + 50f), "setup: the emitter is within the enemy's radius plus 50");
        Assert.IsFalse(ship.Position.InRadius(enemy.Position, enemy.Radius + 50f), "setup: its ship's center is not");

        Assert.IsTrue(Fire(laser, enemy), "a beam fires at a ship its own ship is not on top of");
        AssertEqual(enemy, ((ShipModule)laser.FireTarget).GetParent(), "at that ship");
    }

    [TestMethod]
    public void ABeamFiresAtAShieldWhoseBubbleItReachesWhenNoModuleIsInReach()
    {
        (_, Weapon laser, float range) = BeamShip();
        Ship enemy = SpawnShip("TEST_ShipShield", Enemy, laser.BeamMuzzle + new Vector2(0f, -(range + 500f)));
        ShipModule shield = enemy.GetShields().First();
        Assert.IsTrue(shield.ShieldsAreActive, "setup: the shield is up");
        float shieldDistance = shield.Position.Distance(laser.BeamMuzzle);
        MoveTo(enemy, enemy.Position + new Vector2(0f, shieldDistance - (range + 20f)));
        Assert.IsTrue(laser.Owner.CheckRangeToTarget(laser, enemy), "setup: the ship's range check takes it");
        Assert.IsTrue(NoModuleInReach(enemy, laser, range), "setup: no module is in reach");
        Assert.IsTrue(shield.Position.Distance(laser.BeamMuzzle) < range + shield.ShieldHitRadius, "setup: the shield's bubble is");

        Assert.IsTrue(Fire(laser, enemy), "a beam fires at a shield whose bubble it reaches");
        var aim = (ShipModule)laser.FireTarget;
        Assert.IsTrue(aim.GetParent() == enemy && aim.ShieldsAreActive, "at one of its shields");
        laser.CooldownTimer = 0f;
        Assert.IsTrue(Fire(laser, enemy), "and keeps firing at it");
    }

    [TestMethod]
    public void ABeamFiresAtAShieldBubbleReachingPastItsShipsRadius()
    {
        (_, Weapon laser, float range) = BeamShip();
        Vector2 offset = laser.BeamMuzzle - laser.Module.Position;
        Vector2 side = new Vector2(-offset.Y, offset.X).Normalized();
        Ship enemy = SpawnShip("TEST_ShipShield", Enemy, laser.BeamMuzzle + side * (range + 500f));
        MoveTo(enemy, laser.BeamMuzzle + side * (range + enemy.Radius + 2f));
        Assert.IsTrue(laser.Owner.CheckRangeToTarget(laser, enemy), "setup: the ship's range check takes it");
        Assert.IsFalse(laser.BeamMuzzle.InRadius(enemy.Position, range + enemy.Radius), "setup: its hull radius is out of reach");
        Assert.IsTrue(enemy.GetShields().Any(s => s.ShieldsAreActive && s.Position.Distance(laser.BeamMuzzle) < range + s.ShieldHitRadius),
                      "setup: a raised shield's bubble is in reach");

        Assert.IsTrue(Fire(laser, enemy), "a beam fires at a ship whose shield bubble reaches past its hull into reach");
    }
}
