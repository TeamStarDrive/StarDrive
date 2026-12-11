using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.StrategyAI.WarGoals;
using Ship_Game.AI.Tasks;
using Ship_Game.Commands.Goals;
using Ship_Game.Fleets;
using Ship_Game.Gameplay;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Empire;

/// <summary>
/// An AI empire's war plans: the first strike of a prepared war keeps its war mission, a war with no targets left goes back
/// to peace or escalation, a plan that ends without a war leaves no preparation behind, a plan that waits too long is dropped
/// and blocks new ones for as long, a blocked empire is no personality target, a reprisal plan ignores the block and the time
/// limit, widens a plan it joins and does not take colony ships out of first place as a plan of the AI's own does, a Pacifist
/// wanting peace drops its own plans for 30 turns but not a reprisal, a border war starts even, a peace offer wins back a
/// contested system only with every planet they hold there, a defeated enemy's war goes into the history once, and an empire
/// preparing war on its ally weighs only its own side.
/// </summary>
[TestClass]
public class WarPlanningTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";

    public WarPlanningTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        UState.Objects.EnableParallelUpdate = false;
        UState.Events.Disabled = true;
    }

    static object Call(object instance, string method, params object[] args)
        => instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, args);

    static void SetDefeated(Ship_Game.Empire empire)
        => typeof(Ship_Game.Empire).GetProperty(nameof(Ship_Game.Empire.IsDefeated))!.SetValue(empire, true);

    [TestMethod]
    public void AStagedFleetsStrikeKeepsItsWarMission()
    {
        Planet target = AddDummyPlanetToEmpire(new Vector2(400_000), Player);
        var fleet = new Fleet(UState, Enemy);
        fleet.AddShip(SpawnShip(Warship, Enemy, new Vector2(300_000)));
        var stage = new MilitaryTask(target, Enemy, fleet, MilitaryTaskImportance.Normal) { Type = MilitaryTask.TaskType.StageFleet };
        fleet.FleetTask = stage;
        fleet.TaskStep = 100;

        var mission = new WarMission(Enemy, Player, target, stage, initialStep: 2);
        Assert.AreEqual(GoalStep.TryAgain, mission.Evaluate(), "the war mission made from the stage fleet goes on");
        Assert.AreEqual(MilitaryTask.TaskType.StrikeForce, mission.Task?.Type, "it follows the strike the stage fleet became");
        Assert.AreEqual(fleet, mission.Fleet, "and that fleet");
        Assert.IsTrue(mission.IsWarMissionTarget(target), "so the strike's planet is not picked again by the war");
    }

    [TestMethod]
    public void AWarWithNoTargetsLeftGoesBackToPeaceOrEscalation()
    {
        Assert.IsFalse(Enemy.GetPotentialTargetPlanets(Player, WarType.BorderConflict, out _), "setup: the border war has no targets");
        var manager = new WarManager(Enemy, Player, WarType.BorderConflict);

        Assert.AreEqual(GoalStep.RestartGoal, (GoalStep)Call(manager, "ProcessWar"), "a war waiting for a free mission slot goes back once its targets are gone");
        Call(manager, "SelectTargetSystems");
        Assert.AreEqual("RequestPeaceOrEscalate", manager.StepName, "and with no missions out, it turns to peace or escalation");
    }

    PrepareForWar PreparingAgainstThirdMajor(out Relationship rel)
    {
        rel = Enemy.GetRelations(ThirdMajor);
        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        var plan = (PrepareForWar)Enemy.AI.FindGoal(g => g is PrepareForWar);
        Assert.IsTrue(rel.PreparingForWar && plan?.TargetEmpire == ThirdMajor, "setup: preparing for war on the third empire");
        return plan;
    }

    [TestMethod]
    public void APlanWithNothingToAttackLeavesNoPreparationBehind()
    {
        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        Assert.IsFalse(Enemy.GetPotentialTargetPlanets(ThirdMajor, WarType.BorderConflict, out _), "setup: nothing of theirs to attack");

        Assert.AreEqual(GoalStep.GoalFailed, (GoalStep)Call(plan, "CreateTask"), "the plan ends");
        Assert.IsFalse(rel.PreparingForWar, "and the empire is no longer preparing, so it may plan a war on them again");
    }

    [TestMethod]
    public void APlanOnADefeatedEmpireEnds()
    {
        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        SetDefeated(ThirdMajor);

        Assert.AreEqual(GoalStep.GoalFailed, plan.Evaluate(), "a plan on a defeated empire ends");
        Assert.IsFalse(rel.PreparingForWar, "and leaves no preparation behind");
    }

    [TestMethod]
    public void APlanThatWaitsTooLongIsDroppedAndNoNewOneIsMadeForAsLong()
    {
        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        float maxWait = 12f * UState.P.Pace;
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "setup: the plan skips its first run");

        plan.StarDateAdded = UState.StarDate - maxWait + 0.5f;
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "a plan not yet strong enough keeps waiting within 120 turns");
        Assert.IsTrue(rel.PreparingForWar, "and keeps the preparation");

        plan.StarDateAdded = UState.StarDate - maxWait - 0.5f;
        Assert.AreEqual(GoalStep.GoalFailed, plan.Evaluate(), "after 120 turns it is dropped");
        Assert.IsFalse(rel.PreparingForWar, "with its preparation");

        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsFalse(rel.PreparingForWar, "no new plan against them is made for another 120 turns");
        UState.StarDate += maxWait - 0.5f;
        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsFalse(rel.PreparingForWar, "not even near the end of them");
        UState.StarDate += 1f;
        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsTrue(rel.PreparingForWar, "but one can be made after them");
    }

    [TestMethod]
    public void APlanWhoseFleetHasNotFormed120TurnsAfterItsTaskIsDroppedUnlessAReprisal()
    {
        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        Planet target = AddDummyPlanetToEmpire(new Vector2(400_000), ThirdMajor);
        Enemy.CreateStageFleetTask(target, ThirdMajor, plan);
        Enemy.AI.ApplyPendingChanges();
        MilitaryTask[] staging = Enemy.AI.GetTasks().Filter(t => t.Type == MilitaryTask.TaskType.StageFleet);
        Assert.IsTrue(staging.Length == 1 && staging[0].Fleet == null && staging[0].TargetEmpire == ThirdMajor, "setup: a staging task with no fleet yet");
        MilitaryTask task = staging[0];
        float maxWait = 12f * UState.P.Pace;

        plan.StarDateAdded = UState.StarDate - maxWait + 0.5f;
        Assert.AreEqual(GoalStep.TryAgain, (GoalStep)Call(plan, "DeclareWarIfReady"), "the plan waits for its fleet within 120 turns of its task");

        plan.StarDateAdded = UState.StarDate - maxWait - 0.5f;
        var fleet = new Fleet(UState, Enemy);
        fleet.AddShip(SpawnShip(Warship, Enemy, new Vector2(300_000)));
        fleet.TaskStep = 3;
        PropertyInfo taskFleet = typeof(MilitaryTask).GetProperty(nameof(MilitaryTask.Fleet))!;
        taskFleet.SetValue(task, fleet);
        Assert.AreEqual(GoalStep.TryAgain, (GoalStep)Call(plan, "DeclareWarIfReady"), "a fleet that formed and is on its way to stage is not cut off after them");
        Assert.AreEqual(0f, rel.NoWarPlanBefore, "and new plans against them are not blocked");
        taskFleet.SetValue(task, null);

        rel.ReprisalWarPlan = true;
        Assert.AreEqual(GoalStep.TryAgain, (GoalStep)Call(plan, "DeclareWarIfReady"), "a reprisal waits for its fleet after them");

        rel.ReprisalWarPlan = false;
        Assert.AreEqual(GoalStep.GoalFailed, (GoalStep)Call(plan, "DeclareWarIfReady"), "a plan of its own is dropped after them");
        Assert.IsFalse(rel.PreparingForWar, "with its preparation");
        Enemy.AI.ApplyPendingChanges();
        Assert.AreEqual(0, Enemy.AI.GetTasks().Filter(t => t == task).Length, "and its staging task");

        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsFalse(rel.PreparingForWar, "no new plan against them is made for another 120 turns");
    }

    [TestMethod]
    [DataRow("TheyArePotentialTargetHonorable")]
    [DataRow("TheyArePotentialTargetsPacifist")]
    [DataRow("TheyArePotentialTargetCunning")]
    [DataRow("TheyArePotentialTargetRuthless")]
    [DataRow("TheyArePotentialTargetAggressive")]
    [DataRow("TheyArePotentialTargetXenophobic")]
    public void AnEmpireBlockedFromNewPlansIsNoPersonalityTarget(string check)
    {
        Relationship rel = Enemy.GetRelations(ThirdMajor);
        rel.TurnsKnown = 1000;
        object[] args;
        switch (check)
        {
            case "TheyArePotentialTargetHonorable":
                rel.TotalAnger = 80f;
                args = new object[] { ThirdMajor };
                break;
            case "TheyArePotentialTargetsPacifist":
                UState.P.Difficulty = GameDifficulty.Hard;
                Enemy.SignTreatyWith(Player, TreatyType.Alliance);
                rel.SetDeclaredWarOnAlly();
                rel.Trust = -10f;
                rel.Threat = -20f;
                args = new object[] { Enemy };
                break;
            case "TheyArePotentialTargetCunning":
                ThirdMajor.AtWarCount = 2;
                rel.Threat = -5f;
                args = new object[] { ThirdMajor };
                break;
            case "TheyArePotentialTargetRuthless":
                rel.Threat = -60f;
                args = new object[] { Enemy, ThirdMajor };
                break;
            case "TheyArePotentialTargetAggressive":
                rel.Threat = -50f;
                rel.TotalAnger = 80f;
                args = new object[] { Enemy, ThirdMajor };
                break;
            default:
                Enemy.ExpansionScore = 1f;
                ThirdMajor.ExpansionScore = 10f;
                rel.TotalAnger = 30f;
                args = new object[] { Enemy, ThirdMajor };
                break;
        }

        Assert.IsTrue((bool)Call(rel, check, args), "setup: they are a target of this personality");
        rel.NoWarPlanBefore = UState.StarDate + 1f;
        Assert.IsFalse((bool)Call(rel, check, args), "while plans against them are blocked they are no target of this personality");
    }

    [TestMethod]
    public void AReprisalPlanIsMadeWhilePlansAreBlockedAndWaitsWithNoTimeLimit()
    {
        Relationship rel = Enemy.GetRelations(ThirdMajor);
        rel.NoWarPlanBefore = UState.StarDate + 10f;
        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsFalse(rel.PreparingForWar, "setup: plans against them are blocked");

        rel.PrepareForWar(WarType.ImperialistWar, Enemy, reprisal: true);
        var plan = (PrepareForWar)Enemy.AI.FindGoal(g => g is PrepareForWar);
        Assert.IsTrue(rel.PreparingForWar && plan?.TargetEmpire == ThirdMajor, "a reprisal plan is made even so");
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "setup: the plan skips its first run");

        plan.StarDateAdded = UState.StarDate - 12f * UState.P.Pace - 0.5f;
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "it keeps waiting for its fleet after 120 turns");
        Assert.IsTrue(rel.PreparingForWar, "and keeps the preparation");

        rel.CancelPrepareForWar();
        Assert.IsFalse(rel.ReprisalWarPlan, "a canceled plan shows no reprisal flag");
    }

    [TestMethod]
    public void AReprisalAgainstAnEmpireAlreadyPlannedAgainstJoinsThatPlan()
    {
        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "setup: the plan skips its first run");

        rel.PrepareForWar(WarType.DefensiveWar, Enemy, reprisal: true);
        Assert.AreEqual(1, Enemy.AI.CountGoals(g => g is PrepareForWar), "no second plan is made");
        Assert.AreEqual(WarType.DefensiveWar, rel.PreparingForWarType, "the border plan widens to the reprisal's war, so it keeps targets");
        rel.PrepareForWar(WarType.ImperialistWar, Enemy, reprisal: true);
        Assert.AreEqual(WarType.ImperialistWar, rel.PreparingForWarType, "and widens again for a wider one");
        rel.PrepareForWar(WarType.DefensiveWar, Enemy, reprisal: true);
        Assert.AreEqual(WarType.ImperialistWar, rel.PreparingForWarType, "a narrower reprisal does not narrow it");

        plan.StarDateAdded = UState.StarDate - 12f * UState.P.Pace - 0.5f;
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "the plan now waits for its fleet with no time limit");
        Assert.IsTrue(rel.PreparingForWar, "and keeps the preparation");
    }

    [TestMethod]
    public void AReprisalPlanKeepsColonyShipsFirstButAPlanOfItsOwnDoesNot()
    {
        UState.P.Difficulty = GameDifficulty.Hard;
        Enemy.TestInitModifiers();
        Enemy.AI.EndWarFromEvent(Player);
        Enemy.UpdateRelationships(takeTurn: false);
        Assert.IsTrue(Enemy.ColonyShipsGoFirst, "setup: at peace with no plans, the AI's colony ships go first");

        Enemy.GetRelations(ThirdMajor).PrepareForWar(WarType.BorderConflict, Enemy, reprisal: true);
        Enemy.UpdateRelationships(takeTurn: false);
        Assert.IsTrue(Enemy.ColonyShipsGoFirst, "a reprisal plan keeps them first");

        Enemy.GetRelations(Player).PrepareForWar(WarType.BorderConflict, Enemy);
        Enemy.UpdateRelationships(takeTurn: false);
        Assert.AreEqual(2, Enemy.ActiveWarPreparations, "setup: both plans are made");
        Assert.IsFalse(Enemy.ColonyShipsGoFirst, "a plan of its own puts its warships first");

        Enemy.GetRelations(Player).PrepareForWar(WarType.BorderConflict, Enemy, reprisal: true);
        Enemy.UpdateRelationships(takeTurn: false);
        Assert.AreEqual(2, Enemy.ActiveWarPreparations, "setup: the reprisal joins the plan of its own");
        Assert.IsTrue(Enemy.ColonyShipsGoFirst, "which is now a reprisal, so colony ships go first again");
    }

    Ship_Game.Empire AddMajorEmpire()
    {
        foreach (IEmpireData data in ResourceManager.MajorRaces)
        {
            if (UState.GetEmpireByName(data.Name) != null)
                continue;

            Ship_Game.Empire empire = UState.CreateEmpire(data, isPlayer: false);
            foreach (Ship_Game.Empire other in UState.Empires)
            {
                if (other != empire)
                {
                    Ship_Game.Empire.SetRelationsAsKnown(other, empire);
                    Ship_Game.Empire.UpdateBilateralRelations(other, empire);
                }
            }
            return empire;
        }
        throw new AssertFailedException("setup: no major race left to add");
    }

    War BorderWarAgainst(Ship_Game.Empire them, Vector2 at, bool wonBack)
    {
        Planet ours = AddDummyPlanetToEmpire(at, Enemy);
        Planet theirs = AddPlanetTo(ours.System, them, -6000f);
        Relationship rel = Enemy.GetRelations(them);
        rel.AtWar = true;
        rel.ActiveWar = War.CreateInstance(Enemy, them, WarType.BorderConflict);
        if (wonBack)
            theirs.SetOwner(Enemy);
        else
            ours.SetOwner(them);
        return rel.ActiveWar;
    }

    [TestMethod]
    public void APacifistWhoseWarsGoBadlyEnoughToWantPeaceDropsItsOwnPlansButNotAReprisal()
    {
        Enemy.TestSetPersonality("Pacifist");
        War[] wars =
        {
            BorderWarAgainst(Player, new Vector2(500_000), wonBack: true),
            BorderWarAgainst(AddMajorEmpire(), new Vector2(-500_000), wonBack: true),
            BorderWarAgainst(AddMajorEmpire(), new Vector2(500_000, -500_000), wonBack: false),
        };
        typeof(Ship_Game.Empire).GetProperty(nameof(Ship_Game.Empire.AllActiveWars))!.SetValue(Enemy, wars);
        Assert.AreEqual(7f, Enemy.GetAverageWarGrade(), "setup: two wars won and one lost average 7, not low enough to wait");
        Assert.IsTrue(Enemy.PersonalityModifiers.WarGradeThresholdForPeace > 7f, "setup: but low enough for a Pacifist to want peace");

        PrepareForWar plan = PreparingAgainstThirdMajor(out Relationship rel);
        Assert.AreEqual(GoalStep.TryAgain, plan.Evaluate(), "setup: the plan skips its first run");
        Assert.AreEqual(GoalStep.GoalFailed, plan.Evaluate(), "its own plan is dropped");
        Assert.IsFalse(rel.PreparingForWar, "with its preparation");
        rel.PrepareForWar(WarType.BorderConflict, Enemy);
        Assert.IsFalse(rel.PreparingForWar, "and it makes no new plan of its own against them");
        Assert.AreEqual(UState.StarDate + 3f * UState.P.Pace, rel.NoWarPlanBefore, 0.001f, "for 30 turns");

        rel.PrepareForWar(WarType.ImperialistWar, Enemy, reprisal: true);
        var reprisal = (PrepareForWar)Enemy.AI.FindGoal(g => g is PrepareForWar && g != plan);
        Assert.IsNotNull(reprisal, "setup: a reprisal plan is made");
        Assert.AreEqual(GoalStep.TryAgain, reprisal.Evaluate(), "setup: the reprisal skips its first run");
        Assert.AreEqual(GoalStep.TryAgain, reprisal.Evaluate(), "a reprisal keeps waiting for its fleet");
        Assert.IsTrue(rel.PreparingForWar, "and keeps the preparation");
    }

    Planet AddPlanetTo(SolarSystem system, Ship_Game.Empire owner, float offsetX)
    {
        var planet = new Planet(UState.CreateId(), system, system.Position + new Vector2(offsetX, 0f), 1f, 1f, 4f);
        planet.OrbitalAngle = planet.Position.AngleToTarget(system.Position);
        planet.TestSetOrbitalRadius(planet.Position.Distance(system.Position) + planet.Radius);
        system.RingList.Add(new SolarSystem.Ring { Asteroids = false, OrbitalDistance = planet.OrbitalRadius, Planet = planet });
        system.PlanetList.Add(planet);
        planet.SetOwner(owner);
        return planet;
    }

    [TestMethod]
    public void ABorderWarPeaceOfferWinsBackASystemOnlyWithEveryPlanetTheyHoldThere()
    {
        Planet ours = AddDummyPlanetToEmpire(new Vector2(500_000), Enemy);
        Planet theirs1 = AddPlanetTo(ours.System, Player, -6000f);
        Planet theirs2 = AddPlanetTo(ours.System, Player, 6000f);
        War war = War.CreateInstance(Enemy, Player, WarType.BorderConflict);
        Assert.AreEqual(1, war.StartingNumContestedSystems, "setup: one system holds planets of both");

        var offerOne = new Array<Planet>();
        offerOne.Add(theirs1);
        var offerBoth = new Array<Planet>();
        offerBoth.Add(theirs1);
        offerBoth.Add(theirs2);
        Assert.AreEqual(WarState.EvenlyMatched, war.GetBorderConflictState(offerOne), "an offer of one of their two planets there wins nothing back");
        Assert.AreEqual(WarState.Dominating, war.GetBorderConflictState(offerBoth), "an offer of both wins the system back");

        ours.SetOwner(Player);
        Assert.AreEqual(WarState.LosingBadly, war.GetBorderConflictState(null), "setup: with our planet there lost, the war is lost badly");
        Assert.AreEqual(WarState.EvenlyMatched, war.GetBorderConflictState(offerOne), "an offer of one planet there puts us back in the system beside them");
        offerBoth.Add(ours);
        Assert.AreEqual(WarState.Dominating, war.GetBorderConflictState(offerBoth), "an offer of all three of theirs there gives the system back to us alone");
    }

    [TestMethod]
    public void ABorderWarStartsEvenAndIsWonWhenEveryContestedSystemIsWonBack()
    {
        Planet ours = AddDummyPlanetToEmpire(new Vector2(500_000), Enemy);
        Planet theirs = AddPlanetTo(ours.System, Player, -6000f);

        War war = War.CreateInstance(Enemy, Player, WarType.BorderConflict);
        Assert.AreEqual(1, war.StartingNumContestedSystems, "setup: one system holds planets of both");

        Assert.AreEqual(WarState.EvenlyMatched, war.GetWarScoreState(), "a border war starts even");
        theirs.SetOwner(Enemy);
        Assert.AreEqual(WarState.Dominating, war.GetWarScoreState(), "winning back every contested system dominates it");
        ours.SetOwner(Player);
        theirs.SetOwner(Player);
        Assert.AreEqual(WarState.LosingBadly, war.GetWarScoreState(), "losing every one loses it badly");
    }

    [TestMethod]
    public void ADefeatedEnemysWarGoesIntoTheHistoryOnce()
    {
        AddDummyPlanetToEmpire(new Vector2(500_000), Enemy);
        Enemy.AI.DeclareWarOn(ThirdMajor, WarType.ImperialistWar);
        Relationship rel = Enemy.GetRelations(ThirdMajor);
        War war = rel.ActiveWar;
        Assert.IsNotNull(war, "setup: at war with the third empire");
        SetDefeated(ThirdMajor);

        Call(Enemy.AI, "RunWarPlanner");
        Call(Enemy.AI, "RunWarPlanner");
        Assert.AreEqual(1, rel.WarHistory.Count, "the war goes into the history once");
        Assert.AreEqual(war, rel.WarHistory[0], "that war");
        Assert.IsNull(rel.ActiveWar, "and is no longer the active war");
    }

    [TestMethod]
    public void AnEmpirePreparingWarOnItsAllyWeighsOnlyItsOwnSide()
    {
        Enemy.TestSetPersonality("Aggressive");
        Enemy.SignTreatyWith(ThirdMajor, TreatyType.Alliance);
        Assert.IsTrue(Enemy.IsAlliedWith(ThirdMajor) && ThirdMajor.IsAlliedWith(Enemy), "setup: allied");
        Relationship rel = Enemy.GetRelations(ThirdMajor);
        rel.PreparingForWar = true;

        float needed = 1000f * Enemy.DifficultyModifiers.MinimumThreatStr * Enemy.PersonalityModifiers.GoToWarTolerance * 1.5f;
        for (int i = 0; i < 20 && Enemy.StrengthReadyForTasks() <= needed; ++i)
        {
            SpawnShip(Warship, Enemy, new Vector2(300_000 + i * 2000f, 300_000));
            UState.Objects.Update(TestSimStep); // the empire takes the new ship into its list
            Enemy.ShipsReadyForFleet = new FleetShips(Enemy, Enemy.AllFleetReadyShips());
        }
        Assert.IsTrue(Enemy.StrengthReadyForTasks() > needed, "setup: far stronger than its ally");
        Assert.AreEqual(0f, ThirdMajor.StrengthReadyForTasks(), "setup: the ally has nothing ready");

        Assert.IsTrue(Enemy.ShouldGoToWar(rel, ThirdMajor), "its own navy, not counted on the ally's side too, is enough to go to war");
    }
}
