using Ship_Game.Audio;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.ExtensionMethods;
using static Ship_Game.AI.CombatStanceType;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Commands.Goals;
using Ship_Game.Universe;

namespace Ship_Game.AI
{
    public sealed partial class ShipAI
    {
        StanceType CombatRangeType => ToStanceType(CombatState);

        // For per-tick handlers that orbit/thrust to a planet (Bombard / Exterminate / Orbit /
        // Flee-to-safe-planet / Resupply): if the goal still has unconsumed detours and we're
        // far from the target, head to the next detour instead of straight at the planet.
        // Returns true when we short-circuited; caller should skip its orbit/bomb step this tick.
        bool TryRouteToOrbitTarget(ShipGoal goal, FixedSimTime timeStep)
        {
            if (goal.Detours == null || goal.Detours.Length == 0 || goal.TargetPlanet == null)
                return false;

            Vector2 target = goal.TargetPlanet.Position;
            Vector2 thrust = goal.GetThrustTarget(target, Owner);
            if (thrust == target)
                return false; // all detours consumed, fall through to normal orbit/thrust

            ThrustOrWarpToPos(thrust, timeStep);
            return true;
        }

        void DoOrbit(FixedSimTime timeStep, ShipGoal goal)
        {
            if (!TryRouteToOrbitTarget(goal, timeStep))
                Orbit.Orbit(goal.TargetPlanet, timeStep);
        }

        void DoBoardShip(FixedSimTime timeStep)
        {
            HasPriorityTarget = true;
            ChangeAIState(AIState.Boarding);
            var escortTarget = EscortTarget;
            if (!Owner.HasOurBoarders || escortTarget == null || escortTarget.IsDeadOrDying || escortTarget.IsLaunchingOrLanding
                || escortTarget.Loyalty == Owner.Loyalty || !escortTarget.CanBeBoardedBy(Owner.Loyalty)
                || Owner.Loyalty.MayNotBoard(escortTarget.Loyalty))
            {
                ClearOrders(State);
                if (Owner.IsHangarShip)
                {
                    if (Owner.Mothership.Carrier.TroopsOut)
                        Owner.DoEscort(Owner.Mothership);
                    else
                        OrderReturnToHangar();
                }
                return;
            }

            ThrustOrWarpToPos(escortTarget.Position, timeStep);
            float distance = Owner.Position.Distance(escortTarget.Position);
            if (distance < LandShip.BoardingRange(escortTarget))
            {
                TryLandOnShip(escortTarget);
            }
            else if (distance > 10000f && Owner.Mothership?.AI.CombatState == CombatState.AssaultShip)
            {
                OrderReturnToHangar();
            }
        }

        public bool IsTargetValid(Ship ship)
        {
            if (ship == null)
                return false;

            if (Owner.IsResearchStation && !Owner.Loyalty.IsAtWarWith(ship.Loyalty))
                return false; // prevent neutral research station from shooting at eachother

            if (ship.Active && !ship.Dying && !ship.IsInWarp &&
                Owner.Loyalty.IsEmpireAttackable(ship.Loyalty, ship))
                return true;

            return Owner.Loyalty.isPlayer
                   && HasPriorityTarget
                   && ship.Active && !ship.Dying
                   && ship.Loyalty != Owner.Loyalty
                   && ship.InPlayerSensorRange
                   && !Owner.Loyalty.IsAlliedWith(ship.Loyalty);
        }

        Ship UpdateCombatTarget()
        {
            if (IsTargetValid(Target))
                return Target;
            
            if (State == AIState.Pursue)
                DequeueCurrentOrder();

            if (HasPriorityTarget && HandOverPriorityTarget())
                return Target;

            Target = PotentialTargets.Find(t => IsTargetValid(t)
                                                && t.Position.InRadius(Owner.Position, Owner.SensorRange)
                                                && MayChase(t));
            return Target;
        }

        void DoCombat(FixedSimTime timeStep)
        {
            if (PullBackFromChase(timeStep))
                return;

            Ship target = UpdateCombatTarget();
            if (target == null)
            {
                // this check here, in-case exit auto-combat logic already triggered
                if (Owner.InCombat)
                {
                    ExitCombatState();
                    if (Owner.IsHangarShip)
                        BackToCarrier();
                }
                return;
            }

            AwaitClosest = null; // TODO: Why is this set here?

            if (!HasPriorityOrder && !HasPriorityTarget && Owner.Weapons.Count == 0 && !Owner.Carrier.HasActiveHangars)
                CombatState = CombatState.Evade;

            float distanceToTarget = target.Position.Distance(Owner.Position);
            bool movesToTarget = CombatState != CombatState.HoldPosition && !HoldsBack || HasPriorityTarget; // on Hold Position, or holding back, only a target the player picked draws the ship out
            bool priorityMove = HasPriorityOrder && movesToTarget;
            bool inReach = distanceToTarget <= 7500f || distanceToTarget <= Owner.DesiredCombatRange;

            // a priority order moves the ship to its target even in combat
            if (priorityMove)
            {
                MoveToEngageTarget(target, timeStep);
            }
            else if (movesToTarget && FlyFlankRound(target, inReach, timeStep))
            {
                Owner.Carrier.TryAssaultShipCombat();
            }
            // if we're outside of 7500 and also of desired combat range (which can be huge for carriers) then move towards target
            else if (movesToTarget && !inReach)
            {
                MoveToEngageTarget(target, timeStep);
                // a jump covering less than 7500 before its chosen range drops it out is called off
                if (!HasPriorityOrder && !HasPriorityTarget && Owner.IsSpooling
                    && distanceToTarget < Owner.DesiredCombatRange + FormationWarpExitDistance)
                    Owner.HyperspaceReturn();
            }
            else // we are in range:
            {
                if (movesToTarget && TryOvertakeTargetInReach(target, distanceToTarget))
                    return;

                // Disengage from warp, or give up a jump still spooling, if we get close enough to the target
                // For big ships this can be 110% of DesiredCombatRange,
                // but also ensure we are far enough to prevent warping on top of enemy fleets
                //   which can be a detriment and also an exploit by players
                bool closeEnough = distanceToTarget < 7500f || distanceToTarget < Owner.DesiredCombatRange * 1.1f;
                if (closeEnough && Owner.IsSpoolingOrInWarp)
                {
                    Owner.HyperspaceReturn();
                }

                if (Intercepting && !HoldsBack && CombatRangeType == StanceType.RangedCombatMovement)
                {
                    // clamp the radius here so that it wont flounder if the ship has very long range weapons.
                    float radius = Owner.DesiredCombatRange * 3f;
                    if (Owner.Position.OutsideRadius(target.Position, radius))
                    {
                        ThrustOrWarpToPos(target.Position, timeStep);
                        if (closeEnough && Owner.IsSpooling) // a move this close to its target starts no jump
                            Owner.HyperspaceReturn();
                        return;
                    }
                    if (distanceToTarget < Owner.DesiredCombatRange)
                        Intercepting = false;
                }

                if (HoldsBack && !HasPriorityTarget)
                    HoldBackInCombat(target, distanceToTarget, timeStep);
                else
                    CombatAI.ExecuteCombatTactic(timeStep);
                if (closeEnough && Owner.IsSpooling) // a stance's move this close starts no jump
                    Owner.HyperspaceReturn();
                Owner.Carrier.TryAssaultShipCombat();
            }
        }

        // a ship holding back stops and faces its target; on a stance that keeps its distance it backs away from one inside its range
        void HoldBackInCombat(Ship target, float distanceToTarget, FixedSimTime timeStep)
        {
            RotateTowardsPosition(Owner.PredictAim(target), timeStep, 0.2f);
            float keepAt = Owner.DesiredCombatRange * 0.9f;
            if (CombatState is CombatState.Artillery or CombatState.GuardMode && distanceToTarget < keepAt)
                Owner.SubLightAccelerate(stlSpeedLimit: keepAt - distanceToTarget, Thrust.Reverse);
            else
                ReverseThrustUntilStopped(timeStep);
        }

        internal void MoveToEngageTarget(Ship target, FixedSimTime timeStep)
        {
            if (!Owner.Loyalty.isPlayer && ShouldTryOvertakeTarget() && !Owner.IsInhibitedByUnfriendlyGravityWell)
            {
                Vector2 prediction = OvertakePoint(target, out Vector2 heading);
                if (Owner.Position.Distance(prediction) > 15_000)
                    OrderOvertake(prediction, heading);

                return;
            }

            // TODO: ADD fleet formation warp logic here. 
            if (CombatRangeType == StanceType.RangedCombatMovement )
            {
                Vector2 prediction = target.Position;
                Weapon fastestWeapon = Owner.FastestWeapon;
                if (fastestWeapon != null && target.CurrentVelocity > 0) // if we have a weapon
                {
                    float distance = Owner.Position.Distance(target.Position);
                    if (distance < 7500)
                        prediction = fastestWeapon.ProjectedImpactPointNoError(target);
                }

                ThrustOrWarpToPos(SpreadByGroupPlace(prediction), timeStep);
            }
            else
            {
                ThrustOrWarpToPos(SpreadByGroupPlace(Target.Position), timeStep);
            }

            bool ShouldTryOvertakeTarget()
            {
                // A stationary ship (station/platform) can't overtake anything; issuing a Pursue
                // priority-order move only drops it out of combat (it never reaches the prediction
                // point). This is what left Remnant portals oscillating Combat<->Pursue instead of
                // fighting in place.
                // a ship on its fleet's move keeps that move, which an overtake would clear, and a flanker its round
                if (Owner.IsInWarp || target.IsInWarp || Owner.Stats.IsStationary || Owner.EnginesKnockedOut || Owner.TractorDamage > 0f
                    || !CanWarpNow || OnFleetMove || RoundAheadAt(target) || Owner.Loyalty.Random.RollDice(95 - Owner.Level))
                    return false;

                float distance = Owner.Position.Distance(target.Position);
                return distance < 15_000 && distance > Owner.WeaponsMaxRange * 0.7f && OutpacedAt < target.CurrentVelocity;
            }
        }

        // an overtake is flown in warp, so a ship held out of it, even one caught after this step counted its readiness, or with no working warp drive, stays in its fight
        bool CanWarpNow => Owner.ShipEngines.ReadyForWarp != WarpStatus.UnableToWarp && !Owner.Inhibited;

        // above Normal difficulty a target at three quarters of the chaser's top speed is cut off too
        float OutpacedAt => Owner.Universe.P.Difficulty > GameDifficulty.Normal ? Owner.MaxSTLSpeed * 0.75f : Owner.MaxSTLSpeed;

        // a point ahead of a target getting away, on the forward half of a circle around where it is headed
        Vector2 OvertakePoint(Ship target, out Vector2 heading)
        {
            heading = target.CurrentVelocity > 1f ? target.VelocityDirection : target.Direction;
            return target.Position.GenerateRandomPointOnForwardHalfArc(heading.ToRadians(), 2000, Owner.Loyalty.Random)
                   + heading * (target.CurrentVelocity * 4 + 7500 + Owner.Radius*5);
        }

        // a pursuit to the point, keeping the orbit or escort the ship had
        void OrderOvertake(Vector2 point, Vector2 heading)
        {
            Planet orbiting = FindGoal(Plan.Orbit, out ShipGoal orbit) ? orbit.TargetPlanet : null;
            AIState orbitState = orbit?.WantedState ?? AIState.Orbit;
            Ship escorting = FindGoal(Plan.Escort, out ShipGoal escort) ? escort.TargetShip : null;
            OrderMoveToNoStop(point, heading, AIState.Pursue, MoveOrder.Pursue);
            if (orbiting != null)
                AddOrbitPlanetGoal(orbiting, orbitState);
            else if (escorting is { Active: true })
                AddEscortGoal(escorting, clearOrders: false);

            ChangeAIState(AIState.Pursue);
        }

        // an AI ship in reach of a target backing away from it fast enough to be cut off goes for a point ahead of it now and then, a close-range attacker more often, a fleet ship only once the target is past its guns
        internal bool TryOvertakeTargetInReach(Ship target, float distance)
        {
            if (Owner.Loyalty.isPlayer || Owner.IsHangarShip || CombatState == CombatState.Evade || Owner.IsInWarp || target.IsInWarp
                || Owner.Stats.IsStationary || Owner.EnginesKnockedOut || Owner.TractorDamage > 0f || !CanWarpNow || OnFleetMove || RoundAheadAt(target)
                || distance >= 7500f || distance <= Owner.DesiredCombatRange || distance <= Owner.WeaponsMaxRange * 0.7f
                || Owner.Fleet != null && distance <= Owner.WeaponsMaxRange
                || (distance < 3000f && distance <= Owner.WeaponsMaxRange) // close in and under its guns, the target is fought where it is
                || OutpacedAt >= target.CurrentVelocity || target.Velocity.Dot(target.Position - Owner.Position) <= 0f
                || Owner.IsInhibitedByUnfriendlyGravityWell)
            {
                return false;
            }

            float chance = CombatState is CombatState.ShortRange or CombatState.AttackRuns ? 0.5f : 0.1f;
            if (!Owner.Loyalty.Random.RollDice(chance))
                return false;

            OrderOvertake(OvertakePoint(target, out Vector2 heading), heading);
            return true;
        }

        const float MaxGroupSpread = 3750f;

        // the point where a straight line from this ship passes the target at its place in its fleet or group
        Vector2 SpreadByGroupPlace(Vector2 targetPos)
        {
            float lateral = Owner.Fleet != null ? Owner.RelativeFleetOffset.X : GroupLateralOffset;
            if (lateral == 0f)
                return targetPos;

            (Vector2 direction, float distance) = Owner.Position.GetDirectionAndLength(targetPos);
            if (distance <= 7500f)
                return targetPos;

            lateral = lateral.Clamped(-MaxGroupSpread, MaxGroupSpread);
            float along = (float)Math.Sqrt(distance*distance - lateral*lateral);
            return Owner.Position + (direction*along + direction.RightVector()*lateral) * (along / distance);
        }

        void DoMinePlanet(FixedSimTime timeStep, ShipGoal g)
        {
            if (Owner.Mothership == null || !Owner.Mothership.Active)
            {
                OrderScuttleShip();
                return;
            }

            Planet planet = g.TargetPlanet;
            Vector2 wantedPos = g.MovePosition;
            if (wantedPos.OutsideRadius(Owner.Position, Owner.MaxSTLSpeed * 0.5f))
            {
                ThrustOrWarpToPos(wantedPos, timeStep, Owner.STLSpeedLimit);
                return;
            }

            ReverseThrustUntilStopped(timeStep);
            float miningRate = planet.Mining.Richness * timeStep.FixedTime 
                                                      * Owner.Loyalty.data.MiningSpeedMultiplier 
                                                      / Owner.Universe.P.TurnTimer;
            Owner.LoadCargo(planet.Mining.CargoId, miningRate);
            if (Owner.CargoSpaceFree == 0)
            {
                ClearOrders();
                Owner.InitLaunch(LaunchPlan.MinerReturn, Owner.Rotation.ToDegrees());
                OrderReturnToHangar();
            }
            else if (Owner.CargoSpaceFree > planet.Mining.Richness 
                && Owner.Position.OutsideRadius(planet.Position, planet.Mining.MaxMiningRadius*1.25f))
            {
                OrderMinePlanet(planet);
            }
        }

        void DoDeploy(ShipGoal g, FixedSimTime timeStep)
        {
            Goal goal = g.Goal;
            if (goal is not DeepSpaceBuildGoal bg)
                return;

            Planet target = g.TargetPlanet;
            if (target == null && bg.TetherPlanet != null)
            {
                target = bg.TetherPlanet;
                if (target == null 
                    || target.IsMineable && target.Mining.Owner != null && target.Mining.Owner != Owner.Loyalty) 
                {
                    OrderScrapShip();
                    return;
                }
            }

            if (RefitOrbitalCalledOff(goal))
            {
                OrderScrapShip();
                return;
            }

            if (goal.BuildPosition.OutsideRadius(Owner.Position, (Owner.CurrentVelocity *2).UpperBound(500)))
            {
                ThrustOrWarpToPos(bg.GetThrustTarget(Owner), timeStep);
                return;
            }

            ReverseThrustUntilStopped(timeStep);
            Owner.Construction.AddConstructionEffects(bg.TetherPlanet);
            if (!Owner.Construction.ConsturctionCompleted)
                return;

            Owner.Construction.Complete();
            Ship orbital = Ship.CreateShipAtPoint(Owner.Universe, bg.ToBuild.Name, Owner.Loyalty, goal.BuildPosition);
            if (orbital == null)
                return;

            if (orbital.IsSubspaceProjector)
                Owner.Loyalty.AI.SpaceRoadsManager.AddProjectorToRoadList(orbital, goal.BuildPosition);

            if (orbital.IsDysonSwarmController)
            {
                if (!Owner.System.EmpireOwnsDysonSwarm(Owner.Loyalty) 
                    || !Owner.System.DysonSwarm.TryConnectControllerToGrid(orbital))
                {
                    orbital.QueueTotalRemoval();
                }
            }

            Owner.QueueTotalRemoval();
            if (goal.OldShip?.Active == true) // we are refitting something
            {
                goal.OldShip.TransferCargoUponRefit(orbital);
                goal.OldShip.TransferTroopsUponRefit(orbital);
                goal.OldShip.QueueTotalRemoval();
            }

            if (bg.TetherPlanet != null)
            {
                Planet planetToTether = bg.TetherPlanet;
                orbital.TetherToPlanet(planetToTether);
                orbital.TetherOffset = bg.TetherOffset;
                UpdateResearchStationGoal(orbital, bg.TetherPlanet, goal.OldShip);
                UpdateMiningOpsGoal(orbital, bg.TetherPlanet, goal.OldShip);
                if (planetToTether.IsOverOrbitalsLimit(orbital.ShipData) || planetToTether.IsMisplacedHabitat(orbital))
                    planetToTether.TryRemoveExcessOrbital(orbital);
            }
            else
            {
                UpdateResearchStationGoal(orbital, Owner.System, goal.OldShip);
                if (goal is SalvageDerelict salvage)
                    salvage.OnPlatformBuilt(orbital, Owner);
            }
        }

        void DoDeployOrbital(ShipGoal g, FixedSimTime timeStep)
        {
            Goal goal = g.Goal;
            if (goal is not DeepSpaceBuildGoal bg)
            {
                Log.Info("There was no goal for Construction ship deploying orbital");
                OrderScrapShip();
                return;
            }

            Planet target = bg.TetherPlanet;
            if (target == null 
                || target.Owner != Owner.Loyalty
                || target.IsMineable && target.Mining.OpsOwnedBySomeoneElseThan(Owner.Loyalty))
            {
                OrderScrapShip(); // Planet or Mining ops owner was changed
                return;
            }

            if (RefitOrbitalCalledOff(goal))
            {
                OrderScrapShip();
                return;
            }

            if (goal.BuildPosition.OutsideRadius(Owner.Position, (Owner.CurrentVelocity * 2).UpperBound(500)))
            {
                ThrustOrWarpToPos(bg.GetThrustTarget(Owner), timeStep);
                return;
            }

            ReverseThrustUntilStopped(timeStep);
            Owner.Construction.AddConstructionEffects(bg.TetherPlanet);
            if (!Owner.Construction.ConsturctionCompleted)
                return;

            Owner.Construction.Complete();
            Ship orbital = Ship.CreateShipAtPoint(Owner.Universe, bg.ToBuild.Name, Owner.Loyalty, goal.BuildPosition);
            if (orbital != null)
            {
                orbital.Position = goal.BuildPosition;
                orbital.TetherToPlanet(target);
                Owner.QueueTotalRemoval();
                if (goal.OldShip?.Active == true) // we are refitting something
                {
                    goal.OldShip.TransferCargoUponRefit(orbital);
                    goal.OldShip.QueueTotalRemoval();
                }
                else
                {
                    target.TryRemoveExcessOrbital(orbital);
                }

                UpdateResearchStationGoal(orbital, target, goal.OldShip);
                UpdateMiningOpsGoal(orbital, target, goal.OldShip);
            }
        }

        // the orbital to refit is gone, coming apart, or changed or changing hands
        bool RefitOrbitalCalledOff(Goal goal)
            => goal is RefitOrbital && goal.OldShip is { } old
               && (!old.Active || old.Dismantling || old.Loyalty != Owner.Loyalty || old.LoyaltyTracker.ChangesFrom(Owner.Loyalty));

        void UpdateResearchStationGoal(Ship orbital, ExplorableGameObject target, Ship oldShipToRefit)
        {
            if (!orbital.IsResearchStation)
                return;

            Goal goal = Owner.Loyalty.AI.FindGoal(g => g.IsResearchStationGoal(target)
                                                  && (oldShipToRefit == null
                                                      ? g.StepName == "WaitForConstructor"
                                                            && g.TargetShip == null
                                                            && g.ToBuild?.Name == orbital.Name
                                                      : g.TargetShip == oldShipToRefit));
            if (goal != null)
            {
                goal.TargetShip = orbital;
                Owner.Universe.AddEmpireToResearchableList(Owner.Loyalty, target);
            }
        }

        void UpdateMiningOpsGoal(Ship orbital, Planet planet, Ship oldShipToRefit)
        {
            if (!orbital.IsMiningStation)
                return;

            Goal goal = Owner.Loyalty.AI.FindGoal(g => g.IsMiningOpsGoal(planet)
                                                  && (oldShipToRefit == null
                                                      ? g.StepName == "WaitForConstructor" 
                                                            && g.TargetShip == null 
                                                            && g.ToBuild?.Name == orbital.Name
                                                      : g.TargetShip == oldShipToRefit));

            if (goal != null)
                goal.TargetShip = orbital;

            if (!planet.Mining.HasOpsOwner)
                planet.Mining.ChangeOwnershipIfNeeded(Owner.Loyalty);
        }

        // Gravity-well routing for the explore legs. The explore loop thrusts directly at the
        // target system/planet, so without this it beelines straight THROUGH intervening known
        // systems and gets warp-inhibited crossing them (e.g. a scout cutting through Aphronn on
        // the way to a distant target). Mirrors the goal/trade detour pattern: compute a detour
        // chain once per leg (keyed on the target object so orbiting planets don't force a
        // recompute every tick), then walk it via GravityWellRouter.GetThrustTarget.
        // Deliberately not [StarData]: a mid-flight save/load just clears the cache and the
        // next tick recomputes a fresh chain from the current position.
        object ExploreDetourTarget;
        Vector2[] ExploreDetours;
        int ExploreDetourIndex;
        int ExploreKeptDetour;
        Vector2 ExploreThrustTarget(object legTarget, Vector2 dest)
        {
            if (!ReferenceEquals(ExploreDetourTarget, legTarget))
            {
                ExploreDetourTarget = legTarget;
                ExploreDetours = GravityWellRouter.BuildDetours(Owner, Owner.Position, dest, MoveOrder.Regular);
                ExploreDetourIndex = 0;
                ExploreKeptDetour = 0;
            }
            return GravityWellRouter.GetThrustTarget(Owner, ExploreDetours, ref ExploreDetourIndex, ref ExploreKeptDetour, dest);
        }

        // Test seam for the explore gravity-well routing wrapper (see TestGravityWellRouter).
        public Vector2 TestExploreThrustTarget(object legTarget, Vector2 dest) => ExploreThrustTarget(legTarget, dest);

        public void DoExplore(FixedSimTime timeStep)
        {
            SetPriorityOrder(true);
            IgnoreCombat = true;
            if (ExplorationTarget == null)
            {
                if (!Owner.Loyalty.AI.ExpansionAI.AssignExplorationTargetSystem(Owner, out ExplorationTarget))
                    ClearOrders(); // FB - could not find a new system to explore
            }
            else if (DoExploreSystem(timeStep))
            {
                Owner.Loyalty.AI.ExpansionAI.RemoveExplorationTargetFromList(ExplorationTarget);
                ExplorationTarget.AddSystemExploreSuccessMessage(Owner.Loyalty);
                ExplorationTarget = null;
            }
        }

        bool DoExploreSystem(FixedSimTime timeStep)
        {
            if (Owner.System != null 
                && BadGuysNear 
                && Owner.System.ShipList.Any(s => s.AI.Target == Owner)
                && !Owner.IsInWarp)
            {
                ClearOrders();
                if (Owner.TryGetScoutFleeVector(out Vector2 escapePos))
                {
                    OrderMoveTo(escapePos, Owner.Direction.DirectionToTarget(escapePos), AIState.Flee, MoveOrder.NoStop);
                    Vector2 secondaryPos = escapePos.GenerateRandomPointOnCircle(20_000, Random);  
                    OrderMoveTo(secondaryPos, escapePos.DirectionToTarget(secondaryPos), AIState.Flee, MoveOrder.NoStop | MoveOrder.AddWayPoint);
                    AddShipGoal(Plan.Explore, AIState.Explore); // Add a new exploration order to the queue to fall back to after flee is done
                }
                else
                {
                    OrderFlee();
                }

                return false;
            }

            if (!ExplorationTarget.IsExploredBy(Owner.Loyalty))
            {
                // First we explore the star, since we don't know what is in the system yet.
                DoExploreUnknownSystem(timeStep, ExplorationTarget);
                if (!ExplorationTarget.IsExploredBy(Owner.Loyalty))
                    return false;
            }

            // We explored the Star, now we can proceed to the planets
            if (!TryGetClosestUnexploredPlanet(ExplorationTarget, out PatrolTarget))
            {
                ExplorationTarget.UpdateFullyExploredBy(Owner.Loyalty);
                return true; // All planets explored
            }

            MovePosition = PatrolTarget.Position;
            {
                ThrustOrWarpToPos(ExploreThrustTarget(PatrolTarget, MovePosition), timeStep);
                if (Owner.Position.InRadius(MovePosition, Owner.ExplorePlanetDistance))
                {
                    PatrolTarget.SetExploredBy(Owner.Loyalty);
                    Owner.Loyalty.AI.ExpansionAI.AddFoundPlanet(PatrolTarget);
                    Owner.AddExoticFoundNotification(PatrolTarget);
                }
            }

            return false;
        }

        void DoExploreUnknownSystem(FixedSimTime timeStep, SolarSystem system)
        {
            MovePosition = system.Position;
            // We are doing faster updates that the 1 per second Explore of normal ships
            // Since we are now actively scouting the system
            if (Owner.Position.InRadius(MovePosition, Owner.ExploreSystemDistance))
            {
                if (Owner.Loyalty.isPlayer && system.IsResearchable && !system.IsExploredBy(Owner.Loyalty))
                    Owner.Universe.Screen.NotificationManager?.AddReseachableStar(system);

                system.SetExploredBy(Owner.Loyalty);
                return;
            }

            ThrustOrWarpToPos(ExploreThrustTarget(system, MovePosition), timeStep);
        }

        void DoRebase(FixedSimTime timeStep, ShipGoal goal)
        {
            DoLandTroop(timeStep, goal);
        }

        internal Vector2 LandingOffset;

        void DoLandTroop(FixedSimTime timeStep, ShipGoal goal)
        {
            Planet planet = goal.TargetPlanet;
            if (planet.Owner != null 
                && planet.Owner != Owner.Loyalty 
                && !Owner.Loyalty.IsAtWarWith(planet.Owner))
            {
                AbortLandNoFleet(planet);
                return;
            }

            if (LandingOffset.AlmostZero())
                LandingOffset = FindLandingOffset(planet);

            Vector2 landingSpot = planet.Position + LandingOffset;
            if (Owner.IsDefaultAssaultShuttle || Owner.IsDefaultTroopShip)
            {
                if (!Owner.IsHangarShip && LandShip.LandsOnSpacePort(LandPlan.Troops, planet, Owner.Loyalty))
                {
                    FlyInToLand(timeStep, goal, planet, LandPlan.Troops);
                    return;
                }

                // force the ship out of warp if we get too close
                // this is a balance feature, measured from the landing spot and not from a detour on the way
                Vector2 thrustTarget = goal.GetThrustTarget(landingSpot, Owner);
                ThrustOrWarpToPos(thrustTarget, timeStep, warpExitDistance: thrustTarget == landingSpot ? Owner.WarpOutDistance : 0f);
                LandTroopsViaSingleTransport(planet, landingSpot);
            }
            else
            {
                LaunchShuttlesFromTroopShip(timeStep, planet, landingSpot, goal);
            }
        }

        // Assault Shuttles dive to drop their troop and climb back, a carrier's shuttle then flies back to its hangar
        // Single Troop Ships land on the planet, and the ship is spent once its troop lands
        void LandTroopsViaSingleTransport(Planet planet, Vector2 landingSpot)
        {
            bool dives = Owner.IsDefaultAssaultShuttle || Owner.IsHangarShip;
            float range = Owner.Radius + 40f;
            if (dives && Owner.Direction.Dot(Owner.Position.DirectionToTarget(landingSpot)) > 0.98f)
                range += LandShip.DiveDistance(Owner);

            if (CanStartLanding(landingSpot, range))
                Owner.InitLanding(dives ? LandPlan.AssaultDive : LandPlan.Troops, planet);
        }

        public void FlyOnAfterTroopLanding(Planet planet)
        {
            if (Owner.IsHangarShip && Owner.Mothership.Active)
            {
                OrderReturnToHangar();
                return;
            }

            if (OrderQueue.TryPeekFirst(out ShipGoal goal) && goal.Plan is Plan.LandTroop or Plan.Rebase && goal.TargetPlanet == planet)
                DequeueCurrentOrder();

            if (OrderQueue.NotEmpty)
                return;

            if (planet.Owner != null && planet.Owner != Owner.Loyalty && !Owner.Loyalty.IsAtWarWith(planet.Owner))
                AbortLandNoFleet(planet);
            else
                OrderRebaseToNearest();
        }

        // Big Troop Ships will launch their own Assault Shuttles to land them on the planet
        void LaunchShuttlesFromTroopShip(FixedSimTime timeStep, Planet planet, Vector2 launchPos, ShipGoal goal)
        {
            if (Owner.Position.InRadius(planet.Position, planet.Radius *1.4f))
                ThrustOrWarpToPos(launchPos, timeStep, warpExitDistance: Owner.WarpOutDistance);
            else if (!TryRouteToOrbitTarget(goal, timeStep)) // Doing orbit with AssaultPlanet state to continue landing troops if possible
                Orbit.Orbit(planet, timeStep);

            if (Orbit.InOrbit)
            {
                if (planet.WeCanLandTroopsViaSpacePort(Owner.Loyalty))
                {
                    // We can land all our troops without assault bays since its our planet with space port
                    if (Owner.LandTroopsOnPlanet(planet) > 0)
                        Owner.SendTroopShuttlesToShip(planet);
                }
                else
                {
                    Owner.Carrier.AssaultPlanet(planet); // Launch Assault shuttles or use Transporters (STSA)
                }

                if (!Owner.HasSquadThatMayLandOn(planet))
                {
                    OrderOrbitPlanet(planet, clearOrders: true);
                }
            }
        }

        Vector2 FindLandingOffset(Planet planet)
        {
            if (!Owner.IsSingleTroopShip && !Owner.IsDefaultAssaultShuttle)
                return planet.Position - planet.Position.GenerateRandomPointOnCircle(planet.Radius * 1.5f, planet.Random);

            // anywhere on the half of the planet facing the ship: a spot on the far half is mirrored onto it
            Vector2 offset = Vector2.Zero.GenerateRandomPointInsideCircle(planet.Radius, planet.Random);
            Vector2 toShip = planet.Position.DirectionToTarget(Owner.Position);
            float along = offset.Dot(toShip);
            return along < 0f ? offset - toShip * (2f * along) : offset;
        }

        void DoRefit(FixedSimTime timeStep, ShipGoal goal)
        {
            if (Owner.IsPlatformOrStation)
            {
                ClearOrders(AIState.Refit); // orbitals wait in place for the empire goal
                return;
            }

            if (!EmpireHoldsGoal(GoalType.Refit, timeStep))
            {
                ClearOrders(); // Could not find empire refit goal
                return;
            }

            if (goal.TargetPlanet != null && goal.TargetPlanet.Owner != Owner.Loyalty)
            {
                ReverseThrustUntilStopped(timeStep); // the empire goal picks another port
                return;
            }

            IgnoreCombat = true;
            FlyInToLand(timeStep, goal, goal.TargetPlanet, LandPlan.Refit);
        }

        void DoRepairDroneLogic(Weapon w)
        {
            Ship repairMe = FriendliesNearby.FindMinFiltered(
                filter: ship => ShipNeedsRepair(ship, ShipResupply.RepairDroneRange),
                selector: ship => ship.InternalSlotsHealthPercent);

            if (repairMe == null) return;
            Vector2 target = w.Origin.DirectionToTarget(repairMe.Position);
            target.Y = target.Y * -1f;
            w.FireDrone(target);
        }

        bool ShipNeedsRepair(Ship target, float maxDistance)
        {
            return target.Active
                    && target.HealthPercent < ShipResupply.RepairDroneThreshold
                    && Owner.Position.Distance(target.Position) <= maxDistance;
        }

        void DoOrdinanceTransporterLogic(ShipModule module)
        {
            var ships = (Array<Ship>)module.GetParent().Loyalty.OwnedShips;
            Ship repairMe = ships.FindMinFiltered(
                        filter: ship => Owner.Position.Distance(ship.Position) <= module.TransporterRange + 500f
                                        && ship.Ordinance < ship.OrdinanceMax && !ship.Carrier.HasOrdnanceTransporters,
                        selector: ship => ship.Ordinance);
            if (repairMe == null)
                return;

            module.TransporterTimer = module.TransporterTimerConstant;

            float transferAmount    = module.TransporterOrdnance > module.GetParent().Ordinance
                ? module.GetParent().Ordinance : module.TransporterOrdnance;
            float ordnanceLeft = repairMe.ChangeOrdnance(transferAmount);
            module.GetParent().ChangeOrdnance(ordnanceLeft - transferAmount);
            module.GetParent().AddPower(module.TransporterPower * ((ordnanceLeft - transferAmount) / module.TransporterOrdnance));

            if (Owner.InFrustum)
                GameAudio.PlaySfxAsync("transporter", module.GetParent().SoundEmitter);
        }

        void DoAssaultTransporterLogic(ShipModule module)
        {
            if (NearByShips.IsEmpty)
                return;

            ShipWeight ship = NearByShips.Where(
                    s => s.Ship.Loyalty != null && s.Ship.Loyalty != Owner.Loyalty && s.Ship.ShieldPower <= 0 && s.Ship.CanBeBoardedBy(Owner.Loyalty)
                         && s.Ship.Position.InRadius(Owner.Position, module.TransporterRange + 500f))
                .OrderBy(sw => Owner.Position.SqDist(sw.Ship.Position))
                .FirstOrDefault();
            
            if (ship.Ship == null)
                return;

            int landed = Owner.LandBoardersOnShip(ship.Ship, module.TransporterTroopAssault);
            if (landed > 0)
            {
                module.TransporterTimer = module.TransporterTimerConstant;
                if (Owner.InFrustum) // @todo audio should not be here
                    GameAudio.PlaySfxAsync("transporter");
            }
        }

        void DoReturnToHangar(FixedSimTime timeStep)
        {
            if (!Owner.IsHangarShip || !Owner.Mothership.Active)
            {
                ClearOrders(State);
                if      (Owner.IsMiningShip || Owner.IsConstructor) Owner.Die(null, true);
                else if (Owner.ShipData.Role == RoleName.supply)    OrderScrapShip();
                else                                                GoOrbitNearestPlanetAndResupply(true);
                return;
            }

            // scrap drones which fall outside of Mothership's control radius
            if (Owner.DesignRole == RoleName.drone && 
                !Owner.InRadius(Owner.Mothership.Position, Owner.Mothership.SensorRange))
            {
                Owner.Die(null, true);
                return;
            }

            FlyInToHangar(timeStep, Owner.Mothership);
        }

        public void LandTroopsAfterTouchdown(Ship target)
        {
            if (target.IsDeadOrDying || target.IsLaunchingOrLanding)
                return;

            if (target.Loyalty != Owner.Loyalty)
            {
                if (!Owner.Loyalty.MayNotBoard(target.Loyalty))
                {
                    Owner.TryLandSingleBoarderOnShip(target);
                    Owner.Loyalty.ResetTargetsForShipsTargetingAfterBoarding(target);
                }
                if (Owner.Active)
                    OrderReturnToHangar();
                return;
            }

            int freeRoom = target.TroopCapacity - target.TroopCount;
            for (int i = 0; i < freeRoom && Owner.GetOurFirstTroop(out Troop troop); ++i)
            {
                if (troop.IsVehicle && !target.TakesVehicleSquadNow)
                    break;
                troop.LandOnShip(target);
            }

            if (Owner.Active && !Owner.HasOurTroops)
                OrderReturnToHangar();
        }

        public void ReturnToMothership(Ship mothership)
        {
            if (Owner.IsDefaultTroopTransport)
                Owner.LandTroopsOnShip(mothership);

            if (Owner.IsSupplyShuttle) // fbedard: Supply ship return with Ordinance
                mothership.ChangeOrdnance(Owner.Ordinance);

            if (Owner.IsMiningShip && !mothership.Dismantling)
            {
                string cargoId = mothership.GetTether()?.Mining.CargoId ?? "";
                if (cargoId.NotEmpty())
                {
                    float maxToload = (mothership.MiningStationCargoSpaceMax - mothership.GetOtherCargo(cargoId)).LowerBound(0);
                    mothership.LoadCargo(cargoId, Owner.GetOtherCargo(cargoId).UpperBound(maxToload));
                }
            }
            Owner.Carrier.ScuttleHangarShips();
            mothership.ChangeOrdnance(Owner.ShipRetrievalOrd); // Get back the ordnance it took to launch the ship

            // find which hangar is the owner of this ship
            ShipModule owningHangar = mothership.Carrier.AllHangars.Find(
                                    h => h.TryGetHangarShip(out Ship hs) && hs == Owner);
            if (owningHangar != null)
            {
                // Set up repair and rearm times
                float missingHealth   = Owner.HealthMax - Owner.Health;
                float missingOrdnance = Owner.OrdinanceMax - Owner.Ordinance;
                float repairTime      = missingHealth / (mothership.RepairRate + Owner.RepairRate + mothership.Level * 10);
                float rearmTime       = missingOrdnance / (2 + mothership.Level);
                float shuttlePrepTime = Owner.IsDefaultAssaultShuttle ? 5 : 0;
                // FB - Here we are setting the hangar timer according to the R&R time. Cant be over the time to rebuild the ship
                owningHangar.HangarTimer = (repairTime + rearmTime + shuttlePrepTime).Clamped(5, owningHangar.HangarTimerConstant);
                owningHangar.SetHangarShip(null);

                mothership.OnShipReturned(Owner); // EVT: returned to base
            }
        }

        void DoReturnHome(FixedSimTime timeStep, ShipGoal goal)
        {
            if (Owner.HomePlanet?.Owner != Owner.Loyalty)
            {
                // find another friendly planet to land at
                Owner.UpdateHomePlanet(Owner.Loyalty.FindNearestSpacePort(Owner.Position));
                if (!Owner.IsHomeDefense // new home planet not found
                    || Owner.HomePlanet.System != Owner.System && !Owner.BaseCanWarp) // Cannot warp and its in another system
                {
                    // Nowhere to land, bye bye.
                    ClearOrders(AIState.Scuttle);
                    Owner.ScuttleTimer = 1;
                    return;
                }
            }

            if (Owner.InCombat)
                ClearOrders();

            if (Owner.SecondsAlive <= 5 || Owner.OnHighAlert)
                ThrustOrWarpToPos(Owner.HomePlanet.Position, timeStep);
            else
                FlyInToLand(timeStep, goal, Owner.HomePlanet, LandPlan.HomeDefense);
        }

        void DoBuilderReturnHome(FixedSimTime timeStep, ShipGoal goal)
        {
            if (goal.TargetPlanet.Owner != Owner.Loyalty)
            {
                // Nowhere to land, bye bye.
                ClearOrders(AIState.Scuttle);
                Owner.ScuttleTimer = 1;
                return;
            }

            FlyInToLand(timeStep, goal, goal.TargetPlanet, LandPlan.Builder);
        }

        void DoSupplyReturnHome(FixedSimTime timeStep, ShipGoal goal)
        {
            if (goal.TargetPlanet.Owner != Owner.Loyalty)
            {
                ClearOrders(AIState.Scuttle);
                Owner.ScuttleTimer = 1;
                return;
            }

            FlyInToLand(timeStep, goal, goal.TargetPlanet, LandPlan.Supply);
        }

        // a builder carrying a refund stops near its colony while the delivery sends down what fits, or lands there for all of it
        void DoDeliverRefund(FixedSimTime timeStep, ShipGoal goal)
        {
            Planet colony = goal.TargetPlanet;
            if (goal.Goal is not DeliverRefund delivery || delivery.OldShip != Owner || colony == null)
            {
                ClearOrders();
                return;
            }

            float stopRange = colony.Radius + DeliverRefund.StopDistance;
            if (delivery.Lands)
                FlyInToLand(timeStep, goal, colony, LandPlan.Refund);
            else if (!Owner.IsInWarp && Owner.Position.InRadius(colony.Position, stopRange + Owner.GetMinDecelerationDistance(Owner.CurrentVelocity))) // braking at sublight in time to come to rest there
                ReverseThrustUntilStopped(timeStep);
            else
                ApproachToLand(timeStep, goal.GetThrustTarget(colony.Position, Owner), colony.Position, stopRange, glideSpeed: 0f);
        }

        void DoLandOnPirateBase(FixedSimTime timeStep, ShipGoal goal)
        {
            Ship pirateBase = goal.TargetShip;
            if (pirateBase is not { Active: true } || pirateBase.Loyalty != Owner.Loyalty)
            {
                OrderPirateFleeHome();
                return;
            }

            float range = LandShip.SpacePortLandingRange(Owner);
            if (CanStartLanding(pirateBase.Position, range))
                Owner.InitLandingOnPirateBase(pirateBase);
            else
                ApproachToLand(timeStep, pirateBase.Position, pirateBase.Position, range, LaunchShip.ShipyardSpeed(Owner));
        }

        // the route to a ship more than twice the router's reach away is planned once for the trip (again after a load), and again where its last leg
        // ends if that ship is still that far; a plan for the same order comes the router's reach from the last; the trip ends within reach of the ship
        ShipGoal ShipRouteGoal;
        Vector2[] ShipRouteDetours;
        int ShipRouteDetourIndex;
        int ShipRouteKeptDetour;
        Vector2 ShipRouteLegEnd;
        ShipGoal ShipRoutePlannedFor;
        Vector2 ShipRoutePlannedAt;
        internal int ShipRoutesPlanned;

        // where to thrust on the way to a ship: a point of the route while it is far, the ship itself when nearer, with routing off or for a hangar ship; false within reach of it
        bool ThrustTargetOnWayToShip(ShipGoal goal, Vector2 shipPos, out Vector2 thrustTarget)
        {
            thrustTarget = shipPos;
            float reach = GravityWellRouter.DetourReachDistance;
            if (Owner.Position.InRadius(shipPos, reach))
            {
                ShipRouteGoal = null;
                ShipRoutePlannedFor = null;
                return false;
            }

            if (Owner.IsHangarShip || !GravityWellRouter.RoutesFor(Owner) || Owner.Position.InRadius(shipPos, 2f * reach))
            {
                ShipRouteGoal = null;
                return true;
            }

            bool onTrip = ReferenceEquals(ShipRouteGoal, goal);
            bool legEnded = onTrip && ShipRouteDetourIndex >= ShipRouteDetours.Length && Owner.Position.InRadius(ShipRouteLegEnd, reach);
            if (!onTrip || legEnded)
            {
                if (ReferenceEquals(ShipRoutePlannedFor, goal) && Owner.Position.InRadius(ShipRoutePlannedAt, reach))
                {
                    ShipRouteGoal = null;
                    return true;
                }

                ShipRouteGoal = goal;
                ShipRoutePlannedFor = goal;
                ShipRoutePlannedAt = Owner.Position;
                ShipRouteLegEnd = shipPos;
                ShipRouteDetours = GravityWellRouter.BuildDetours(Owner, Owner.Position, shipPos, MoveOrder.Regular);
                ShipRouteDetourIndex = 0;
                ShipRouteKeptDetour = 0;
                ++ShipRoutesPlanned;
            }

            thrustTarget = GravityWellRouter.GetThrustTarget(Owner, ShipRouteDetours, ref ShipRouteDetourIndex, ref ShipRouteKeptDetour, ShipRouteLegEnd);
            return true;
        }

        void DoRebaseToShip(FixedSimTime timeStep, ShipGoal goal)
        {
            if (EscortTarget == null || !EscortTarget.Active || EscortTarget.IsLanding
                                     || EscortTarget.AI.State == AIState.Scrap
                                     || EscortTarget.AI.State == AIState.Refit)
            {
                OrderRebaseToNearest();
                return;
            }

            if (ThrustTargetOnWayToShip(goal, EscortTarget.Position, out Vector2 thrustTarget))
            {
                ThrustOrWarpToPos(thrustTarget, timeStep);
                return;
            }

            ThrustOrWarpToPos(EscortTarget.Position, timeStep);
            if (Owner.Position.InRadius(EscortTarget.Position, LandShip.BoardingRange(EscortTarget)))
            {
                if (EscortTarget.TroopCount >= EscortTarget.TroopCapacity
                    || Owner.CarriesVehicleSquad && !EscortTarget.TakesVehicleSquadNow)
                {
                    OrderRebaseToNearest();
                    return;
                }

                TryLandOnShip(EscortTarget);
            }
        }

        void DoBuildOrbital(FixedSimTime timeStep, ShipGoal goal)
        {
            Ship constructor = goal.TargetShip;
            if (constructor == null 
                || !constructor.Active 
                || constructor.Loyalty != Owner.Loyalty && !Owner.Loyalty.IsAlliedWith(constructor.Loyalty))
            {
                OrderBuilderReturnHome(goal.TargetPlanet);
                return;
            }

            if (!Owner.Position.InRadius(constructor.Position, constructor.Radius + ConstructionShip.ConstructingDistance))
            {
                ThrustTargetOnWayToShip(goal, constructor.Position, out Vector2 thrustTarget);
                ThrustOrWarpToPos(thrustTarget, timeStep);
            }
            else
            {
                constructor.Construction.AddConstructionFromBuilder();
                OrderBuilderReturnHome(goal.TargetPlanet);
            }
        }

        void DoRearmShip(FixedSimTime timeStep, ShipGoal goal)
        {
            if (EscortTarget == null || !EscortTarget.Active)
            {
                ClearOrders();
                return;
            }

            if (!Owner.Position.InRadius(EscortTarget.Position, EscortTarget.Radius + 300f))
            {
                ThrustTargetOnWayToShip(goal, EscortTarget.Position, out Vector2 thrustTarget);
                ThrustOrWarpToPos(thrustTarget, timeStep);
            }
            else
                ReverseThrustUntilStopped(timeStep); // the empire goal takes care of the rearm
        }

        void DoSupplyShip(FixedSimTime timeStep, ShipGoal goal)
        {
            var escortTarget = EscortTarget;
            if (EscortTarget == null || !escortTarget.Active
                                     || escortTarget.AI.State == AIState.Resupply
                                     || escortTarget.AI.State == AIState.Scrap
                                     || escortTarget.AI.State == AIState.Refit)
            {
                OrderReturnToHangar();
                return;
            }

            
            ThrustTargetOnWayToShip(goal, escortTarget.Position, out Vector2 thrustTarget);
            ThrustOrWarpToPos(thrustTarget, timeStep);
            if (Owner.Position.InRadius(escortTarget.Position, escortTarget.Radius + 300f))
            {
                // remove amount from incoming supply (we counted full ordnance so remove it now)
                EscortTarget.Supply.ChangeIncomingOrdnance(-Owner.Ordinance);
                // how much the target did not take.
                float leftOverOrdnance = EscortTarget.ChangeOrdnance(Owner.Ordinance);
                // how much the target did take.
                float ordnanceDelivered = Owner.Ordinance - leftOverOrdnance;
                Owner.ChangeOrdnance(-ordnanceDelivered);
                Owner.SendOrdnanceShuttles(EscortTarget, ordnanceDelivered);
                EscortTarget.AI.TerminateResupplyIfDone(SupplyType.Rearm, terminateIfEnemiesNear: true);
                DequeueCurrentOrder();
                if (Owner.Ordinance < 1)
                    OrderReturnToHangar();
                else
                    ChangeAIState(AIState.AwaitingOrders);
            }
        }

        void DoResupplyEscort(FixedSimTime timeStep, ShipGoal goal)
        {
            if (EscortTarget == null || !EscortTarget.Active
                                     || !EscortTarget.SupplyShipCanSupply)
            {
                DequeueCurrentOrder();
                ChangeAIState(AIState.AwaitingOrders);
                Owner.Supply.ResetIncomingOrdnance(SupplyType.Rearm);
                ExitCombatState();
                Owner.AI.SetPriorityOrder(false);
                Owner.AI.IgnoreCombat = false;
                return;
            }

            var escortVector = EscortTarget.FindStrafeVectorFromTarget(goal.VariableNumber, goal.Direction);
            float distanceToEscortSpot = Owner.Position.Distance(escortVector);
            float supplyShipVelocity   = EscortTarget.CurrentVelocity;
            float escortVelocity       = Owner.VelocityMax;
            if (distanceToEscortSpot < 50)
                escortVelocity = distanceToEscortSpot;
            else if (distanceToEscortSpot < 2000) // ease up thrust on approach to escort spot
                escortVelocity = distanceToEscortSpot / 2000 * Owner.VelocityMax + supplyShipVelocity + 25;

            bool terminateIfEnemiesNear = distanceToEscortSpot < 2000;
            ThrustOrWarpToPos(escortVector, timeStep, escortVelocity);

            switch (goal.VariableString)
            {
                default:       TerminateResupplyIfDone(SupplyType.All, terminateIfEnemiesNear);    break;
                case "Rearm":  TerminateResupplyIfDone(SupplyType.Rearm, terminateIfEnemiesNear);  break;
                case "Repair": TerminateResupplyIfDone(SupplyType.Repair, terminateIfEnemiesNear); break;
                case "Troops": TerminateResupplyIfDone(SupplyType.Troops, terminateIfEnemiesNear); break;
            }
        }

        void DoTroopToShip(FixedSimTime timeStep, ShipGoal goal)
        {
            if (EscortTarget == null || !EscortTarget.Active || EscortTarget.IsLanding)
            {
                ClearOrders();
                return;
            }
            SubLightMoveTowardsPosition(EscortTarget.Position, timeStep);
            if (Owner.Position.InRadius(EscortTarget.Position, LandShip.BoardingRange(EscortTarget)))
            {
                if (EscortTarget.TroopCapacity > EscortTarget.TroopCount)
                {
                    TryLandOnShip(EscortTarget);
                    return;
                }
                Orbit.Orbit(EscortTarget, timeStep);
            }
        }

        void DoStop(FixedSimTime timeStep, ShipGoal goal)
        {
            if (ReverseThrustUntilStopped(timeStep))
            {
                DequeueCurrentOrder();
            }
        }

        bool DoBombard(FixedSimTime timeStep, ShipGoal goal)
        {
            Planet planet = goal.TargetPlanet;
            if (planet == null) // wtf? this happened when loading a savegame
            {
                Log.Error("DoBombard: targetPlant was null");
                DequeueCurrentOrder();
                return false;
            }

            if (!planet.TroopsHereAreEnemies(Owner.Loyalty) && planet.Population <= 0f // Everyone is dead
                || planet.Owner != null && !Owner.Loyalty.IsEmpireAttackable(planet.Owner))
            {
                ClearOrders();
                AddOrbitPlanetGoal(planet); // Stay in Orbit
            }

            if (TryRouteToOrbitTarget(goal, timeStep))
                return false; // still routing around wells, no bombing yet

            Orbit.Orbit(planet, timeStep);
            if (planet.Owner == Owner.Loyalty)
            {
                ClearOrders();
                return true; // skip combat rest of the update
            }

            DropBombsAtGoal(goal, Orbit.InOrbit);
            return false;
        }

        void DoExterminate(FixedSimTime timeStep, ShipGoal goal)
        {
            Planet planet = goal.TargetPlanet;
            if (planet == null)
            {
                DoFindExterminationTarget(timeStep, goal);
                return;
            }

            if (TryRouteToOrbitTarget(goal, timeStep))
                return; // still routing around wells, no bombing yet

            Orbit.Orbit(planet, timeStep);

            // have we exterminated it?
            if (planet.Owner == Owner.Loyalty || planet.Owner == null)
            {
                ClearOrders();
                DoFindExterminationTarget(timeStep, goal);
            }
            else
            {
                // keep bombing it
                DropBombsAtGoal(goal, Orbit.InOrbit);
            }
        }
    }
}