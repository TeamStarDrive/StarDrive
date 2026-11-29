using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Fleets;

/// <summary>
/// A fleet ordered at full speed (Ctrl and Alt with the right-click) flies every ship at its own top speed and warps
/// it on its own, then each ship takes its place in the formation at the destination.
/// </summary>
[TestClass]
public class FullSpeedFleetMoveTests : StarDriveTest
{
    const string FastShip = "Terran-Prototype";
    const string SlowShip = "Dreadnought mk1-a";
    static readonly Vector2 Start = new(200_000f, 200_000f);
    static readonly Vector2 Midway = new(-100_000f, 200_000f);
    static readonly Vector2 Destination = new(-400_000f, 200_000f);

    public FullSpeedFleetMoveTests()
    {
        LoadStarterShips(FastShip, SlowShip);
        CreateUniverseAndPlayerEmpire();
        UState.Events.Disabled = true;
    }

    Fleet FleetOfAFastAndASlowShip(out Ship fast, out Ship slow)
    {
        fast = SpawnShip(FastShip, Player, Start);
        slow = SpawnShip(SlowShip, Player, Start + new Vector2(0f, 1500f));
        AssertGreaterThan(fast.MaxFTLSpeed, slow.MaxFTLSpeed * 1.5f, "setup: one ship is much faster at warp");
        Fleet fleet = Player.CreateFleet(1, null);
        fleet.AddShips(new[] { fast, slow });
        fleet.AutoArrange();
        return fleet;
    }

    // how far the slow ship is from its place when the fast one comes near its own
    float SlowShipsDistanceWhenTheFastOneArrives(MoveOrder order)
    {
        Fleet fleet = FleetOfAFastAndASlowShip(out Ship fast, out Ship slow);
        fleet.MoveTo(Destination, Start.DirectionToTarget(Destination), order);
        RunSimWhile((simTimeout: 120, fatal: true), () => !fast.Position.InRadius(fleet.GetFinalPos(fast), 10_000f),
                    () => UpdateFleet(fleet));
        return slow.Position.Distance(fleet.GetFinalPos(slow));
    }

    // the empire's fleet updates: Update runs every frame, the position and speed limit once a turn
    void UpdateFleet(Fleet fleet)
    {
        fleet.AveragePosition(force: true);
        fleet.UpdateSpeedLimit();
        fleet.Update(TestSimStep);
    }

    [TestMethod]
    public void AFleetMovedAtFullSpeedLeavesItsSlowShipBehind()
    {
        AssertGreaterThan(SlowShipsDistanceWhenTheFastOneArrives(MoveOrder.Regular | MoveOrder.FullSpeed), 150_000f,
                          "at full speed the fast ship arrives long before the slow one");
    }

    [TestMethod]
    public void AFleetMovedInFormationArrivesTogether()
    {
        AssertLessThan(SlowShipsDistanceWhenTheFastOneArrives(MoveOrder.Regular), 50_000f,
                       "in formation the fast ship keeps to the slow one's pace");
    }

    // a fleet one second into a move, its ships still turning toward the destination
    Fleet FleetTurningOntoAMove(MoveOrder order, out Ship fast, out Ship slow)
    {
        Fleet fleet = FleetOfAFastAndASlowShip(out fast, out slow);
        fleet.MoveTo(Destination, Start.DirectionToTarget(Destination), order);
        RunSimWhile((simTimeout: 1, fatal: false), body: () => UpdateFleet(fleet));
        UpdateFleet(fleet);
        foreach (Ship ship in new[] { fast, slow })
            Assert.IsTrue(ship.AI.OrderQueue.PeekFirst?.Plan == ShipAI.Plan.RotateToFaceMovePosition, "setup: the ship is still turning");
        return fleet;
    }

    [TestMethod]
    public void AFleetAtFullSpeedIsNotHeldForAFormationWarp()
    {
        Fleet fleet = FleetTurningOntoAMove(MoveOrder.Regular | MoveOrder.FullSpeed, out Ship fast, out Ship slow);
        Assert.IsFalse(fleet.InFormationMove, "a fleet at full speed is not on a formation move");
        foreach (Ship ship in new[] { fast, slow })
            AssertEqual(WarpStatus.ReadyToWarp, ship.ShipEngines.ReadyForFormationWarp, "a turning ship does not hold back a formation warp it is not in");
    }

    [TestMethod]
    public void AFleetInFormationWaitsForItsTurningShipsBeforeItWarps()
    {
        Fleet fleet = FleetTurningOntoAMove(MoveOrder.Regular, out Ship fast, out Ship slow);
        Assert.IsTrue(fleet.InFormationMove, "a fleet in formation is on a formation move");
        foreach (Ship ship in new[] { fast, slow })
            AssertEqual(WarpStatus.WaitingOrRecalling, ship.ShipEngines.ReadyForFormationWarp, "its turning ships hold back the fleet's warp");
        Assert.IsFalse(fleet.ReadyForWarp, "so the fleet waits");
    }

    static int CountPlans(Ship ship, ShipAI.Plan plan)
    {
        int count = 0;
        foreach (ShipAI.ShipGoal goal in ship.AI.OrderQueue.ToArray())
            if (goal.Plan == plan)
                ++count;
        return count;
    }

    // a fleet sent to a point midway, with its destination queued behind it
    Fleet FleetOnATwoLegRoute(MoveOrder order, out Ship fast, out Ship slow)
    {
        Fleet fleet = FleetOfAFastAndASlowShip(out fast, out slow);
        Vector2 dir = Start.DirectionToTarget(Destination);
        fleet.MoveTo(Midway, dir, order);
        fleet.MoveTo(Destination, dir, order | MoveOrder.AddWayPoint);
        return fleet;
    }

    [TestMethod]
    public void AFullSpeedRouteKeepsItsOrderOnEveryLegAndStopsOnlyAtTheEnd()
    {
        FleetOnATwoLegRoute(MoveOrder.Regular | MoveOrder.FullSpeed, out Ship fast, out Ship slow);
        foreach (Ship ship in new[] { fast, slow })
        {
            foreach (ShipAI.ShipGoal goal in ship.AI.OrderQueue.ToArray())
                Assert.IsTrue(goal.MoveOrder.IsSet(MoveOrder.FullSpeed), $"every leg is at full speed, but {goal.Plan} is {goal.MoveOrder}");
            AssertEqual(1, CountPlans(ship, ShipAI.Plan.MakeFinalApproach), "a ship at full speed stops only at the end of its route");
            Assert.IsTrue(ship.AI.MovesAtFullSpeed, "the ship knows its move is at full speed");
            Assert.IsFalse(ship.AI.MovesInFormation, "so it does not keep to the fleet's pace");
        }
    }

    [TestMethod]
    public void AFleetRouteInFormationReformsAtEachWaypoint()
    {
        FleetOnATwoLegRoute(MoveOrder.Regular, out Ship fast, out Ship slow);
        foreach (Ship ship in new[] { fast, slow })
        {
            AssertEqual(2, CountPlans(ship, ShipAI.Plan.MakeFinalApproach), "a fleet in formation stops at the waypoint to reform");
            Assert.IsTrue(ship.AI.MovesInFormation, "and keeps to the fleet's pace");
        }
    }

    // a fleet ship sent off its fleet's move to resupply, and done with it at once
    Ship ShipBackFromResupplyOnAMove(MoveOrder order)
    {
        Planet planet = AddDummyPlanetToEmpire(Start + new Vector2(0f, 50_000f), Player);
        Fleet fleet = FleetOfAFastAndASlowShip(out Ship fast, out _);
        fleet.MoveTo(Destination, Start.DirectionToTarget(Destination), order);
        fast.AI.OrderResupply(planet, clearOrders: false);
        AssertEqual(AIState.Resupply, fast.AI.State, "setup: the ship goes to resupply");
        fast.AI.TerminateResupplyIfDone(SupplyType.All, terminateIfEnemiesNear: false);
        AssertEqual(AIState.FormationMoveTo, fast.AI.State, "setup: done resupplying, it rejoins its fleet's move");
        return fast;
    }

    [TestMethod]
    public void AShipBackFromResupplyRejoinsAFullSpeedMoveAtFullSpeed()
    {
        Ship ship = ShipBackFromResupplyOnAMove(MoveOrder.Regular | MoveOrder.FullSpeed);
        Assert.IsTrue(ship.AI.MovesAtFullSpeed, "the ship flies back to its place at full speed");
        Assert.IsFalse(ship.AI.MovesInFormation, "and does not keep to the fleet's pace");
    }

    [TestMethod]
    public void AShipBackFromResupplyRejoinsAFormationMoveInFormation()
    {
        Ship ship = ShipBackFromResupplyOnAMove(MoveOrder.Regular);
        Assert.IsTrue(ship.AI.MovesInFormation, "the ship flies back to its place at the fleet's pace");
    }

    // the move order a right-click gives with these keys held, and the stance a right-click on a planet gives
    (MoveOrder move, MoveOrder planetStance) OrdersWithKeysHeld(params Keys[] keys)
    {
        try
        {
            foreach (Keys key in keys)
                MockInput.KeysDown.Add(key);
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
            var commands = new ShipMoveCommands(Universe);
            return (commands.GetMoveOrderType(), commands.GetStanceType());
        }
        finally
        {
            MockInput.KeysDown.Clear();
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
        }
    }

    [TestMethod]
    public void CtrlAndAltGiveAFullSpeedMoveToASelectedFleet()
    {
        Universe.SelectedFleet = FleetOfAFastAndASlowShip(out _, out _);
        (MoveOrder move, MoveOrder planetStance) = OrdersWithKeysHeld(Keys.LeftControl, Keys.LeftAlt);
        Assert.IsTrue(move.IsSet(MoveOrder.FullSpeed) && move.IsSet(MoveOrder.Regular), $"Ctrl and Alt move at full speed in the regular stance, not {move}");
        Assert.IsFalse(move.IsSet(MoveOrder.Aggressive) || move.IsSet(MoveOrder.StandGround), $"and in no other stance, not {move}");
        AssertEqual(MoveOrder.Aggressive, planetStance, "a right-click on a planet with Ctrl and Alt still orbits it in the aggressive stance");

        (move, _) = OrdersWithKeysHeld(Keys.LeftShift, Keys.LeftControl, Keys.LeftAlt);
        Assert.IsTrue(move.IsSet(MoveOrder.FullSpeed) && move.IsSet(MoveOrder.AddWayPoint), $"Shift queues a full speed move, not {move}");

        (move, _) = OrdersWithKeysHeld(Keys.LeftControl);
        AssertEqual(MoveOrder.Regular | MoveOrder.Aggressive, move, "Ctrl alone still moves in the aggressive stance");
        (move, _) = OrdersWithKeysHeld(Keys.LeftAlt);
        AssertEqual(MoveOrder.Regular | MoveOrder.StandGround, move, "Alt alone still moves in the stand-ground stance");
    }

    [TestMethod]
    public void CtrlAndAltMoveShipsOutsideAFleetInTheAggressiveStanceAsBefore()
    {
        Assert.IsNull(Universe.SelectedFleet, "setup: no fleet is selected");
        (MoveOrder move, _) = OrdersWithKeysHeld(Keys.LeftControl, Keys.LeftAlt);
        AssertEqual(MoveOrder.Regular | MoveOrder.Aggressive, move, "without a fleet selected, Ctrl and Alt move as Ctrl does");
    }
}
