using System;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;

namespace Ship_Game.Commands.Goals
{
    [StarDataType]
    public class PrepareForWar : Goal
    {
        [StarData] public sealed override Empire TargetEmpire { get; set; }
        [StarData] public sealed override Planet TargetPlanet { get; set; }
        [StarData] bool SkipFirstRun = true;

        [StarDataConstructor]
        public PrepareForWar(Empire owner) : base(GoalType.PrepareForWar, owner)
        {
            Steps = new Func<GoalStep>[]
            {
                CheckIfShouldCreateStagingFleets,
                CreateTask,
                DeclareWarIfReady
            };
        }

        public PrepareForWar(Empire owner, Empire enemy) : this(owner)
        {
            TargetEmpire = enemy;
            Log.Info(ConsoleColor.Green, $"---- Prepare For War: New {Owner.Name} Vs.: {TargetEmpire.Name} ----");
        }

        // a target that was defeated or merged ends the plan
        protected override GoalStep? PreEvaluate()
        {
            if (!TargetEmpire.IsDefeated)
                return null;

            if (TryGetTask(out MilitaryTask task))
                task.EndTask();
            return Fail();
        }

        // a plan that ends without a war leaves no preparation behind
        GoalStep Fail()
        {
            Owner.GetRelations(TargetEmpire).CancelPrepareForWar();
            return GoalStep.GoalFailed;
        }

        // an own plan not ready to stage its fleet within 120 turns (by pace), or whose fleet has not formed 120 turns after its task was made, is dropped
        float MaxWaitBeforeStaging => 12f * Owner.Universe.P.Pace;

        // a dropped plan blocks new own plans against them for another 120 turns (by pace); a reprisal waits as long as it takes
        bool WaitedTooLong(Relationship rel)
        {
            if (rel.ReprisalWarPlan || LifeTime <= MaxWaitBeforeStaging)
                return false;

            rel.NoWarPlanBefore = Owner.Universe.StarDate + MaxWaitBeforeStaging;
            return true;
        }

        bool TryGetTask(out MilitaryTask task)
        {
            task = null;
            var tasks = Owner.AI.GetTasks().Filter(t => t.Type == MilitaryTask.TaskType.StageFleet & t.TargetEmpire == TargetEmpire);
            if (tasks.Length > 0)
            {
                if (tasks.Length > 1)
                    Log.Warning($"Found multiple tasks for Prepare for War Goal. Owner: {Owner.Name}, Target Empire: {TargetEmpire.Name}");

                task = tasks[0];
            }

            return tasks.Length > 0;
        }

        GoalStep CheckIfShouldCreateStagingFleets()
        {
            if (SkipFirstRun) // Hack - skipping first run to prevent insta war dec when loading a save. 
            {
                SkipFirstRun = false;
                return GoalStep.TryAgain;
            }

            if (!Owner.TryGetPrepareForWarType(TargetEmpire, out _))
                return Fail();

            var rel = Owner.GetRelations(TargetEmpire);
            if (WaitedTooLong(rel))
                return Fail();

            if (Owner.IsAtWarWithMajorEmpire && Owner.GetAverageWarGrade() < 7)
                return GoalStep.TryAgain;

            // an AI not losing badly enough to wait, but wanting peace, drops its own plans (not reprisals) and makes none against them for 30 turns (by pace)
            if (!rel.ReprisalWarPlan && Owner.ShouldCancelPrepareForWar())
            {
                rel.NoWarPlanBefore = Owner.Universe.StarDate + 3f * Owner.Universe.P.Pace;
                return Fail();
            }

            if (Owner.ShouldGoToWar(rel, TargetEmpire))
            {
                if (TargetEmpire.DetectPrepareForWarVsPlayer(Owner))
                    Owner.Universe.Notifications.NotifyPreparingForWar(Owner);

                return GoalStep.GoToNextStep;
            }

            return GoalStep.TryAgain;
        }

        GoalStep CreateTask()
        {
            if (!Owner.TryGetPrepareForWarType(TargetEmpire, out WarType warType))
                return Fail();

            if (!Owner.GetPotentialTargetPlanets(TargetEmpire, warType, out Planet[] targetPlanets))
                return Fail();

            TargetPlanet = Owner.SortPlanetTargets(targetPlanets, warType, TargetEmpire)[0];
            Owner.CreateStageFleetTask(TargetPlanet, TargetEmpire, this);
            StarDateAdded = Owner.Universe.StarDate; // the staging fleet's strength wanted fades from when its task is made
            return GoalStep.GoToNextStep;
        }

        GoalStep DeclareWarIfReady()
        {
            if (!TryGetTask(out MilitaryTask task))
                return Fail();

            if (!Owner.IsPreparingForWarWith(TargetEmpire))
            {
                if (Owner.IsAtWarWith(TargetEmpire) && task.Fleet != null)
                {
                    Owner.AI.AddGoal(new WarMission(Owner, TargetEmpire, TargetPlanet, task, 2));
                    return GoalStep.GoalComplete;
                }

                task.EndTask();
                return Fail();
            }

            if (task.Fleet?.TaskStep >= 100)
            {
                if (!Owner.TryGetPrepareForWarType(TargetEmpire, out WarType warType)
                    || !Owner.GetPotentialTargetPlanets(TargetEmpire, warType, out _))
                {
                    // no target planets were found for this war type
                    task.EndTask();
                    return Fail();
                }

                Owner.AI.DeclareWarOn(TargetEmpire, warType);
                int initialStrikeFleetTaskStep = task.Fleet.TaskStep == 100 ? 2 : 6;
                Owner.AI.AddGoal(new WarMission(Owner, TargetEmpire, TargetPlanet, task, initialStrikeFleetTaskStep));
                return GoalStep.GoalComplete;
            }

            if (task.Fleet == null && WaitedTooLong(Owner.GetRelations(TargetEmpire)))
            {
                task.EndTask();
                return Fail();
            }

            return GoalStep.TryAgain;
        }
    }
}