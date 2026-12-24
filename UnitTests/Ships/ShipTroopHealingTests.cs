using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// Troops aboard a ship heal. Each turn, in space combat too, a ship's sickbays heal its infantry squads, its hangar
/// crews mend its vehicle squads, sickbay or not, and an infantry squad its sickbays do not reach heals on its own
/// (3603, 3608, 3609, 3631); none heals while boarders are aboard (3633). What the sickbays have left heals the infantry
/// aboard the other ships of its fleet within its sensor range, a hospital ship with none aboard as well, though not
/// while it fights boarders (3575, 3576). A colony heals the squads of every ship in its supply range, infantry and
/// vehicles, once the ship's combat is over (3615). A heal that finds every troop healthy is remembered, so later heals
/// skip the ship until a troop arrives, is hurt, levels up or changes sides.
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

    static string Vehicle => ResourceManager.TroopTypes.First(t => ResourceManager.GetTroopTemplate(t, out Troop body) && body.IsVehicle);

    // the ship's squads replaced by these, each at half its HP
    Troop[] Aboard(Ship ship, params string[] troopTypes)
    {
        ship.KillAllTroops();
        var squads = new Troop[troopTypes.Length];
        for (int i = 0; i < squads.Length; ++i)
        {
            squads[i] = ResourceManager.CreateTroop(troopTypes[i], Player);
            foreach (TroopUnit unit in squads[i].Units)
                unit.HP = squads[i].UnitMaxHP * 0.5f;
            squads[i].LandOnShip(ship);
            Assert.IsTrue(squads[i].IsWounded, "setup: the squad is wounded");
        }
        Assert.AreEqual(squads.Length, ship.GetOurTroops().Count, "setup: only these squads aboard");
        return squads;
    }

    static void AssertHealedBy(float points, Troop squad, float before, string message)
        => AssertEqual(0.001f, before + points * Troop.HPPerStrength, squad.HP, message);

    TestShip Hospital()
    {
        TestShip hospital = StoppedAt(new Vector2(-200_000));
        Fleet fleet = Player.CreateFleet(1, null);
        fleet.AddShip(hospital);
        return hospital;
    }

    TestShip Mate(Ship hospital, float apart, bool inFleet = true)
    {
        TestShip mate = StoppedAt(hospital.Position + new Vector2(apart, 0f));
        if (inFleet)
            hospital.Fleet.AddShip(mate);
        return mate;
    }

    // a turn of the ship's troops, then one step of the universe, which hands over the fleet heals
    void Turn(Ship ship, float healPerTurn)
    {
        TroopTurn(ship, healPerTurn);
        RunObjectsSim(TestSimStep);
    }

    void TroopTurn(Ship ship, float healPerTurn)
    {
        ship.HealPerTurn = healPerTurn;
        MethodInfo update = typeof(Ship).GetMethod("UpdateTroops", BindingFlags.Instance | BindingFlags.NonPublic);
        update!.Invoke(ship, new object[] { new FixedSimTime((float)UState.P.TurnTimer) });
    }

    [TestMethod]
    public void ASickbayHealsItsTroopsInSpaceCombat()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        ship.InCombat = true;
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.HP;

        Turn(ship, healPerTurn: 5f);

        Assert.IsTrue(troop.HP > before, "its sickbay heals the troop during the ship's combat");
    }

    [TestMethod]
    public void AColonyHealsTroopsAboardOnceTheShipsCombatIsOver()
    {
        TestShip ship = StoppedAt(Homeworld.Position + new Vector2(3000, 0));
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.HP;

        ship.InCombat = true;
        Homeworld.GeodeticManager.AffectNearbyShips();
        AssertEqual(0.001f, before, troop.HP, "the colony does not heal it during the ship's combat");

        ship.InCombat = false;
        Homeworld.GeodeticManager.AffectNearbyShips();
        Assert.IsTrue(troop.HP > before, "it does once the combat is over");
    }

    [TestMethod]
    public void ASickbayHealsTheTroopsAboardItsFleetsShipsWithinItsSensorRange()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        hospital.HealTroops(5f);
        Assert.IsTrue(hospital.TroopsAllHealthy, "setup: a heal found the hospital's own troops all healthy, as on every turn after its first");
        Troop troop = Wound(mate, 0, 3f);
        float before = troop.HP;

        Turn(hospital, healPerTurn: 5f);

        Assert.IsTrue(troop.HP > before, "the hospital's sickbay heals a troop aboard another ship of its fleet");
    }

    [TestMethod]
    public void ASickbayHealsNoShipBeyondItsSensorRangeNorOutsideItsFleet()
    {
        TestShip hospital = Hospital();
        TestShip far = Mate(hospital, hospital.SensorRange + 5000f);
        TestShip stranger = Mate(hospital, 2000f, inFleet: false);
        TestShip near = Mate(hospital, 3000f);
        Troop farTroop = Wound(far, 0, 3f);
        Troop strangerTroop = Wound(stranger, 0, 3f);
        Troop nearTroop = Wound(near, 0, 3f);
        float farBefore = farTroop.HP;
        float strangerBefore = strangerTroop.HP;
        float nearBefore = nearTroop.HP;

        Turn(hospital, healPerTurn: 5f);

        Assert.IsTrue(nearTroop.HP > nearBefore, "setup: a near ship of its fleet is healed");
        AssertEqual(0.001f, farBefore, farTroop.HP, "a ship of its fleet beyond its sensor range is not healed");
        AssertEqual(0.001f, strangerBefore, strangerTroop.HP, "nor a ship near it outside its fleet");
    }

    [TestMethod]
    public void AShipOfTheFleetFightingBoardersIsPassedOverForTheNext()
    {
        TestShip hospital = Hospital();
        TestShip boarded = Mate(hospital, 2000f);
        TestShip next = Mate(hospital, 3000f);
        Troop boardedTroop = Wound(boarded, 0, 3f);
        Troop nextTroop = Wound(next, 0, 3f);
        ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(boarded);
        Assert.IsTrue(boarded.TroopsAreBoardingShip, "setup: boarders aboard the first ship of the fleet");
        float boardedBefore = boardedTroop.HP;
        float nextBefore = nextTroop.HP;

        Turn(hospital, healPerTurn: 1f);

        Assert.IsTrue(boardedTroop.HP <= boardedBefore, "the ship fighting boarders gets no turn heal");
        Assert.IsTrue(nextTroop.HP > nextBefore, "and the point goes on to the next ship of the fleet");
    }

    [TestMethod]
    public void BoardersLandingOnTheHospitalBeforeTheHandOverKeepItsSickbayForItsCrew()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        Troop troop = Wound(mate, 0, 3f);
        float before = troop.HP;

        TroopTurn(hospital, healPerTurn: 5f);
        ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(hospital);
        RunObjectsSim(TestSimStep);

        AssertEqual(0.001f, before, troop.HP, "boarders arrived after its turn, before its points were handed over");
    }

    [TestMethod]
    public void ASickbayHealsItsOwnShipsTroopsBeforeItsFleets()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        Troop ours = Wound(hospital, 0, 3f);
        Troop[] theirs = { Wound(mate, 0, 3f), Wound(mate, 1, 3f) };
        float oursBefore = ours.HP;
        float[] theirsBefore = { theirs[0].HP, theirs[1].HP };

        Turn(hospital, healPerTurn: 2f);

        Assert.IsTrue(ours.HP > oursBefore, "one of its two points heals its own troop");
        int healed = (theirs[0].HP > theirsBefore[0] ? 1 : 0) + (theirs[1].HP > theirsBefore[1] ? 1 : 0);
        Assert.AreEqual(1, healed, "and the one left heals one troop of the fleet");
    }

    [TestMethod]
    public void AHospitalShipWithNoTroopsAboardHealsItsFleet()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        hospital.KillAllTroops();
        Assert.AreEqual(0, hospital.GetOurTroops().Count, "setup: no troops aboard the hospital");
        Troop troop = Wound(mate, 0, 3f);
        float before = troop.HP;

        Turn(hospital, healPerTurn: 5f);

        Assert.IsTrue(troop.HP > before, "its sickbay still heals the fleet");
    }

    [TestMethod]
    public void ASickbayFightingBoardersHealsNoneOfItsFleet()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(hospital);
        Assert.IsTrue(hospital.TroopsAreBoardingShip, "setup: boarders aboard the hospital");
        Troop troop = Wound(mate, 0, 3f);
        float before = troop.HP;

        Turn(hospital, healPerTurn: 5f);

        AssertEqual(0.001f, before, troop.HP, "its sickbay tends its own fight, not the fleet");
    }

    [TestMethod]
    public void AColonyHealsTroopsAboardAShipWithoutASickbay()
    {
        TestShip ship = StoppedAt(Homeworld.Position + new Vector2(3000, 0));
        Assert.AreSame(Homeworld.System, ship.System, "setup: the ship is in the colony's system");
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.HP;

        Homeworld.GeodeticManager.AffectNearbyShips();

        Assert.IsTrue(troop.HP > before, "the colony's supply heals the troop");
    }

    [TestMethod]
    public void AnInfantrySquadHealsOnAShipWithNoSickbayInSpaceCombatToo()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        ship.InCombat = true;
        Troop marine = Aboard(ship, "Space Marine")[0];
        float before = marine.HP;

        Turn(ship, healPerTurn: 0f);

        AssertHealedBy(Ship.InfantryHealAboard, marine, before, "far from any colony and in combat, it heals on its own");
    }

    [TestMethod]
    public void HangarCrewsMendAVehicleSquadAndTheSickbayHealsTheInfantry()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop[] squads = Aboard(ship, Vehicle, "Space Marine");
        float vehicleBefore = squads[0].HP;
        float marineBefore = squads[1].HP;

        Turn(ship, healPerTurn: 1f);

        AssertHealedBy(Ship.VehicleHealAboard, squads[0], vehicleBefore, "the hangar crews mend the vehicle squad on a ship with a sickbay too");
        AssertHealedBy(1f, squads[1], marineBefore, "and the sickbay's one point passes it over for the infantry squad after it");
    }

    [TestMethod]
    public void AVehicleSquadStillWoundedAfterATurnIsMendedTheNext()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop vehicles = Aboard(ship, Vehicle)[0];
        TroopTurn(ship, healPerTurn: 0f);
        Assert.IsTrue(vehicles.IsWounded, "setup: still wounded after a turn");
        float before = vehicles.HP;

        TroopTurn(ship, healPerTurn: 0f);

        AssertHealedBy(Ship.VehicleHealAboard, vehicles, before, "the crews mend it again");
    }

    [TestMethod]
    public void AnInfantrySquadItsShipsSickbaysDoNotReachHealsOnItsOwn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop[] marines = Aboard(ship, "Space Marine", "Space Marine");
        float firstBefore = marines[0].HP;
        float secondBefore = marines[1].HP;

        Turn(ship, healPerTurn: 1f);

        AssertHealedBy(1f, marines[0], firstBefore, "the sickbay's one point heals the first");
        AssertHealedBy(Ship.InfantryHealAboard, marines[1], secondBefore, "the second heals as on a ship with no sickbay");
    }

    [TestMethod]
    public void ASickbayHealsNoVehicleSquadAboardItsFleetsShips()
    {
        TestShip hospital = Hospital();
        TestShip mate = Mate(hospital, 2000f);
        TestShip next = Mate(hospital, 3000f);
        hospital.KillAllTroops();
        Troop vehicles = Aboard(mate, Vehicle)[0];
        Troop marines = Aboard(next, "Space Marine")[0];
        float vehiclesBefore = vehicles.HP;
        float marinesBefore = marines.HP;

        Turn(hospital, healPerTurn: 1f);

        AssertEqual(0.001f, vehiclesBefore, vehicles.HP, "the hospital's sickbay does not heal a vehicle squad of its fleet");
        AssertHealedBy(1f, marines, marinesBefore, "its point goes on to the infantry squad aboard the next ship");

        TroopTurn(mate, healPerTurn: 0f);
        AssertHealedBy(Ship.VehicleHealAboard, vehicles, vehiclesBefore, "passed over, the vehicle squad is still mended by its own ship's crews");
    }

    [TestMethod]
    public void AColonyHealsTheVehicleSquadsAboardToo()
    {
        TestShip ship = StoppedAt(Homeworld.Position + new Vector2(3000, 0));
        Troop vehicles = Aboard(ship, Vehicle)[0];
        float before = vehicles.HP;

        Homeworld.GeodeticManager.AffectNearbyShips();

        Assert.IsTrue(vehicles.HP > before, "the colony's supply heals a vehicle squad as well");
    }

    [TestMethod]
    public void NoSquadHealsAboardAShipFightingBoarders()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop vehicles = Aboard(ship, Vehicle)[0];
        ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(ship);
        Assert.IsTrue(ship.TroopsAreBoardingShip, "setup: boarders aboard");
        float before = vehicles.HP;

        TroopTurn(ship, healPerTurn: 0f);

        AssertEqual(0.001f, before, vehicles.HP, "the hangar crews do not mend it during the fight");
    }

    [TestMethod]
    public void AHealOfLessThanOnePointHealsNothing()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.HP;

        ship.HealTroops(0.5f);

        AssertEqual(0.001f, before, troop.HP, "a total below 1 heals no troop");
    }

    [TestMethod]
    public void ATroopHurtAboardIsHealedAgain()
    {
        TestShip ship = HealthyShip();
        Troop troop = Wound(ship, 0, 3f);
        float before = troop.HP;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.HP > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void AWoundedTroopArrivingAboardIsHealed()
    {
        TestShip ship = HealthyShip();
        Troop troop = ResourceManager.CreateTroop("Wyvern", Player);
        troop.DamageUnits(3f);
        troop.LandOnShip(ship);
        float before = troop.HP;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.HP > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopLevelingUpAboardIsHealedToItsNewMax()
    {
        TestShip ship = HealthyShip();
        Troop troop = OurTroop(ship, 0);
        Assert.AreEqual(0, troop.Level, "setup: a new troop levels up on its first win");
        troop.LevelUp();
        Assert.IsTrue(troop.IsWounded, "setup: its max rose with its level");
        float before = troop.HP;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.HP > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopChangingSidesAboardIsHealedToItsNewMax()
    {
        TestShip ship = HealthyShip();
        Troop troop = OurTroop(ship, 0);
        Enemy.data.Traits.GroundCombatModifier = Player.data.Traits.GroundCombatModifier + 0.5f;
        troop.ChangeLoyalty(Enemy);
        Assert.IsTrue(troop.IsWounded, "setup: its max rose with its new empire's bonus");
        float before = troop.HP;

        ship.HealTroops(5f);

        Assert.IsTrue(troop.HP > before, "the heal looks at the troops again");
    }

    [TestMethod]
    public void ATroopStillWoundedAfterAHealIsHealedNextTurn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Troop troop = Wound(ship, 0, 3f);
        ship.HealTroops(1f);
        float before = troop.HP;

        ship.HealTroops(1f);

        Assert.IsTrue(troop.HP > before, "it heals on until full");
    }

    [TestMethod]
    public void ATroopTheHealDidNotReachIsHealedNextTurn()
    {
        TestShip ship = StoppedAt(new Vector2(-200_000));
        Wound(ship, 0, 1f);
        Troop second = Wound(ship, 1, 1f);
        ship.HealTroops(1f);
        float before = second.HP;

        ship.HealTroops(1f);

        Assert.IsTrue(second.HP > before, "the next heal reaches it");
    }
}
