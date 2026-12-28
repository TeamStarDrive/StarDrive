using System;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// No squad below its Attacking share lands as an attacker, the player's or the AI's (3599): on a planet that is
/// neither its own nor an ally's it stays aboard at every landing order, while on its own or an ally's planet it may
/// land (3613). A ship whose squads are all below their share takes no order to land; a carrier's shuttles take only
/// the squads that may land, and a carrier or troop ship left with none of those stops its assault and orbits (3624);
/// a fleet invasion counts only the squads that may land; Send Troops and the AI's gathering of troops for an invasion
/// pass over squads that may not (3625), and the AI takes no more troops for an invasion when the squads that may land
/// fall short of its need (3948); and the landing step keeps them aboard last of all (3610). The planet list's
/// and the planet panel's Send Troops send no squad to the planet of an empire we are not at war with (3925).
/// </summary>
[TestClass]
public class GroundLandingRuleTests : StarDriveTest
{
    const string TroopCarrier = "Neutron Troopship Mk2";
    readonly Planet Homeworld;
    readonly Planet EnemyPlanet;

    public GroundLandingRuleTests()
    {
        LoadStarterShips(TroopCarrier);
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip, Player.data.DefaultAssaultShuttle, Enemy.data.DefaultTroopShip);
        UState.Objects.EnableParallelUpdate = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.GetRelations(Enemy).TurnsAtWar = 5;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player, new Vector2(205_000), explored: true);
        EnemyPlanet = AddHomeWorldToEmpire(new Vector2(400_000), Enemy, new Vector2(405_000), explored: true);
        EnemyPlanet.HasSpacePort = false;
    }

    static void Wound(Troop troop, float share)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.HP = troop.UnitMaxHP * share;
    }

    // the player's squad just below its Attacking share, or just above it
    Troop Squad(bool wounded)
    {
        Troop troop = ResourceManager.CreateTroop("Wyvern", Player);
        float share = Player.FallBackShare(troop, defending: false);
        AssertGreaterThan(share, 0.05f, "setup: the player's squads fall back");
        Wound(troop, wounded ? share - 0.05f : share + 0.05f);
        Assert.AreEqual(wounded, troop.BelowFallBackShare(defending: false), "setup: the squad's HP against its Attacking share");
        return troop;
    }

    void WoundAboard(Ship ship, int count)
    {
        var troops = ship.GetOurTroops();
        for (int i = 0; i < count; ++i)
            Wound(troops[i], Player.FallBackShare(troops[i], defending: false) - 0.05f);
    }

    Ship TroopShipNear(Planet planet, bool wounded, float distance = 3000f)
    {
        Ship troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, planet.Position + new Vector2(planet.Radius + distance, 0f));
        Squad(wounded).LandOnShip(troopShip);
        return troopShip;
    }

    // a troop carrier of the player near the planet, a squad above its share aboard for each of its bays, each bay ready
    Ship TroopCarrierNear(Planet planet)
    {
        Ship carrier = SpawnShip(TroopCarrier, Player, planet.Position + new Vector2(planet.Radius + 3000f, 0f));
        carrier.KillAllTroops();
        foreach (ShipModule bay in carrier.Carrier.AllTroopBays)
        {
            bay.HangarTimer = 0f;
            Squad(wounded: false).LandOnShip(carrier);
        }
        AssertGreaterThan(carrier.TroopCount, 2, "setup: the carrier carries several squads");
        return carrier;
    }

    static int ShuttlesOut(Ship carrier) => carrier.Carrier.AllTroopBays.Count(b => b.TryGetHangarShipActive(out _));

    static int ShuttlesSentTo(Ship carrier, Planet planet) => carrier.Carrier.AllTroopBays.Count(b => b.TryGetHangarShipActive(out Ship s)
        && s.AI.FindGoal(ShipAI.Plan.LandTroop, out ShipAI.ShipGoal goal) && goal.TargetPlanet == planet);

    void LeaveRoom(Planet planet, int room)
    {
        for (int i = 0; i < 100 && planet.RoomForSquads(Player) > room; ++i)
            Assert.IsTrue(ResourceManager.CreateTroop("Wyvern", Player).TryLandTroop(planet), "setup: a troop of ours lands");
        AssertEqual(room, planet.RoomForSquads(Player), "setup: room left for our troops");
    }

    double StepWhile(Func<bool> condition, double timeout)
    {
        double elapsed = 0;
        for (; condition(); elapsed += TestSimStepD)
        {
            if (elapsed >= timeout)
                throw new TimeoutException("Timed out in StepWhile");
            UState.Objects.Update(TestSimStep);
            Universe.CargoShuttles.Update(Universe, TestSimStep);
        }
        return elapsed;
    }

    static object CallFleet(Fleet fleet, string method, params object[] args)
        => typeof(Fleet).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(fleet, args);

    [TestMethod]
    public void ASquadBelowItsAttackingShareLandsOnlyOnItsOwnOrAnAllysPlanet()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        Planet allied = AddHomeWorldToEmpire(new Vector2(600_000), ThirdMajor);
        Planet unowned = AddDummyPlanet(new Vector2(800_000));
        Troop wounded = Squad(wounded: true);

        Assert.IsFalse(wounded.MayLandOn(EnemyPlanet), "below its Attacking share a squad does not land on an enemy planet");
        Assert.IsFalse(wounded.MayLandOn(unowned), "nor on one with no owner, where every squad lands as an attacker");
        Assert.IsTrue(wounded.MayLandOn(Homeworld), "on its own planet it may (3613)");
        Assert.IsTrue(wounded.MayLandOn(allied), "and on an ally's");
        Assert.IsTrue(Squad(wounded: false).MayLandOn(EnemyPlanet), "above its share it lands anywhere");

        Assert.IsFalse(wounded.TryLandTroop(EnemyPlanet), "the landing step refuses it");
        AssertEqual(0, EnemyPlanet.CountEmpireTroops(Player), "and nothing lands");
    }

    [TestMethod]
    public void TheLandingStepLandsTheSquadsThatMayAndKeepsTheOthersAboard()
    {
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        int aboard = carrier.TroopCount;
        WoundAboard(carrier, 1);

        int landed = carrier.LandTroopsOnPlanet(EnemyPlanet);

        AssertEqual(aboard - 1, landed, "every squad lands but the wounded one, the first aboard, which the others land past");
        AssertEqual(1, carrier.TroopCount, "it alone stays aboard");
        Assert.IsTrue(carrier.GetOurFirstTroop(out Troop left) && left.BelowFallBackShare(defending: false), "the wounded one");
    }

    [TestMethod]
    public void AShipWhoseSquadsAreAllBelowTheirShareTakesNoOrderToLandOnAnEnemyPlanet()
    {
        Ship wounded = TroopShipNear(EnemyPlanet, wounded: true);
        Assert.IsFalse(wounded.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "a troop ship whose squad is below its share is refused");
        Assert.AreNotEqual(AIState.AssaultPlanet, wounded.AI.State, "and does not go in");
        Assert.IsTrue(wounded.AI.OrderLandAllTroops(Homeworld, clearOrders: true), "while it may land on our own planet (3613)");

        Ship carrier = TroopCarrierNear(EnemyPlanet);
        WoundAboard(carrier, carrier.TroopCount - 1);
        Assert.IsTrue(carrier.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true) && carrier.AI.State == AIState.AssaultPlanet,
                      "a ship with one squad above its share takes the order");

        Ship empty = SpawnShip(Player.data.DefaultTroopShip, Player, EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 5000f, 0f));
        Assert.IsTrue(empty.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "and a ship with no squads aboard takes it as before");
    }

    [TestMethod]
    public void ATroopShipWhoseSquadFallsBelowItsShareBeforeTouchdownTakesOffWithIt()
    {
        Ship troopShip = TroopShipNear(EnemyPlanet, wounded: false);
        Assert.IsTrue(troopShip.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "setup: the troop ship goes in");
        StepWhile(() => !troopShip.IsLanding, timeout: 60);
        WoundAboard(troopShip, 1);

        StepWhile(() => troopShip is { Active: true, IsLanding: true }, timeout: 30);

        AssertEqual(0, EnemyPlanet.CountEmpireTroops(Player), "its squad does not land");
        Assert.IsTrue(troopShip is { Active: true, IsLaunching: true }, "the troop ship takes off again");
        AssertEqual(1, troopShip.TroopCount, "with its squad");
    }

    [TestMethod]
    public void ACarriersShuttlesLeaveItsWoundedSquadsAboard()
    {
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        int aboard = carrier.TroopCount;
        WoundAboard(carrier, aboard - 1);

        carrier.Carrier.AssaultPlanet(EnemyPlanet);

        AssertEqual(1, ShuttlesOut(carrier), "one shuttle goes, for the one squad above its share");
        AssertEqual(aboard - 1, carrier.TroopCount, "the wounded stay aboard");
    }

    [TestMethod]
    public void AShuttleOutWithAWoundedSquadIsNotSentDownAndHoldsNoRoom()
    {
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        LeaveRoom(EnemyPlanet, 1);
        WoundAboard(carrier, 1);
        Assert.IsTrue(carrier.GetOurFirstTroop(out Troop wounded), "setup: the wounded squad");
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(carrier.Carrier.TryScrambleSingleAssaultShuttle(wounded, out Ship woundedShuttle), "setup: it is out in a shuttle");
        UState.P.DebugDisableShipLaunch = false;

        carrier.Carrier.AssaultPlanet(EnemyPlanet);

        Assert.IsFalse(woundedShuttle.AI.FindGoal(ShipAI.Plan.LandTroop, out _), "the wounded squad's shuttle is not sent down");
        AssertEqual(1, ShuttlesSentTo(carrier, EnemyPlanet), "and the room left goes to a squad from the bays");
    }

    [TestMethod]
    public void ACarrierLeftWithOnlyWoundedSquadsAboardStopsItsAssaultAndOrbits()
    {
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        int aboard = carrier.TroopCount;
        WoundAboard(carrier, aboard - 1);
        Assert.IsTrue(carrier.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "setup: the carrier goes in");

        StepWhile(() => ShuttlesOut(carrier) == 0, timeout: 120);

        AssertEqual(aboard - 1, carrier.TroopCount, "its one squad above its share has gone down");
        Assert.AreEqual(AIState.Orbit, carrier.AI.State, "and with only wounded squads aboard the carrier stops its assault and orbits (3624)");
    }

    (Fleet Fleet, MilitaryTask Task) InvasionOf(Planet target)
    {
        var task = new MilitaryTask(target, Player, MilitaryTaskImportance.Normal);
        return (new Fleet(UState, Player) { FleetTask = task }, task);
    }

    [TestMethod]
    public void AnInvasionFleetSendsATroopShipInPlaceOfACarrierWhoseSquadsAreAllWounded()
    {
        (Fleet fleet, MilitaryTask task) = InvasionOf(EnemyPlanet);
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        WoundAboard(carrier, carrier.TroopCount);
        Ship troopShip = TroopShipNear(EnemyPlanet, wounded: false, distance: 6000f);
        fleet.AddShip(carrier);
        fleet.AddShip(troopShip);
        LeaveRoom(EnemyPlanet, 1);

        CallFleet(fleet, "OrderShipsToInvade", new[] { troopShip, carrier }, task, false);

        Assert.AreNotEqual(AIState.AssaultPlanet, carrier.AI.State, "the carrier with only wounded squads is not sent");
        Assert.AreEqual(AIState.AssaultPlanet, troopShip.AI.State, "so the room it would have taken goes to the troop ship");
    }

    [TestMethod]
    public void AnInvasionFleetCountsOnlyTheSquadsAboardThatMayLand()
    {
        (Fleet fleet, MilitaryTask task) = InvasionOf(EnemyPlanet);
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        WoundAboard(carrier, carrier.TroopCount - 1);
        Ship troopShip = TroopShipNear(EnemyPlanet, wounded: false, distance: 6000f);
        fleet.AddShip(carrier);
        fleet.AddShip(troopShip);
        LeaveRoom(EnemyPlanet, 2);

        CallFleet(fleet, "OrderShipsToInvade", new[] { troopShip, carrier }, task, false);

        Assert.AreEqual(AIState.AssaultPlanet, carrier.AI.State, "setup: the carrier goes in first");
        Assert.AreEqual(AIState.AssaultPlanet, troopShip.AI.State, "it takes room for its one squad that may land, so the troop ship goes for the other");
    }

    [TestMethod]
    public void TheWoundedSquadsAboardALandingCarrierHoldNoRoomFromTheTroopShips()
    {
        (Fleet fleet, MilitaryTask task) = InvasionOf(EnemyPlanet);
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        WoundAboard(carrier, carrier.TroopCount - 1);
        Ship troopShip = TroopShipNear(EnemyPlanet, wounded: false, distance: 6000f);
        fleet.AddShip(carrier);
        fleet.AddShip(troopShip);
        Assert.IsTrue(carrier.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true) && carrier.AI.State == AIState.AssaultPlanet,
                      "setup: the carrier is landing its squads");
        LeaveRoom(EnemyPlanet, 2);

        CallFleet(fleet, "OrderShipsToInvade", new[] { troopShip, carrier }, task, false);

        Assert.AreEqual(AIState.AssaultPlanet, troopShip.AI.State, "the carrier's wounded squads hold no room, so the troop ship is sent");
    }

    static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    [TestMethod]
    public void ThePlanetListSendsTroopsOnlyToAPlanetTheyMayLandOn()
    {
        Homeworld.AddTroop(Squad(wounded: false));
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        var list = new PlanetListScreen(Universe, Universe.EmpireUI);
        list.ResetList();
        Assert.IsTrue(list.CanSendTroopsTo(EnemyPlanet), "setup: at war its Send Troops sends a squad there");

        SetWar(Player, Enemy, false);
        Assert.IsFalse(Player.IsNAPactWith(Enemy), "setup: at peace with no pact, so the button shows");
        list.ResetList();
        Assert.IsFalse(list.CanSendTroopsTo(EnemyPlanet), "no squad lands on the planet of an empire we are not at war with, so it is grayed out (3925)");
        Assert.IsTrue(list.CanSendTroopsTo(Homeworld), "while it still sends squads to our own planets");
    }

    [TestMethod]
    public void ThePlanetPanelSendsTroopsOnlyToAPlanetTheyMayLandOn()
    {
        Troop squad = Squad(wounded: false);
        Homeworld.AddTroop(squad);
        Universe.pInfoUI ??= new PlanetInfoUIElement(new SDGraphics.Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Universe.pInfoUI.SetPlanet(EnemyPlanet);
        SDGraphics.Vector2 sendTroops = Universe.pInfoUI.SendTroopsRectForTesting.CenterF;
        SDGraphics.Vector2 mouseBefore = MockInput.MousePos;
        void ClickSendTroops()
        {
            try
            {
                MockInput.MousePos = sendTroops;
                Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
                MockInput.LeftMouse = SDGraphics.Input.ButtonState.Pressed;
                Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
                Universe.pInfoUI.HandleInput(Universe.Input);
            }
            finally
            {
                MockInput.LeftMouse = SDGraphics.Input.ButtonState.Released;
                MockInput.MousePos = mouseBefore;
                Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
            }
            Universe.InvokePendingSimThreadActions();
        }

        SetWar(Player, Enemy, false);
        ClickSendTroops();
        Assert.IsTrue(Homeworld.Troops.Contains(squad), "at peace its Send Troops is hidden, and a click there sends no squad (3925)");

        SetWar(Player, Enemy, true);
        ClickSendTroops();
        Assert.IsFalse(Homeworld.Troops.Contains(squad), "control: at war the click sends the squad");
    }

    [TestMethod]
    public void SendTroopsPassesOverATroopShipWhoseSquadMayNotLandForTheNextNearest()
    {
        Ship near = TroopShipNear(EnemyPlanet, wounded: true, distance: 3000f);
        Ship far = TroopShipNear(EnemyPlanet, wounded: false, distance: 30_000f);
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(near.IsIdleSingleTroopship && far.IsIdleSingleTroopship, "setup: two idle troop ships");
        Ship sent = null;

        Player.QueueTroopShipTo(EnemyPlanet, ship => sent = ship, () => { });
        Universe.InvokePendingSimThreadActions();

        Assert.AreSame(far, sent, "the nearest one's squad may not land there, so the next nearest goes");
        Assert.IsTrue(Player.GetTroopShipForRebase(out Ship rebasing, EnemyPlanet.Position) && rebasing == near,
                      "while a rebase still takes the nearest");
    }

    [TestMethod]
    public void SendTroopsLaunchesASquadThatMayLandAndLeavesAWoundedOneOnThePlanet()
    {
        Troop healthy = Squad(wounded: false);
        Homeworld.AddTroop(healthy);
        Troop wounded = Squad(wounded: true);
        Homeworld.AddTroop(wounded);
        Assert.IsTrue(wounded.CanLaunch, "setup: the player's wounded squad could launch");
        Ship sent = null;

        Player.QueueTroopShipTo(EnemyPlanet, ship => sent = ship, () => { });
        Universe.InvokePendingSimThreadActions();

        Assert.IsTrue(sent != null && sent.GetOurFirstTroop(out Troop aboard) && aboard != wounded, "a squad that may land is launched for it");
        Assert.IsTrue(Homeworld.Troops.Contains(wounded), "the wounded one stays on the planet");
    }

    [TestMethod]
    public void SendTroopsMovesOnToAFartherColonyWhenTheNearestHasOnlySquadsThatMayNotLand()
    {
        Planet near = AddHomeWorldToEmpire(new Vector2(350_000), Player);
        AssertEqual(0, near.Troops.Count, "setup: the nearer colony starts with no squads");
        Troop wounded = Squad(wounded: true);
        near.AddTroop(wounded);
        Troop healthy = Squad(wounded: false);
        Homeworld.AddTroop(healthy);
        Assert.IsTrue(near.NumTroopsCanLaunch > 0 && wounded.CanLaunch, "setup: the nearer colony's wounded squad could launch");
        Ship sent = null;

        Player.QueueTroopShipTo(EnemyPlanet, ship => sent = ship, () => { });
        Universe.InvokePendingSimThreadActions();

        Assert.IsTrue(sent != null && sent.GetOurFirstTroop(out Troop aboard) && aboard != wounded,
                      "the nearer colony's squad may not land there, so one from a farther colony goes");
        Assert.IsTrue(near.Troops.Contains(wounded), "the wounded one stays where it is");
    }

    [TestMethod]
    public void ACarrierWhoseSquadThatMayLandIsOutInAShuttleTakesTheOrder()
    {
        Ship carrier = TroopCarrierNear(EnemyPlanet);
        Assert.IsTrue(carrier.GetOurFirstTroop(out Troop healthy), "setup: a squad above its share");
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(carrier.Carrier.TryScrambleSingleAssaultShuttle(healthy, out Ship shuttle), "setup: it is out in a shuttle");
        UState.P.DebugDisableShipLaunch = false;
        WoundAboard(carrier, carrier.TroopCount);
        Assert.IsTrue(carrier.AllOurSquadsMayNotLandOn(EnemyPlanet), "setup: every squad still aboard is below its share");

        Assert.IsTrue(carrier.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "the carrier takes the order for its shuttle's squad");

        Wound(healthy, Player.FallBackShare(healthy, defending: false) - 0.05f);
        Assert.IsFalse(carrier.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true), "once that squad is wounded too, it is refused");
    }

    [TestMethod]
    public void AFreeAttackerIsAnIdleTroopShipOrAColonysSquadAboveItsShare()
    {
        AssertEqual(0, Homeworld.Troops.Count, "setup: our homeworld starts with no squads");
        Ship wounded = TroopShipNear(Homeworld, wounded: true);
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(wounded.IsIdleSingleTroopship, "setup: an idle troop ship");
        Assert.IsFalse(Player.HasFreeAttacker(), "an idle troop ship whose squad is below its share is no free attacker");

        Ship healthy = TroopShipNear(Homeworld, wounded: false, distance: 6000f);
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(Player.HasFreeAttacker(), "one whose squad is above its share is");

        healthy.KillAllTroops();
        Homeworld.AddTroop(Squad(wounded: true));
        Assert.IsFalse(Player.HasFreeAttacker(), "nor is a wounded squad on a colony");
        Homeworld.AddTroop(Squad(wounded: false));
        Assert.IsTrue(Player.HasFreeAttacker(), "while a squad there above its share is");
    }

    Ship TroopShipOfTheAI(float share, float distance = 3000f, string body = "Wyvern")
    {
        Ship ship = SpawnShip(Enemy.data.DefaultTroopShip, Enemy, Homeworld.Position + new Vector2(Homeworld.Radius + distance, 0f));
        Troop troop = ResourceManager.CreateTroop(body, Enemy);
        Wound(troop, share);
        troop.LandOnShip(ship);
        return ship;
    }

    [TestMethod]
    public void TheAIGathersNoTroopShipForAnInvasionWhoseSquadsMayNotLand()
    {
        Ship wounded = TroopShipOfTheAI(0.04f);
        Ship healthy = TroopShipOfTheAI(1f);
        Assert.IsTrue(wounded.AllOurSquadsMayNotLandOn(Homeworld), "setup: the AI's wounded squad may not land on our planet");
        var pool = new FleetShips(Enemy, new Array<Ship> { wounded, healthy });
        AssertEqual(2, pool.TotalShips, "setup: both troop ships are ready for a fleet");

        Array<Ship> gathered = pool.ExtractTroops(1, Homeworld);

        Assert.IsFalse(gathered.Contains(wounded), "the wounded squad's troop ship is passed over");
        Assert.IsTrue(gathered.Contains(healthy), "for one whose squad may land");
    }

    [TestMethod]
    public void TheAIGathersTroopShipsForAnInvasionUntilTheirSquadsRealStrengthReachesWhatItAsks()
    {
        string body = Enemy.GetUnlockedTroops().MaxBy(t => t.StrengthFor(Enemy)).Name;
        Ship first = TroopShipOfTheAI(0.6f, distance: 3000f, body);
        Ship second = TroopShipOfTheAI(0.6f, distance: 30_000f, body);
        Ship third = TroopShipOfTheAI(0.6f, distance: 60_000f, body);
        Ship spare = TroopShipOfTheAI(1f, distance: 90_000f, body);
        float each = first.GetOurTroopStrength(maxTroops: 1);
        int asked = (int)(2f * each) + 1;
        AssertEqual(2, 1 + asked / Enemy.GetTypicalTroopStrength(), "setup: counting squads of its typical strength would take two");
        Assert.IsTrue(3f * each >= asked, "setup: three of its wounded squads reach the ask");
        var pool = new FleetShips(Enemy, new Array<Ship> { first, second, third, spare });

        Array<Ship> gathered = pool.ExtractTroops(asked, Homeworld);

        Assert.IsTrue(gathered.Contains(first) && gathered.Contains(second) && gathered.Contains(third),
                      "two wounded squads fall short of the ask, so a third troop ship comes too (3928)");
        Assert.IsFalse(gathered.Contains(spare), "and none once their strength reaches it");
    }

    // a troop ship of the AI with one fresh squad and two below the AI's Attacking share aboard
    Ship TroopShipOfTheAIWithWoundedSquads()
    {
        Ship mixed = TroopShipOfTheAI(1f);
        for (int i = 0; i < 2; ++i)
        {
            Troop wounded = ResourceManager.CreateTroop("Wyvern", Enemy);
            Wound(wounded, Enemy.FallBackShare(wounded, defending: false) - 0.05f);
            Assert.IsTrue(wounded.BelowFallBackShare(defending: false), "setup: a squad below the AI's Attacking share");
            wounded.LandOnShip(mixed);
        }
        AssertEqual(3, mixed.TroopCount, "setup: one fresh squad and two wounded ones aboard");
        return mixed;
    }

    // squads on the AI's colony that its invasions may count on, its system's commander set up as its turn would
    void ColonySquadsOfTheAI(int count)
    {
        for (int i = 0; i < count; ++i)
            EnemyPlanet.AddTroop(ResourceManager.CreateTroop("Wyvern", Enemy));
        DefensiveCoordinator defense = Enemy.AI.DefensiveCoordinator;
        defense.DefenseDict[EnemyPlanet.System] = new SystemCommander(defense, EnemyPlanet.System, Enemy);
    }

    [TestMethod]
    public void TroopShipsAreGatheredForAnInvasionByTheStrengthOfTheSquadsAboardThatMayLand()
    {
        Ship mixed = TroopShipOfTheAIWithWoundedSquads();
        Ship second = TroopShipOfTheAI(1f, distance: 30_000f);
        int asked = (int)mixed.Carrier.PlanetAssaultStrengthOn(Homeworld) + 1;
        Assert.IsTrue(mixed.Carrier.PlanetAssaultStrength >= asked, "setup: with its wounded squads it would reach the ask");
        var pool = new FleetShips(Enemy, new Array<Ship> { mixed, second });
        AssertEqual(2, pool.TotalShips, "setup: both troop ships are ready for a fleet");

        Array<Ship> gathered = pool.ExtractTroops(asked, Homeworld);

        Assert.IsTrue(gathered.Contains(mixed) && gathered.Contains(second),
                      "its wounded squads do not count toward the ask, so a second troop ship comes too (3625, 3945)");
    }

    [TestMethod]
    public void TheAIsInvasionTakesMoreTroopsOnlyFromSquadsThatMayLand()
    {
        Ship wounded = TroopShipOfTheAI(0.04f, distance: 3000f);
        Ship healthy = TroopShipOfTheAI(1f, distance: 30_000f);
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(wounded.IsIdleSingleTroopship && healthy.IsIdleSingleTroopship, "setup: two idle troop ships of the AI");
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, new Array<Ship> { wounded });
        ColonySquadsOfTheAI(2);
        var task = new MilitaryTask(Homeworld, Enemy, MilitaryTaskImportance.Normal);
        Assert.IsFalse(task.GetMoreTroops(Homeworld, out _, troopStrengthAboard: 1_000_000f), "setup: the task works out the strength it needs");
        int needed = task.NeededTroopStrength;

        Assert.IsTrue(task.GetMoreTroops(Homeworld, out Array<Ship> more, troopStrengthAboard: needed - 0.01f), "the task finds more troops");

        Assert.IsFalse(more.Contains(wounded), "not the wounded squad, from the fleet pool or as the nearest idle troop ship");
        Assert.IsTrue(more.Contains(healthy), "but the farther one whose squad may land");
    }

    [TestMethod]
    public void TheAIsInvasionTakesNoMoreTroopsWhenTheSquadsThatMayLandFallShortOfTheNewPlanet()
    {
        Ship mixed = TroopShipOfTheAIWithWoundedSquads();
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, new Array<Ship> { mixed });
        var task = new MilitaryTask(Homeworld, Enemy, MilitaryTaskImportance.Normal);
        Assert.IsFalse(task.GetMoreTroops(Homeworld, out _, troopStrengthAboard: 1_000_000f), "setup: the task works out the strength it needs");
        float aboard = task.NeededTroopStrength - mixed.Carrier.PlanetAssaultStrengthOn(Homeworld) - 1f;
        AssertGreaterThan(aboard, 0f, "setup: the fleet's own troops and the squads that may land fall short of the planet");
        Assert.IsTrue(aboard + mixed.Carrier.PlanetAssaultStrength >= task.NeededTroopStrength, "setup: with the wounded squads they would reach it");

        Assert.IsFalse(task.GetMoreTroops(Homeworld, out Array<Ship> more, troopStrengthAboard: aboard),
                       "the wounded squads do not count toward the planet's need, so the task takes no troops short of it (3948)");
        Assert.IsTrue(more.IsEmpty, "none at all");
    }
}
