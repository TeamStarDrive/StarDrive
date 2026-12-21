using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using UnitTests.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Ships;

/// <summary>
/// An empire's ship with troop bays boards the ship it fights on its own: a carrier, bomber, support ship or troop
/// ship like any warship, but no small craft, assault shuttle, civilian ship or orbital. The player's carrier boards
/// the ship it is ordered to attack whatever its role or strength, while Allow Boarding is on; turned off, its shuttles
/// on their way turn back. Only a ship with troop bays makes the player's pick a priority target when unarmed.
/// </summary>
[TestClass]
public class AutomaticBoardingTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Frigate = "TEST_Spearhead mk1-a";
    const string Freighter = "Small Transport";

    public AutomaticBoardingTests()
    {
        LoadStarterShips(Carrier, Frigate, Freighter, "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
    }

    // true when the enemy's carrier, fighting a frigate of the player's, designed under this role, launches its shuttles at it
    bool LaunchesAt(RoleName role)
    {
        TestShip target = SpawnShip(Frigate, Player, new Vector2(0f, 600f));
        ShipDesign design = target.ShipData.GetClone(null);
        typeof(ShipDesign).GetProperty(nameof(ShipDesign.Role)).SetValue(design, role);
        target.ShipData = design;

        TestShip carrier = SpawnShip(Carrier, Enemy, Vector2.Zero);
        for (int i = 0; i < 6; ++i)
            ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(carrier);
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(carrier, 10);
        carrier.AI.Target = target;

        carrier.Carrier.TryAssaultShipCombat();
        return carrier.Carrier.AllTroopBays.Any(b => b.HangarShip != null);
    }

    [TestMethod]
    [DataRow(RoleName.carrier)]
    [DataRow(RoleName.bomber)]
    [DataRow(RoleName.support)]
    [DataRow(RoleName.troopShip)]
    [DataRow(RoleName.frigate)]
    public void AnEmpireBoardsAWarshipOnItsOwn(RoleName role)
    {
        Assert.IsTrue(LaunchesAt(role), $"an empire's carrier launches its shuttles at a {role}");
    }

    [TestMethod]
    [DataRow(RoleName.fighter)]
    [DataRow(RoleName.drone)]
    [DataRow(RoleName.troop)]
    [DataRow(RoleName.freighter)]
    [DataRow(RoleName.station)]
    public void AnEmpireBoardsNoSmallCraftCivilianShipOrOrbitalOnItsOwn(RoleName role)
    {
        Assert.IsFalse(LaunchesAt(role), $"an empire's carrier launches no shuttles at a {role}");
    }

    // true when the player's carrier, next to an enemy freighter, launches its shuttles at it
    bool PlayerLaunchesAtFreighter(bool ordered, bool allowBoarding)
    {
        TestShip freighter = SpawnShip(Freighter, Enemy, new Vector2(0f, 600f));
        Assert.AreEqual(RoleName.freighter, freighter.ShipData.Role, "setup: the target is a freighter");
        AssertEqual(0f, freighter.GetStrength(), "setup: of no strength");

        TestShip carrier = SpawnShip(Carrier, Player, Vector2.Zero);
        carrier.Carrier.AllowBoardShip = allowBoarding;
        for (int i = 0; i < 6; ++i)
            ResourceManager.CreateTroop("Wyvern", Player).LandOnShip(carrier);
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(carrier, 10);
        if (ordered)
            carrier.AI.OrderAttackSpecificTarget(freighter);
        else
            carrier.AI.Target = freighter;
        Assert.AreEqual(ordered, carrier.AI.HasPriorityTarget, "setup: an attack order makes it a priority target");

        carrier.Carrier.TryAssaultShipCombat();
        return carrier.Carrier.AllTroopBays.Any(b => b.HangarShip != null);
    }

    // the player's carrier with no weapons and troops aboard
    TestShip UnarmedCarrier()
    {
        TestShip carrier = SpawnShip(Carrier, Player, Vector2.Zero);
        carrier.Weapons.Clear();
        for (int i = 0; i < 6; ++i)
            ResourceManager.CreateTroop("Wyvern", Player).LandOnShip(carrier);
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(carrier, 10);
        return carrier;
    }

    TestShip UnarmedEnemy(string name, Vector2 at)
    {
        TestShip ship = SpawnShipNoCombatHoldPos(name, Enemy, at);
        ship.Weapons.Clear();
        return ship;
    }

    static bool Launched(Ship carrier) => carrier.Carrier.AllTroopBays.Any(b => b.HangarShip != null);

    [TestMethod]
    public void AnUnarmedCarrierBoardsTheFreighterItIsOrderedToAttack()
    {
        TestShip carrier = UnarmedCarrier();
        TestShip freighter = UnarmedEnemy(Freighter, new Vector2(0f, 1500f));
        carrier.AI.OrderAttackSpecificTarget(freighter);
        Assert.AreEqual(AIState.Intercept, carrier.AI.State, "setup: a ship with no weapons told to attack intercepts");

        RunObjectsSim(5f);
        Assert.IsTrue(Launched(carrier), "an unarmed carrier boards the freighter it was ordered to attack");
    }

    [TestMethod]
    public void AnUnarmedCarrierBoardsAFreighterGivenWithShift()
    {
        TestShip carrier = UnarmedCarrier();
        TestShip far = UnarmedEnemy(Frigate, new Vector2(0f, 60_000f));
        TestShip freighter = UnarmedEnemy(Freighter, new Vector2(0f, 1500f));
        carrier.AI.OrderAttackSpecificTarget(far);
        carrier.AI.OrderQueueSpecificTarget(freighter);
        far.Die(null, cleanupOnly: true);

        RunObjectsSim(5f);
        Assert.IsTrue(Launched(carrier), "an unarmed carrier boards the freighter given with shift once the first target is gone");
    }

    [TestMethod]
    public void ShuttlesOnTheirWayTurnBackWhenTheCarrierForbidsBoarding()
    {
        TestShip carrier = UnarmedCarrier();
        TestShip freighter = UnarmedEnemy(Freighter, new Vector2(0f, 600f));
        carrier.AI.OrderAttackSpecificTarget(freighter);
        carrier.Carrier.TryAssaultShipCombat();
        Ship[] shuttles = carrier.Carrier.AllTroopBays.Select(b => b.HangarShip).Where(s => s != null).ToArray();
        Assert.IsTrue(shuttles.Length > 0 && shuttles.All(s => s.AI.EscortTarget == freighter), "setup: the carrier sent its shuttles to board the freighter");

        carrier.Carrier.SetAllowBoarding(false);
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(shuttles.All(s => s.AI.State == AIState.ReturnToHangar), "turning Allow Boarding off turns back the shuttles on their way, home with Troops off");
        RunObjectsSim(5f);
        Assert.IsFalse(shuttles.Any(s => s.AI.State == AIState.Boarding), "and the carrier sends none back out");
        Assert.IsTrue(freighter.Loyalty == Enemy && !freighter.TroopsAreBoardingShip, "and none boards the freighter");
    }

    [TestMethod]
    public void AnUnarmedShipWithNoTroopBaysToldToAttackIsNoPriorityPick()
    {
        TestShip frigate = SpawnShip(Frigate, Player, Vector2.Zero);
        frigate.Weapons.Clear();
        Assert.IsFalse(frigate.Carrier.HasTroopBays, "setup: the frigate has no troop bays");
        TestShip enemy = UnarmedEnemy(Frigate, new Vector2(0f, 1500f));

        frigate.AI.OrderAttackSpecificTarget(enemy);
        Assert.AreEqual(AIState.Intercept, frigate.AI.State, "setup: a ship with no weapons told to attack intercepts");
        Assert.IsFalse(frigate.AI.HasPriorityTarget, "only a ship with troop bays, which boards the player's pick, makes it a priority target");
    }

    [TestMethod]
    public void ThePlayersCarrierBoardsAFreighterOnlyWhenOrdered()
    {
        Assert.IsFalse(PlayerLaunchesAtFreighter(ordered: false, allowBoarding: true), "on its own, the player's carrier leaves a freighter alone");
        Assert.IsTrue(PlayerLaunchesAtFreighter(ordered: true, allowBoarding: true), "ordered to attack one, it boards it, though the freighter has no strength");
        Assert.IsFalse(PlayerLaunchesAtFreighter(ordered: true, allowBoarding: false), "but not while Allow Boarding is off");
    }
}
