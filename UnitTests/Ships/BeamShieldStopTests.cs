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
        LoadStarterShips("Proton Troopship  Mk1", "TEST_ShipShield");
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
}
