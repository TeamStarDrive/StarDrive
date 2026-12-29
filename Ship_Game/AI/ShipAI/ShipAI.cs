using Ship_Game.AI.ShipMovement;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.Utils;
using System;
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Spatial;
#pragma warning disable CA2213

namespace Ship_Game.AI
{
    [StarDataType]
    public sealed partial class ShipAI : IDisposable
    {
        Planet AwaitClosest;
        Planet PatrolTarget;
        float UtilityModuleCheckTimer;
        [StarData] public FleetDataNode FleetNode;
        [StarData] public Ship Owner;
        [Pure] public RandomBase Random => Owner.Loyalty.Random;
        [StarData] public AIState State = AIState.AwaitingOrders;
        [StarData] public Planet ResupplyTarget;
        [StarData] public SolarSystem ExplorationTarget;
        [StarData] public AIState DefaultAIState = AIState.AwaitingOrders;

        public SafeQueue<ShipGoal> OrderQueue  = new();
        public Array<ShipWeight>   NearByShips = new();

        [StarData] ShipGoal[] GoalsSave
        {
            get => OrderQueue.ToArray();
            set => OrderQueue.SetRange(value);
        }

        // TODO: We should not keep these around, it increases memory usage by a lot
        DropOffGoods DropOffGoods;
        PickupGoods PickupGoods;
        OrbitPlan Orbit;

        public bool IsDisposed => Owner == null;

        [Flags]
        public enum Flags
        {
            None = 0,
            HasPriorityTarget = (1 << 0),
            HasPriorityOrder  = (1 << 1),
            HadPO             = (1 << 2),
            IgnoreCombat      = (1 << 3),
            IsNonCombatant    = (1 << 4),
            TargetProjectiles = (1 << 5),
            Intercepting      = (1 << 6),
            FiringAtMainTarget= (1 << 7),
            BadShipsNear      = (1 << 8),
            BadPlanetsNear    = (1 << 9),
            ReturnToHangarSoon = (1 << 10),
            HoldsBack         = (1 << 11),
            BadShipsOrPlanetsNear = BadShipsNear | BadPlanetsNear,
        }

        [StarData] public Flags StateBits;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Bit(Flags tag, bool value) => StateBits = value ? StateBits|tag : StateBits & ~tag;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool Bit(Flags tag) => (StateBits & tag) != 0;
        
        public bool HasPriorityTarget
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.HasPriorityTarget);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.HasPriorityTarget, value); }
        public bool HasPriorityOrder
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.HasPriorityOrder);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] private set => Bit(Flags.HasPriorityOrder, value); }
        public bool HadPO
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.HadPO);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] private set => Bit(Flags.HadPO, value); }
        public bool BadGuysNear
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.BadShipsNear);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.BadShipsNear, value); }
        // within the reach of the guns of a planet whose owner may fire on this ship
        public bool BadPlanetsNear
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.BadPlanetsNear);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] private set => Bit(Flags.BadPlanetsNear, value); }
        public bool IgnoreCombat
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.IgnoreCombat);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.IgnoreCombat, value); }
        public bool Intercepting
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.Intercepting);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.Intercepting, value); }
        public bool TargetProjectiles
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.TargetProjectiles);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.TargetProjectiles, value); }
        public bool IsNonCombatant
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.IsNonCombatant);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.IsNonCombatant, value); }
        public bool IsFiringAtMainTarget
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.FiringAtMainTarget); 
          [MethodImpl(MethodImplOptions.AggressiveInlining)] private set => Bit(Flags.FiringAtMainTarget, value); }
        bool ReturnToHangarSoon
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.ReturnToHangarSoon); 
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.ReturnToHangarSoon, value); }
        // in combat it fights from its spot and closes in on no enemy, until its next order
        public bool HoldsBack
        { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Bit(Flags.HoldsBack);
          [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Bit(Flags.HoldsBack, value); }

        [StarDataConstructor]
        ShipAI() {}

        public ShipAI(Ship owner)
        {
            Owner = owner;
            CreateShipAIPlans();
            InitializeTargeting();
        }

        [StarDataDeserialized]
        void OnDeserialized()
        {
            CreateShipAIPlans();
        }

        void CreateShipAIPlans()
        {
            // TODO: THESE SHOULD BE REMOVED BECAUSE THEY EAT UP A LOT OF MEMORY
            if (Owner.IsFreighter)
            {
                DropOffGoods = new DropOffGoods(this);
                PickupGoods = new PickupGoods(this);
            }

            Orbit = new OrbitPlan(this);
            CombatAI = new CombatAI(this);
        }

        void DisposeOrders()
        {
            var orders = OrderQueue.TakeAll();
            for (int i = 0; i < orders.Length; i++)
            {
                ShipGoal g = orders[i];
                g?.Dispose();
            }
        }

        public void Dispose()
        {
            if (IsDisposed)
                return;

            // Absolutely necessary to dispose all of these manually
            // because C# is not always able to break bugged cyclic references
            Owner = null;
            DisposeOrders(); // dispose any active goals
            
            StateBits = Flags.None;
            AwaitClosest = null;
            PatrolTarget = null;
            FleetNode = null;
            ResupplyTarget = null;
            ExplorationTarget = null;
            GuardedSystem = null;
            GuardedPlanet = null;
            GuardedStation = null;

            Mem.Dispose(ref OrderQueue);
            NearByShips?.Clear();
            NearByShips = null;
            FriendliesNearby = Empty<Ship>.Array;
            PotentialTargets = Empty<Ship>.Array;
            TrackProjectiles = Empty<Projectile>.Array;

            Mem.Dispose(ref DropOffGoods);
            Mem.Dispose(ref PickupGoods);
            Mem.Dispose(ref Orbit);
            Mem.Dispose(ref CombatAI);
            EscortTarget = null;
            ExterminationTarget = null;
            Target = null;
            TargetQueue?.Clear();
            TargetQueue = null;

            ScannedTargets.Clear();
            ScannedTargets = null;
            ScannedFriendlies.Clear();
            ScannedFriendlies = null;
            ScannedProjectiles.Clear();
            ScannedProjectiles = null;

            OrbitTarget = null;
            WayPoints?.Dispose();
            WayPoints = null;
        }

        // Resets all important state of the AI
        public void Reset()
        {
            if (IsDisposed)
                return;

            Target = null;
            ResupplyTarget = null;
            EscortTarget = null;
            ExplorationTarget = null;

            PotentialTargets = Empty<Ship>.Array;
            FriendliesNearby = Empty<Ship>.Array;
            TrackProjectiles = Empty<Projectile>.Array;
            NearByShips.Clear();
            ClearOrders();
        }

        public Planet ColonizeTarget => FindGoal(Plan.Colonize, out ShipGoal g)
                                      ? g.TargetPlanet : null;

        public Vector2 GoalTarget
        {
            get
            {
                if (OrderQueue.TryPeekFirst(out ShipGoal goal) && goal != null)
                {
                    Vector2 pos = goal.TargetPlanet?.Position ?? goal.MovePosition;
                    if (pos.NotZero())
                        return pos;
                }
                return Target?.Position
                    ?? ExplorationTarget?.Position
                    ?? ResupplyTarget?.Position
                    ?? ColonizeTarget?.Position
                    ?? Vector2.Zero;
            }
        }

        /// <summary>
        /// Check if a ship has an exploration order
        /// A ship can have Evade/Escape order during exploration, hack workaround is to iterate orders queue
        /// </summary>
        public bool IsExploring => State == AIState.Explore
                                || ExplorationTarget != null
                                || OrderQueue.Any(g => g.Plan == Plan.Explore);

        void DoStandByColonize(FixedSimTime timeStep)
        {
            ReverseThrustUntilStopped(timeStep);
        }

        void DoColonize(ShipGoal shipGoal)
        {
            Planet targetPlanet = shipGoal.TargetPlanet;
            if (targetPlanet == null) // wtf? this happened when loading a savegame
            {
                Log.Error("Colonize: targetPlanet was null");
                DequeueCurrentOrder();
                return;
            }

            if (Owner.Position.OutsideRadius(targetPlanet.Position, 2000f))
            {
                DequeueCurrentOrder();
                OrderColonization(targetPlanet, shipGoal.Goal);
                return;
            }

            if (!CanSettle(targetPlanet))
            {
                shipGoal.Goal?.NotifyMainGoalCompleted();
                ClearOrders();
                return;
            }

            Owner.Universe.Objects.QueueSettling(Owner, shipGoal);
        }

        bool CanSettle(Planet planet)
        {
            return planet.Owner == null
                && planet.Habitable
                && !planet.RecentCombat
                && planet.ColonyGraceTurnsLeft(Owner.Loyalty) <= 0
                && planet.InSafeDistanceFromRadiation();
        }

        // on the sim thread, after every ship's AI has run
        internal void Settle(ShipGoal shipGoal)
        {
            if (!Owner.Active || Owner.Dying || Owner.IsLanding)
                return;

            Planet targetPlanet = shipGoal.TargetPlanet;
            if (!CanSettle(targetPlanet))
            {
                shipGoal.Goal?.NotifyMainGoalCompleted();
                ClearOrders();
                return;
            }

            targetPlanet.Colonize(Owner);
            Owner.InitLanding(LandPlan.Colonize, targetPlanet);
        }

        bool TryGetClosestUnexploredPlanet(SolarSystem system, out Planet planet)
        {
            planet = PatrolTarget;
            if (PatrolTarget != null && !PatrolTarget.IsExploredBy(Owner.Loyalty))
                return true;

            if (system.IsFullyExploredBy(Owner.Loyalty))
                return false;

            planet = system.PlanetList.FindMinFiltered(p => !p.IsExploredBy(Owner.Loyalty), p => Owner.Position.SqDist(p.Position));
            return planet != null;
        }

        void DoScrapShip(FixedSimTime timeStep, ShipGoal goal)
        {
            if (!EmpireHoldsGoal(GoalType.ScrapShip, timeStep))
            {
                ClearOrders(); // Could not find empire scrap goal
                return;
            }

            FlyInToLand(timeStep, goal, goal.TargetPlanet, LandPlan.Scrap);
        }

        void FlyInToLand(FixedSimTime timeStep, ShipGoal goal, Planet planet, LandPlan landPlan)
        {
            if (planet == null)
            {
                ClearOrders();
                return;
            }

            Ship shipyard = LandShip.UsesShipyards(landPlan) ? planet.FindShipyardToLandOn(Owner) : null;
            if (TryLand(landPlan, planet, shipyard))
                return;

            Vector2 landAt = shipyard?.Position ?? planet.Position;
            ApproachToLand(timeStep, goal.GetThrustTarget(landAt, Owner.Position), landAt,
                           LandingRange(landPlan, planet, shipyard), GlideSpeed(landPlan, planet, shipyard));
        }

        public void FlyInToTrade(FixedSimTime timeStep, ShipGoal goal, Planet planet)
        {
            if (TryLand(LandPlan.Trade, planet, shipyard: null))
                Owner.SendShuttlesToPort(planet);
            else
                ApproachToLand(timeStep, goal.Trade.GetThrustTarget(planet.Position, Owner.Position), planet.Position,
                               LandingRange(LandPlan.Trade, planet, shipyard: null), GlideSpeed(LandPlan.Trade, planet, shipyard: null), tradeStop: true);
        }

        public void FlyInToStation(FixedSimTime timeStep, ShipGoal goal, Ship station)
        {
            float range = LandShip.ShipyardLandingRange(Owner);
            if (CanStartLanding(station.Position, range))
                Owner.InitLandingOnStation(station);
            else
                ApproachToLand(timeStep, goal.Trade.GetThrustTarget(station.Position, Owner.Position), station.Position, range, LaunchShip.ShipyardSpeed(Owner), tradeStop: true);
        }

        void FlyInToHangar(FixedSimTime timeStep, Ship mothership)
        {
            if (Owner.LaunchShip is { MinesPlanet: true })
                Owner.InitLaunch(LaunchPlan.MinerReturn, Owner.RotationDegrees);

            float range = LandShip.HangarLandingRange(Owner);
            if (CanStartLanding(mothership.Position, range))
            {
                Owner.InitLandingInHangar(mothership);
            }
            else
            {
                float mothershipPullingAway = Math.Max(0f, mothership.Velocity.Dot(Owner.Position.DirectionToTarget(mothership.Position)));
                ApproachToLand(timeStep, mothership.Position, mothership.Position, range, LaunchShip.HangarSpeed(Owner) + mothershipPullingAway);
            }
        }

        void TryLandOnShip(Ship target)
        {
            if (!target.IsDeadOrDying && !target.IsLaunchingOrLanding && !target.IsSpoolingOrInWarp
                && CanStartLanding(target.Position, LandShip.BoardingRange(target)))
                Owner.InitLandingOnShip(target);
        }

        public bool InTradeLandingRange(Planet planet)
            => Owner.Position.InRadius(planet.Position, LandingRange(LandPlan.Trade, planet, shipyard: null));

        // a trade stop, made on every trip, leaves warp where its glide in begins, outside its landing range unless the 7000 cap cuts that short; other landings leave room to slow down
        void ApproachToLand(FixedSimTime timeStep, Vector2 thrustTarget, Vector2 landAt, float range, float glideSpeed, bool tradeStop = false)
        {
            if (thrustTarget != landAt)
            {
                ThrustOrWarpToPos(thrustTarget, timeStep);
                return;
            }

            float glideZone = range + Owner.WarpExitBrakingDistance + 500f;
            float speedLimit = 0f;
            if (glideSpeed > 0f && !Owner.IsInWarp && Owner.Position.InRadius(landAt, glideZone))
                speedLimit = glideSpeed;

            float warpExit = tradeStop ? glideZone : range + Owner.WarpOutDistance;
            ThrustOrWarpToPos(landAt, timeStep, speedLimit, warpExitDistance: Math.Min(warpExit, 7000f));
        }

        float GlideSpeed(LandPlan landPlan, Planet planet, Ship shipyard)
            => shipyard != null || LandShip.LandsOnSpacePort(landPlan, planet, Owner.Loyalty) ? LaunchShip.ShipyardSpeed(Owner) : 0f;

        float LandingRange(LandPlan landPlan, Planet planet, Ship shipyard)
        {
            if (shipyard != null)
                return LandShip.ShipyardLandingRange(Owner);
            return LandShip.LandsOnSpacePort(landPlan, planet, Owner.Loyalty) ? LandShip.SpacePortLandingRange(Owner) : planet.Radius + 300f;
        }

        public bool TryLand(LandPlan landPlan, Planet planet, Ship shipyard)
        {
            Vector2 landAt = shipyard?.Position ?? planet.Position;
            if (!CanStartLanding(landAt, LandingRange(landPlan, planet, shipyard)))
                return false;

            Owner.InitLanding(landPlan, planet, shipyard);
            return true;
        }

        bool CanStartLanding(Vector2 landAt, float range)
        {
            return !Owner.Position.OutsideRadius(landAt, range)
                   && !Owner.IsLaunching && !Owner.IsSpoolingOrInWarp && !Owner.Dying && !Owner.EMPDisabled;
        }

        public void Update(FixedSimTime timeStep)
        {
            if (State == AIState.AwaitingOrders && DefaultAIState == AIState.Exterminate)
                ChangeAIState(AIState.Exterminate);

            CheckTargetQueue();
            PrioritizePlayerCommands();
            if (HadPO && State != AIState.AwaitingOrders)
                HadPO = false;

            UpdateUtilityModuleAI(timeStep);
            ThrustTarget = Vector2.Zero;
            WarpExitRadius = 0f;

            // deferred return to hangar
            if (ReturnToHangarSoon)
            {
                ReturnToHangarSoon = false;
                OrderReturnToHangar();
            }

            UpdateCombatStateAI(timeStep);

            if (timeStep.FixedTime > 0f
                && GlobalStats.EnableShipFlocking
                && FriendliesNearby.Length != 0 
                && (Owner.InCombat || BadGuysNear && OrderQueue.PeekFirst?.Plan == Plan.HoldPosition)
                && !Orbit.InOrbit)
            {
                KeepDistanceUsingFlocking(timeStep);
            }

            // Evaluate ShipGoals
            Orbit.SuspendOrbit(); // in orbit only while this update's goal orbits
            if (OrderQueue.TryPeekFirst(out ShipGoal first))
            {
                EvaluateShipGoal(timeStep, first);
            }
            else
            {
                // LEGACY: there is no default goal right now
                //         so this tries to do "something" based on AIState
                // TODO: figure out a way to only use ShipGoal system which is less error prone
                UpdateFromAIState(timeStep);
            }
            HoldWherePushed(); // after the goals, which set this step's thrust
        }

        public Ship NearBySupplyShip => FriendliesNearby.FindMinFiltered(
            supply => supply.Carrier.HasSupplyBays && supply.SupplyShipCanSupply,
            supply => supply.Position.SqDist(Owner.Position));

        public Ship NearByRepairShip => FriendliesNearby.FindMinFiltered(
            supply => supply.HasRepairModule && !supply.Dismantling,
            supply => supply.Position.SqDist(Owner.Position));

        public void ProcessResupply(ResupplyReason resupplyReason)
        {
            Planet nearestRallyPoint = null;
            switch (resupplyReason)
            {
                case ResupplyReason.LowOrdnanceCombatOrDepleted:
                case ResupplyReason.LowOrdnanceNonCombat:
                    Ship supplyShip = NearBySupplyShip;
                    if (supplyShip != null && State != AIState.ResupplyEscort)
                    {
                        SetUpSupplyEscort(supplyShip, supplyType: "Rearm");
                        return;
                    }

                    nearestRallyPoint = Owner.Loyalty.FindNearestSafeRallyPoint(Owner.Position);
                    break;
                case ResupplyReason.RequestResupplyForOrbital:
                    RequestResupplyFromPlanetForOrbital();
                    return;
                case ResupplyReason.NoCommand:
                case ResupplyReason.LowHealth:
                    Ship repairShip = NearByRepairShip;
                    if (repairShip != null && State != AIState.ResupplyEscort)
                        SetUpSupplyEscort(repairShip, supplyType: "Repair");
                    else
                        nearestRallyPoint = Owner.Loyalty.FindNearestSafeRallyPoint(Owner.Position);
                    break;
                case ResupplyReason.LowTroops:
                    if (Owner.Carrier.SendTroopsToShip)
                    {
                        int freeBays = Owner.FreeTroopBays;
                        for (int i = 0; i < Owner.Carrier.MissingTroops - Owner.NumTroopsRebasingHere; ++i)
                        {
                            if (!Owner.Loyalty.GetTroopShipForRebase(out Ship troopShip, Owner, vehicles: freeBays > 0))
                                break;
                            if (troopShip.CarriesVehicleSquad)
                                --freeBays;
                            troopShip.AI.OrderRebaseToShip(Owner);
                        }

                        return;
                    }

                    nearestRallyPoint = Owner.Loyalty.SafeSpacePorts.FindMax(p => p.Troops.Count);
                    break;
                case ResupplyReason.NotNeeded:
                    TerminateResupplyIfDone(SupplyType.All, terminateIfEnemiesNear: false);
                    return;
            }

            if (Owner.IsPlatformOrStation)
                return;

            SetPriorityOrder(true);
            if (State != AIState.Resupply && State != AIState.ResupplyEscort)
            {
                DecideWhereToResupply(nearestRallyPoint);
            }
        }

        void SetUpSupplyEscort(Ship supplyShip, string supplyType = "All")
        {
            IgnoreCombat = true;
            ChangeAIState(AIState.ResupplyEscort);
            EscortTarget = supplyShip;

            float strafeOffset = Owner.Radius + supplyShip.Radius + Random.Float(200, 1000);
            AddShipGoal(Plan.ResupplyEscort, Vector2.Zero, Random.Direction2D(), null, 
                        supplyType, strafeOffset, AIState.ResupplyEscort, pushToFront: true);
        }

        void DecideWhereToResupply(Planet nearestRallyPoint, bool cancelOrders = false)
        {
            if (Owner.Loyalty.WeArePirates)
            {
                // Pirates have no colonies — resupply at the nearest base.
                // No base reachable → do nothing (don't fall to OrderFlee).
                if (!Owner.IsPlatformOrStation
                    && Owner.Loyalty.Pirates.GetBases(out Array<Ship> bases))
                {
                    Ship nearestBase = bases.FindClosestTo(Owner);
                    OrderMoveToPirateBase(Owner.Loyalty.Pirates, nearestBase);
                }
                return;
            }

            if (nearestRallyPoint != null)
                OrderResupply(nearestRallyPoint, cancelOrders);
            else
            {
                nearestRallyPoint = Owner.Loyalty.FindNearestRallyPoint(Owner.Position);

                if      (nearestRallyPoint != null)   OrderResupply(nearestRallyPoint, cancelOrders);
                else if (Owner.Loyalty.WeAreRemnants) OrderRemnantFlee(Owner.Loyalty.Remnants);
                else                                  OrderFlee();
            }
        }

        public void TerminateResupplyIfDone(SupplyType supplyType, bool terminateIfEnemiesNear)
        {
            if (Owner.AI.State != AIState.Resupply && Owner.AI.State != AIState.ResupplyEscort)
                return;

            if (Owner.Supply.DoneResupplying(supplyType) || terminateIfEnemiesNear && Owner.AI.BadGuysNear)
            {
                DequeueCurrentOrder();
                ExitCombatState();
                Owner.AI.SetPriorityOrder(false);
                Owner.AI.IgnoreCombat = false;
                if (Owner.Fleet is { } fleet) // not in the state of a resupply trip still queued, and at full speed if the move it left was
                    OrderMoveTo(fleet.GetFinalPos(Owner), fleet.FinalDirection, State is AIState.Resupply or AIState.ResupplyEscort ? AIState.MoveTo : State,
                                MovesAtFullSpeed ? MoveOrder.Regular | MoveOrder.FullSpeed : MoveOrder.Regular);
                else if (ShouldNotReturnToLastPos())
                    ClearOrders();

                Owner.Supply.ResetIncomingOrdnance(supplyType);

                bool ShouldNotReturnToLastPos()
                {
                    if (OrderQueue.TryPeekFirst(out ShipGoal nextGoal) && nextGoal.MovePosition != Vector2.Zero)
                    {
                        Vector2 movePos = nextGoal.MovePosition;
                        return Owner.Universe.Influence.GetInfluenceStatus(Owner.Loyalty, MovePosition) == Universe.InfluenceStatus.Enemy
                                || Owner.Loyalty.AI.ThreatMatrix.GetHostileStrengthAt(movePos, Owner.SensorRange * 2) > Owner.GetStrength();
                    }

                    return false;
                }
            }
        }

        void RequestResupplyFromPlanetForOrbital()
        {
            if (Owner.GetTether()?.Owner == Owner.Loyalty)
                return;

            EmpireAI ai = Owner.Loyalty.AI;
            if (ai.HasGoal(g => g.Type == GoalType.RearmShipFromPlanet && g.TargetShip == Owner))
                return; // Supply ship is on the way

            var possiblePlanets = Owner.Loyalty.GetPlanets().Filter(p => p.NumSupplyShuttlesCanLaunch() > 0);
            if (possiblePlanets.Length == 0)
                return;

            Planet planet = possiblePlanets.FindMin(p => p.Position.SqDist(Owner.Position));
            ai.AddPlanetaryRearmGoal(Owner, planet);
        }

        public bool FireWeapons(FixedSimTime timeStep)
        {
            TriggerDelay -= timeStep.FixedTime;
            if (TriggerDelay <= 0f)
            {
                TriggerDelay = timeStep.FixedTime * StepsBetweenFireAttempts;
                return FireOnTarget(timeStep.FixedTime);
            }
            return false;
        }

        void EvaluateShipGoal(FixedSimTime timeStep, ShipGoal goal)
        {
            switch (goal.Plan)
            {
                case Plan.AwaitOrders:              DoAwaitOrders(timeStep, goal);            break;
                case Plan.AwaitOrdersAIManaged:     AwaitOrdersAIControlled(timeStep);        break;
                case Plan.Stop:                     DoStop(timeStep, goal);                   break;
                case Plan.Bombard:                  DoBombard(timeStep, goal);                break;
                case Plan.FindExterminationTarget:  DoFindExterminationTarget(timeStep, goal);break;
                case Plan.Exterminate:              DoExterminate(timeStep, goal);            break;
                case Plan.Scrap:                    DoScrapShip(timeStep, goal);              break;
                case Plan.RotateToFaceMovePosition: RotateToFaceMovePosition(timeStep, goal); break;
                case Plan.RotateToDesiredFacing:    RotateToDesiredFacing(timeStep, goal);    break;
                case Plan.MoveToWithin1000:         MoveToWithin1000(timeStep, goal);         break;
                case Plan.MakeFinalApproach:        MakeFinalApproach(timeStep, goal);        break;
                case Plan.RotateInlineWithVelocity: RotateInLineWithVelocity(timeStep);       break;
                case Plan.Colonize:                 DoColonize(goal);                         break;
                case Plan.StandByColonize:          DoStandByColonize(timeStep);              break;
                case Plan.Explore:                  DoExplore(timeStep);                      break;
                case Plan.Rebase:                   DoRebase(timeStep, goal);                 break;
                case Plan.DoCombat:                 DoCombat(timeStep);                       break;
                case Plan.DeployStructure:          DoDeploy(goal, timeStep);                 break;
                case Plan.DeployOrbital:            DoDeployOrbital(goal, timeStep);          break;
                case Plan.PickupGoods:              PickupGoods.Execute(timeStep, goal);      break;
                case Plan.DropOffGoods:             DropOffGoods.Execute(timeStep, goal);     break;
                case Plan.PickupGoodsForStation:    DoPickupGoodsForStation(timeStep, goal);  break;
                case Plan.DropOffGoodsForStation:   DoDropOffGoodsForStation(timeStep, goal); break;
                case Plan.ReturnToHangar:           DoReturnToHangar(timeStep);               break;
                case Plan.TroopToShip:              DoTroopToShip(timeStep, goal);            break;
                case Plan.BoardShip:                DoBoardShip(timeStep);                    break;
                case Plan.SupplyShip:               DoSupplyShip(timeStep, goal);             break;
                case Plan.RearmShipFromPlanet:      DoRearmShip(timeStep, goal);              break;
                case Plan.BuildOrbital:             DoBuildOrbital(timeStep, goal);           break;
                case Plan.Refit:                    DoRefit(timeStep, goal);                  break;
                case Plan.LandTroop:                DoLandTroop(timeStep, goal);              break;
                case Plan.ResupplyEscort:           DoResupplyEscort(timeStep, goal);         break;
                case Plan.ReturnHome:               DoReturnHome(timeStep, goal);             break;
                case Plan.RebaseToShip:             DoRebaseToShip(timeStep, goal);           break;
                case Plan.HoldPosition:             DoHoldPositionPlan(timeStep, goal);       break;
                case Plan.Escort:                   AIStateEscort(timeStep, goal);            break;
                case Plan.Meteor:                   DoMeteor(goal);                           break;
                case Plan.BuilderReturnHome:        DoBuilderReturnHome(timeStep, goal);      break;
                case Plan.SupplyReturnHome:         DoSupplyReturnHome(timeStep, goal);       break;
                case Plan.LandOnPirateBase:         DoLandOnPirateBase(timeStep, goal);       break;
                case Plan.MinePlanet:               DoMinePlanet(timeStep, goal);             break;
                case Plan.Orbit:                    DoOrbit(timeStep, goal);                  break;
                case Plan.DeliverRefund:            DoDeliverRefund(timeStep, goal);          break;
            }
        }

        void UpdateFromAIState(FixedSimTime timeStep)
        {
            SetPriorityOrder(false);

            Fleet fleet = Owner.Fleet;
            if (fleet == null)
            {
                ClearWayPoints();
                Plan correspondingPlan = GetMatchingShipGoalPlan(State);
                AddShipGoal(correspondingPlan, State);
            }
            else
            {
                IdleFleetAI(timeStep, fleet);
            }
        }

        // figure out which ShipGoal Plan corresponds to AIState
        static Plan GetMatchingShipGoalPlan(AIState state)
        {
            switch (state)
            {
                default:
                case AIState.AwaitingOrders: return Plan.AwaitOrders;
                case AIState.Resupply:       return Plan.AwaitOrdersAIManaged; // @see Ship.UpdateResupply()
                case AIState.Escort:         return Plan.Escort;
                case AIState.ReturnToHangar: return Plan.ReturnToHangar;
                case AIState.Exterminate:    return Plan.FindExterminationTarget;
            }
        }

        void AbortLandNoFleet(Planet planet)
        {
            if (Owner.Fleet == null) // AI fleets cancel this in their eval process
            {
                OrderRebaseToNearest();
                if (Owner.Loyalty.isPlayer)
                    Owner.Universe.Notifications.AddAbortLandNotification(planet, Owner);
            }
        }

        bool DoNearFleetOffset(FixedSimTime timeStep, Fleet fleet)
        {
            if (Owner.Position.InRadius(fleet.GetFinalPos(Owner), 75f))
            {
                ReverseThrustUntilStopped(timeStep);
                RotateToDirection(fleet.FinalDirection, timeStep, 0.02f);
                return true;
            }
            return false;
        }

        bool ShouldReturnToFleet(Fleet fleet)
        {
            if (Owner.Position.InRadius(fleet.GetFormationPos(Owner), 400f))
                return false;
            if (State == AIState.Pursue)
                return false;
            // separated for clarity as this section can be very confusing.
            // we might need a toggle for the player action here.
            if (State == AIState.FormationMoveTo && HasPriorityOrder || HadPO)
                return true;
            if (HasPriorityOrder || HadPO)
                return false;
            if (BadGuysNear)
                return false;
            if (!Owner.CanTakeFleetMoveOrders())
                return false;
            if (State == AIState.Orbit ||
                State == AIState.AwaitingOrders)
                return true;

            return false;
        }

        void IdleFleetAI(FixedSimTime timeStep, Fleet fleet)
        {
            if (DoNearFleetOffset(timeStep, fleet))
            {
                if (State != AIState.HoldPosition && Owner.CanTakeFleetMoveOrders())
                    ChangeAIState(AIState.AwaitingOrders);
                return;
            }

            if (ShouldReturnToFleet(fleet))
            {
                OrderMoveTo(fleet.GetFinalPos(Owner), fleet.FinalDirection, AIState.MoveTo);
            }
            else
            {
                if (State != AIState.HoldPosition && Owner.CanTakeFleetMoveOrders())
                    OrderAwaitOrders(false);
            }
        }

        public bool HasTradeGoal(Goods goods)
        {
            return OrderQueue.Any(g => g.Trade?.Goods == goods);
        }

        // a freighter outside a blockaded planet's system waits this long for the blockade to lift, then gives up the trip
        public const float BlockadeWaitSeconds = 25f;
        // a blockade must last this long before a freighter stops for it: longer than a colony's recheck, so the blockade one gun shot leaves does not drop it out of warp
        const float BlockadeNoticeSeconds = Planet.SpaceCombatRecheckSeconds + 0.5f;

        public bool WaitForBlockadeRemoval(ShipGoal g, Planet planet, FixedSimTime timeStep)
        {
            if (planet.TradeBlocked && Owner.System != planet.System)
            {
                g.Trade.BlockadeTimer -= timeStep.FixedTime;
                if (!g.Trade.WaitingOutBlockade && !planet.Quarantine)
                    return false;

                if (g.Trade.BlockadeTimer > 0f && !planet.Quarantine)
                {
                    ReverseThrustUntilStopped(timeStep);
                    return true;
                }

                // blockade is going on for too long or manual quarantine, abort
                ClearOrders();
                ChangeAIState(AIState.AwaitingOrders);
                Planet fallback = Owner.Loyalty.FindNearestRallyPoint(Owner.Position);
                if (fallback != planet)
                    AddOrbitPlanetGoal(fallback, AIState.AwaitingOrders);

                return true;
            }

            g.Trade.BlockadeTimer = BlockadeWaitSeconds; // blockade was removed, continue as planned
            return false;
        }

        // @note This is only called via user interaction, so not performance critical
        public bool ClearOrdersIfCombat()
        {
            bool clearOrders = OrderQueue.Any(goal => goal.Plan == Plan.DoCombat);
            if (clearOrders)
                ClearOrders();
            return clearOrders;
        }

        public void CancelTradePlan(Planet orbitPlanet = null)
        {
            ClearOrders();
            if (orbitPlanet != null)
                AddOrbitPlanetGoal(orbitPlanet, AIState.AwaitingOrders);
            else
                ChangeAIState(AIState.AwaitingOrders);
        }

        void UpdateUtilityModuleAI(FixedSimTime timeStep)
        {
            UtilityModuleCheckTimer -= timeStep.FixedTime;
            if (Owner.engineState != Ship.MoveState.Warp && UtilityModuleCheckTimer <= 0f)
            {
                UtilityModuleCheckTimer = 1f;
                //Added by McShooterz: logic for transporter modules
                if (Owner.Carrier.HasTransporters)
                    for (int x = 0; x < Owner.Carrier.AllTransporters.Length; x++)
                    {
                        ShipModule module = Owner.Carrier.AllTransporters[x];
                        if (module.TransporterTimer > 0f || !module.Active || !module.Powered ||
                            module.TransporterPower >= Owner.PowerCurrent) continue;
                        if (FriendliesNearby.Length > 0 && module.TransporterOrdnance > 0 && Owner.Ordinance > 0)
                            DoOrdinanceTransporterLogic(module);
                        if (module.TransporterTroopAssault > 0 && Owner.HasOurBoarders)
                            DoAssaultTransporterLogic(module);
                    }

                //Do repair check if friendly ships around
                if (FriendliesNearby.Length == 0)
                    return;

                if (!Owner.HasRepairModule)
                    return;

                var weapons = Owner.Weapons;
                for (int i = 0; i < weapons.Count; i++)
                {
                    Weapon w = weapons[i];
                    if (!w.IsRepairDrone)
                        continue;

                    // Weapon.Update skips drone weapons, this second is their only cooldown
                    if (w.CooldownTimer > 0f)
                    {
                        w.CooldownTimer = Math.Max(w.CooldownTimer - 1, 0f);
                        continue;
                    }

                    if (w.Module.Powered && Owner.Ordinance >= w.OrdinanceRequiredToFire && Owner.PowerCurrent >= w.PowerRequiredToFire)
                        DoRepairDroneLogic(w);
                }
            }
        }

        public void UpdateRebase()
        {
            if (State == AIState.Rebase && !Owner.Loyalty.isPlayer)
            {
                // if our Rebase troop ships order is targeting a conquered planet, cancel orders
                if (FindGoal(Plan.Rebase, out ShipGoal rebase) && rebase.TargetPlanet.Owner != Owner.Loyalty)
                    OrderRebaseToNearest();
            }
        }

        void DoMeteor(ShipGoal g)
        {
            if (Owner.SecondsAlive > 1 && Owner.System == null)
                Owner.Die(null, true);

            // constant velocity, no acceleration
            // Ship Sim should take care of the rest
            Owner.Velocity = g.Direction * g.SpeedLimit;
            Owner.MaxSTLSpeed = g.SpeedLimit;

            if (Owner.Position.InRadius(g.TargetPlanet.Position, g.TargetPlanet.GravityWellRadius * 0.5f))
            {
                Owner.PlanetCrash = new PlanetCrash(g.TargetPlanet, Owner);
                Owner.Dying       = true;
            }
        }

        public void OrderTroopToBoardShip(Ship s)
        {
            ClearOrders(priority: true);
            EscortTarget = s;
            AddShipGoal(Plan.BoardShip, State);
        }

        public void OrderTroopToShip(Ship s)
        {
            ClearOrders();
            EscortTarget = s;
            AddShipGoal(Plan.TroopToShip, State);
        }

        public void ResetStateFlee()
        {
            if (State == AIState.Flee
                && !BadGuysNear 
                && !HasPriorityOrder
                && CombatState != CombatState.Evade
                && OrderQueue.NotEmpty)
            {
                ShipGoal order = OrderQueue.PeekFirst;
                State = order.WantedState;
                if (order.Plan == Plan.Orbit)
                    State = AIState.Orbit;
                else
                    OrderQueue.RemoveLast();
            }
        }

        void PrioritizePlayerCommands()
        {
            if (Owner.Loyalty == Owner.Universe.Player &&
                (State is AIState.Bombard or AIState.AssaultPlanet 
                 || State == AIState.Rebase 
                 || State == AIState.Scrap 
                 || State == AIState.Resupply 
                 || State == AIState.Refit))
            {
                SetPriorityOrder(true);
                HadPO = false;
                EscortTarget = null;
            }
        }

        void CheckTargetQueue()
        {
            if (!HasPriorityTarget)
                TargetQueue.Clear();

            for (int x = TargetQueue.Count - 1; x >= 0; x--)
            {
                Ship target = TargetQueue[x];
                if (!target.Active || target.Loyalty == Owner.Loyalty)
                    TargetQueue.RemoveAt(x); // keeps the order the targets were queued in
            }
        }

        void AIStateEscort(FixedSimTime timeStep, ShipGoal goal)
        {
            Owner.AI.SetPriorityOrder(false);
            var escortTarget = EscortTarget;
            if (escortTarget == null || !escortTarget.Active)
            {
                EscortTarget = null;
                ClearOrders();
                if (Owner.IsHangarShip && Owner.Mothership.Active)
                {
                    OrderReturnToHangar();
                    return;
                }
                
                ChangeAIState(AIState.AwaitingOrders);
                if (Owner.Loyalty.WeArePirates)
                    OrderPirateFleeHome();

                return;
            }

            // a fighter idle by its carrier goes back to its hangar unless the Fighters button keeps it out
            if (Owner.IsHangarShip && escortTarget == Owner.Mothership && !Owner.InCombat && !escortTarget.InCombat
                && !escortTarget.AI.BadGuysNear && !escortTarget.Carrier.FightersLaunched && escortTarget.Carrier.IsOwnFighter(Owner))
            {
                OrderReturnToHangar();
                return;
            }

            if (!Owner.IsHangarShip && ThrustTargetOnWayToShip(goal, escortTarget.Position, out Vector2 thrustTarget))
            {
                ThrustOrWarpToPos(thrustTarget, timeStep);
                return;
            }

            if (Owner.GetStrength() <= 0
                || !Owner.IsHangarShip && escortTarget.Position.InRadius(Owner.Position, Owner.SensorRange)
                || !Owner.IsHangarShip
                || !Owner.Mothership.AI.BadGuysNear
                || escortTarget != Owner.Mothership)
            {
                Orbit.Orbit(escortTarget, timeStep);
                return;
            }
            // Doctor: This should make carrier-launched fighters scan for their own combat targets, except using the mothership's position
            // and a standard 30k around it instead of their own. This hopefully will prevent them flying off too much, as well as keeping them
            // in a carrier-based role while allowing them to pick appropriate target types depending on the fighter type.
            // gremlin Moved to setcombat status as target scan is expensive and did some of this already. this also shortcuts the UseSensorforTargets switch. Im not sure abuot the using the mothership target.
            // i thought i had added that in somewhere but i cant remember where. I think i made it so that in the scan it takes the motherships target list and adds it to its own.
            if (!Owner.InCombat)
            {
                Orbit.Orbit(escortTarget, timeStep);
                return;
            }

            if (Owner.InCombat && Owner.Position.OutsideRadius(escortTarget.Position, Owner.DesiredCombatRange))
            {
                Owner.AI.SetPriorityOrder(true);
                Orbit.Orbit(escortTarget, timeStep);
            }
        }


        // This is done for player projectors to visualize empires in projection radius
        public void ProjectorScan(float sensorRadius, float time)
        {
            Ship projector = Owner;
            Empire us = projector.Loyalty;
            var findEnemies = new SearchOptions(projector.Position, sensorRadius, GameObjectType.Ship)
            {
                MaxResults = 32,
                Exclude = projector,
                ExcludeLoyalty = us,
            };

            SpatialObjectBase[] enemies = projector.Universe.Spatial.FindNearby(ref findEnemies);
            for (int i = 0; i < enemies.Length; ++i)
            {
                var enemy = (Ship)enemies[i];
                if (!enemy.Active || enemy.Dying || enemy.BaseStrength == 0 || enemy.IsFreighter)
                    continue;

                projector.PlayerProjectorHasSeenEmpires.SetSeen(enemy.Loyalty, time);
            }
        }

        // For Unit tests
        public Planet TestGetPatrolTarget() => PatrolTarget;
    }
}