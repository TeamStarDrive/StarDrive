using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Fleets;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Fleets;

/// <summary>
/// A fleet waits for its projector's constructor only while that constructor is being built: a build that ended without
/// one, its port invaded or its queue cleared, ends the projector goal and the fleet goes on without a projector.
/// </summary>
[TestClass]
public class FleetProjectorTests : StarDriveTest
{
    const string Constructor = "Terran Constructor";

    public FleetProjectorTests()
    {
        LoadStarterShips(Constructor);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
    }

    static bool WaitsForItsProjector(Fleet fleet, Planet target)
        => (bool)typeof(Fleet).GetMethod("FleetProjectorGoalIsStillBuildingConstructor", BindingFlags.Instance | BindingFlags.NonPublic)!
                              .Invoke(fleet, new object[] { target.System });

    DeployFleetProjector WaitingForItsConstructor(out Fleet fleet, out Planet target, out BuildConstructionShip build)
    {
        fleet = Enemy.CreateFleet(1, null);
        target = AddDummyPlanetToEmpire(new Vector2(400_000), Player);
        var goal = new DeployFleetProjector(fleet, target, Enemy);
        build = new BuildConstructionShip(target.Position + new Vector2(-10_000, 0), "Subspace Projector", Enemy, rush: true);
        typeof(DeployFleetProjector).GetField("BuildGoal", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(goal, build);
        goal.AdvanceToNextStep();
        Enemy.AI.AddGoal(goal);
        Assert.AreEqual("WaitAndPrioritizeProjector", goal.StepName, "setup: the projector goal waits for its constructor");
        Assert.IsTrue(WaitsForItsProjector(fleet, target), "setup: the fleet waits for its projector");
        return goal;
    }

    [TestMethod]
    public void AFleetWaitsForItsProjectorWhileTheConstructorIsBeingBuilt()
    {
        DeployFleetProjector goal = WaitingForItsConstructor(out Fleet fleet, out Planet target, out BuildConstructionShip build);
        Enemy.AI.AddGoal(build);

        Assert.AreEqual(GoalStep.TryAgain, goal.Evaluate(), "the projector goal keeps waiting for the constructor");
        Assert.IsTrue(WaitsForItsProjector(fleet, target), "and so does the fleet");
    }

    [TestMethod]
    public void AFleetGoesOnWithoutAProjectorWhenThePortBuildingItsConstructorIsInvaded()
    {
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Planet port = AddHomeWorldToEmpire(new Vector2(-200_000), Enemy);
        DeployFleetProjector goal = WaitingForItsConstructor(out Fleet fleet, out Planet target, out BuildConstructionShip build);
        Enemy.AI.AddGoal(build);
        build.PlanetBuildingAt = port;
        port.Construction.Enqueue(QueueItemType.OrbitalUrgent, build.ToBuild, ResourceManager.Ships.GetDesign(Constructor),
                                  build.ToBuild.GetCost(Enemy), rush: true, build);
        build.AdvanceToNextStep();
        Assert.AreEqual("WaitForShipBuilt", build.StepName, "setup: the constructor's build waits for the port");
        Assert.AreEqual(GoalStep.TryAgain, build.Evaluate(), "setup: the port is building the constructor");
        Assert.AreEqual(GoalStep.TryAgain, goal.Evaluate(), "setup: the fleet's projector goal waits for it");

        port.ChangeOwnerByInvasion(Player, planetLevel: 1);
        Assert.AreEqual(GoalStep.GoalFailed, build.Evaluate(), "setup: the invasion cleared the port's queue, so the build ends without a constructor");

        Assert.AreEqual(GoalStep.GoalFailed, goal.Evaluate(), "the fleet's projector goal ends with it");
        Assert.IsFalse(WaitsForItsProjector(fleet, target), "and the fleet goes on without a projector");
    }
}
