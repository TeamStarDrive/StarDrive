using Ship_Game.AI;
using Ship_Game.Ships;
using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Vector2 = SDGraphics.Vector2;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Ship_Game
{
    [StarDataType]
    public class ShipGroup
    {
        [StarData] public readonly Array<Ship> Ships = new();
        [StarData] public Empire Owner;

        public Ship CommandShip
        {
            get => LeadShip?.Leader;
            private set => LeadShip = new GroupLeader(value, value?.Fleet);
        }

        GroupLeader LeadShip;

        public void SetCommandShip(Ship ship) => CommandShip = ship;

        /// <summary>
        /// STL Speed LIMIT of the entire ship group, so the ships can stay together
        /// </summary>
        [StarData] public float STLSpeedLimit { get; private set; }

        /// <summary>
        /// FTL Speed LIMIT of the entire ship group, so the ships can stay together in warp
        /// </summary>
        [StarData] public float FTLSpeedLimit { get; private set; }

        // FINAL DESTINATION center position of the ship group
        // This can also be considered as the ASSEMBLY POSITION
        // If you set this to X location, ships will gather around it when idle
        [StarData] public Vector2 FinalPosition;

        // FINAL direction facing of this ship group
        [StarData] public Vector2 FinalDirection = Vectors.Up;

        // Holo-Projection of the ship group
        public Vector2 ProjectedPos;
        public Vector2 ProjectedDirection;

        /// <summary>
        /// Cached average position of the fleet.
        /// The average pos is the command ship's pos, if exists
        /// </summary>
        protected Vector2 AveragePos;
        int LastAveragePosUpdate = -1;

        protected float Strength;
        int LastStrengthUpdate = -1;

        public int CountShips => Ships.Count;
        public override string ToString() => $"FleetGroup ships={Ships.Count}";

        ///////////////////////////////////////////////////////////////////////

        public ShipGroup()
        {
        }

        public ShipGroup(Array<Ship> shipList, Vector2 start, Vector2 end, Vector2 direction, Empire owner)
        {
            Owner = owner;
            FinalDirection = direction;
            Vector2 fleetCenter = AssembleDefaultGroup(shipList, start, end);
            ProjectPos(fleetCenter, direction);
        }

        public void ProjectPos(Vector2 projectedPos, Vector2 direction)
        {
            ProjectedPos = projectedPos;
            ProjectedDirection = direction;
            float facing = direction.ToRadians();

            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                float angle = ship.RelativeFleetOffset.ToRadians() + facing;
                float distance = ship.RelativeFleetOffset.Length();
                ship.ProjectedPosition = projectedPos + angle.RadiansToDirection() * distance;
            }
        }

        // This is used for single-ship groups
        public void ProjectPosNoOffset(Vector2 projectedPos, Vector2 direction)
        {
            ProjectedPos = projectedPos;
            ProjectedDirection = direction;
            for (int i = 0; i < Ships.Count; ++i)
                Ships[i].ProjectedPosition = projectedPos + direction;
        }

        public bool ContainsShip(Ship ship)
        {
            return Ships.ContainsRef(ship);
        }

        public virtual bool AddShip(Ship ship)
        {
            if (!Ships.AddUnique(ship)) return false;
            LastAveragePosUpdate = -1; // deferred position refresh
            LastStrengthUpdate = -1;
            return true;
        }

        protected void AssignPositionTo(Ship ship) => ship.FleetOffset = GetPositionFromDirection(ship, FinalDirection);

        public Vector2 GetPositionFromDirection(Ship ship, Vector2 direction)
        {
            float angle = ship.RelativeFleetOffset.ToRadians() + direction.ToRadians();
            float distance = ship.RelativeFleetOffset.Length();
            return angle.RadiansToDirection() * distance;
        }

        public void AssignPositions(Vector2 newDirection)
        {
            if (!newDirection.IsUnitVector())
                Log.Error($"AssignPositions newDirection {newDirection} must be a direction unit vector!");

            FinalDirection = newDirection;
            float facing = newDirection.ToRadians();

            for (int i = 0; i < Ships.Count; ++i) // rotate the existing fleet offsets
            {
                Ship ship = Ships[i];
                float angle = ship.RelativeFleetOffset.ToRadians() + facing;
                float distance = ship.RelativeFleetOffset.Length();
                ship.FleetOffset = angle.RadiansToDirection() * distance;
            }
        }

        /// <summary>
        /// Assembles the fleet at final position and direction
        /// </summary>
        /// <param name="finalPosition">Final position of the formation</param>
        /// <param name="finalDirection">Final direction of the formation</param>
        /// <param name="forceAssembly">Whether to always recalculate FleetOffset</param>
        public void AssembleFleet(Vector2 finalPosition, Vector2 finalDirection, bool forceAssembly)
        {
            if (!finalDirection.IsUnitVector())
                Log.Error($"AssembleFleet newDirection {finalDirection} must be a direction unit vector!");

            FinalPosition = finalPosition;
            FinalDirection = finalDirection;
            float facing = finalDirection.ToRadians();

            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                if (ship.AI.State == AIState.AwaitingOrders || forceAssembly)
                {
                    float angle = ship.RelativeFleetOffset.ToRadians() + facing;
                    float distance = ship.RelativeFleetOffset.Length();
                    ship.FleetOffset = angle.RadiansToDirection() * distance;
                }
            }
        }

        static float GetMaxRadius(Ship[] shipList)
        {
            float maxRadius = 0.0f;
            for (int i = 0; i < shipList.Length; ++i)
                maxRadius = Math.Max(maxRadius, shipList[i].Radius);
            return maxRadius;
        }

        static int GetShipOrder(Ship ship)
        {
            switch (ship.DesignRole)
            {
                case RoleName.fighter: return 1;
                case RoleName.gunboat: return 1;
                case RoleName.corvette: return 1;
                case RoleName.bomber: return 2; // bombers behind fighters
                case RoleName.frigate: return 3;
                case RoleName.destroyer: return 3;
                case RoleName.cruiser: return 3;
                case RoleName.prototype: return 3;
                case RoleName.battleship: return 4;
                case RoleName.capital: return 5;
                default: return 6; // everything else to the back
            }
        }

        // this performs a consistent sort of input ships so that they are always ordered to same
        // fleet offsets even if ship groups are recreated
        static Ship[] ConsistentSort(Array<Ship> ships)
        {
            return ships.Sorted((a, b) =>
            {
                int order = GetShipOrder(a) - GetShipOrder(b);
                if (order != 0) return order;
                return a.Id.CompareTo(b.Id); // otherwise sort by ship ID which never changes
            });
        }

        Vector2 AssembleDefaultGroup(Array<Ship> shipList, Vector2 start, Vector2 end)
        {
            if (shipList.IsEmpty)
                return start;

            Ship[] ships = ConsistentSort(shipList);
            Ships.AddRange(ships);
            LastAveragePosUpdate = -1; // deferred position refresh
            LastStrengthUpdate = -1;

            float shipSpacing = GetMaxRadius(ships) + 500f;
            float fleetWidth = start.Distance(end);

            if (fleetWidth > shipSpacing * ships.Length)
                fleetWidth = shipSpacing * ships.Length;

            int w = ships.Length, h = 1; // virtual layout grid

            if (fleetWidth.AlmostZero()) // no width provided, probably RIGHT CLICK
            {
                // SO, we perform automatic layout to rows and columns
                // until w/h ratio is < 4 resulting in: 2x1 3x1 4x2 5x2 6x3 7x4 8x4...
                while (w / (float)h > 4f)
                {
                    w -= w / 2;
                    h = (int)Math.Ceiling(ships.Length / (double)w);
                }
            }
            else // automatically calculate layout depth based on provided fleetWidth
            {
                fleetWidth = Math.Max(1600f, fleetWidth); // fleets cannot be smaller than this
                w = Math.Min((int)(fleetWidth / shipSpacing), ships.Length);
                h = (int)Math.Ceiling(ships.Length / (double)w);
            }

            // center offset, this makes our Ad-Hoc group be centered
            // to mouse position
            float cx = w * 0.5f - 0.5f;
            int i = 0;
            for (int y = 0; y < h; ++y)
            {
                bool lastLine = (y == h - 1);
                if (!lastLine) // fill front lines:
                {
                    for (int x = 0; x < w; ++x)
                    {
                        var ship = Ships[i++];
                        ship.RelativeFleetOffset = new Vector2(x - cx, y) * shipSpacing;
                        AssignPositionTo(ship);
                    }
                }
                else
                {
                    int remaining = ships.Length - i;
                    float cx2 = remaining * 0.5f - 0.5f; // last line center offset by remaining ships
                    for (int x = 0; x < remaining; ++x)
                    {
                        var ship = Ships[i++];
                        ship.RelativeFleetOffset = new Vector2(x - cx2, y) * shipSpacing;
                        AssignPositionTo(ship);
                    }
                }
            }

            Log.Assert(i == ships.Length, "Some ships were not assigned virtual fleet positions!");
            return GetProjectedMidPoint(start, end, new Vector2(fleetWidth, 0));
        }

        public Vector2 GetProjectedMidPoint(Vector2 start, Vector2 end, Vector2 size)
        {
            Vector2 dir = start.DirectionToTarget(end);
            float width = size.X * 0.5f;
            Vector2 center = start + dir * width;

            float height = size.Y * 0.75f;
            return center + dir.RightVector() * height;
        }

        public Vector2 GetRelativeSize()
        {
            Vector2 min = default, max = default;
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                if (ship.FleetOffset.X < min.X) min.X = ship.FleetOffset.X;
                if (ship.FleetOffset.X > max.X) max.X = ship.FleetOffset.X;
                if (ship.FleetOffset.Y < min.Y) min.Y = ship.FleetOffset.Y;
                if (ship.FleetOffset.Y > max.Y) max.Y = ship.FleetOffset.Y;
            }

            return max - min;
        }

        public bool IsShipListEqual(Array<Ship> ships)
        {
            if (Ships.Count != ships.Count)
                return false;
            for (int i = 0; i < Ships.Count; ++i)
                if (!ships.ContainsRef(Ships[i]))
                    return false;
            return true;
        }

        // Gets the average position of a group of ships, weighing the center
        // towards the biggest ship
        public static Vector2 GetAveragePosition(Array<Ship> ships)
        {
            int count = ships.Count;
            if (count == 0)
                return Vector2.Zero;

            Ship[] items = ships.GetInternalArrayItems();
            int catchingUp = ships.Count(s => s is { CatchingUpToFleet: true });

            bool skipCatchingUp = catchingUp > 0 && catchingUp < count;
            int first = 0;
            while (skipCatchingUp && first < count && items[first] is not { CatchingUpToFleet: false })
                ++first;

            if (first == count)
            {
                skipCatchingUp = false;
                first = 0;
            }

            Ship biggestShip = items[first];
            float biggestSize = biggestShip.SurfaceArea;
            for (int i = first + 1; i < count; ++i)
            {
                Ship ship = items[i];
                // TODO: this IsAlive (with null) check is a concurrency issue,
                // TODO: the `ships` array is being modified while we calculate the avg pos
                if (ship is { IsAlive: true } && !(skipCatchingUp && ship.CatchingUpToFleet)
                    && biggestSize < ship.SurfaceArea && ship.CanTakeFleetMoveOrders())
                {
                    biggestShip = ship;
                    biggestSize = ship.SurfaceArea;
                }
            }

            float totalRatioSum = 1f;
            Vector2 avg = biggestShip.Position - biggestShip.FleetOffset;

            for (int i = first + 1; i < count; ++i)
            {
                Ship ship = items[i];
                if (ship is { IsAlive: true } && !(skipCatchingUp && ship.CatchingUpToFleet) && ship.CanTakeFleetMoveOrders())
                {
                    float ratio = ship.SurfaceArea / biggestSize;
                    totalRatioSum += ratio;
                    Vector2 p = (ship.Position - ship.FleetOffset) * ratio;
                    avg.X += p.X;
                    avg.Y += p.Y;
                }
            }
            return avg / totalRatioSum;
        }

        public Vector2 FleetCommandShipPosition => CommandShip != null ? CommandShip.Position : AveragePosition();

        /// <summary> Use for DrawThread </summary>
        public Vector2 CachedAveragePos => AveragePos;

        public Vector2 AveragePosition(bool force = false)
        {
            // Update Pos once per frame, OR if LastAveragePosUpdate was invalidated
            // force check is pretty rare so evaluate last
            if (force || StarDriveGame.Instance == null || LastAveragePosUpdate != StarDriveGame.Instance.FrameId)
            {
                LastAveragePosUpdate = StarDriveGame.Instance?.FrameId ?? 0;
                AveragePos = GetAveragePosition(Ships);
            }
            return AveragePos;
        }

        public float GetStrength()
        {
            // Update Strength once per frame, OR if LastStrengthUpdate was invalidated
            if (StarDriveGame.Instance == null || LastStrengthUpdate != StarDriveGame.Instance.FrameId)
            {
                LastStrengthUpdate = StarDriveGame.Instance?.FrameId ?? 0;
                Strength = 0f;
                for (int i = 0; i < Ships.Count; i++)
                {
                    Ship ship = Ships[i];
                    if (ship?.Active == true)
                        Strength += ship.GetStrength();
                }
            }
            return Strength;
        }

        public float GetBomberStrength()
        {
            float str = 0f;
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                if (ship.Active && ship.DesignRole == RoleName.bomber)
                    str += ship.GetStrength();
            }

            return str;
        }

        public Ship GetClosestShipTo(Vector2 worldPos)
        {
            return Ships.FindMin(ship => ship.Position.SqDist(worldPos));
        }

        /// <summary>
        /// Unified MoveTo command with ability to Queue WayPoints
        /// </summary>
        /// <param name="finalPos">Final position of the fleet</param>
        /// <param name="finalDir">Final direction of the fleet</param>
        /// <param name="order">MoveTo parameters, @see MoveOrder enum</param>
        public void MoveTo(Vector2 finalPos, Vector2 finalDir, MoveOrder order = MoveOrder.Regular/*DO NOT ADD ANY MORE PARAMETERS HERE FOR GOD SAKES, USE FLAGS*/)
        {
            if (this is Fleet && !order.IsSet(MoveOrder.FullSpeed)) order |= MoveOrder.ReformAtWayPoint;
            bool forceAssembly = order.IsSet(MoveOrder.AddWayPoint) || order.IsSet(MoveOrder.ForceReassembly);
            AssembleFleet(finalPos, finalDir, forceAssembly: forceAssembly);

            UpdateSpeedLimit();

            // Gravity-well routing: if the group is clustered enough, compute ONE detour
            // chain at the fleet's average position and translate per-ship by FleetOffset.
            // Dispersed groups, and ships whose translated chain hits an obstacle, route on their own.
            Vector2[] sharedDetours = TryComputeClusteredDetours(finalPos, order);
            Ship[] ships = Ships.ToArray();
            bool supportHoldsBack = order.IsSet(MoveOrder.Aggressive) && HasWarshipForAttack(ships);

            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (ship.PlayerShipCanTakeFleetOrders())
                {
                    // set PriorityOrder = true, so that our ships don't scatter after arriving
                    ship.AI.ResetPriorityOrder(clearOrders: false);

                    MoveOrder shipOrder = order;
                    // Allow AI ships in gravity wells to react to incoming attacks
                    if (!ship.Loyalty.isPlayer && ship.IsInhibitedByUnfriendlyGravityWell)
                        shipOrder |= MoveOrder.Aggressive;

                    Vector2 finalShipPos = FinalPosition + ship.FleetOffset;
                    if (sharedDetours != null && !shipOrder.IsSet(MoveOrder.Aggressive))
                    {
                        Vector2[] shipDetours = TranslateDetours(sharedDetours, ship.FleetOffset);
                        if (GravityWellRouter.IsRouteClear(ship, ship.Position, shipDetours, finalShipPos))
                            ship.AI.SetPendingDetours(shipDetours);
                    }

                    ship.AI.OrderMoveTo(finalShipPos, finalDir, AIState.FormationMoveTo, shipOrder);
                    ship.AI.HoldsBack = supportHoldsBack && ship.HoldsBackFromAttacks;
                    if (this is not Fleet)
                        ship.AI.GroupLateralOffset = ship.RelativeFleetOffset.X;
                }
            }
        }

        // whether one of these ships is a player's warship that takes an attack order
        public static bool HasWarshipForAttack(Ship[] ships)
        {
            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (IsPlayersWarship(ship) && ship.PlayerShipCanTakeFleetOrders(forAttack: true))
                    return true;
            }
            return false;
        }

        // whether one of the player's warships among these ships attacks the target or has it queued
        public static bool WarshipTookTheAttack(Ship[] ships, Ship target)
        {
            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (IsPlayersWarship(ship) && (ship.AI.Target == target || ship.AI.TargetQueue.ContainsRef(target)))
                    return true;
            }
            return false;
        }

        static bool IsPlayersWarship(Ship ship) => ship.Loyalty.isPlayer && ship.DesignRoleType == RoleType.Warship;

        // Returns a shared detour chain if the group is clustered enough that its ships
        // can reuse the same route (with their FleetOffset applied). Returns null when
        // dispersed (each ship will route independently) or when routing produced none.
        Vector2[] TryComputeClusteredDetours(Vector2 finalPos, MoveOrder order)
        {
            Ship sample = (this as Fleet)?.CommandShip ?? (Ships.Count > 0 ? Ships[0] : null);
            if (sample == null)
                return null;
            // Aggressive moves explicitly skip routing — don't bother computing
            if (order.IsSet(MoveOrder.Aggressive) || order.IsSet(MoveOrder.Pursue))
            {
                if (GravityWellRouter.LogVerbose)
                    Log.Info($"[GWRouter] FLEET ({Ships.Count} ships) skip — order={order}");
                return null;
            }

            // Queued waypoints (shift-click) start at the previous fleet waypoint, not the
            // current average position. A shared avg-anchored route would be wrong for the
            // queued leg, so skip clustering and let each ship route its own leg in
            // AddWayPoint (which anchors at that ship's previous queued waypoint).
            if (order.IsSet(MoveOrder.AddWayPoint))
            {
                if (GravityWellRouter.LogVerbose)
                    Log.Info($"[GWRouter] FLEET ({Ships.Count} ships) queued waypoint — per-ship routing");
                return null;
            }

            Vector2 avg = AveragePosition();
            float cohesion = GetRelativeSize().Length();
            float cohesionSq = cohesion * cohesion;
            for (int i = 0; i < Ships.Count; i++)
            {
                if (Ships[i].Position.SqDist(avg) > cohesionSq)
                {
                    if (GravityWellRouter.LogVerbose)
                        Log.Info($"[GWRouter] FLEET ({Ships.Count} ships) DISPERSED — falling back to per-ship routing");
                    return null; // dispersed — let each ship route on its own
                }
            }

            if (GravityWellRouter.LogVerbose)
                Log.Info($"[GWRouter] FLEET ({Ships.Count} ships) CLUSTERED → routing once at avg={avg}");
            Vector2[] detours = GravityWellRouter.BuildDetours(sample, avg, finalPos, order);
            return detours.Length == 0 ? null : detours;
        }

        static Vector2[] TranslateDetours(Vector2[] src, Vector2 offset)
        {
            var copy = new Vector2[src.Length];
            for (int i = 0; i < src.Length; i++)
                copy[i] = src[i] + offset;
            return copy;
        }

        /// <summary>
        /// Orders the group's ships in the area to orbit the planet. A ship already orbiting or heading to a supply ship,
        /// and one that can't take fleet orders, keep their orders.
        /// </summary>
        internal void DoOrbitAreaRestricted(Planet planet, Vector2 position, float radius, bool excludeInvade = false)
        {
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                if (excludeInvade && (ship.DesignRole == RoleName.troopShip || ship.ShipData.Role == RoleName.troop))
                    continue;

                if (ship.AI.State is AIState.Orbit or AIState.ResupplyEscort || !ship.CanTakeFleetOrders
                    || !ship.Position.InRadius(position, radius))
                    continue;

                ship.OrderToOrbit(planet, clearOrders: true, MoveOrder.Aggressive);
            }
        }

        /// <summary>
        /// When at least this fraction of a fleet's surface area is assembled in
        /// formation, the fleet is treated as a coherent body: it travels at full
        /// speed without waiting for the out-of-position minority (e.g. distant
        /// reinforcements), which catch up on their own.
        /// </summary>
        public const float MajorityAssembledSurfaceRatio = 0.85f;

        /// <summary>
        /// Warp readiness uses a stricter threshold than movement: we don't want to
        /// warp off and strand the last few ships (e.g. a carrier still recalling its
        /// fighters), so nearly the whole established body must be warp-ready first.
        /// </summary>
        public const float WarpReadySurfaceRatio = 0.95f;

        [Flags]
        public enum MoveStatus
        {
            None = 0,
            Dispersed = 1,
            Assembled = 2,
            DispersedInCombat = 4,
            AssembledInCombat = 8,
            MajorityAssembled = 16,
            All = ~(~0 << 5)

        }

        public MoveStatus FleetMoveStatus(float radius, Vector2? ao = null, IReadOnlyList<Ship> ships = null)
        {
            ships ??= Ships;
            Vector2 finalPos = ao ?? FinalPosition;
            float ourStrengthInAO = Owner.AI.ThreatMatrix.GetStrengthAt(Owner, finalPos, radius);
            float enemyStrengthInAO = Owner.AI.ThreatMatrix.GetHostileStrengthAt(finalPos, radius);

            MoveStatus moveStatus = MoveStatus.None;
            float surfaceAssembled = 0;
            int totalShipSurface = 0;

            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship.AI.State is AIState.Bombard or AIState.AssaultPlanet or AIState.Resupply)
                    continue;

                if (ship.Fleet?.HasPatrolPlan == true && ship.AI.HasPriorityOrder)
                    continue; // skip ships which their fleet has patrol plan but got another priority order

                totalShipSurface += ship.SurfaceArea;
                if (!ship.IsSpoolingOrInWarp)
                {
                    if (ship.Position.OutsideRadius(finalPos, radius))
                    {
                        if (ship.CanTakeFleetOrders)
                            moveStatus |= MoveStatus.Dispersed;

                        bool cantAttackValidTarget = ship.AI.Target?.BaseStrength > 0 && ship.AI.HasPriorityOrder;
                        if (cantAttackValidTarget && ship.AI.Target.Position.InRadius(ship.Position, ship.AI.FleetNode.OrdersRadius))
                            moveStatus |= MoveStatus.DispersedInCombat;
                    }
                    else // Ship is in AO
                    {
                        surfaceAssembled += ship.SurfaceArea;
                        moveStatus |= MoveStatus.Assembled;

                        if (ourStrengthInAO > enemyStrengthInAO &&
                            ship.AI.Target?.BaseStrength > 0 && ship.AI.Target.Position.InRadius(ship.Position, ship.AI.FleetNode.OrdersRadius))
                        {
                            moveStatus |= MoveStatus.AssembledInCombat;
                        }
                    }
                }
                else if (ship.CanTakeFleetOrders)
                    moveStatus |= MoveStatus.Dispersed;
            }

            if (totalShipSurface > 0 && surfaceAssembled / totalShipSurface > MajorityAssembledSurfaceRatio)
                moveStatus |= MoveStatus.MajorityAssembled;

            return moveStatus;
        }

        public enum CombatStatus
        {
            InCombat = 0,
            EnemiesNear,
            ClearSpace,
        }

        public CombatStatus FleetInAreaInCombat(Vector2 position, float radius)
        {
            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                CombatStatus status = CombatStatusOfShipInArea(ship, position, radius);
                if (status != CombatStatus.ClearSpace)
                {
                    ClearPriorityOrderIfSubLight(ship);
                    return status;
                }
            }
            return CombatStatus.ClearSpace;
        }

        protected CombatStatus CombatStatusOfShipInArea(Ship ship, Vector2 position, float radius)
        {
            float combatRadius = Math.Min(radius, ship.AI.FleetNode.OrdersRadius);
            if (!ship.CanTakeFleetOrders || ship.Position.OutsideRadius(position + ship.FleetOffset, combatRadius))
                return CombatStatus.ClearSpace;

            if (ship.InCombat) return CombatStatus.InCombat;
            if (ship.AI.BadGuysNear) return CombatStatus.EnemiesNear;
            return CombatStatus.ClearSpace;
        }

        protected void ClearPriorityOrderIfSubLight(Ship ship)
        {
            if (!ship.Loyalty.isPlayer && !ship.IsSpoolingOrInWarp)
            {
                ship.AI.ClearPriorityOrderAndTarget();
                ship.AI.ChangeAIState(AIState.AwaitingOrders);
            }
        }

        // @return The desired formation pos for this ship
        public Vector2 GetFormationPos(Ship ship)
        {
            return AveragePosition() + ship.FleetOffset;
        }

        /// <summary>
        /// The Final destination position for this ship:
        ///   Fleet.FinalPosition + ship.FleetOffset
        /// </summary>
        public Vector2 GetFinalPos(Ship ship)
        {
            if (CommandShip?.InCombat == true &&
                FinalPosition.InRadius(CommandShip.Position, CommandShip.AI.FleetNode.OrdersRadius))
            {
                return CommandShip.Position + ship.FleetOffset;
            }

            return FinalPosition + ship.FleetOffset;
        }

        /// <summary>
        /// Return TRUE if ship is within `range` of its designated Fleet formation Offset
        /// </summary>
        public bool IsShipInFormation(Ship ship, float range)
        {
            return ship.Position.InRadius(GetFormationPos(ship), range);
        }

        /// <summary>
        /// Returns TRUE if ship is within `range` of this fleets FinalPosition + ship.FleetOffset
        /// </summary>
        /// <param name="ship"></param>
        /// <param name="range"></param>
        /// <returns></returns>
        public bool IsShipAtFinalPosition(Ship ship, float range)
        {
            return ship.Position.InRadius(GetFinalPos(ship), range);
        }

        /// <summary>
        /// Gets the imposed speed limit set by the formation, or 0 which means there is no speed limit
        /// </summary>
        public float GetSTLSpeedLimitFor(Ship ship)
        {
            // if ship is within its formation position, use formation speed limit
            if (IsShipInFormation(ship, 1000f))
                return STLSpeedLimit;
            return 0; // otherwise, there is no limit
        }

        public void UpdateSpeedLimit()
        {
            if (Ships.Count == 0)
                return;

            // First, measure how much of the fleet (by surface area) is actually
            // assembled in formation. If the in-formation body is the overwhelming
            // majority, we let it travel at full speed and let the out-of-position
            // minority (e.g. a distant reinforcement) catch up on its own, rather
            // than throttling the whole fleet down to wait for a handful of ships.
            int totalSurface = 0;
            int inFormationSurface = 0;
            // some ships are staying behind, but they can still catch up
            bool gotCapableStragglers = false;
            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                // catching-up reinforcements don't count toward the assembled body
                if (!ship.CatchingUpToFleet && ship.CanTakeFleetMoveOrders() && !ship.InCombat)
                {
                    totalSurface += ship.SurfaceArea;
                    if (IsShipInFormation(ship, 30_000))
                    {
                        inFormationSurface += ship.SurfaceArea;
                    }
                    else if (!gotCapableStragglers)
                    {
                        float angleDiff = AveragePos.AngleToTargetWithFacing(ship.Position, ship.RotationDegrees);
                        if (angleDiff > 150)
                            gotCapableStragglers = true;
                    }
                }
            }

            bool bodyIsMajority = totalSurface > 0
                                  && inFormationSurface >= totalSurface * MajorityAssembledSurfaceRatio;

            // Compute the formation speed cap from the constraining ships. When the
            // body is the majority, only in-formation ships constrain it, so a slow
            // straggler can't drag the assembled fleet's cap down to its own speed.
            float speedCapSTL = 0f; // important that the default values are 0 (uncapped)
            float speedCapFTL = 0f;
            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                if (!ship.CatchingUpToFleet && ship.CanTakeFleetMoveOrders() && !ship.InCombat
                    && (!bodyIsMajority || IsShipInFormation(ship, 30_000)))
                {
                    // the MaxFTLSpeed is often limited by WarpPercent, because the ship direction drifts too much
                    // from its final target position, see UpdateWarpThrust() for more details on SetWarpPercent
                    speedCapSTL = speedCapSTL != 0f ? Math.Min(speedCapSTL, ship.MaxSTLSpeed) : ship.MaxSTLSpeed;
                    speedCapFTL = speedCapFTL != 0f ? Math.Min(speedCapFTL, ship.MaxFTLSpeed) : ship.MaxFTLSpeed;
                }
            }

            // in order to allow ships to speed up / slow down slightly to hold
            // formation, set the fleet speed a bit lower (if some ships are not in
            // formation). But if the body is the overwhelming majority, run at full
            // speed - the out-of-formation minority will catch up on its own.
            if (bodyIsMajority || !gotCapableStragglers)
            {
                // full speed ahead
                STLSpeedLimit = speedCapSTL;
                FTLSpeedLimit = speedCapFTL;
            }
            else
            {
                // set the fleet speed a bit lower if some ships are not in formation
                STLSpeedLimit = speedCapSTL != 0f ? Math.Max(50, (float)Math.Round(speedCapSTL * 0.8f)) : 0f;
                FTLSpeedLimit = speedCapFTL != 0f ? Math.Max(50, (float)Math.Round(speedCapFTL * 0.8f)) : 0f;
            }
        }

        public float GetMinFleetSpeedFTL()
        {
            return Ships.Min(s => s.MaxFTLSpeed).LowerBound(Ship.LightSpeedConstant);
        }

        public float GetMinFleetSpeedSTL()
        {
            return Ships.Count == 0 ? 50f : Ships.Min(s => s.MaxSTLSpeed);
        }

        public float GetAverageWarpOutDistance()
        {
            return Ships.Count == 0 ? 7500f : Ships.Average(ship => ship.WarpOutDistance);
        }
    }
}