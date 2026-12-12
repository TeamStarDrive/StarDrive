using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// Troops aboard a ship heal out of combat. A colony heals the troops of every ship in its supply range, with or
/// without a sickbay, and a ship without a sickbay heals none on its own. A heal that finds every troop healthy is
/// remembered, so later heals skip the ship until a troop arrives, is hurt, levels up or changes sides.
/// </summary>
[TestClass]
public class ShipTroopHealingTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;

    public ShipTroopHealingTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    TestShip StoppedAt(Vector2 position)
    {
        TestShip ship = SpawnShip(Carrier, Player, position);
        ship.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        RunObjectsSim(TestSimStep);
        RunObjectsSim(TestSimStep);
        ship.Velocity = Vector2.Zero;
        Assert.IsTrue(ship.HealPerTurn < 1f, "setup: the ship has no sickbay");
        return ship;
    }

    // a ship far from any colony, whose troops a heal found all healthy
    TestShip HealthyShip()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        ship.HealTroops(5f);
        Assert.IsTrue(ship.TroopsAllHealthy, "setup: the heal found every troop healthy");
        return ship;
    }

    static Troop OurTroop(Ship ship, int index)
    {
        Assert.IsTrue(ship.GetOurTroops().Count > index, "setup: the carrier has its troops aboard");
        return ship.GetOurTroops()[index];
    }

    static Troop Wound(Ship ship, int index, float wound)
    {
        Troop troop = OurTroop(ship, index);
        float damage = wound;
        troop.DamageTroop(ship, ref damage);
        Assert.IsTrue(troop.IsWounded, "setup: the troop is wounded");
        return troop;
    }

    [TestMethod]
    public void AColonyHealsTroopsAboardAShipWithoutASickbay()
    {
        TestShip ship = StoppedAt(Homeworld.Position + new Vector2(3000, 0));
        Assert.AreSame(Homeworld.System, ship.System, "setup: the ship is in the colony's system");
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.Strength;

        Homeworld.GeodeticManager.AffectNearbyShips();

        Assert.IsTrue(troop.Strength > before, "the colony's supply heals the troop");
    }

    [TestMethod]
    public void AShipWithoutASickbayHealsNoTroopsOnItsOwn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.Strength;

        RunObjectsSim(UState.P.TurnTimer * 3f);

        AssertEqual(0.001f, before, troop.Strength, "far from any colony, the troop stays wounded");
    }

    [TestMethod]
    public void AHealOfLessThanOnePointHealsNothing()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.Strength;

        ship.HealTroops(0.5f);

        AssertEqual(0.001f, before, troop.Strength, "a total below 1 heals no troop");
    }

    [TestMethod]
    public void ATroopHurtAboardIsHealedAgain()
    {
        TestShip ship = HealthyShip();
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.Strength;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.Strength > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void AWoundedTroopArrivingAboardIsHealed()
    {
        TestShip ship = HealthyShip();
        Troop troop = ResourceManager.CreateTroop("Wyvern", Player);
        troop.DamageUnits(3f);
        troop.LandOnShip(ship);
        float before = troop.Strength;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.Strength > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopLevelingUpAboardIsHealedToItsNewMax()
    {
        TestShip ship = HealthyShip();
        Troop troop = OurTroop(ship, 0);
        Assert.AreEqual(0, troop.Level, "setup: a new troop levels up on its first win");
        troop.LevelUp();
        Assert.IsTrue(troop.IsWounded, "setup: its max rose with its level");
        float before = troop.Strength;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.Strength > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopChangingSidesAboardIsHealedToItsNewMax()
    {
        TestShip ship = HealthyShip();
        Troop troop = OurTroop(ship, 0);
        Enemy.data.Traits.GroundCombatModifier = Player.data.Traits.GroundCombatModifier + 0.5f;
        troop.ChangeLoyalty(Enemy);
        Assert.IsTrue(troop.IsWounded, "setup: its max rose with its new empire's bonus");
        float before = troop.Strength;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.Strength > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopStillWoundedAfterAHealIsHealedNextTurn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop troop = Wound(ship, 0, 3f);
        ship.HealTroops(1f);
        float before = troop.Strength;

        ship.HealTroops(1f);

        Assert.IsTrue(troop.Strength > before, "it heals on until full");
    }

    [TestMethod]
    public void ATroopTheHealDidNotReachIsHealedNextTurn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Wound(ship, 0, 1f);
        Troop second = Wound(ship, 1, 1f);
        ship.HealTroops(1f);
        float before = second.Strength;

        ship.HealTroops(1f);

        Assert.IsTrue(second.Strength > before, "the next heal reaches it");
    }
}
