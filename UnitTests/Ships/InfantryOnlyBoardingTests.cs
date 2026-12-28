using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// Only infantry boards ships (3564): vehicle and airborne squads ride in the hangars, with no room to fight aboard. A
/// carrier's shuttles board with its infantry and leave a vehicle aboard, and its shuttle out with a vehicle is not sent
/// to board; the AI weighs only its infantry, aboard and out in shuttles, against a boarding defense; a touchdown and a
/// transporter put only infantry aboard; a troop ship carrying only a vehicle drops a boarding order, and the player's
/// right-click to board with it is refused; a planet sends only infantry at bombers.
/// </summary>
[TestClass]
public class InfantryOnlyBoardingTests : StarDriveTest
{
    const string Vehicle = "Spider Tank";
    const string Infantry = "Space Marine";
    readonly Ship Carrier;
    readonly Ship Target;

    public InfantryOnlyBoardingTests()
    {
        LoadStarterShips("TEST_Excalibur-Class Supercarrier", "Heavy Carrier mk5-b", "Vulcan Scout",
                         "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip, Enemy.data.DefaultTroopShip);
        UnlockAllShipsFor(Player);
        UState.Objects.EnableParallelUpdate = false;
        Carrier = SpawnShip("TEST_Excalibur-Class Supercarrier", Player, new Vector2(300_000));
        Carrier.KillAllTroops();
        Target = SpawnShip("Heavy Carrier mk5-b", Enemy, Carrier.Position + new Vector2(1000, 0));
        Assert.IsFalse(Player.MayNotBoard(Enemy), "setup: the target's empire may be boarded");
    }

    static Troop Squad(string body, Empire owner, Ship aboard)
    {
        Troop squad = ResourceManager.CreateTroop(body, owner);
        squad.LandOnShip(aboard);
        return squad;
    }

    Ship TroopShipWith(string body, out Troop squad)
    {
        Ship troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, Target.Position - new Vector2(8000, 0));
        squad = Squad(body, Player, troopShip);
        return troopShip;
    }

    void ReadyToBoard(Ship carrier)
    {
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(carrier, 3);
        carrier.AI.Target = Target;
        carrier.AI.HasPriorityTarget = true;
        carrier.Carrier.AllowBoardShip = true;
    }

    static bool SentToBoard(Ship ship, Ship target)
        => ship.AI.FindGoal(ShipAI.Plan.BoardShip, out _) && ship.AI.EscortTarget == target;

    [TestMethod]
    public void ACarriersShuttlesBoardWithItsInfantryAndLeaveItsVehicleAboard()
    {
        Troop tank = Squad(Vehicle, Player, Carrier);
        Troop marines = Squad(Infantry, Player, Carrier);
        Assert.IsTrue(Carrier.GetOurFirstTroop(out Troop first) && first == tank, "setup: the vehicle is first aboard");
        Assert.IsTrue(tank.IsVehicle && !marines.IsVehicle, "setup: a vehicle and an infantry squad");
        ReadyToBoard(Carrier);

        UState.P.DebugDisableShipLaunch = true;
        Carrier.Carrier.TryAssaultShipCombat();
        UState.P.DebugDisableShipLaunch = false;

        Assert.AreSame(Carrier, tank.HostShip, "the vehicle stays aboard the carrier");
        Assert.IsNotNull(marines.HostShip, "setup: the infantry is on a ship");
        Assert.AreNotSame(Carrier, marines.HostShip, "the infantry leaves in a shuttle");
        Assert.IsTrue(SentToBoard(marines.HostShip, Target), "and its shuttle is sent to board the target");
    }

    [TestMethod]
    public void ACarriersShuttleOutWithAVehicleIsNotSentToBoard()
    {
        Troop tank = Squad(Vehicle, Player, Carrier);
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(Carrier.Carrier.TryScrambleSingleAssaultShuttle(tank, out Ship tankShuttle), "setup: the vehicle is out in a shuttle");
        Troop marines = Squad(Infantry, Player, Carrier);
        ReadyToBoard(Carrier);

        Carrier.Carrier.TryAssaultShipCombat();
        UState.P.DebugDisableShipLaunch = false;

        Assert.IsTrue(SentToBoard(marines.HostShip, Target), "setup: the carrier boards with its infantry");
        Assert.IsFalse(tankShuttle.AI.FindGoal(ShipAI.Plan.BoardShip, out _), "the shuttle carrying the vehicle is not sent to board");
    }

    // an AI carrier with no troops yet, ready to board our ship, which holds only its mechanical defense, worn down to
    // the defense left when one is given
    (Ship ours, Ship aiCarrier) AnAICarrierBesideOurShip(float defenseLeft = float.MaxValue)
    {
        Ship ours = SpawnShip("Heavy Carrier mk5-b", Player, Carrier.Position + new Vector2(0, -20_000));
        ours.KillAllTroops();
        typeof(Ship).GetMethod("CalcTroopBoardingDefense", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ours, null);
        while (ours.CurrentMechanicalBoardingDefense > defenseLeft)
            ours.CauseTroopDamage(1000f);
        Ship aiCarrier = SpawnShip("TEST_Excalibur-Class Supercarrier", Enemy, ours.Position + new Vector2(0, 1000));
        aiCarrier.KillAllTroops();
        typeof(Ship).GetProperty(nameof(Ship.SecondsAlive)).SetValue(aiCarrier, 3);
        aiCarrier.AI.Target = ours;
        return (ours, aiCarrier);
    }

    [TestMethod]
    public void TheAIWeighsOnlyItsInfantryAgainstABoardingDefense()
    {
        (Ship ours, Ship aiCarrier) = AnAICarrierBesideOurShip();
        Troop tank = Squad(Vehicle, Enemy, aiCarrier);
        Troop tankOut = Squad(Vehicle, Enemy, aiCarrier);
        Troop marines = Squad(Infantry, Enemy, aiCarrier);
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(aiCarrier.Carrier.TryScrambleSingleAssaultShuttle(tankOut, out Ship tankShuttle), "setup: a vehicle is out in a shuttle");
        float half = ours.BoardingDefenseTotal / 2;
        while (marines.Strength >= half && marines.Units.Count(u => u.Alive) > 1)
        {
            float damage = 1f;
            marines.DamageTroop(aiCarrier, ref damage);
        }
        Assert.IsTrue(marines.Strength < half && marines.Strength + tank.Strength > half && marines.Strength + tankOut.Strength > half,
                      $"setup: the infantry alone falls short of half the target's defense {half}, with either vehicle it would not");

        aiCarrier.Carrier.TryAssaultShipCombat();
        UState.P.DebugDisableShipLaunch = false;

        Assert.AreSame(aiCarrier, marines.HostShip, "the AI does not send its infantry against a defense it cannot overcome alone");
        Assert.AreSame(aiCarrier, tank.HostShip, "nor its vehicle aboard");
        Assert.IsFalse(tankShuttle.AI.FindGoal(ShipAI.Plan.BoardShip, out _), "nor its vehicle out in a shuttle");
    }

    [TestMethod]
    public void TheAIDoesNotTakeAVehicleOutInAShuttleForBoarders()
    {
        (Ship ours, Ship aiCarrier) = AnAICarrierBesideOurShip(defenseLeft: 20f);
        Troop tankOut = Squad(Vehicle, Enemy, aiCarrier);
        Troop marines = Squad(Infantry, Enemy, aiCarrier);
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(aiCarrier.Carrier.TryScrambleSingleAssaultShuttle(tankOut, out _), "setup: a vehicle is out in a shuttle");
        float half = ours.BoardingDefenseTotal / 2;
        Assert.IsTrue(marines.Strength > half && tankOut.Strength >= half,
                      $"setup: the infantry can overcome half the target's worn defense {half}, and so would the vehicle out if it counted");

        aiCarrier.Carrier.TryAssaultShipCombat();
        UState.P.DebugDisableShipLaunch = false;

        Assert.AreNotSame(aiCarrier, marines.HostShip, "the AI launches its infantry to board, not counting on the vehicle already out");
        Assert.IsTrue(SentToBoard(marines.HostShip, ours), "and sends it at our ship");
    }

    [TestMethod]
    public void ACarrierLaunchesItsInfantryFromAnotherBayThanOneWhoseIdleShuttleHoldsAVehicle()
    {
        (Ship ours, Ship aiCarrier) = AnAICarrierBesideOurShip(defenseLeft: 20f);
        Troop tankOut = Squad(Vehicle, Enemy, aiCarrier);
        Troop marines = Squad(Infantry, Enemy, aiCarrier);
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(aiCarrier.Carrier.TryScrambleSingleAssaultShuttle(tankOut, out Ship tankShuttle), "setup: a vehicle is out in a shuttle");
        tankShuttle.AI.ClearOrders();
        AssertGreaterThan(aiCarrier.Carrier.AllTroopBays.Length, 1, "setup: a carrier with another bay to launch from");
        Assert.IsTrue(marines.Strength > ours.BoardingDefenseTotal / 2, "setup: the infantry can overcome half the target's worn defense");

        aiCarrier.Carrier.TryAssaultShipCombat();
        UState.P.DebugDisableShipLaunch = false;

        Assert.AreNotSame(aiCarrier, marines.HostShip, "the infantry is launched, the idle shuttle holding the vehicle not taken for it");
        Assert.IsTrue(SentToBoard(marines.HostShip, ours), "and sent at our ship");
    }

    [TestMethod]
    public void ATouchdownPutsOnlyInfantryAboard()
    {
        Troop tank = Squad(Vehicle, Player, Carrier);
        Troop marines = Squad(Infantry, Player, Carrier);

        Carrier.AI.LandTroopsAfterTouchdown(Target);

        Assert.AreSame(Target, marines.HostShip, "the infantry goes aboard the target");
        Assert.AreSame(Carrier, tank.HostShip, "the vehicle, first aboard, stays");
    }

    [TestMethod]
    public void ATransporterBeamsOnlyInfantryAboard()
    {
        Ship scout = SpawnShip("Vulcan Scout", Enemy, Carrier.Position + new Vector2(0, 300f));
        Troop tank = Squad(Vehicle, Player, Carrier);
        Troop marines = Squad(Infantry, Player, Carrier);
        Carrier.AI.NearByShips = new() { new(scout) };
        AssertEqual(0f, scout.ShieldPower, "setup: a target with no shields up");

        MethodInfo beam = typeof(ShipAI).GetMethod("DoAssaultTransporterLogic", BindingFlags.Instance | BindingFlags.NonPublic);
        beam.Invoke(Carrier.AI, new object[] { Carrier.Modules[0] });

        Assert.AreSame(scout, marines.HostShip, "the infantry is beamed aboard");
        Assert.AreSame(Carrier, tank.HostShip, "the vehicle is not");
    }

    [TestMethod]
    public void ATransportersLimitCountsOnlyTheInfantryItBeams()
    {
        Ship scout = SpawnShip("Vulcan Scout", Enemy, Carrier.Position + new Vector2(0, 300f));
        Troop tank = Squad(Vehicle, Player, Carrier);
        Troop marines = Squad(Infantry, Player, Carrier);
        Troop moreMarines = Squad(Infantry, Player, Carrier);

        AssertEqual(1, Carrier.LandBoardersOnShip(scout, maxBoardersToLand: 1), "a transporter beaming one squad beams one");

        Assert.AreSame(scout, marines.HostShip, "the first infantry, past the vehicle aboard before it");
        Assert.AreSame(Carrier, moreMarines.HostShip, "and no more");
        Assert.AreSame(Carrier, tank.HostShip, "the vehicle stays");
    }

    [TestMethod]
    public void ATroopShipCarryingOnlyAVehicleDropsABoardingOrder()
    {
        Ship troopShip = TroopShipWith(Vehicle, out _);
        Ship marineShip = TroopShipWith(Infantry, out _);
        troopShip.AI.OrderTroopToBoardShip(Target);
        marineShip.AI.OrderTroopToBoardShip(Target);
        troopShip.AI.Update(TestSimStep);
        marineShip.AI.Update(TestSimStep);

        Assert.IsTrue(marineShip.AI.FindGoal(ShipAI.Plan.BoardShip, out _), "setup: a troop ship with infantry keeps the order");
        Assert.IsFalse(troopShip.AI.FindGoal(ShipAI.Plan.BoardShip, out _), "a troop ship with only a vehicle drops it");
    }

    [TestMethod]
    public void ThePlayersOrderToBoardWithOnlyAVehicleIsRefused()
    {
        Ship tankShip = TroopShipWith(Vehicle, out _);
        Ship marineShip = TroopShipWith(Infantry, out _);
        var commands = new Ship_Game.Universe.ShipMoveCommands(Universe);

        Assert.IsTrue(commands.AttackSpecificShip(marineShip, Target), "setup: a troop ship with infantry may be sent to board");
        Assert.IsTrue(commands.RightClickOnShip(marineShip, Target), "setup: by a right-click on the target too");
        Assert.IsFalse(commands.AttackSpecificShip(tankShip, Target), "a right-click to board with a troop ship carrying only a vehicle is refused");
        Assert.IsFalse(commands.RightClickOnShip(tankShip, Target), "and for the selected troop ship");
        Assert.IsFalse(tankShip.AI.FindGoal(ShipAI.Plan.BoardShip, out _), "it is given no boarding order");
    }

    // the enemy's homeworld holding the infantry, then the vehicles, which it lists first as the last to land, with our
    // bomber in its system
    Planet EnemyWorldBombedBy(string bomberDesign, int infantry, int vehicles, out Troop[] squads, out Ship bomber)
    {
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Planet enemyWorld = AddHomeWorldToEmpire(new Vector2(200_000), Enemy, new Vector2(205_000), explored: true);
        squads = new Troop[infantry + vehicles];
        for (int i = 0; i < squads.Length; ++i)
        {
            squads[i] = ResourceManager.CreateTroop(i < infantry ? Infantry : Vehicle, Enemy);
            Assert.IsTrue(squads[i].TryLandTroop(enemyWorld), "setup: the planet must hold the squads");
            squads[i].LandedThisTurn = false;
        }
        bomber = SpawnShip(bomberDesign, Player, enemyWorld.Position + new Vector2(0, enemyWorld.Radius + 5000));
        RunSimWhile((simTimeout: 1.5, fatal: false));
        Assert.IsTrue(enemyWorld.System.ShipList.Contains(bomber), "setup: the bomber is in the planet's system");
        return enemyWorld;
    }

    [TestMethod]
    public void APlanetSendsOnlyInfantryAgainstBombers()
    {
        Enemy.TestSetPersonality("Ruthless");
        Planet enemyWorld = EnemyWorldBombedBy("Vulcan Scout", infantry: 1, vehicles: 2, out Troop[] squads, out Ship bomber);

        new AssaultBombers(enemyWorld, Enemy, Player).Evaluate();

        Assert.IsTrue(squads[0].HostShip != null && squads[0].HostShip.AI.EscortTarget == bomber, "the infantry is sent to board the bomber");
        Assert.IsTrue(squads.Skip(1).All(s => s.HostShip == null && s.HostPlanet == enemyWorld), "the vehicles stay on the planet");
    }

    [TestMethod]
    public void APlanetSendsItsShareOfItsInfantryAgainstBombersWhateverItsVehicles()
    {
        Enemy.TestSetPersonality("Pacifist");
        Planet enemyWorld = EnemyWorldBombedBy("Heavy Carrier mk5-b", infantry: 2, vehicles: 4, out Troop[] squads, out Ship bomber);
        Troop[] infantry = squads.Take(2).ToArray();
        int share = (int)(Enemy.PersonalityModifiers.AssaultBomberRatio * infantry.Length);
        Assert.IsTrue(share is >= 1 and < 2, $"setup: the enemy keeps some of its infantry home ({share} of 2 sent)");
        AssertGreaterThan(bomber.BoardingDefenseTotal * 1.2f, infantry.Sum(s => s.ActualStrengthMax), "setup: a defense the infantry cannot overcome, so only the share stops the launches");

        new AssaultBombers(enemyWorld, Enemy, Player).Evaluate();

        AssertEqual(share, infantry.Count(s => s.HostShip != null), "the planet sends its share of its infantry, its vehicles not counted in it");
    }
}
