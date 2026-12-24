using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A beam stops at a shield that reaches outside its ship's hull on every sim step, instead of flickering through
/// to full range every other step.
/// </summary>
[TestClass]
public class BeamShieldStopTests : StarDriveTest
{
    public BeamShieldStopTests()
    {
        LoadStarterShips("Proton Troopship  Mk1", "TEST_ShipShield", "Vulcan Scout");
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
        }
    }

    // the spatial box of every beam is tested against every ship it overlaps, so a long box costs a lot in big fights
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

        // each step builds the box from where the beam hit the step before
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
