using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A beam stops at a shield that reaches outside its ship's hull on every sim step, instead of flickering through
/// to full range every other step, and stays on a ship fleeing at its top speed at the slowest sim rate.
/// </summary>
[TestClass]
public class BeamShieldStopTests : StarDriveTest
{
    const string Fast = "Ralyeh Interceptor";

    public BeamShieldStopTests()
    {
        LoadStarterShips("Proton Troopship  Mk1", "TEST_ShipShield", "Vulcan Scout", Fast);
        CreateUniverseAndPlayerEmpire();
    }

    [TestMethod]
    public void ABeamStopsAtAShieldWiderThanTheHullEveryStep()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip("TEST_ShipShield", Enemy, new Vector2(0f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f));
        ShipModule shield = victim.GetModuleAt(0, 2);
        Assert.IsTrue(shield.ShieldsAreActive, "setup: the shield is up");
        Assert.IsTrue(shield.Position.Distance(victim.Position) + shield.ShieldHitRadius > victim.Radius,
                      "setup: the shield reaches outside the ship's hull radius");

        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);

        for (int step = 0; step < 10; ++step)
        {
            float shieldPower = shield.ShieldPower;
            UState.Objects.Update(TestSimStep);
            Assert.IsTrue(beam.Active, "setup: the beam still burns");
            Assert.IsTrue(beam.BeamCollidedThisFrame, $"step {step}: the beam hits the shield");
            Assert.IsTrue(shield.ShieldPower < shieldPower, $"step {step}: the shield takes the beam's damage");
            Assert.IsTrue(beam.ActualHitDestination.Distance(shield.Position) <= shield.ShieldHitRadius + 10f,
                          $"step {step}: the beam ends at the shield, not at {beam.Source.Distance(beam.ActualHitDestination):0} away");
            float boxBack = beam.Position.X - beam.RadiusX;
            Assert.IsTrue(boxBack >= beam.Source.X - 2f,
                          $"step {step}: the beam's box is padded past its hit only, not back to {boxBack:0} behind its shooter at {beam.Source.X:0}");
        }
    }

    [TestMethod]
    public void ABeamStaysOnAShieldMovingAwayFast()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip("TEST_ShipShield", Enemy, new Vector2(0f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f), shipDirection: new Vector2(1f, 0f));
        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);
        UState.Objects.Update(TestSimStep);
        Assert.IsTrue(beam.BeamCollidedThisFrame, "setup: the beam stops on the shield");

        for (int step = 1; step <= 20; ++step)
        {
            victim.Position += new Vector2(20f, 0f); // 20 a step, straight away along the beam
            UState.Objects.Update(TestSimStep);
            Assert.IsTrue(beam.Active, "setup: the beam still burns");
            Assert.IsTrue(victim.GetShields().Any(s => s.ShieldsAreActive), "setup: its shields are still up");
            Assert.IsTrue(beam.BeamCollidedThisFrame, $"step {step}: the beam still hits the shield moving away");
        }
    }

    [TestMethod]
    public void ABeamStaysOnAShipFleeingAtTopSpeedAtTheSlowestSimRate()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip(Fast, Enemy, new Vector2(0f, 0f), shipDirection: new Vector2(1f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f), shipDirection: new Vector2(1f, 0f));
        var slowest = new FixedSimTime(0.1f); // the game's sim rate at its lowest, 10 steps a second
        var fleeing = new Vector2(victim.MaxSTLSpeed, 0f); // straight away along the beam at its top speed
        victim.Velocity = fleeing;
        UState.Objects.Update(slowest);
        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);
        victim.Velocity = fleeing;
        UState.Objects.Update(slowest);
        Assert.IsTrue(beam.BeamCollidedThisFrame, "setup: the beam stops on the ship already under way");

        int steps = 0;
        while (steps < 4)
        {
            victim.Velocity = fleeing;
            Vector2 before = victim.Position;
            UState.Objects.Update(slowest);
            if (!beam.Active)
                break;
            ++steps;
            float moved = victim.Position.Distance(before);
            Assert.IsTrue(moved > 30f, $"setup: step {steps}: the ship moves farther than a beam's box reached past it, not {moved}");
            Assert.IsTrue(beam.BeamCollidedThisFrame, $"step {steps}: the beam stays on the ship moving {moved:0} a step");
        }
        Assert.IsTrue(steps >= 3, $"setup: the beam burned {steps} steps");
    }

    [TestMethod]
    public void ABeamThatMissesPadsItsBoxNoMore()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip("TEST_ShipShield", Enemy, new Vector2(0f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f), shipDirection: new Vector2(1f, 0f));
        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);
        UState.Objects.Update(TestSimStep);
        Assert.IsTrue(beam.BeamCollidedThisFrame && beam.HitPad > 4f, "setup: the beam stops on the shield, its box padded");

        victim.Position = new Vector2(0f, 5000f);
        UState.Objects.Update(TestSimStep);
        Assert.IsFalse(beam.BeamCollidedThisFrame, "setup: its target is gone from its line");
        UState.Objects.Update(TestSimStep);
        Assert.IsFalse(beam.BeamCollidedThisFrame, "setup: nothing on its line");
        Vector2 source = beam.Source, end = beam.ActualHitDestination;
        float left = beam.Position.X - beam.RadiusX, right = beam.Position.X + beam.RadiusX;
        float top = beam.Position.Y - beam.RadiusY, bottom = beam.Position.Y + beam.RadiusY;
        Assert.IsTrue(left >= Math.Min(source.X, end.X) - 2f && right <= Math.Max(source.X, end.X) + 2f
                      && top >= Math.Min(source.Y, end.Y) - 2f && bottom <= Math.Max(source.Y, end.Y) + 2f,
                      $"the next step builds its box to full range unpadded, not ({left:0},{top:0}) to ({right:0},{bottom:0})");
    }

    [TestMethod]
    public void ABeamOnAShipWhoseShieldsAreDownKeepsItsBoxEndingAtTheHit()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip("TEST_ShipShield", Enemy, new Vector2(0f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f), shipDirection: new Vector2(1f, 0f));
        ShipModule[] shields = victim.GetShields().ToArray();
        void ShieldsDown()
        {
            foreach (ShipModule s in shields)
                s.DamageShield(s.ShieldPower, null, out _);
        }
        ShieldsDown();
        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);
        UState.Objects.Update(TestSimStep);

        for (int step = 1; step < 10; ++step)
        {
            Vector2 lastHit = beam.ActualHitDestination;
            Assert.IsTrue(lastHit.Distance(victim.Position) <= victim.Radius, $"setup: step {step}: the beam ends on the hull");
            ShieldsDown();
            UState.Objects.Update(TestSimStep);
            Assert.IsFalse(shields.Any(s => s.ShieldsAreActive), "setup: the shields stay down");
            Assert.IsTrue(beam.BeamCollidedThisFrame, $"setup: step {step}: the beam hits the ship");
            float boxEnd = beam.Position.X + beam.RadiusX;
            Assert.IsTrue(boxEnd <= lastHit.X + 1f, $"step {step}: the beam's box ends at its hit {lastHit.X:0}, not at {boxEnd:0}");
        }
    }

    [TestMethod]
    public void ABeamOnAHullWithNoShieldKeepsItsBoxEndingAtTheHit()
    {
        UState.ViewState = UniverseScreen.UnivScreenState.GalaxyView;
        Ship victim = SpawnShip("Vulcan Scout", Enemy, new Vector2(0f, 0f));
        Ship attacker = SpawnShip("Proton Troopship  Mk1", Player, new Vector2(-1000f, 0f), shipDirection: new Vector2(1f, 0f));
        Assert.IsFalse(victim.Modules.Any(m => m.ShieldPowerMax > 0f), "setup: the victim has no shield");

        ShipModule emitter = attacker.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", attacker, emitter);
        var beam = new Beam(UState.CreateId(), laser, emitter.Position, victim.Position, victim);

        UState.Objects.Update(TestSimStep);
        for (int step = 1; step < 10; ++step)
        {
            Vector2 lastHit = beam.ActualHitDestination;
            Assert.IsTrue(lastHit.Distance(victim.Position) <= victim.Radius, $"setup: step {step}: the beam ends on the victim");
            UState.Objects.Update(TestSimStep);
            Assert.IsTrue(beam.Active, "setup: the beam still burns");
            Assert.IsTrue(beam.Source.Distance(beam.Destination) > beam.Range - 10f, $"setup: step {step}: the beam reaches out to its full range");
            float boxEnd = beam.Position.X + beam.RadiusX;
            Assert.IsTrue(boxEnd <= lastHit.X + 1f, $"step {step}: the beam's box ends at its hit {lastHit.X:0}, not at {boxEnd:0}");
        }
    }
}
