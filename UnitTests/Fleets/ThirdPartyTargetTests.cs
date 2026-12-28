using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Commands.Goals;
using Ship_Game.Empires.Components;
using Ship_Game.Fleets;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Fleets;

/// <summary>
/// An AI war fleet keeps out of a fight between its enemy and a third empire hostile to it. The war's pick of
/// targets passes over a system where it knows such an empire's armed ships are. A fleet about to go in waits
/// outside while they are there, unless it is at war with them all and strong enough for everyone, and after two
/// minutes it moves on to the enemy's planet in a nearby system without them. A fleet that went in stays. On its way,
/// in its fight, holding for a third party or investigating, a fleet weighs only three quarters of the force there,
/// so it keeps its task against a force it could not take on whole.
/// </summary>
[TestClass]
public class ThirdPartyTargetTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string Bomber = "Neutron Bomber Mk1";
    const string ResearchStation = "Basic Research Station";
    const string Constructor = "Terran Constructor";
    readonly Planet Target;

    public ThirdPartyTargetTests()
    {
        LoadStarterShips(Warship, Bomber, ResearchStation, Constructor);
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        LoadStarterShips(Enemy.data.DefaultTroopShip);
        Enemy.AddBuildableShip(ResourceManager.Ships.GetDesign(Constructor)); // a fleet heading for a new target sends a constructor for its projector
        UState.Objects.EnableParallelUpdate = false;
        UState.Events.Disabled = true;
        UState.P.TurnTimer = 5;
        Player.TotalScore = Enemy.TotalScore = 100;
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, Enemy.AllFleetReadyShips()); // set by the empire's turn in a game
        Target = AddDummyPlanetToEmpire(new Vector2(400_000), Player);
    }

    static object Call(object instance, string method, params object[] args)
        => instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, args);

    void HostileThirdEmpire()
    {
        Relationship rel = Enemy.GetRelations(ThirdMajor);
        rel.CanAttack = true;
        rel.IsHostile = true;
        Assert.IsTrue(Enemy.IsEmpireHostile(ThirdMajor) && !Enemy.IsAtWarWith(ThirdMajor), "setup: the third empire is hostile, not at war");
    }

    void AtWarWithThirdEmpire()
    {
        Enemy.AI.DeclareWarOn(ThirdMajor, WarType.BorderConflict);
        Assert.IsTrue(Enemy.IsEmpireHostile(ThirdMajor) && Enemy.IsAtWarWith(ThirdMajor), "setup: at war with the third empire");
    }

    // ships the attacking empire has seen, placed in the system around pos
    Ship[] SeenAt(Vector2 pos, SolarSystem system, Empire owner, int count = 1, string design = Warship)
    {
        var ships = new Ship[count];
        for (int i = 0; i < count; ++i)
        {
            ships[i] = SpawnShip(design, owner, pos + new Vector2(0f, 1000f * i));
            ships[i].SetSystem(system);
            Enemy.Threats.SetSeen(ships[i], fromBackgroundThread: false);
        }
        Enemy.Threats.Update(new FixedSimTime(2f));
        return ships;
    }

    Ship[] SeenBeside(Planet p, Empire owner, int count = 1, string design = Warship)
        => SeenAt(p.Position + new Vector2(5000f, 0f), p.System, owner, count, design);

    Vector2 Rally => Target.System.Position + new Vector2(Target.System.Radius * 2f, 0f);

    Fleet AttackFleet(int warships, Vector2 at, out MilitaryTask task, MilitaryTask.TaskType type = MilitaryTask.TaskType.AssaultPlanet,
                      string design = Warship)
    {
        var fleet = new Fleet(UState, Enemy);
        task = new MilitaryTask(Target, Enemy, fleet, MilitaryTaskImportance.Normal) { Type = type };
        fleet.FleetTask = task;
        fleet.AddShip(SpawnShip(Enemy.data.DefaultTroopShip, Enemy, at));
        for (int i = 0; i < warships; ++i)
            fleet.AddShip(SpawnShip(design, Enemy, at + new Vector2(0f, 1000f * (i + 1))));
        fleet.TaskStep = 5;
        return fleet;
    }

    // as a fleet on its task weighs the force there
    bool CanBeatEveryoneThere(Fleet fleet)
        => Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), Enemy.Threats.GetWeightedHostileStrengthAt(Target.Position, 100_000f) * Fleet.StayInFightEnemyShare);

    static void Assault(Fleet fleet, MilitaryTask task) => Call(fleet, "DoAssaultPlanet", task);

    static void AssertHolds(Fleet fleet, MilitaryTask task, int step, string message)
    {
        Assert.AreEqual(task, fleet.FleetTask, message + ": the fleet keeps its task");
        Assert.AreEqual(step, fleet.TaskStep, message + ": and does not go in");
        Assert.IsFalse(task.WentIn, message + ": and is not ordered in");
    }

    static void AssertGoesIn(Fleet fleet, MilitaryTask task, string message)
    {
        Assert.AreEqual(task, fleet.FleetTask, message + ": the fleet keeps its task");
        Assert.IsTrue(task.WentIn, message + ": and is ordered in");
    }

    Planet NearbyTarget(Vector2 pos)
    {
        Planet p = AddDummyPlanetToEmpire(pos, Player);
        Target.System.FiveClosestSystems = UState.GetFiveClosestSystems(Target.System);
        return p;
    }

    [TestMethod]
    public void AHostileThirdEmpiresWarshipInTheSystemIsAThirdParty()
    {
        HostileThirdEmpire();
        SeenBeside(Target, Player);
        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "the ships of the empire we attack are no third party");

        SeenBeside(Target, ThirdMajor);
        Assert.IsTrue(Enemy.HasThirdPartyIn(Target.System, Player, out bool allAtWar), "a hostile third empire's warship in the system is");
        Assert.IsFalse(allAtWar, "and we are not at war with it");
    }

    [TestMethod]
    public void AThirdEmpireAtPeaceIsNoThirdParty()
    {
        Assert.IsFalse(Enemy.IsEmpireHostile(ThirdMajor), "setup: at peace with the third empire");
        SeenBeside(Target, ThirdMajor);

        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "an empire that would not fight us is no third party");
    }

    [TestMethod]
    public void AThirdPartyMustBeInsideTheSystem()
    {
        HostileThirdEmpire();
        SolarSystem system = Target.System;
        SeenAt(system.Position + new Vector2(system.Radius + 800f, 0f), null, ThirdMajor);
        Assert.IsFalse(Enemy.HasThirdPartyIn(system, Player), "ships just past the system's edge, like a fleet waiting there, are outside it");

        SeenAt(system.Position + new Vector2(system.Radius - 800f, 0f), system, ThirdMajor);
        Assert.IsTrue(Enemy.HasThirdPartyIn(system, Player), "ships just inside the edge are in it");
    }

    [TestMethod]
    public void TheRemnantsAreNoThirdParty()
    {
        CreateAMinorFaction("Remnant");
        Assert.IsTrue(Faction.WeAreRemnants && Enemy.IsEmpireHostile(Faction), "setup: hostile Remnants");
        SeenBeside(Target, Faction);

        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "the Remnants are left to their own rule");
    }

    [TestMethod]
    public void PiratesAreNoThirdParty()
    {
        CreateAMinorFaction("Corsairs");
        Assert.IsTrue(Faction.WeArePirates && Enemy.IsEmpireHostile(Faction), "setup: hostile pirates");
        SeenBeside(Target, Faction);

        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "a pirate base in the system does not keep a war away from it");
    }

    [TestMethod]
    public void AResearchStationIsNoThirdParty()
    {
        AtWarWithThirdEmpire();
        Ship station = SeenBeside(Target, ThirdMajor, design: ResearchStation)[0];
        Assert.IsTrue(station.IsResearchStation && station.GetStrength() > 0f, "setup: an armed research station");
        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "a research station is no third party");

        SeenBeside(Target, ThirdMajor);
        Assert.IsTrue(Enemy.HasThirdPartyIn(Target.System, Player, out bool allAtWar), "a warship beside it is");
        Assert.IsTrue(allAtWar, "and we are at war with its empire");
    }

    Planet WarPicks(out GoalStep step)
    {
        var war = Enemy.GetRelations(Player).ActiveWar;
        Assert.IsNotNull(war, "setup: the enemy is at war with the player");
        war.ChangeWarType(WarType.ImperialistWar);
        var manager = new WarManager(Enemy, Player, WarType.ImperialistWar);
        step = (GoalStep)Call(manager, "SelectTargetSystems");
        Goal[] missions = Enemy.AI.FindGoals(g => g is WarMission);
        return missions.Length > 0 ? missions[0].TargetPlanet : null;
    }

    [TestMethod]
    public void TheWarsPickPassesOverASystemWithAThirdParty()
    {
        Planet other = AddDummyPlanetToEmpire(new Vector2(-600_000), Player);
        Enemy.WeightedCenter = Vector2.Zero;
        Assert.IsTrue(Enemy.GetPotentialTargetPlanets(Player, WarType.ImperialistWar, out Planet[] targets), "setup: there are targets");
        Planet first = Enemy.SortPlanetTargets(targets, WarType.ImperialistWar, Player)[0];
        Planet second = first == Target ? other : Target;
        HostileThirdEmpire();
        SeenBeside(first, ThirdMajor);

        Assert.AreEqual(second, WarPicks(out _), "the war picks the planet in a system without a third party over the one it would have picked");
    }

    [TestMethod]
    public void WithOnlyATargetWithAThirdPartyLeftTheWarWaits()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);

        Assert.IsNull(WarPicks(out GoalStep step), "no mission goes to the only target, where a third party is");
        Assert.AreEqual(GoalStep.GoToNextStep, step, "the war goes on to wait and pick again");
        Assert.IsTrue(Enemy.GetPotentialTargetPlanets(Player, WarType.ImperialistWar, out Planet[] targets), "the war still has targets");
        CollectionAssert.Contains(targets, Target, "the planet is still one of them, so the war is not seen as out of targets");
    }

    [TestMethod]
    public void AFleetAboutToGoInWaitsOutsideWhileAHostileThirdEmpireIsThere()
    {
        Fleet control = AttackFleet(6, Rally, out MilitaryTask controlTask);
        Assault(control, controlTask);
        AssertGoesIn(control, controlTask, "control: with no third party");

        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Assert.IsTrue(CanBeatEveryoneThere(fleet), "setup: the fleet could beat everyone there");

        Assault(fleet, task);
        AssertHolds(fleet, task, 5, "not at war with the third empire, the fleet waits however strong it is");
    }

    [TestMethod]
    public void AtWarWithTheThirdEmpireAFleetStrongEnoughForEveryoneGoesIn()
    {
        AtWarWithThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Assert.IsTrue(CanBeatEveryoneThere(fleet), "setup: the fleet can beat everyone there");

        Assault(fleet, task);
        AssertGoesIn(fleet, task, "at war with the third empire and strong enough");
    }

    [TestMethod]
    public void AtWarWithTheThirdEmpireAFleetTooWeakForEveryoneWaits()
    {
        AtWarWithThirdEmpire();
        SeenBeside(Target, ThirdMajor, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task);
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the fleet cannot beat everyone there");

        Assault(fleet, task);
        AssertHolds(fleet, task, 5, "at war but too weak for everyone");
    }

    [TestMethod]
    public void AfterTwoMinutesAFleetStillFacingTheThirdEmpireMovesOnToAnotherSystem()
    {
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);
        UState.StarDate += 2.3f;
        Assault(fleet, task);
        AssertHolds(fleet, task, 5, "short of two minutes, at five seconds a turn");
        Assert.AreEqual(Target, task.TargetPlanet, "and keeps its target");

        UState.StarDate += 0.2f;
        Assault(fleet, task);
        Assert.AreEqual(task, fleet.FleetTask, "after two minutes the fleet keeps its task");
        Assert.AreEqual(next, task.TargetPlanet, "and turns to the enemy's planet in a nearby system");
        Assert.AreEqual(next.Position, task.AO, "with its area of operation");
        Assert.AreEqual(2, fleet.TaskStep, "and heads there");
    }

    [TestMethod]
    public void TheNewTargetIsInASystemNoRemnantRaidIsHeadedFor()
    {
        Planet closer = NearbyTarget(new Vector2(400_000, 800_000));
        Planet farther = NearbyTarget(new Vector2(400_000, -200_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        SeenBeside(farther, Player, count: 4);
        Assert.IsTrue(Enemy.KnownEnemyStrengthIn(closer.System) < Enemy.KnownEnemyStrengthIn(farther.System),
            "setup: by known enemy strength alone the closer system would be picked");
        RemnantRaidOn(closer);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.AreEqual(farther, task.TargetPlanet, "the fleet passes over a nearby system a Remnant raid is headed for");
    }

    [TestMethod]
    public void TheNewTargetIsInASystemWithoutAThirdParty()
    {
        Planet closer = NearbyTarget(new Vector2(400_000, 800_000));
        Planet farther = NearbyTarget(new Vector2(400_000, -200_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        SeenBeside(closer, ThirdMajor);
        SeenBeside(farther, Player, count: 4);
        Assert.IsTrue(Enemy.KnownEnemyStrengthIn(closer.System) < Enemy.KnownEnemyStrengthIn(farther.System),
            "setup: by known enemy strength alone the closer system would be picked");
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.AreEqual(farther, task.TargetPlanet, "the fleet passes over a nearby system where the third empire is too");
    }

    [TestMethod]
    public void TheNewTargetIsInTheSystemWithTheLeastKnownEnemyStrength()
    {
        Planet closer = NearbyTarget(new Vector2(400_000, 800_000));
        Planet farther = NearbyTarget(new Vector2(400_000, -200_000));
        SeenBeside(closer, Player, count: 4);
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.AreEqual(farther, task.TargetPlanet, "of two nearby systems the fleet turns to the one with fewer known defenders");
    }

    [TestMethod]
    public void TheNewTargetIsTheSameEnemysPlanet()
    {
        Planet othersPlanet = AddDummyPlanetToEmpire(new Vector2(400_000, 800_000), ThirdMajor);
        Planet enemysPlanet = NearbyTarget(new Vector2(400_000, -200_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        CollectionAssert.Contains(Target.System.FiveClosestSystems, othersPlanet.System, "setup: the third empire's planet is nearby");

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.AreEqual(enemysPlanet, task.TargetPlanet, "the fleet turns to a planet of the empire it is at war with, not to another empire's");
    }

    Ship LoadedTroopShip(Vector2 at)
    {
        Ship ship = SpawnShip(Enemy.data.DefaultTroopShip, Enemy, at);
        ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(ship);
        return ship;
    }

    // troop ships with their troops aboard, waiting at home for a fleet
    Ship[] SpareTroopShips(int count)
    {
        var spare = new Ship[count];
        for (int i = 0; i < count; ++i)
            spare[i] = LoadedTroopShip(new Vector2(-800_000f, 1000f * i));
        var pool = new Array<Ship>();
        pool.AddRange(spare);
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, pool);
        return spare;
    }

    void TroopsAboard(Fleet fleet, int ships)
    {
        for (int i = 0; i < ships; ++i)
            fleet.AddShip(LoadedTroopShip(Rally - new Vector2(1000f * (i + 1), 0f)));
    }

    static void WearDownTo(Troop troop, float strength)
    {
        float share = strength / troop.Strength;
        Assert.IsTrue(share > 0f && share <= 1f, $"setup: {troop.Name} wears down from {troop.Strength} to {strength}");
        foreach (TroopUnit unit in troop.Units)
            unit.HP *= share * share;
    }

    static float TroopStrengthOf(Fleet fleet)
    {
        float strength = 0f;
        foreach (Ship s in fleet.Ships)
            strength += s.Carrier.PlanetAssaultStrength;
        return strength;
    }

    // ships join their empire's ship list on the next game update, which these tests do not run; free troop ships are called up from it
    void OwnedByTheEnemy(params Ship[] ships)
    {
        foreach (Ship s in ships)
            Enemy.EmpireShips.Add(s);
        Enemy.EmpireShips.UpdatePublicLists();
        Assert.AreEqual(ships.Length, Enemy.OwnedShips.Count, "setup: the free troop ships are on the empire's list");
    }

    static int JoinedFleet(Ship[] ships, Fleet fleet)
    {
        int joined = 0;
        foreach (Ship s in ships)
            if (s.Fleet == fleet)
                ++joined;
        return joined;
    }

    // holds outside a target with a third party for two minutes, then turns to the next
    void WaitAndTurn(Fleet fleet, MilitaryTask task)
    {
        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);
    }

    [TestMethod]
    public void AFleetTurningToANewTargetTakesMoreTroopsWhenItsEmpireHasThem()
    {
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Ship[] spare = SpareTroopShips(10);
        Assert.IsTrue(Enemy.ShipsReadyForFleet.InvasionTroopStrengthOn(next) > 60f, "setup: troops enough for a planet with no defenders wait at home");

        WaitAndTurn(fleet, task);

        Assert.AreEqual(next, task.TargetPlanet, "setup: the fleet turns to another planet");
        Assert.IsTrue(JoinedFleet(spare, fleet) > 0, "and takes troops waiting at home for it, having none aboard");
    }

    [TestMethod]
    public void AFleetWhoseOwnTroopsCoverTheNewPlanetTakesNoMore()
    {
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        TroopsAboard(fleet, 10);
        Ship[] spare = SpareTroopShips(10);

        WaitAndTurn(fleet, task);

        Assert.AreEqual(next, task.TargetPlanet, "setup: the fleet turns to another planet");
        Assert.IsTrue(TroopStrengthOf(fleet) >= task.NeededTroopStrength, "setup: its own troops cover the new planet's need");
        Assert.AreEqual(0, JoinedFleet(spare, fleet), "a fleet carrying troops enough takes no more from home");
    }

    static void WoundBelowTheAttackingShare(Ship ship)
    {
        var troops = ship.GetOurTroops();
        for (int i = 0; i < troops.Count; ++i)
        {
            Troop troop = troops[i];
            float share = troop.Loyalty.FallBackShare(troop, defending: false) - 0.05f;
            foreach (TroopUnit unit in troop.Units)
                unit.HP = troop.UnitMaxHP * share;
            Assert.IsTrue(troop.BelowFallBackShare(defending: false), "setup: a squad below the AI's Attacking share");
        }
    }

    static float MayLandStrengthOf(Fleet fleet, Planet planet)
    {
        float strength = 0f;
        foreach (Ship s in fleet.Ships)
            strength += s.Carrier.PlanetAssaultStrengthOn(planet);
        return strength;
    }

    [TestMethod]
    public void AFleetWhoseOwnSquadsThatMayLandFallShortOfTheNewPlanetTakesMore()
    {
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        var probe = new MilitaryTask(next, Enemy, MilitaryTaskImportance.Normal);
        Assert.IsFalse(probe.GetMoreTroops(next, out _, troopStrengthAboard: 1_000_000f), "setup: the strength the new planet needs");
        int needed = probe.NeededTroopStrength;
        for (int i = 1; TroopStrengthOf(fleet) < needed; ++i)
        {
            Ship ship = LoadedTroopShip(Rally - new Vector2(1000f * i, 0f));
            if (MayLandStrengthOf(fleet, next) + ship.Carrier.PlanetAssaultStrengthOn(next) >= needed)
                WoundBelowTheAttackingShare(ship);
            fleet.AddShip(ship);
        }
        AssertGreaterThan(needed, MayLandStrengthOf(fleet, next), "setup: the squads aboard that may land fall short of the new planet's need");
        Ship[] spare = SpareTroopShips(10);

        WaitAndTurn(fleet, task);

        Assert.AreEqual(next, task.TargetPlanet, "setup: the fleet turns to another planet");
        Assert.IsTrue(JoinedFleet(spare, fleet) > 0, "its wounded squads do not count toward the new planet's need, so it takes troops from home (3948)");
    }

    [TestMethod]
    public void AFleetDoesNotInvadeWhenItsSquadsAtThePlanetMayNotLand()
    {
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Ship troops = LoadedTroopShip(Target.Position + new Vector2(Target.Radius + 3000f, 0f));
        fleet.AddShip(troops);
        Assert.IsTrue((bool)Call(fleet, "CanInvadeNow", Target, task), "setup: a fleet whose fresh squad is at the undefended planet invades it");

        WoundBelowTheAttackingShare(troops);

        Assert.IsFalse((bool)Call(fleet, "CanInvadeNow", Target, task), "one whose squad there may not land on it does not (3948)");
    }

    [TestMethod]
    public void AFleetShortOfTroopsTakesFewerThanOneWithNoneAboard()
    {
        NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet empty = AttackFleet(6, Rally, out MilitaryTask emptyTask);
        Ship[] firstPool = SpareTroopShips(10);
        WaitAndTurn(empty, emptyTask);
        int takenWithNoneAboard = JoinedFleet(firstPool, empty);

        Fleet partly = AttackFleet(6, Rally, out MilitaryTask task);
        TroopsAboard(partly, 1);
        Ship[] secondPool = SpareTroopShips(10);
        WaitAndTurn(partly, task);
        int taken = JoinedFleet(secondPool, partly);

        Assert.IsTrue(taken > 0, "setup: a fleet with a troop ship aboard is short and takes troops");
        Assert.IsTrue(taken < takenWithNoneAboard, $"it takes fewer ({taken}) than a fleet with none aboard ({takenWithNoneAboard})");
    }

    [TestMethod]
    public void AFleetsOwnTroopsCountTowardTheNewPlanetsNeed()
    {
        NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet probe = AttackFleet(6, Rally, out MilitaryTask probeTask);
        SpareTroopShips(0);
        WaitAndTurn(probe, probeTask);
        int need = probeTask.NeededTroopStrength;
        Ship idle = LoadedTroopShip(new Vector2(-900_000f, 0f)); // a free troop ship outside the pool, which the call-up for more could take
        float perShip = idle.Carrier.PlanetAssaultStrength;
        int aboard = (int)System.Math.Ceiling(need / perShip) - 1;
        Assert.IsTrue(aboard >= 1 && perShip < need, $"setup: the new planet needs {need}, more than one troop ship's {perShip}");

        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        TroopsAboard(fleet, aboard);
        Ship[] spare = SpareTroopShips(1);
        OwnedByTheEnemy(idle);
        WaitAndTurn(fleet, task);

        Assert.AreEqual(1, JoinedFleet(spare, fleet),
            "one troop ship at home makes up what the fleet's own troops lack, though alone it is far short of the planet's need");
        Assert.AreNotEqual(fleet, idle.Fleet, "and no free troop ship is called up beyond that");
    }

    [TestMethod]
    public void TroopsCalledUpToMakeUpAShortfallCountEachShipOnce()
    {
        Enemy.TestSetPersonality(nameof(PersonalityType.Ruthless)); // the lowest Attacking share, so a worn-down troop still lands
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet probe = AttackFleet(6, Rally, out MilitaryTask probeTask);
        SpareTroopShips(0);
        WaitAndTurn(probe, probeTask);
        int need = probeTask.NeededTroopStrength;

        Ship full = LoadedTroopShip(new Vector2(-800_000f, 0f));
        float perShip = full.Carrier.PlanetAssaultStrength;
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        int gap = System.Math.Max(2, Enemy.GetTypicalTroopStrength() / 2);
        TroopsAboard(fleet, (int)((need - gap) / perShip));
        float rest = need - gap - TroopStrengthOf(fleet);
        if (rest > 0f)
        {
            Ship topUp = LoadedTroopShip(Rally + new Vector2(1000f, 0f));
            WearDownTo(topUp.GetOurTroops()[0], rest);
            fleet.AddShip(topUp);
        }
        int lacking = need - (int)TroopStrengthOf(fleet);
        Assert.IsTrue(lacking >= 2 && lacking < Enemy.GetTypicalTroopStrength(),
            $"setup: the fleet lacks {lacking} of {need}, less than a typical troop, so one troop ship is taken from home");

        Ship weakened = SpawnShip(Enemy.data.DefaultTroopShip, Enemy, next.Position + new Vector2(5000f, 0f));
        Troop hurt = ResourceManager.CreateTroop("Space Marine", Enemy);
        hurt.LandOnShip(weakened);
        WearDownTo(hurt, lacking - 1); // a troop worn down in battle, one short of what the fleet lacks
        Assert.IsTrue(hurt.MayLandOn(next), "setup: worn down, yet above its Attacking share, so it may still land (3625)");
        var pool = new Array<Ship>();
        pool.Add(weakened);
        pool.Add(full);
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, pool);
        OwnedByTheEnemy(weakened, full);

        WaitAndTurn(fleet, task);

        Assert.AreEqual(next, task.TargetPlanet, "setup: the fleet turns to the next planet");
        Assert.AreEqual(fleet, weakened.Fleet, "setup: the weakened troop ship is taken first");
        Assert.IsTrue(TroopStrengthOf(fleet) >= task.NeededTroopStrength,
            $"the free troop ship called up to make up the rest is another one, not the weakened ship counted twice (has {TroopStrengthOf(fleet)} of {task.NeededTroopStrength})");
    }

    [TestMethod]
    public void AGlassingFleetTurningToANewTargetTakesNoTroops()
    {
        Planet next = NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(4, Rally, out MilitaryTask task, MilitaryTask.TaskType.GlassPlanet, Bomber);
        fleet.TaskStep = 4;
        Ship[] spare = SpareTroopShips(10);

        Call(fleet, "DoGlassPlanet", task);
        UState.StarDate += 2.5f;
        Call(fleet, "DoGlassPlanet", task);

        Assert.AreEqual(next, task.TargetPlanet, "setup: the glassing fleet turns to another planet");
        Assert.AreEqual(0, JoinedFleet(spare, fleet), "a fleet that bombs its target takes no troops along");
    }

    [TestMethod]
    public void WithNoOtherTargetNearbyTheFleetGivesUp()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.IsNull(fleet.FleetTask, "with nowhere else to go the fleet ends its task");
    }

    [TestMethod]
    public void AReclaimFleetGivesUpRatherThanTurningElsewhere()
    {
        NearbyTarget(new Vector2(400_000, 900_000));
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task, MilitaryTask.TaskType.ReclaimPlanet);

        Assault(fleet, task);
        UState.StarDate += 2.5f;
        Assault(fleet, task);

        Assert.IsNull(fleet.FleetTask, "a fleet reclaiming its planet does not turn to another one");
    }

    void ThirdPartyLeaves(Ship[] thirdParty, Ship[] stillSeen)
    {
        foreach (Ship s in thirdParty)
            s.Die(null, cleanupOnly: true);
        SpawnShip(Warship, Enemy, thirdParty[0].Position); // a ship of ours sees the space they left
        foreach (Ship s in stillSeen)
            Enemy.Threats.SetSeen(s, fromBackgroundThread: false);
        Enemy.Threats.Update(new FixedSimTime(2f));
        Assert.IsFalse(Enemy.HasThirdPartyIn(Target.System, Player), "setup: the third party is gone");
    }

    [TestMethod]
    public void OnceTheThirdEmpireIsGoneTheFleetGoesIn()
    {
        HostileThirdEmpire();
        Ship[] thirdParty = SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Assault(fleet, task);
        AssertHolds(fleet, task, 5, "setup: the fleet waits");

        ThirdPartyLeaves(thirdParty, new Ship[0]);
        Assault(fleet, task);

        AssertGoesIn(fleet, task, "the third empire gone, the fleet goes in");
        Assert.AreEqual(0f, task.ThirdPartyHoldEndsAt, "and its wait is over");
    }

    [TestMethod]
    public void OnceTheThirdEmpireIsGoneAFleetTooWeakForWhatIsLeftGivesUp()
    {
        Ship[] defenders = SeenAt(Target.Position - new Vector2(30_000f, 0f), Target.System, Player, count: 4);
        HostileThirdEmpire();
        Ship[] thirdParty = SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task);
        Assault(fleet, task);
        AssertHolds(fleet, task, 5, "setup: the fleet waits");

        ThirdPartyLeaves(thirdParty, defenders);
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the planet's own defenders are too strong");
        Assault(fleet, task);

        Assert.IsFalse(task.WentIn, "after its wait the fleet goes in only if it can beat what is left");
        Assert.IsNull(fleet.FleetTask, "and ends its task when it cannot");
    }

    [TestMethod]
    public void WithoutAThirdPartyAFleetAtTheAttackStepGoesInAsBefore()
    {
        SeenAt(Target.Position - new Vector2(30_000f, 0f), Target.System, Player, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task);
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the planet's defenders outmatch the fleet");

        Assault(fleet, task);

        AssertGoesIn(fleet, task, "with no third party the step that sends the fleet in is unchanged");
    }

    void RemnantFaction()
    {
        CreateAMinorFaction("Remnant");
        UState.Remnants = Faction;
        typeof(Ship_Game.Remnants).GetProperty(nameof(Ship_Game.Remnants.Story))!
            .SetValue(Faction.Remnants, Ship_Game.Remnants.RemnantStory.AncientExterminators); // helpers never raid
    }

    // a Remnant raid whose task targets the planet's system, its fleet still well outside it
    void RemnantRaidOn(Planet p)
    {
        RemnantFaction();
        Fleet raid = Faction.CreateFleet(1, null);
        raid.AddShip(SpawnShip(Warship, Faction, p.System.Position + new Vector2(0f, p.System.Radius * 3f)));
        raid.FleetTask = new MilitaryTask(p, Faction, raid, MilitaryTaskImportance.Normal);
        Assert.IsTrue(Enemy.RemnantsRaid(p.System), "setup: a Remnant raid targets the system");
    }

    [TestMethod]
    public void AFleetAboutToGoInGivesUpWhenARemnantRaidTargetsTheSystem()
    {
        RemnantRaidOn(Target);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);

        Assault(fleet, task);

        Assert.IsFalse(task.WentIn, "a fleet at its staging point does not go in while a Remnant raid targets the system");
        Assert.IsNull(fleet.FleetTask, "it gives up its task there");
    }

    [TestMethod]
    public void AfterItsPlanetFallsAFleetTurnsToASystemNoRemnantRaidIsHeadedFor()
    {
        Planet closer = NearbyTarget(new Vector2(400_000, 800_000));
        Planet farther = NearbyTarget(new Vector2(400_000, -200_000));
        SeenBeside(farther, Player, count: 4);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        Assert.AreEqual(closer, Call(fleet, "TryGetNewTargetPlanetInvasion", Target.System, task),
            "setup: by known enemy strength alone the closer system would be picked");
        RemnantRaidOn(closer);

        Assert.AreEqual(farther, Call(fleet, "TryGetNewTargetPlanetInvasion", Target.System, task),
            "the fleet passes over a nearby system a Remnant raid is headed for");
    }

    [TestMethod]
    public void AfterItsPlanetFallsAStrikeTurnsToAPlanetNoRemnantRaidIsHeadedFor()
    {
        Planet closer = NearbyTarget(new Vector2(400_000, 800_000));
        Planet farther = NearbyTarget(new Vector2(400_000, -200_000));
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task, MilitaryTask.TaskType.StrikeForce);
        task.PlanetsThatRepelledAWave.Add(Target); // the planet it struck is done with
        Assert.AreEqual(closer, Call(fleet, "TryGetNewTargetPlanetStrike", Target.System, Player, task),
            "setup: the strike would turn to the nearest planet");
        RemnantRaidOn(closer);

        Assert.AreEqual(farther, Call(fleet, "TryGetNewTargetPlanetStrike", Target.System, Player, task),
            "the strike passes over the nearer planet a Remnant raid is headed for");
    }

    [TestMethod]
    public void TheWarsPickPassesOverASystemARemnantRaidIsHeadedFor()
    {
        Planet other = AddDummyPlanetToEmpire(new Vector2(-600_000), Player);
        Enemy.WeightedCenter = Vector2.Zero;
        Assert.IsTrue(Enemy.GetPotentialTargetPlanets(Player, WarType.ImperialistWar, out Planet[] targets), "setup: there are targets");
        Planet first = Enemy.SortPlanetTargets(targets, WarType.ImperialistWar, Player)[0];
        Planet second = first == Target ? other : Target;
        RemnantRaidOn(first);

        Assert.AreEqual(second, WarPicks(out _), "the war picks the planet in a system no Remnant raid is headed for");
    }

    [TestMethod]
    public void AFleetWeighsEachEmpireNearItsTargetByItsOwnStrengthMultiplier()
    {
        RemnantFaction();
        SeenBeside(Target, Faction);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        fleet.TaskStep = 3;
        Enemy.FleetStrEmpireMultiplier[Player.Id] = 1f;
        Enemy.FleetStrEmpireMultiplier[Faction.Id] = 100f;
        float seen = Enemy.Threats.GetHostileStrengthAt(Target.Position, 100_000f);
        Assert.IsTrue(seen > 0f, "setup: the Remnant ship near the target is known");
        Assert.IsTrue(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), seen * Enemy.GetFleetStrEmpireMultiplier(Player)), "setup: weighed as the planet owner's, the fleet could take it");

        Assault(fleet, task);

        Assert.IsNull(fleet.FleetTask, "weighed by the Remnants' own multiplier it cannot, and the fleet gives up its task");
    }

    [TestMethod]
    public void AFleetInItsFightWeighsEachEmpireByItsOwnStrengthMultiplier()
    {
        RemnantFaction();
        SeenAt(Target.Position + new Vector2(2000f, 0f), Target.System, Faction);
        Fleet fleet = AttackFleet(6, Target.Position + new Vector2(20_000f, 0f), out MilitaryTask task);
        task.TargetEmpire = Player;
        Enemy.FleetStrEmpireMultiplier[Player.Id] = 1f;
        Enemy.FleetStrEmpireMultiplier[Faction.Id] = 100f;
        float seen = Enemy.Threats.GetHostileStrengthAt(task.AO, task.AORadius);
        Assert.IsTrue(seen > 0f, "setup: the Remnant ship in the fight is known");
        Assert.IsTrue(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), seen * Enemy.GetFleetStrEmpireMultiplier(Player)), "setup: weighed as the planet owner's, the fleet could take it");

        Assert.IsFalse((bool)Call(fleet, "StillCombatEffective", task, false), "weighed by the Remnants' own multiplier it cannot");
    }

    // ships of the empire seen beside the target, more than the fleet could take on whole but less than the share a fleet on its task weighs
    void SeenBetweenStayAndGoIn(Fleet fleet, Ship_Game.Empire owner, float radius)
    {
        Enemy.FleetStrEmpireMultiplier[owner.Id] = 1f;
        float canTake = fleet.GetStrength() * Enemy.PersonalityModifiers.CanWeTakeThisFightMultiplier;
        float oneShip = SpawnShip(Warship, owner, new Vector2(-900_000f)).GetStrength();
        SeenAt(Target.Position + new Vector2(2000f, 0f), Target.System, owner, count: (int)(canTake / oneShip) + 1);
        float hostiles = Enemy.Threats.GetWeightedHostileStrengthAt(Target.Position, radius);
        Assert.IsFalse(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), hostiles), "setup: whole, the force is more than the fleet can take on");
        Assert.IsTrue(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), hostiles * Fleet.StayInFightEnemyShare),
                      "setup: at the share a fleet on its task weighs, it can stay against it");
    }

    [TestMethod]
    public void AnAssaultFleetOnItsWayWeighsTheShareOfTheForceAtItsTarget()
    {
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        fleet.TaskStep = 3;
        SeenBetweenStayAndGoIn(fleet, Player, Fleet.AssaultEnemyScanRadius);

        Assault(fleet, task);

        Assert.AreEqual(task, fleet.FleetTask, "a fleet on its way keeps its task against a force it can stay against");
    }

    [TestMethod]
    public void AFleetInItsFightWeighsTheShareOfTheForceThere()
    {
        Fleet fleet = AttackFleet(6, Target.Position + new Vector2(20_000f, 0f), out MilitaryTask task);
        task.TargetEmpire = Player;
        SeenBetweenStayAndGoIn(fleet, Player, task.AORadius);

        Assert.IsTrue((bool)Call(fleet, "StillCombatEffective", task, false), "a fleet in its fight stays combat effective against a force it can stay against");
    }

    [TestMethod]
    public void AtWarWithTheThirdEmpireAFleetWeighsTheShareOfEveryoneThere()
    {
        AtWarWithThirdEmpire();
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        SeenBetweenStayAndGoIn(fleet, ThirdMajor, Fleet.AssaultEnemyScanRadius);

        Assault(fleet, task);

        AssertGoesIn(fleet, task, "at war with the third empire and able to stay against everyone there");
    }

    [TestMethod]
    public void AnInvestigationFleetWeighsTheShareOfTheForceAtItsArea()
    {
        var fleet = new Fleet(UState, Enemy) { TaskStep = 1 };
        MilitaryTask task = MilitaryTask.InhibitorInvestigateTask(Enemy, Target.Position, 50_000f, 100f, Player);
        typeof(MilitaryTask).GetProperty(nameof(MilitaryTask.Fleet))!.SetValue(task, fleet);
        fleet.FleetTask = task;
        for (int i = 0; i < 6; ++i)
            fleet.AddShip(SpawnShip(Warship, Enemy, Rally + new Vector2(0f, 1000f * i)));
        SeenBetweenStayAndGoIn(fleet, Player, 100_000f);

        Call(fleet, "DoDeepSpaceInvestigate", task);

        Assert.AreEqual(task, fleet.FleetTask, "the fleet keeps its investigation against a force it can stay against");
    }

    [TestMethod]
    public void AFleetClearingItsSystemWeighsEachEmpireByItsOwnStrengthMultiplier()
    {
        RemnantFaction();
        SolarSystem system = AddDummyPlanetToEmpire(new Vector2(-400_000), Enemy).System;
        Vector2 inSystem = system.Position + new Vector2(5000f, 0f);
        SeenAt(inSystem, system, Player, count: 3);
        SeenAt(inSystem + new Vector2(0f, 8000f), system, Faction);
        Fleet attackers = Player.CreateFleet(1, null);
        attackers.AddShip(SpawnShip(Warship, Player, system.Position + new Vector2(80_000f, 0f)));
        Enemy.ThreatDetector.SystemsWithThreat = new[] { new IncomingThreat(Enemy, system, new[] { attackers }) };
        Assert.IsTrue(Enemy.IsSystemUnderThreatForUs(system), "setup: a threat is coming to the system");

        var task = new MilitaryTask(MilitaryTask.TaskType.ClearAreaOfEnemies, Enemy, system.Position, system.Radius,
                                    system, 0f, MilitaryTaskImportance.Normal);
        Assert.AreSame(Player, task.TargetEmpire, "setup: the player is the strongest hostile there");
        var fleet = new Fleet(UState, Enemy) { FleetTask = task };
        for (int i = 0; i < 6; ++i)
            fleet.AddShip(SpawnShip(Warship, Enemy, system.Position + new Vector2(-20_000f, 1000f * i)));
        Enemy.FleetStrEmpireMultiplier[Player.Id] = 1f;
        Enemy.FleetStrEmpireMultiplier[Faction.Id] = 100f;
        float seen = Enemy.Threats.GetHostileStrengthAt(task.AO, task.AORadius);
        Assert.IsTrue(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), seen * 0.5f * Enemy.GetFleetStrEmpireMultiplier(Player)),
                      "setup: weighed as the player's, the fleet could take everyone there");

        Call(fleet, "DoClearAreaOfEnemies", task);

        Assert.IsNull(fleet.FleetTask, "weighed by the Remnants' own multiplier it cannot, and the fleet gives up its task");
    }

    // a fleet sent to clear the player's system, its hostiles seen there and no threat on its way, as in a system the fleet's empire has lost
    Fleet ClearingThePlayersSystem(int seenHostiles, out MilitaryTask task)
    {
        SolarSystem system = Target.System;
        SeenBeside(Target, Player, count: seenHostiles);
        task = new MilitaryTask(MilitaryTask.TaskType.ClearAreaOfEnemies, Enemy, system.Position, system.Radius,
                                system, 0f, MilitaryTaskImportance.Normal);
        var fleet = new Fleet(UState, Enemy) { FleetTask = task, TaskStep = 3 };
        typeof(MilitaryTask).GetProperty(nameof(MilitaryTask.Fleet))!.SetValue(task, fleet);
        for (int i = 0; i < 3; ++i)
            fleet.AddShip(SpawnShip(Warship, Enemy, system.Position + new Vector2(-system.Radius * 3f, 1000f * i)));
        Enemy.FleetStrEmpireMultiplier[Player.Id] = 1f;
        Assert.IsFalse(Enemy.IsSystemUnderThreatForUs(system) || Enemy.IsSystemUnderThreatForAllies(system), "setup: no threat is on its way to the system");
        return fleet;
    }

    [TestMethod]
    public void AFleetClearingASystemGivesUpAForceTooStrongForItWithNoThreatOnItsWay()
    {
        Fleet fleet = ClearingThePlayersSystem(seenHostiles: 20, out MilitaryTask task);
        float seen = Enemy.Threats.GetWeightedHostileStrengthAt(task.AO, task.AORadius);
        Assert.IsFalse(Fleet.CanTakeWeightedFight(Enemy, fleet.GetStrength(), seen * 0.5f), "setup: the fleet cannot take the force there");

        Call(fleet, "DoClearAreaOfEnemies", task);

        Assert.IsNull(fleet.FleetTask, "a force too strong for the fleet ends its task, whether or not it is a fleet on its way");
    }

    [TestMethod]
    public void AFleetClearingASystemStaysToClearALoneShipWithNoThreatOnItsWay()
    {
        Fleet fleet = ClearingThePlayersSystem(seenHostiles: 1, out MilitaryTask task);

        Call(fleet, "DoClearAreaOfEnemies", task);

        Assert.AreSame(task, fleet.FleetTask, "a lone ship left in the area is the fleet's to clear");
    }

    [TestMethod]
    public void AFleetThatWentInStaysInItsFight()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        task.WentIn = true;

        Assault(fleet, task);

        Assert.AreEqual(task, fleet.FleetTask, "a fleet already ordered in keeps its task");
        Assert.AreEqual(6, fleet.TaskStep, "and goes on with its attack when a third party shows up");
        Assert.AreEqual(0f, task.ThirdPartyHoldEndsAt, "without a wait");
    }

    [TestMethod]
    public void AFleetAlreadyInTheTargetSystemDoesNotTurnBack()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Target.Position + new Vector2(20_000f, 0f), out MilitaryTask task);

        Assault(fleet, task);

        AssertGoesIn(fleet, task, "a fleet inside the system goes on with its attack");
    }

    [TestMethod]
    public void AFleetThatTurnedToAnotherPlanetInItsSystemStaysInItsFight()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Target.Position + new Vector2(20_000f, 0f), out MilitaryTask task);
        fleet.TaskStep = 6; // as after an invasion moves on to a planet it can invade at once, which clears its record

        Assault(fleet, task);
        Assert.IsTrue(task.WentIn, "a fleet attacking inside the system is in its fight");

        foreach (Ship s in fleet.Ships)
            s.Position = Rally;
        Assault(fleet, task);
        Assert.AreEqual(0f, task.ThirdPartyHoldEndsAt, "and does not wait outside when the fight takes it past the system's edge");
    }

    [TestMethod]
    public void AFleetSentInWhenItsRearShipsComeUnderFireStaysInItsFight()
    {
        HostileThirdEmpire();
        Ship hostile = SeenBeside(Target, ThirdMajor)[0];
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        fleet.AutoArrange();
        Ship troops = fleet.Ships.Find(s => s.IsTroopShip);
        troops.Position = Target.Position + new Vector2(10_000f, 0f);
        hostile.AI.Target = troops;
        troops.AI.PotentialTargets = new[] { hostile };
        fleet.TaskStep = 3;

        Assault(fleet, task);
        Assert.AreEqual(6, fleet.TaskStep, "setup: a rear ship under fire near the planet sends the fleet in");

        Assault(fleet, task);
        Assert.AreEqual(0f, task.ThirdPartyHoldEndsAt, "a fleet sent in that way does not then wait outside");
    }

    [TestMethod]
    public void AScatteredFleetWithAThirdPartyAheadGathersAgainOutsideTheSystem()
    {
        Vector2 farFromItsShips = Rally + new Vector2(0f, 200_000f);
        Fleet control = AttackFleet(6, Rally, out MilitaryTask controlTask);
        control.TaskStep = 4;
        control.FinalPosition = farFromItsShips;
        Assault(control, controlTask);
        Assert.AreEqual(3, control.TaskStep, "setup: a scattered fleet gathers again");
        Assert.IsTrue(control.FinalPosition.InRadius(Target.System.Position, Target.System.Radius),
            "control: with no third party it gathers again inside the system, near the planet");

        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task);
        fleet.TaskStep = 4;
        fleet.FinalPosition = farFromItsShips;

        Assault(fleet, task);
        Assert.AreEqual(3, fleet.TaskStep, "setup: the scattered fleet gathers again");
        Assert.IsFalse(fleet.FinalPosition.InRadius(Target.System.Position, Target.System.Radius),
            "with a third party ahead it gathers outside the system, where it waits");
    }

    [TestMethod]
    public void AStrikeFromAStagedFleetWaitsToo()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(6, Rally, out MilitaryTask task, MilitaryTask.TaskType.StrikeForce);
        fleet.TaskStep = 6;

        Assault(fleet, task);
        AssertHolds(fleet, task, 6, "a strike made from a fleet staged outside the system starts at the attack step");

        task.WentIn = true;
        Assault(fleet, task);
        Assert.AreEqual(5, fleet.TaskStep, "control: a fleet that went in goes on through its attack steps");
    }

    [TestMethod]
    public void ATravelingFleetIsNotCalledOffByAThirdPartyItWillWaitOutAtTheRally()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task);
        fleet.TaskStep = 3;
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the fleet cannot beat everyone there");

        Assault(fleet, task);

        Assert.AreEqual(task, fleet.FleetTask, "a fleet on its way keeps its task, for the wait before going in decides");
    }

    [TestMethod]
    public void ATravelingFleetIsStillCalledOffByTheEnemyItsTooWeakFor()
    {
        SeenBeside(Target, Player, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task);
        fleet.TaskStep = 3;
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the fleet cannot beat the planet's defenders");

        Assault(fleet, task);

        Assert.IsNull(fleet.FleetTask, "without a third party, a fleet too weak for its target ends its task as before");
    }

    [TestMethod]
    public void AGlassingFleetWaitsOutsideToo()
    {
        Fleet control = AttackFleet(4, Rally, out MilitaryTask controlTask, MilitaryTask.TaskType.GlassPlanet, Bomber);
        control.TaskStep = 4;
        Call(control, "DoGlassPlanet", controlTask);
        Assert.IsTrue(controlTask.WentIn, "control: with no third party the bombers go in");

        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor);
        Fleet fleet = AttackFleet(4, Rally, out MilitaryTask task, MilitaryTask.TaskType.GlassPlanet, Bomber);
        fleet.TaskStep = 4;

        Call(fleet, "DoGlassPlanet", task);
        AssertHolds(fleet, task, 4, "a glassing fleet waits outside like the others");
    }

    [TestMethod]
    public void AGlassingFleetThatWentInIsStillCalledOffWhenOutmatched()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task, MilitaryTask.TaskType.GlassPlanet, Bomber);
        fleet.TaskStep = 5;
        task.WentIn = true;

        Call(fleet, "DoGlassPlanet", task);

        Assert.IsNull(fleet.FleetTask, "a glassing fleet that went in and is outmatched ends its task as before");
    }

    [TestMethod]
    public void ATravelingGlassingFleetIsNotCalledOffByAThirdParty()
    {
        HostileThirdEmpire();
        SeenBeside(Target, ThirdMajor, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task, MilitaryTask.TaskType.GlassPlanet, Bomber);
        fleet.TaskStep = 3;
        Assert.IsFalse(CanBeatEveryoneThere(fleet), "setup: the fleet cannot beat everyone there");

        Call(fleet, "DoGlassPlanet", task);

        Assert.AreEqual(task, fleet.FleetTask, "a glassing fleet on its way keeps its task, for the wait before going in decides");
    }

    [TestMethod]
    public void ATravelingGlassingFleetIsStillCalledOffByTheEnemyItsTooWeakFor()
    {
        SeenBeside(Target, Player, count: 4);
        Fleet fleet = AttackFleet(1, Rally, out MilitaryTask task, MilitaryTask.TaskType.GlassPlanet, Bomber);
        fleet.TaskStep = 3;

        Call(fleet, "DoGlassPlanet", task);

        Assert.IsNull(fleet.FleetTask, "without a third party, a glassing fleet too weak for its target ends its task as before");
    }

    [TestMethod]
    public void ANewTargetStartsWithNoWaitAndNoOrderIn()
    {
        Planet other = AddDummyPlanetToEmpire(new Vector2(-400_000), Player);
        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal) { WentIn = true, ThirdPartyHoldEndsAt = 1002f };

        task.SetTargetPlanet(other);

        Assert.IsFalse(task.WentIn, "the fleet has not gone in at its new target");
        Assert.AreEqual(0f, task.ThirdPartyHoldEndsAt, "nor started a wait there");
    }
}
