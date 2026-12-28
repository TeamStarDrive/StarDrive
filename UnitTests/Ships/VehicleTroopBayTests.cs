using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// A vehicle squad rides in a troop bay, one squad to a working bay, its ship's vehicle squads aboard, out in its
/// assault shuttles and on their way taking a bay each (3632, 3636). A colony loading its troops onto a ship in its
/// orbit, a ship calling troop ships to it and a squad that leaves a ship send a vehicle squad only to a ship with a
/// bay free for it, and a ship refuses a vehicle squad arriving when its bays are taken, as a full ship refuses any
/// squad (3634, 3635).
/// </summary>
[TestClass]
public class VehicleTroopBayTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string NoBays = "TEST_Heavy Carrier mk1";
    readonly Planet Homeworld;

    public VehicleTroopBayTests()
    {
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip, Player.data.DefaultAssaultShuttle, Carrier, NoBays);
        UState.Objects.EnableParallelUpdate = false;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player, new Vector2(205_000), explored: true);
        Homeworld.AutoBuildTroops = true;
    }

    static string Vehicle => ResourceManager.TroopTypes.First(t => ResourceManager.GetTroopTemplate(t, out Troop body)
                                                                   && body.IsVehicle && !body.IsAirborne && body.UnitSpeed > 0f
                                                                   && ResourceManager.AnyTechUnlocksTroop(t));

    Troop OnPlanet(string troopType)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, Player);
        Assert.IsTrue(troop.TryLandTroop(Homeworld), "setup: the planet holds the squad");
        troop.LandedThisTurn = false;
        return troop;
    }

    Ship ShipAt(string design, Vector2 position, params string[] aboard)
    {
        Ship ship = SpawnShip(design, Player, position);
        ship.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        ship.KillAllTroops();
        foreach (string troopType in aboard)
            ResourceManager.CreateTroop(troopType, Player).LandOnShip(ship);
        return ship;
    }

    Vector2 Orbit(float distance) => Homeworld.Position + new Vector2(Homeworld.Radius + distance, 0);

    void Settle()
    {
        RunObjectsSim(TestSimStep);
        RunObjectsSim(TestSimStep);
    }

    [TestMethod]
    public void AColonyLoadsNoVehicleSquadOntoAShipWithNoTroopBay()
    {
        Troop vehicle = OnPlanet(Vehicle);
        Troop marines = OnPlanet("Space Marine");
        Ship ship = ShipAt(NoBays, Orbit(1000));
        Settle();
        Assert.IsFalse(ship.Carrier.HasTroopBays, "setup: a ship with barracks and no troop bay");

        Homeworld.GeodeticManager.AffectNearbyShips();

        Assert.IsTrue(Homeworld.Troops.Contains(vehicle), "the vehicle squad stays on the planet");
        Assert.AreSame(ship, marines.HostShip?.AI.EscortTarget, "the infantry squad flies to the ship");
    }

    [TestMethod]
    public void AColonyLoadsVehicleSquadsOnlyIntoTheShipsFreeTroopBays()
    {
        Troop[] vehicles = { OnPlanet(Vehicle), OnPlanet(Vehicle), OnPlanet(Vehicle) };
        Ship carrier = ShipAt(Carrier, Orbit(1000), Vehicle);
        Settle();
        AssertEqual(1, carrier.FreeTroopBays, "setup: one of its two troop bays is free");

        Homeworld.GeodeticManager.AffectNearbyShips();

        AssertEqual(1, vehicles.Count(v => v.HostShip?.AI.EscortTarget == carrier), "one vehicle squad flies to it, for its one free bay");
    }

    Ship IdleTroopShip(string troopType, Vector2 position)
    {
        Ship troopShip = ShipAt(Player.data.DefaultTroopShip, position, troopType);
        return troopShip;
    }

    [TestMethod]
    public void AShipCallingForTroopsTakesVehicleSquadsOnlyForItsFreeTroopBays()
    {
        Ship carrier = ShipAt(Carrier, new Vector2(-200_000), Vehicle);
        Ship[] tanks = { IdleTroopShip(Vehicle, new Vector2(-198_000)), IdleTroopShip(Vehicle, new Vector2(-197_000)) };
        Ship marines = IdleTroopShip("Space Marine", new Vector2(-196_000));
        Settle();
        Assert.IsTrue(tanks.All(t => t.IsIdleSingleTroopship) && marines.IsIdleSingleTroopship, "setup: idle troop ships");
        AssertEqual(1, carrier.FreeTroopBays, "setup: one of its two troop bays is free");

        carrier.AI.ProcessResupply(ResupplyReason.LowTroops);

        AssertEqual(1, tanks.Count(t => t.AI.State == AIState.RebaseToShip && t.AI.EscortTarget == carrier),
                    "one vehicle squad is called, for its one free bay");
        Assert.AreSame(carrier, marines.AI.EscortTarget, "and the infantry squad, past the second vehicle squad");
    }

    [TestMethod]
    public void AShipWithNoFreeTroopBayCallingForTroopsHasNoVehicleSquadLaunchedFromAPlanet()
    {
        Troop vehicle = OnPlanet(Vehicle);
        Troop marines = OnPlanet("Space Marine");
        Ship carrier = ShipAt(Carrier, Orbit(1000), Vehicle, Vehicle);
        Settle();
        AssertEqual(0, carrier.FreeTroopBays, "setup: its troop bays are taken");

        carrier.AI.ProcessResupply(ResupplyReason.LowTroops);

        Assert.IsTrue(Homeworld.Troops.Contains(vehicle), "the vehicle squad stays on the planet");
        Assert.AreSame(carrier, marines.HostShip?.AI.EscortTarget, "the infantry squad is launched to it");
    }

    [TestMethod]
    public void ASquadLeavingAShipTakesAVehicleSquadOnlyToAShipWithAFreeTroopBay()
    {
        Ship leaving = ShipAt(NoBays, new Vector2(-200_000), Vehicle, "Space Marine");
        Ship taken = ShipAt(Carrier, new Vector2(-198_500), Vehicle, Vehicle);
        Ship free = ShipAt(Carrier, new Vector2(-197_500));
        Settle();
        AssertEqual(0, taken.FreeTroopBays, "setup: the nearer carrier's troop bays are taken");
        Troop vehicle = leaving.GetOurTroops()[0];
        Assert.IsTrue(vehicle.IsVehicle, "setup: the vehicle squad leaves first");

        leaving.DisengageExcessTroops(1);

        Ship shuttle = vehicle.HostShip;
        Assert.IsTrue(shuttle != null && shuttle != leaving, "setup: it left in an assault shuttle");
        Assert.IsTrue(free.Carrier.AllTroopBays.Any(b => b.TryGetHangarShip(out Ship s) && s == shuttle),
                      "it rebases into the farther carrier's free troop bay");
    }

    [TestMethod]
    public void AShipRefusesAVehicleSquadArrivingWhenItsTroopBaysAreTaken()
    {
        Ship taken = ShipAt(Carrier, new Vector2(-200_000), Vehicle, Vehicle);
        Ship free = ShipAt(Carrier, new Vector2(-180_000), Vehicle);
        Ship toTaken = IdleTroopShip(Vehicle, taken.Position + new Vector2(50, 0));
        Ship toFree = IdleTroopShip(Vehicle, free.Position + new Vector2(50, 0));
        Settle();
        toTaken.AI.OrderRebaseToShip(taken);
        toFree.AI.OrderRebaseToShip(free);

        RunObjectsSim(TestSimStep);

        Assert.IsTrue(toFree.AI.State == AIState.RebaseToShip && toFree.AI.EscortTarget == free, "setup: one with a free bay is not turned away");
        Assert.IsFalse(toTaken.AI.State == AIState.RebaseToShip && toTaken.AI.EscortTarget == taken,
                       "one whose bays are taken turns it away, to rebase elsewhere");
    }

    [TestMethod]
    public void AVehicleSquadFindingTheLastTroopBayTakenAtTouchdownTakesOffWithItAndRebasesElsewhere()
    {
        Ship carrier = ShipAt(Carrier, new Vector2(-200_000), Vehicle);
        Ship tank = IdleTroopShip(Vehicle, carrier.Position - new Vector2(LandShip.BoardingRange(carrier) + 1000f, 0));
        Settle();
        tank.AI.OrderRebaseToShip(carrier);
        RunSimWhile((simTimeout: 30, fatal: true), () => !tank.IsLanding);

        ResourceManager.CreateTroop(Vehicle, Player).LandOnShip(carrier);
        Assert.IsTrue(carrier.TroopCount < carrier.TroopCapacity && !carrier.TakesVehicleSquadNow,
                      "setup: another vehicle squad takes the last bay while it lands, leaving room");
        RunSimWhile((simTimeout: 10, fatal: true), () => tank.IsLanding);

        Assert.IsTrue(tank is { Active: true, IsLaunching: true } && tank.CarriesVehicleSquad, "it takes off again with its squad");
        AssertEqual(2, carrier.GetOurTroops().Count(t => t.IsVehicle), "one vehicle squad to a bay");
        RunSimWhile((simTimeout: 10, fatal: true), () => tank.IsLaunching);
        RunObjectsSim(TestSimStep);
        Assert.IsFalse(tank.AI.State == AIState.RebaseToShip && tank.AI.EscortTarget == carrier, "and rebases elsewhere");
    }

    [TestMethod]
    public void AVehicleSquadBoundForAHomeShipWithNoTroopBayFreeStaysOnTheColony()
    {
        Ship carrier = ShipAt(Carrier, Orbit(1000), Vehicle, Vehicle);
        Troop vehicle = OnPlanet(Vehicle);
        Settle();
        vehicle.RefitHome = carrier;
        Assert.IsTrue(carrier.TroopCount < carrier.TroopCapacity && !carrier.HasFreeTroopBay, "setup: its home has room and no troop bay free");

        Player.StartMarkedRefits();

        Assert.IsTrue(Homeworld.Troops.Contains(vehicle), "it stays on the colony, as with no room at its home");
        Assert.IsNull(vehicle.RefitHome, "and is no longer bound for it");
    }
}
