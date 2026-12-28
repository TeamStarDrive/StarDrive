using Microsoft.Xna.Framework.Graphics;
using Ship_Game.AI.Tasks;
using Ship_Game.Debug;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using SDGraphics;
using SDUtils;
using Ship_Game.Fleets.FleetTactics;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.Empires;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Universe;
using Microsoft.Xna.Framework;
using System.Threading.Tasks;
using Ship_Game.Ships.AI;

namespace Ship_Game.Fleets
{
    [StarDataType]
    public sealed partial class Fleet : ShipGroup
    {
        [StarData] public readonly Array<FleetDataNode> DataNodes = new();
        
        // unique object id assigned by the universe
        [StarData] public readonly int Id;
            
        // fleet key [1..9] when assigned to the Empire
        [StarData] public int Key;
        
        [StarData] public string Name = "";
        public ShipAI.TargetParameterTotals TotalFleetAttributes;
        public ShipAI.TargetParameterTotals AverageFleetAttributes;

        // immutable focus-fire snapshot; written on the sim or input thread (Fleet.Update),
        // swapped via a single atomic reference assignment so the parallel ship-update phase
        // reads it lock-free and always sees a complete old-or-new snapshot
        public FleetFocus Focus { get; private set; }
        float FocusClumpTimer;
        const float MinFocusSearchRadius = 50_000f;

        public sealed record FleetFocus(Vector2 Center, float Radius);

        [StarData] readonly Array<Ship> CenterShips  = new();
        [StarData] readonly Array<Ship> LeftShips    = new();
        [StarData] readonly Array<Ship> RightShips   = new();
        [StarData] readonly Array<Ship> RearShips    = new();
        [StarData] readonly Array<Ship> ScreenShips  = new();
        [StarData] public Array<Squad> CenterFlank   = new();
        [StarData] public Array<Squad> LeftFlank     = new();
        [StarData] public Array<Squad> RightFlank    = new();
        [StarData] public Array<Squad> ScreenFlank   = new();
        [StarData] public Array<Squad> RearFlank     = new();
        [StarData] public readonly Array<Array<Squad>> AllFlanks = new();

        int DefenseTurns = 50;
        [StarData] public MilitaryTask FleetTask;
        [StarData] public CombatStatus TaskCombatStatus = CombatStatus.InCombat;

        [StarData] public int FleetIconIndex;
        public SubTexture Icon => ResourceManager.FleetIcon(FleetIconIndex);

        [StarData] public int TaskStep;
        [StarData] public bool AutoRequisition { get; private set; }

        Ship[] AllButRearShips => Ships.Except(RearShips);
        [StarData] public bool HasRepair { get; private set; }  //fbedard: ships in fleet with repair capability will not return for repair.
        [StarData] public bool HasOrdnanceSupplyShuttles { get; private set; } // FB: fleets with supply bays will be able to resupply ships
        [StarData] public bool ReadyForWarp { get; private set; }

        [StarData] public bool InFormationMove { get; private set; }

        [StarData] public FleetPatrol Patrol;

        public bool HasPatrolPlan => Patrol != null;

        Ship LongestSensorShip;
        float LongestSensorShipRange;

        // looked up again once the ship it came from has died, left the fleet or changed its range, or a ship has joined
        public float LongestSensorRange
        {
            get
            {
                Ship sensorShip = LongestSensorShip;
                float range = LongestSensorShipRange;
                if (sensorShip is not { Active: true } || sensorShip.SensorRange != range)
                {
                    sensorShip = Ships.FindMaxFiltered(s => s is { Active: true }, s => s.SensorRange);
                    range = sensorShip?.SensorRange ?? 0f;
                    LongestSensorShipRange = range;
                    LongestSensorShip = sensorShip;
                }
                return range;
            }
        }

        public override string ToString()
            => $"{Owner.Name} {Name} ships={Ships.Count} pos={FinalPosition} ID={Id} task={FleetTask?.Type}";

        [StarDataConstructor] Fleet() {}

        public Fleet(UniverseState us, Empire owner)
        {
            Id = us.CreateId();
            Owner = owner;
            FleetIconIndex = owner.Random.Int(1, 30);
            SetCommandShip(null);
        }

        // Depends on Ships being finalized
        [StarDataDeserialized(typeof(Ship))]
        void OnDeserialized()
        {
            AssignPositions(FinalDirection);
            MarkStragglersOnNextUpdate = Owner.isPlayer;
            UpdateSpeedLimit();
        }

        public void AddShips(IReadOnlyList<Ship> ships)
        {
            for (int i = 0; i < ships.Count; i++)
                if (ships[i].CanBeAddedToFleets())
                    AddShip(ships[i]);
        }

        /// <summary>
        /// The player adds ships to this fleet: the ships away from its main group catch up on their own
        /// </summary>
        public void AddShipsJoiningFleet(IReadOnlyList<Ship> ships)
        {
            AddShips(ships);
            MarkShipsAwayFromTheBody();
        }

        bool MarkStragglersOnNextUpdate;

        void MarkShipsAwayFromTheBody()
        {
            Ship[] ships = Ships.ToArray();
            Vector2 body = Vector2.Zero;
            int bodySurface = 0;
            foreach (Ship ship in ships)
            {
                if (ship is not { Active: true })
                    continue;

                Vector2 centre = ship.Position - ship.FleetOffset;
                int surface = 0;
                foreach (Ship other in ships)
                    if (other is { Active: true } && (other.Position - other.FleetOffset).InRadius(centre, 30_000))
                        surface += other.SurfaceArea;

                if (surface > bodySurface)
                {
                    bodySurface = surface;
                    body = centre;
                }
            }

            foreach (Ship ship in ships)
                if (ship is { Active: true })
                    ship.CatchingUpToFleet = (ship.Position - ship.FleetOffset).OutsideRadius(body, 30_000);

            AveragePosition(force: true);
        }

        /// @return TRUE if ship was added to the Fleet,
        /// FALSE if ship cannot be assigned to a fleet (already in fleet)
        public override bool AddShip(Ship newShip)
        {
            if (newShip == null) // Added ship should never be null
            {
                Log.Error($"Ship Was Null for {Name}");
                return false;
            }
            if (newShip.Loyalty != Owner)
                Log.Warning("ship loyalty incorrect");

            // This is finding a logic bug: Ship is already in a fleet or this fleet already contains the ship.
            // This should likely be two different checks. There is also the possibility that the ship is in another
            // Fleet ship list.
            if (newShip.Fleet != null || !base.AddShip(newShip))
            {
                if (newShip.Fleet != this)
                {
                    Log.Warning($"{newShip}: \n already in another fleet:\n{newShip.Fleet}\nthis fleet:\n{this}");
                    return false; // this ship is not added to the fleet
                }
                Log.Warning($"{newShip}: \n Added to fleet it was already part of:\n{newShip.Fleet}");
                return true;
            }

            LongestSensorShip = null; // a ship that joins may see farther
            UpdateOurFleetShip(newShip);

            SortIntoFlanks(newShip, TotalFleetAttributes.GetAveragedValues());
            AddShipToNodes(newShip);
            AssignPositionTo(newShip);
            return true;
        }

        void UpdateOurFleetShip(Ship ship)
        {
            HasRepair = HasRepair || ship.HasRepairModule && ship.Ordinance > 0;

            HasOrdnanceSupplyShuttles = HasOrdnanceSupplyShuttles ||
                                        ship.Carrier.HasSupplyBays && ship.Ordinance >= 100;
        }

        public void AddExistingShip(Ship ship, FleetDataNode node)
        {
            node.Ship = ship;
            base.AddShip(ship);
            LongestSensorShip = null;
            ship.Fleet = this;
            ship.AI.FleetNode = node;
            if (node.StanceChosen)
                ship.SetCombatStance(node.CombatState);
            ship.RelativeFleetOffset = node.RelativeFleetOffset;
            AssignPositionTo(ship);
            // A reinforcement that spawns away from the fleet body is "catching up":
            // exclude it from the fleet's assembly throttling until it reaches formation,
            // so it doesn't slow the established fleet down (see UpdateSpeedLimit/Update).
            ship.CatchingUpToFleet = !IsShipInFormation(ship, 30_000);
            if (Ships.Count == 1 && HasPatrolPlan)
                ExecutePatrol(Patrol);

            for (int i = 0; i < AllFlanks.Count; i++)
            {
                Array<Squad> flank = AllFlanks[i];
                for (int x = 0; x < flank.Count; x++)
                {
                    var squad = flank[x];
                    if (!squad.DataNodes.ContainsRef(node)) continue;
                    squad.Ships.AddUniqueRef(ship);
                    foreach (var flankShip in squad.Ships)
                    {
                        if (CenterShips.ContainsRef(flankShip)) { CenterShips.AddUniqueRef(ship); return; }
                        if (ScreenShips.ContainsRef(flankShip)) { ScreenShips.AddUniqueRef(ship); return; }
                        if (RearShips.ContainsRef(flankShip))   { RearShips.AddUniqueRef(ship);   return; }
                        if (RightShips.ContainsRef(flankShip))  { RightShips.AddUniqueRef(ship);  return; }
                        if (LeftShips.ContainsRef(flankShip))   { LeftShips.AddUniqueRef(ship);   return; }
                    }
                }
            }
        }

        // a ship the player can put in a fleet by hand
        public static bool CanJoinFleet(Ship ship)
        {
            return ship.Fleet == null
                && ship.IsAlive
                && !ship.IsLanding
                && ship.CanBeAddedToFleets()
                && !ship.IsHangarShip
                && !ship.IsHomeDefense
                && ship.AI.State is not (AIState.Refit or AIState.Scrap or AIState.Scuttle);
        }

        // Requisition also passes over ships that are resupplying
        public static bool CanBeRequisitioned(Ship ship) => CanJoinFleet(ship) && !ship.Resupplying;

        public int CountShipsThatFit(Ship[] ships) => FillEmptyNodes(ships, assign: false);

        public int AssignShipsToEmptyNodes(Ship[] ships) => FillEmptyNodes(ships, assign: true);

        int FillEmptyNodes(Ship[] ships, bool assign)
        {
            var taken = new bool[DataNodes.Count];
            int filled = 0;
            for (int s = 0; s < ships.Length; ++s)
            {
                Ship ship = ships[s];
                if (!CanBeRequisitioned(ship))
                    continue;

                for (int i = 0; i < DataNodes.Count; ++i)
                {
                    FleetDataNode node = DataNodes[i];
                    if (taken[i] || node.Ship != null || node.Goal != null || node.ShipName != ship.Name)
                        continue;

                    taken[i] = true;
                    ++filled;
                    if (assign)
                    {
                        if (Ships.Count == 0)
                            FinalPosition = ship.Position;

                        AddExistingShip(ship, node);
                        ship.AI.ResetPriorityOrder(false);
                        ship.AI.OrderMoveTo(GetFinalPos(ship), FinalDirection);
                    }
                    break;
                }
            }
            return filled;
        }

        bool AddShipToNodes(Ship shipToAdd)
        {
            shipToAdd.Fleet = this;
            return AssignExistingOrCreateNewNode(shipToAdd);
        }

        public void CreatePatrol(WayPoints waypoints)
        {
            ClearFleetOrdersAndWaypoints();
            FleetPatrol patrol = Owner.AddPatrolRoute(this, waypoints);
            ExecutePatrol(patrol);
        }

        void ClearFleetOrdersAndWaypoints()
        {
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                ship.AI.ClearOrdersAndWayPoints();
            }
        }

        public void LoadPatrol(FleetPatrol patrol)
        {
            ClearFleetOrdersAndWaypoints();
            Patrol = patrol;
            ExecutePatrol(Patrol);
        }

        void ExecutePatrol(FleetPatrol patrol)
        {
            Patrol = patrol;
            FleetTask = MilitaryTask.CreatePatrolTask(Owner, patrol);
            if (Owner.isPlayer)
            {
                TaskStep = 1;
                DoPatrol(FleetTask);
            }
            else
            {
                // todo add implementation for AI fleet patrol, if needed (task eval)
                Owner.AI.AddPendingTask(FleetTask);
            }
        }

        public void ClearPatrol(bool clearOrders = true)
        {
            if (clearOrders) 
                ClearOrders();

            Patrol = null;
        }

        void ClearFlankList()
        {
            CenterShips.Clear();
            LeftShips.Clear();
            RightShips.Clear();
            ScreenShips.Clear();
            RearShips.Clear();
            CenterFlank.Clear();
            LeftFlank.Clear();
            RightFlank.Clear();
            ScreenFlank.Clear();
            RearFlank.Clear();
            AllFlanks.Clear();
        }

        void ResetFlankLists()
        {
            ClearFlankList();
            if (Ships.IsEmpty)
            {
                Log.Error($"Fleet ships was empty! Fleet: {Name}");
                return;
            }

            var mainShipList = new Array<Ship>();

            foreach (var ship in Ships)
            {
                TotalFleetAttributes.AddTargetValue(ship);
                mainShipList.Add(ship);
            }

            var fleetParameters = TotalFleetAttributes.GetAveragedValues();

            for (int i = mainShipList.Count - 1; i >= 0; i--)
            {
                Ship ship = mainShipList[i];
                SortIntoFlanks(ship, fleetParameters);
            }
        }

        void SortIntoFlanks(Ship ship, ShipAI.TargetParameterTotals fleetAverages)
        {
            int leftCount = LeftShips.Count;
            var roleType = ship.DesignRoleType;

            if (roleType != RoleType.Warship)
            {
                RearShips.AddUniqueRef(ship);
            }
            else if (CommandShip == ship)
            {
                CenterShips.AddUniqueRef(ship);
            }
            else if (ship.DesignRole == RoleName.carrier)
            {
                if (leftCount <= RightShips.Count)
                {
                    LeftShips.AddUniqueRef(ship);
                }
                else
                {
                    RightShips.AddUniqueRef(ship);
                }
            }
            else if (fleetAverages.ScreenShip(ship))
            {
                ScreenShips.AddUniqueRef(ship);
            }
            else if (fleetAverages.LongRange(ship) )
            {
                CenterShips.AddUniqueRef(ship);
            }
            else if (leftCount <= RightShips.Count)
            {
                LeftShips.AddUniqueRef(ship);
            }
            else
            {
                RightShips.AddUniqueRef(ship);
            }
        }

        enum FlankType
        {
            Screen,
            Center,
            Left,
            Right,
            Rear
        }

        const int SquadsPerWingRow = 4;

        // the flank's squads go outward beside the center, four to a row, each row behind the one before; a row level with rear squads clears them too
        void FlankToCenterOffset(Array<Squad> flank, FlankType flankType)
        {
            if (flank.IsEmpty)
                return;

            int side = flankType == FlankType.Left ? -1 : 1;
            float centerEdge = OuterEdge(CenterFlank, side, float.MinValue, float.MaxValue);
            float rowTop = 75f;
            Span<Vector2> sizes = stackalloc Vector2[SquadsPerWingRow];

            for (int first = 0; first < flank.Count; first += SquadsPerWingRow)
            {
                int count = Math.Min(SquadsPerWingRow, flank.Count - first);
                float rowHeight = 0f;
                for (int i = 0; i < count; i++)
                {
                    sizes[i] = SizeAtCenter(flank[first + i]);
                    rowHeight = Math.Max(rowHeight, sizes[i].Y);
                }

                float edge = Math.Max(centerEdge, OuterEdge(RearFlank, side, rowTop, rowTop + rowHeight));
                for (int i = 0; i < count; i++)
                {
                    Squad squad = flank[first + i];
                    float gap = squad.Ships[0].GridWidth * 16;
                    squad.SetOffSets(new(side * (edge + gap + sizes[i].X * 0.5f), rowTop + sizes[i].Y * 0.5f));
                    edge += gap + sizes[i].X;
                }
                rowTop += rowHeight;
            }
        }

        // a squad's size measured at the center, before it is placed
        static Vector2 SizeAtCenter(Squad squad)
        {
            squad.SetOffSets(Vector2.Zero);
            return squad.GetSquadSize();
        }

        // how far the placed squads level with the band from top to bottom reach out to one side of the fleet's center line
        static float OuterEdge(Array<Squad> squads, int side, float top, float bottom)
        {
            float edge = 0f;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad squad = squads[i];
                Vector2 size = squad.GetSquadSize();
                if (squad.Offset.Y + size.Y * 0.5f > top && squad.Offset.Y - size.Y * 0.5f < bottom)
                    edge = Math.Max(edge, side * squad.Offset.X + size.X * 0.5f);
            }
            return edge;
        }

        static float BackEdge(Array<Squad> squads)
        {
            if (squads.IsEmpty)
                return 0f;

            float back = float.MinValue;
            for (int i = 0; i < squads.Count; i++)
                back = Math.Max(back, squads[i].Offset.Y + squads[i].GetSquadSize().Y * 0.5f);
            return back;
        }

        const float CenterFirstRowY = 1000f;
        const float ScreenFirstRowY = -1000f;

        // the rear's first row stands behind the center's last row
        float RearFirstRowY()
        {
            if (CenterFlank.IsEmpty)
                return CenterFirstRowY;

            float tallest = 0f;
            for (int i = 0; i < RearFlank.Count; i++)
                tallest = Math.Max(tallest, SizeAtCenter(RearFlank[i]).Y);
            return BackEdge(CenterFlank) + tallest * 0.5f;
        }

        void LeftFlankToCenterOffset() => FlankToCenterOffset(LeftFlank, FlankType.Left);
        void RightFlankToCenterOffset() => FlankToCenterOffset(RightFlank, FlankType.Right);

        public void AutoArrange()
        {
            ResetFlankLists(); // set up center, left, right, screen, rear...
            UpdateSpeedLimit();

            CenterFlank = SortSquadBySpeed(CenterShips);
            LeftFlank   = SortSquadBySpeed(LeftShips);
            RightFlank  = SortSquadBySpeed(RightShips);
            ScreenFlank = SortSquadByDefense(ScreenShips);
            RearFlank   = SortSquadByUtility(RearShips);

            AllFlanks.Add(CenterFlank);
            AllFlanks.Add(LeftFlank);
            AllFlanks.Add(RightFlank);
            AllFlanks.Add(ScreenFlank);
            AllFlanks.Add(RearFlank);

            for (int x = 0; x < Ships.Count; x++)
            {
                Ship s = Ships[x];
                AssignExistingOrCreateNewNode(s);
            }

            ArrangeSquad(CenterFlank, CenterFirstRowY, FlankType.Center);
            ArrangeSquad(ScreenFlank, ScreenFirstRowY, FlankType.Screen);
            ArrangeSquad(RearFlank, RearFirstRowY(), FlankType.Rear);

            LeftFlankToCenterOffset();
            RightFlankToCenterOffset();

            FinalPosition = AveragePosition(true);
            SetAllSquadsShipPositions(FinalDirection.ToRadians());
            SetAIDefaultTactics();
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship s = Ships[i];
                if (!s.OnHighAlert)
                {
                    s.AI.OrderAllStop();
                    s.AI.OrderThrustTowardsPosition(GetFinalPos(s), FinalDirection, false);
                }
            }
        }

        public void OrderAbortMove()
        {
            FinalPosition = AveragePos;
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship s = Ships[i];
                if (s.InCombat)
                    continue;

                s.AI.OrderAllStop();
                s.AI.OrderThrustTowardsPosition(GetFinalPos(s), FinalDirection, false);
            }
        }

        void SetAIDefaultTactics()
        {
            if (Owner.isPlayer) return;

            for (int i = 0; i < ScreenFlank.Count; i++)
            {
                Squad squad = ScreenFlank[i];
                squad.SetSquadTactics(s =>
                {
                    if (s.MaxSTLSpeed >= AverageFleetAttributes.Speed)
                        s.AI.CombatState = CombatState.Artillery;
                    else
                        s.AI.CombatState = CombatState.ShortRange;
                });
            }

            for (int i = 0; i < CenterFlank.Count; i++)
            {
                Squad squad = CenterFlank[i];
                squad.SetSquadTactics(s => s.AI.CombatState = CombatState.Artillery);
            }
            SetOrdersRadius(Ships, AverageFleetAttributes.MaxSensorRange);
        }

        bool AssignExistingOrCreateNewNode(Ship ship)
        {
            // a ship already in a slot keeps it, before any empty slot of its design is offered
            FleetDataNode node = DataNodes.Find(n => n.Ship == ship)
                              ?? DataNodes.Find(n => n.Ship == null && n.ShipName == ship.Name && n.Goal == null);
            bool nodeFound = node != null;
            bool takesEmptySlot = nodeFound && node.Ship == null;

            if (node == null)
            {
                node = new() { CombatState = ship.AI.CombatState };
                DataNodes.Add(node);
            }

            node.Ship = ship;
            node.ShipName = ship.Name;
            node.OrdersRadius = node.OrdersRadius < 2 ? ship.AI.GetSensorRadius() : node.OrdersRadius;
            ship.AI.FleetNode = node;
            if (takesEmptySlot && node.StanceChosen)
                ship.SetCombatStance(node.CombatState);
            return nodeFound;
            
        }

        public void RefitNodeName(string oldName, string newName)
        {
            foreach (FleetDataNode node in DataNodes)
            {
                if (node.ShipName == oldName)
                    node.ShipName = newName;
            }
        }

        enum SquadSortType
        {
            Size,
            Speed,
            Defense,
            Utility
        }

        Array<Squad> SortSquadBySpeed(Array<Ship> allShips) => SortSquad(allShips, SquadSortType.Speed);
        Array<Squad> SortSquadBySize(Array<Ship> allShips) => SortSquad(allShips, SquadSortType.Size);
        Array<Squad> SortSquadByDefense(Array<Ship> allShips) => SortSquad(allShips, SquadSortType.Defense);
        Array<Squad> SortSquadByUtility(Array<Ship> allShips) => SortSquad(allShips, SquadSortType.Utility);

        Array<Squad> SortSquad(Array<Ship> allShips, SquadSortType sort)
        {
            var destSquad = new Array<Squad>();
            if (allShips.IsEmpty)
                return destSquad;

            int SortValue(Ship ship)
            {
                switch (sort)
                {
                    case SquadSortType.Size: return ship.SurfaceArea;
                    case SquadSortType.Speed: return (int)ship.MaxSTLSpeed;
                    case SquadSortType.Defense: return (int)(ship.ArmorMax + ship.ShieldMax);
                    case SquadSortType.Utility: return ship.DesignRole == RoleName.support || ship.DesignRoleType == RoleType.Troop ? 1 : 0;
                    default: return 0;
                }
            }

            allShips.Sort((a, b) =>
            {
                int aValue = SortValue(a);
                int bValue = SortValue(b);

                int order = bValue - aValue;
                if (order != 0) return order;
                return b.Id.CompareTo(a.Id);
            });

            var squad = new Squad { Fleet = this };

            for (int x = 0; x < allShips.Count; ++x)
            {
                if (squad.Ships.Count < 4)
                {
                    var squadShip = allShips[x];
                    squad.Ships.Add(squadShip);
                    squad.DataNodes.AddUnique(squadShip.AI.FleetNode);
                }

                if (squad.Ships.Count != 4 && x != allShips.Count - 1)
                    continue;

                destSquad.Add(squad);
                squad = new Squad { Fleet = this };
            }
            return destSquad;
        }

        static void ArrangeSquad(Array<Squad> squads, float firstRowY, FlankType flank)
        {
            int upOrDown = flank == FlankType.Screen ? -1 : 1;
            Vector2 squadOffset = new(0, firstRowY);
            int row = 0;
            int columns = flank == FlankType.Screen ? 9 : 5;
            int rowMax = columns - 1; // wrap to a new row after `columns` squads
            float tallestSquad = 0;

            // Cumulative outer edges of squads placed on each side this row.
            // Each squad's center is placed past the prior squad's edge by its
            // own half-width so the bounding boxes touch but don't overlap.
            float rightEdge = 0f; // running right-most X of odd-index squads
            float leftEdge  = 0f; // running left-most X of even-index squads (row > 0)

            for (int index = 0; index < squads.Count; ++index)
            {
                var squad = squads[index];
                Vector2 sz = SizeAtCenter(squad);
                float halfX = sz.X * 0.5f;

                if (row == 0)
                {
                    int dir = upOrDown == 1 ? 1 : -1;
                    int wantedIndex = dir == 1 ? 0 : 3;
                    int wantedShip = squad.Ships.Count >= wantedIndex + 1 ? wantedIndex : -1;
                    float height = dir == -1 ? 0 : squad.Ships[wantedShip].GridHeight * 16 * dir;
                    squad.SetOffSets(new(0, squadOffset.Y + height));
                    rightEdge = halfX;
                    leftEdge = -halfX;
                }
                else if (index % 2 == 1)
                {
                    int dir = squad.Ships.Count >= 3 ? 2 : -1;
                    float width = dir == -1 ? 0 : squad.Ships[dir].GridWidth * 16;
                    squad.SetOffSets(new(rightEdge + halfX + width, squadOffset.Y));
                    rightEdge += sz.X + width;
                }
                else
                {
                    int dir = squad.Ships.Count >= 2 ? 1 : -1;
                    float width = dir == -1 ? 0 : squad.Ships[dir].GridWidth * 16;
                    squad.SetOffSets(new(leftEdge - halfX - width, squadOffset.Y));
                    leftEdge -= sz.X + width;
                }

                tallestSquad = Math.Max(tallestSquad, sz.Y);
                row++;

                if (row > rowMax)
                {
                    row = 0;
                    // accumulate Y instead of reassigning so subsequent rows
                    // stack outward from the fleet center instead of snapping
                    // back to a fixed offset.
                    squadOffset.Y += upOrDown * tallestSquad;
                    rightEdge = 0f;
                    leftEdge = 0f;
                    tallestSquad = 0;
                }
            }
        }

        void SetAllSquadsShipPositions(float facing)
        {
            for (int flank = 0; flank < AllFlanks.Count; flank++)
            {
                Array<Squad> squads = AllFlanks[flank];
                for (int i = 0; i < squads.Count; i++)
                {
                    Squad squad = squads[i];
                    squad.SetNodeOffsets(facing);
                }
            }
        }

        void EvaluateTask(MilitaryTask task)
        {
            if (Owner.Universe.Screen.SelectedFleet == this)
                Owner.Universe.DebugWin?.DrawCircle(DebugModes.Tasks, FinalPosition, task.AORadius, Color.AntiqueWhite);

            if (task.RallyPlanet == null)
                task.SetRallyPlanet(AveragePosition(force: true));

            TaskCombatStatus = FleetInAreaInCombat(task.AO, task.AORadius);

            switch (task.Type)
            {
                case MilitaryTask.TaskType.StrikeForce:
                case MilitaryTask.TaskType.ReclaimPlanet:
                case MilitaryTask.TaskType.AssaultPlanet:        DoAssaultPlanet(task);        break;
                case MilitaryTask.TaskType.ClearAreaOfEnemies:   DoClearAreaOfEnemies(task);   break;
                case MilitaryTask.TaskType.Exploration:          DoExplorePlanet(task);        break;
                case MilitaryTask.TaskType.DefendClaim:          DoClaimDefense(task);         break;
                case MilitaryTask.TaskType.DefendPostInvasion:   DoPostInvasionDefense(task);  break;
                case MilitaryTask.TaskType.GlassPlanet:          DoGlassPlanet(task);          break;
                case MilitaryTask.TaskType.AssaultPirateBase:    DoAssaultPirateBase(task);    break;
                case MilitaryTask.TaskType.RemnantEngagement:    DoRemnantEngagement(task);    break;
                case MilitaryTask.TaskType.RemnantHelp:          DoRemnantHelp(task);          break;
                case MilitaryTask.TaskType.DefendVsRemnants:     DoDefendVsRemnant(task);      break;
                case MilitaryTask.TaskType.GuardBeforeColonize:  DoPreColonizationGuard(task); break;
                case MilitaryTask.TaskType.StageFleet:           DoStagingFleet(task);         break;
                case MilitaryTask.TaskType.InhibitorInvestigate: DoDeepSpaceInvestigate(task); break;
                case MilitaryTask.TaskType.RemnantPortalDefense: DoRemnantPortalDefense(task); break;
                case MilitaryTask.TaskType.Patrol:               DoPatrol(task);               break;
            }
        }

        void DoExplorePlanet(MilitaryTask task)
        {
            Planet targetPlanet = task.TargetPlanet;
            task.TargetEmpire ??= Owner.AI.ThreatMatrix.GetStrongestHostileAt(targetPlanet.System);

            if (EndInvalidTask(!task.PlanetLeftToExplore
                               || !MajorityTroopShipsAreInWell(targetPlanet) && (!StillInvasionEffective(task) 
                               || !StillCombatEffective(task, inCombat: TaskStep >= 4))))
            {
                return;
            }

            switch (TaskStep)
            {
                case 0:
                    if (ShouldGatherAtRallyFirst(task))
                    {
                        FleetTaskGatherAtRally(task);
                        TaskStep = 1;
                    }
                    else
                    {
                        AddFleetProjectorGoal();
                        TaskStep = 2;
                    }

                    break;
                case 1:
                    if (!HasArrivedAtRallySafely() || Ships.Any(s => s?.System == task.RallyPlanet.System && s?.InCombat == true))
                        break;

                    AddFleetProjectorGoal();
                    TaskStep = 2;
                    break;
                case 2:
                    if (FleetProjectorGoalIsStillBuildingConstructor(task.TargetPlanet.System))
                        break;

                    GatherAtAO(task, distanceFromAO: targetPlanet.GravityWellRadius);
                    TaskStep = 3;
                    break;
                case 3:
                    if (ArrivedAtCombatRally(FinalPosition))
                    {
                        TaskStep = 4;
                        var combatOffset = task.AO.OffsetTowards(AveragePosition(), targetPlanet.GravityWellRadius);
                        EscortingToPlanet(combatOffset, MoveOrder.Regular);
                    }
                    break;
                case 4:
                    var planetMoveStatus = FleetMoveStatus(targetPlanet.GravityWellRadius, FinalPosition);

                    if (!planetMoveStatus.IsSet(MoveStatus.MajorityAssembled))
                    {
                        if (planetMoveStatus.IsSet(MoveStatus.AssembledInCombat))
                        {
                            ClearPriorityOrderForShipsInAO(Ships, FinalPosition, targetPlanet.GravityWellRadius);
                        }
                        break;
                    }
                    var planetGuard = task.AO.OffsetTowards(AveragePosition(), 500);
                    EngageCombatToPlanet(planetGuard, MoveOrder.Aggressive);
                    TaskStep = 5;
                    break;

                case 5:
                    EndInvalidTask(StatusOfPlanetAssault(task) == Status.Critical);
                    break;
            }
        }

        bool ClearPriorityOrderForShipsInAO(Array<Ship> ships, Vector2 ao, float radius)
        {
            bool clearedOrder = false;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship.IsSpoolingOrInWarp) continue;

                if (ship.AI.HasPriorityOrder && ship.AI.State != AIState.AssaultPlanet
                                             && ship.AI.State != AIState.Bombard
                                             && ship.AI.Target != null
                                             && ship.InRadius(ao, radius)
                                             && ship.AI.Target.InRadius(ao, radius))
                {
                    ship.AI.ClearPriorityOrderAndTarget();
                    clearedOrder = true;
                }
            }

            return clearedOrder;
        }

        void DoPostInvasionDefense(MilitaryTask task)
        {
            // a ground battle lost leaves nothing of ours to guard there
            Planet guarded = task.TargetPlanet;
            if (EndInvalidTask(guarded.Owner != null && guarded.Owner != Owner && !guarded.AnyOfOurTroops(Owner)))
                return;

            switch (TaskStep)
            {
                case 0:
                    SetPostInvasionFleetCombat();
                    DefenseTurns = Owner.PersonalityModifiers.PostInvasionTurns;
                    TaskStep     = 1;
                    break;
                case 1:
                    if (!DoOrbitTaskArea(task) || !AttackEnemyStrengthClumpsInAO(task))
                        EndInvalidTask(--DefenseTurns <= 0 
                            && !Owner.IsSystemUnderThreatForUs(task.TargetPlanet.System));
                    break;
            }
        }

        void RemoveTroopShips()
        {
            for (int i = Ships.Count -1; i >= 0; i--)
            {
                Ship ship = Ships[i];
                if (ship.DesignRole == RoleName.troop)
                {
                    RemoveShip(ship, clearOrders: true);
                }
            }
        }

        public static void CreatePostInvasionFromCurrentTask(Fleet fleet, MilitaryTask task, Empire owner, string name)
        {
            fleet.RemoveTroopShips();
            task.FlagFleetNeededForAnotherTask();
            fleet.TaskStep = 0;
            var postInvasion = MilitaryTask.CreatePostInvasion(task.TargetPlanet, task.Fleet, owner);
            fleet.Name = name;
            fleet.FleetTask = postInvasion;
            owner.AI.QueueForRemoval(task);
            owner.AI.AddPendingTask(postInvasion);
        }

        // Note - the task type of the reclaim fleet is Assault Planet
        public static void CreateReclaimFromCurrentTask(Fleet fleet, MilitaryTask task, Empire owner)
        {
            task.FlagFleetNeededForAnotherTask();
            fleet.TaskStep = 0;
            var reclaim = MilitaryTask.CreateReclaimTask(owner, task.TargetPlanet, task.Fleet);
            fleet.Name = "Reclaim Fleet " + fleet.Key;
            fleet.FleetTask  = reclaim;
            owner.AI.QueueForRemoval(task);
            owner.AI.RemoveTaskFromGoals(task); // the goal that asked for the cleared area is done with it
            owner.AI.AddPendingTask(reclaim);
        }

        public static void CreateStrikeFromCurrentTask(Fleet fleet, MilitaryTask task, Empire owner, Goal goal, int taskStep)
        {
            task.FlagFleetNeededForAnotherTask();
            fleet.TaskStep = taskStep;
            var strikeFleet = new MilitaryTask(task.TargetPlanet, owner, fleet, MilitaryTaskImportance.Normal)
            {
                Goal = goal,
                Type = MilitaryTask.TaskType.StrikeForce,
                NeedEvaluation = false,
            };

            fleet.Name = "Strike Fleet " + fleet.Key;
            fleet.FleetTask = strikeFleet;
            owner.AI.QueueForRemoval(task);
            owner.AI.AddPendingTask(strikeFleet);
        }

        public static void CreateRemnantEngagementFromPortalDefenseFleet(Fleet fleet, MilitaryTask task, Empire owner)
        {
            task.FlagFleetNeededForAnotherTask();
            fleet.TaskStep = 1;
            var remnantEngagement = MilitaryTask.CreateRemnantEngagement(task.TargetPlanet, owner);
            fleet.Name = $"Ancient Extermination Fleet";
            fleet.FleetTask = remnantEngagement;
            owner.AI.QueueForRemoval(task);
            owner.AI.AddPendingTask(remnantEngagement);
        }

        bool ShouldGatherAtRallyFirst(MilitaryTask task)
        {
            if (task.RallyPlanet?.System == null)
                return false;

            Vector2 enemySystemPos = task.TargetSystem?.Position ?? task.TargetPlanet.System.Position;
            Vector2 rallySystemPos = task.RallyPlanet.System.Position;
            Vector2 fleetPos       = AveragePosition(force: true);

            return fleetPos.SqDist(rallySystemPos) < fleetPos.SqDist(enemySystemPos) * 2;
        }

        void DoStagingFleet(MilitaryTask task)
        {
            switch (TaskStep)
            {
                case 0:
                    FleetTaskGatherAtRally(task); // rally is closest planet to fleet average pos now
                    TaskStep = 1;
                    break;
                case 1:
                    if (!HasArrivedAtRallySafely())
                        break;

                    task.SetRallyPlanet(task.TargetPlanet.Position);
                    FleetTaskGatherAtRally(task); // move the fleet to the closest system to target planet
                    TaskStep = 2; 
                    break;
                case 2:
                    if (!HasArrivedAtRallySafely())
                        break;

                    AddFleetProjectorGoal();
                    if (task.TargetPlanet.OwnerIsPlayer && Owner.Universe.P.Difficulty > GameDifficulty.Normal)
                        TaskStep = 3;
                    else
                        TaskStep = 100; // Wait for PrepareForWar.cs goal to handle this fleet
                    break;
                case 3:
                    if (FleetProjectorGoalIsStillBuildingConstructor(task.TargetPlanet.System))
                        break;

                    SetOrdersRadius(Ships, 5000);
                    float offset = Owner.IsAlliedWith(task.TargetEmpire) || Owner.IsOpenBordersTreaty(task.TargetEmpire) ? 1 : 2;
                    float radius = task.RallyPlanet.System == task.TargetPlanet.System ? task.TargetPlanet.Radius + 5000 
                                                                                       : task.TargetPlanet.System.Radius * offset;
                    GatherAtAO(task, distanceFromAO: radius);
                    TaskStep = 4;
                    break;
                case 4:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    TaskStep = 200; // Wait for PrepareForWar.cs goal to handle this fleet
                    SetOrdersRadius(Ships, 5000f);
                    break;
            }
        }

        void DoAssaultPlanet(MilitaryTask task)
        {
            if (!Owner.IsEmpireAttackable(task.TargetPlanet.Owner))
            {
                TaskStep = 8;
            }
            else
            {
                task.TargetEmpire = task.TargetPlanet.Owner;
                float enemyStr = Owner.Threats.GetWeightedHostileStrengthAt(task.AO, AssaultEnemyScanRadius);
                if (EndInvalidTask(TaskStep < 5 && !CanStayInFight(enemyStr, task, inCombat: TaskStep >= 5) && !ThirdPartyAhead(task)))
                    return;

                if (EndInvalidTask(TaskStep == 5 && !task.WentIn && RemnantsTargetingSystemOf(task)))
                    return;

                if (TaskStep is 5 or 6 && !task.WentIn && HoldsForThirdParty(task))
                    return;
            }

            switch (TaskStep)
            {
                case 0:
                    if (AveragePos.InRadius(task.TargetPlanet.System.Position, task.TargetPlanet.System.Radius * 2))
                    {
                        TaskStep = 5;
                        break;
                    }

                    if (ShouldGatherAtRallyFirst(task))
                    {
                        FleetTaskGatherAtRally(task);
                        TaskStep = 1;
                    }
                    else
                    {
                        AddFleetProjectorGoal();
                        TaskStep = 2;
                    }

                    break;
                case 1:
                    if (!HasArrivedAtRallySafely())
                        break;

                    AddFleetProjectorGoal();
                    TaskStep = 2; 
                    break;
                case 2: 
                    if (FleetProjectorGoalIsStillBuildingConstructor(task.TargetPlanet.System))
                        break;

                    SetOrdersRadius(Ships, 5000);
                    GatherAtAO(task, distanceFromAO: task.TargetPlanet.System.Radius * 2);
                    TaskStep = 3;
                    break;
                case 3:
                    if (ShipsUnderAttackInAo(RearShips, task.TargetPlanet.Position,
                        task.TargetPlanet.System.Radius, out Ship shipBeingTargeted))
                    {
                        EngageCombatToPlanet(shipBeingTargeted.Position, MoveOrder.Aggressive);
                        ClearPriorityOrderForShipsInAO(Ships, shipBeingTargeted.Position, shipBeingTargeted.SensorRange);
                        task.WentIn = true;
                        TaskStep = 6;
                        break;
                    }
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;
                    
                    TaskStep = 4; // Note - Reclaim fleets (from clear area) are set to this step number when created
                    SetOrdersRadius(Ships, 5000f);
                    break;
                case 4:
                    MoveStatus combatRally = FleetMoveStatus(GetRelativeSize().Length() * 2 , FinalPosition);
                    if (!combatRally.IsSet(MoveStatus.MajorityAssembled))
                    {
                        if (combatRally.IsSet(MoveStatus.AssembledInCombat))
                            ClearPriorityOrderForShipsInAO(Ships, FinalPosition, GetRelativeSize().Length() / 2);

                        if (combatRally.IsSet(MoveStatus.Dispersed))
                        {
                            // with a third party ahead the fleet gathers again outside the system, where it waits
                            GatherAtAO(task, distanceFromAO: ThirdPartyAhead(task) ? task.TargetPlanet.System.Radius * 2 : 30000);
                            TaskStep = 3;
                        }

                        break;
                    }

                    TaskStep = 5;
                    break;
                case 5: // strike fleets created from stage fleets might get this step at creation
                    Vector2 combatOffset  = task.AO.OffsetTowards(AveragePosition(), task.TargetPlanet.GravityWellRadius);
                    MoveStatus inPosition = FleetMoveStatus(task.TargetPlanet.GravityWellRadius, combatOffset);
                    if (!inPosition.IsSet(MoveStatus.MajorityAssembled))
                    {
                        if (inPosition.IsSet(MoveStatus.AssembledInCombat))
                            ClearPriorityOrderForShipsInAO(Ships, combatOffset, GetRelativeSize().Length());
                    }

                    Vector2 resetPos = task.AO.OffsetTowards(AveragePosition(), task.TargetPlanet.Radius);
                    EngageCombatToPlanet(resetPos, MoveOrder.Aggressive);
                    task.WentIn = true;
                    TaskStep = 6;
                    break;
                case 6:
                    task.WentIn = true; // every fleet at this step has passed the hold
                    if (TroopsGoingIn(task))
                        OrbitWhileTroopsLand(task);
                    else
                        RearShipsToCombat(MoveOrder.Aggressive);

                    switch (StatusOfPlanetAssault(task))
                    {
                        case Status.NotApplicable: TaskStep = 5; break;
                        case Status.Good:          TaskStep = 7; break;
                        case Status.Critical:      TaskStep = 8; break;
                    }

                    break;
                case 7:
                    TaskStep = !TroopsGoingIn(task) && ShipsOffMission(task) ? 5 : 6; // while troops land the warships stay in orbit
                    break;
                case 8:
                    if (TryGetNewTargetPlanet(task, out Planet newTarget)
                        && task.GetMoreTroops(newTarget, out Array<Ship> troopShips))
                    {
                        AddShips(troopShips);
                        AutoArrange();
                        FinalPosition = task.TargetPlanet.Position;
                        task.AO       = task.TargetPlanet.Position;
                        bool inSystem = AveragePos.InRadius(newTarget.System.Position, newTarget.System.Radius);
                        if (inSystem)
                        {
                            GatherAtAO(task, distanceFromAO: 30000);
                            if (CanInvadeNow(newTarget, task))
                            {
                                TaskStep = 6;
                                EscortingToPlanet(newTarget.Position, MoveOrder.Aggressive);
                            }
                            else
                            {
                                TaskStep = 3;
                            }
                        }
                        else
                        {
                            AddFleetProjectorGoal();
                            TaskStep = 2;
                        }

                        task.SetTargetPlanet(newTarget);
                        task.AO = newTarget.Position;
                    }
                    else if (task.WaveNeverLanded && Owner.IsEmpireAttackable(task.TargetPlanet.Owner))
                    {
                        EndInvalidTask(true);
                    }
                    else
                    {
                        CreatePostInvasionFromCurrentTask(this, task, Owner, "Post Invasion Defense");
                    }

                    return;
            }

            bool invasionEffective = StillInvasionEffective(task);
            bool combatEffective   = ThirdPartyAhead(task) || StillCombatEffective(task, inCombat: TaskStep >= 5); // a third party ahead is left to the hold before going in
            bool remnantsTargeting = CommandShip?.System == task.TargetPlanet.System && RemnantsTargetingSystemOf(task);

            EndInvalidTask(remnantsTargeting
                          || !MajorityTroopShipsAreInWell(task.TargetPlanet)
                             && (!invasionEffective || !combatEffective));
        }

        bool RemnantsTargetingSystemOf(MilitaryTask task) => Owner.RemnantsRaid(task.TargetPlanet.System);

        void DoDeepSpaceInvestigate(MilitaryTask task)
        {
            float enemyStr = Owner.Threats.GetWeightedHostileStrengthAt(task.AO, 100_000);
            if (EndInvalidTask(!CanStayInFight(enemyStr, task, inCombat: TaskStep >= 3)))
                return;

            switch (TaskStep)
            {
                case 0:
                    FleetTaskGatherAtRally(task);
                    TaskStep = 1;
                    break;
                case 1:
                    if (HasArrivedAtRallySafely())
                    {
                        GatherAtAO(task, distanceFromAO: Owner.GetProjectorRadius());
                        TaskStep= 2;
                    }
                    break;
                case 2:
                    if (ArrivedAtCombatRally(FinalPosition))
                    {
                        FinalPosition = task.AO;
                        FleetMoveToPosition(FinalPosition, 0, MoveOrder.Aggressive);
                        TaskStep= 3;
                        TaskStep = 3;
                    }
                    break;
                case 3:
                    if (ArrivedAtCombatRally(FinalPosition))
                    {
                        CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                        AttackEnemyStrengthClumpsInAO(task);
                        TaskStep = 4;
                    }

                    break;
                case 4:
                    task.TargetEmpire = Owner.Threats.GetStrongestHostileAt(task.AO, 30_000);
                    if (enemyStr == 0)
                        task.EndTask();

                    break;
            }
        }

        bool ShipsUnderAttackInAo(Array<Ship> ships, Vector2 ao, float radius, out Ship shipBeingTargeted)
        {
            shipBeingTargeted = null;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship.Position.InRadius(ao, radius) && ship.IsBeingTargeted(out _))
                {
                    shipBeingTargeted = ship;
                    return true;
                }
            }

            return false;
        }

        bool CanInvadeNow(Planet p, MilitaryTask task)
        {
            if (!StillCombatEffective(task, inCombat: false) || !TryGetTroopShipsInArea(p.Position, p.System.Radius, out Ship[] troopShips))
                return false;

            float troopStr  = troopShips.Sum(s => s.OurStrengthThatMayLandOn(p));
            float groundStr = p.GetGroundStrength(task.TargetEmpire) * p.InvasionResistance * Owner.DifficultyModifiers.EnemyTroopStrength;
            return troopStr > groundStr * AirDefense.LossFactor(p, Owner);
        }

        bool TryGetTroopShipsInArea(Vector2 center, float radius, out Ship[] troopShips)
        {
            troopShips = Ships.Filter(s => s.Position.InRadius(center, radius) && s.IsTroopShip);
            return troopShips.Length > 0;
        }

        bool TryGetNewTargetPlanet(MilitaryTask task, out Planet newTarget)
        {
            Planet currentTarget = task.TargetPlanet;
            newTarget            = null;
            if (task.WaveNeverLanded)
                task.PlanetsThatRepelledAWave.AddUniqueRef(currentTarget);

            if (currentTarget.Owner != null && Owner.IsAtWarWith(currentTarget.Owner) && !task.WaveNeverLanded)
            {
                newTarget = currentTarget; // Invasion or bombing was not effective, retry
                return true; 
            }

            var currentSystem    = currentTarget.System;
            newTarget            = task.Type == MilitaryTask.TaskType.ReclaimPlanet
                ? currentSystem.PlanetList.Find(p => !task.RepelledAWave(p) && Owner.IsAtWarWith(p.Owner))
                : Owner.SafestToInvade(currentSystem.PlanetList, p => !task.RepelledAWave(p) && Owner.IsAtWarWith(p.Owner) && !Owner.LeavesToBombers(p));

            if (newTarget != null)
                return true;

            if (task.Type == MilitaryTask.TaskType.ReclaimPlanet)
                return false; // No targets found in system for reclaim fleets

            newTarget =  task.Type == MilitaryTask.TaskType.StrikeForce 
                ? TryGetNewTargetPlanetStrike(currentSystem, task.TargetEmpire, task) 
                : TryGetNewTargetPlanetInvasion(currentSystem, task);

            return newTarget != null;
        }

        Planet TryGetNewTargetPlanetInvasion(SolarSystem system, MilitaryTask task)
        {
            var potentialSystems = system.FiveClosestSystems.Filter(s => s.PlanetList.Any(p => !task.RepelledAWave(p) && p.Owner?.IsAtWarWith(Owner) == true
                                                                                             && !Owner.LeavesToBombers(p))
                                                                         && !Owner.RemnantsRaid(s));
            if (potentialSystems.Length == 0)
                return null;

            SolarSystem potentialSystem = potentialSystems.FindMin(s => Owner.KnownEnemyStrengthIn(s));
            return Owner.SafestToInvade(potentialSystem.PlanetList, p => !task.RepelledAWave(p) && Owner.IsAtWarWith(p.Owner) && !Owner.LeavesToBombers(p));
        }

        Planet TryGetNewTargetPlanetStrike(SolarSystem system, Empire enemy, MilitaryTask task)
        {
            var planets = enemy?.GetPlanets() ?? new Array<Planet>();
            Planet closest = null;
            float closestDistance = float.MaxValue;
            for (int i = 0; i < planets.Count; ++i)
            {
                Planet p = planets[i];
                float distance = p.Position.Distance(system.Position);
                if (distance < closestDistance && !task.RepelledAWave(p) && !Owner.LeavesToBombers(p) && !Owner.RemnantsRaid(p.System))
                {
                    closest = p;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        void DoClaimDefense(MilitaryTask task)
        {
            bool inCombat = TaskStep >= 4;
            SolarSystem system = task.TargetPlanet.System;
            if (EndInvalidTask(task.TargetPlanet.Owner != null 
                               && !task.TargetPlanet.Owner.IsFaction 
                               && !task.TargetPlanet.Owner.data.IsRebelFaction
                               || !CanTakeThisFight(task.EnemyStrength, task, inCombat)
                               || OutmatchedIn(task, system, inCombat)
                               || TaskStep >= 4 && !Ships.Any(s => !s.IsTroopShip || s.AI.State == AIState.AssaultPlanet))) // troop ships alone do not take or hold a claim, unless they are landing
            {
                return;
            }

            task.AO = task.TargetPlanet.Position;
            if (TaskStep is 5 or 6 && !ClaimNeedsTroops(task.TargetPlanet) && Owner.AI.ThreatMatrix.FindHostileClusters(task.AO, task.AORadius).Length == 0)
            {
                TaskStep = 7; // going in to a system with no hostile left and no troops to land, the fleet orbits the planet now instead of holding position
                task.PeakFleetStrength = 0f;
            }

            switch (TaskStep)
            {
                case 0:
                    if (IsInSystem(task.TargetPlanet.System))
                    {
                        TaskStep = 4; // formed in the target system: straight to the planet, no gathering at the system's edge
                    }
                    else if (ShouldGatherAtRallyFirst(task))
                    {
                        FleetTaskGatherAtRally(task);
                        TaskStep = 1;
                    }
                    else
                    {
                        AddFleetProjectorGoal();
                        TaskStep = 2;
                    }

                    break;
                case 1:
                    if (!HasArrivedAtRallySafely()
                        || Ships.Any(s => s?.System == task.RallyPlanet.System && s?.InCombat == true))
                    {
                        break;
                    }

                    AddFleetProjectorGoal();
                    TaskStep = 2;
                    break;
                case 2:
                    if (FleetProjectorGoalIsStillBuildingConstructor(task.TargetPlanet.System))
                        break;

                    GatherAtAO(task, FleetTask.TargetPlanet.System.Radius);
                    TaskStep = 3;
                    break;
                case 3:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    TaskStep = 4;
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
                case 4:
                    CombatMoveToAO(task, FleetTask.TargetPlanet.GravityWellRadius * 1.5f);
                    InvadeTactics(Ships.Filter(s => s.IsTroopShip), InvasionTactics.Wait, FinalPosition, MoveOrder.Regular); // troop ships hold back until the fight is won
                    TaskStep = 5;
                    break;
                case 5:
                    Ship[] goingIn = Ships.Filter(s => !s.IsTroopShip && !s.EnginesKnockedOut); // a stranded ship does not hold up the rest
                    if (goingIn.Length > 0 && !ArrivedAtCombatRally(FinalPosition, ships: goingIn))
                        break;

                    TaskStep = 6;
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
                case 6:
                    if (!AttackEnemyStrengthClumpsInAO(task, FreeShipsGoingIn())
                        && Owner.AI.ThreatMatrix.FindHostileClustersByDist(task.AO, task.AORadius).Length == 0) // with no ship free to send, it waits while hostiles remain
                    {
                        TaskStep = 7;
                        task.PeakFleetStrength = 0f; // the fight won, a later one is counted on its own
                    }
                    break;
                case 7:
                    if (DoOrbitTaskArea(task, excludeInvade: true))
                        WaitingTroopShipsToOrbit(task);
                    else
                        AttackEnemyStrengthClumpsInAO(task, FreeShipsGoingIn());

                    if (ClaimNeedsTroops(task.TargetPlanet))
                        OrderShipsToInvade(Ships, task, false);
                    TaskStep = task.TargetPlanet != null ? 8 : 9; // if we need to capture the planet, go to 8.

                    break;
                case 8:
                    if (StillInvasionEffective(task) && task.TargetPlanet.Owner != null && task.TargetPlanet.Owner != Owner)
                    {
                        OrderShipsToInvade(Ships, task, false);
                        break;
                    }

                    TaskStep = 9;
                    break;
                case 9: // waiting for colonization goal to issue orders to this fleet
                    if (DoOrbitTaskArea(task, excludeInvade: true))
                        WaitingTroopShipsToOrbit(task);
                    else
                        AttackEnemyStrengthClumpsInAO(task, FreeShipsGoingIn());

                    break;
            }
        }

        // troops land only on a planet with an owner or with troops we are at war with; a colony ship takes over a free one as it is
        bool ClaimNeedsTroops(Planet target) => target.Owner != null || target.TroopsHereAreEnemies(Owner);

        // the hostiles known in the system now, each empire by its own multiplier, are more than the fleet can stay in a fight against
        bool OutmatchedIn(MilitaryTask task, SolarSystem system, bool inCombat)
        {
            float strength = FightStrength(task, inCombat);
            float hostiles = Owner.Threats.GetWeightedHostileStrengthAt(system.Position, system.Radius);
            if (CanTakeWeightedFight(Owner, strength, hostiles * StayInFightEnemyShare))
                return false;

            if (LostItsFight(task, inCombat, strength)) // the lost fight counts against the strongest empire there
                Owner.IncreaseFleetStrEmpireMultiplier(Owner.Threats.GetStrongestHostileAt(system));
            return true;
        }

        // a fleet that gives up its task's fight has lost it once its strength is below this share of the most it had in that fight
        const float LostFightStrengthShare = 0.75f;

        // the fleet's strength, kept on its task as the most it has had in the task's fight while it fights; a new target planet, however the task got it, is a new fight
        float FightStrength(MilitaryTask task, bool inCombat)
        {
            float strength = GetStrength();
            if (inCombat)
            {
                if (task.PeakFleetPlanet != task.TargetPlanet)
                {
                    task.PeakFleetPlanet = task.TargetPlanet;
                    task.PeakFleetStrength = 0f;
                }
                task.PeakFleetStrength = task.PeakFleetStrength.LowerBound(strength);
            }
            return strength;
        }

        // a fleet that only found the odds against it did not lose the fight; one that lost more than a quarter of its strength in it did
        static bool LostItsFight(MilitaryTask task, bool inCombat, float strength)
            => inCombat && strength < task.PeakFleetStrength * LostFightStrengthShare;

        // the ships that went in and can be sent at the enemy, carriers and bombers among them; troop ships, stranded ships and ships under a priority order are not
        Ship[] FreeShipsGoingIn() => Ships.Filter(s => !s.IsTroopShip && !s.EnginesKnockedOut && !s.AI.HasPriorityOrder);

        // the troop ships that waited join the fleet in orbit once the area is clear and a ship that went in is there
        void WaitingTroopShipsToOrbit(MilitaryTask task)
        {
            if (!Ships.Any(s => !s.IsTroopShip && !s.Resupplying && s.Position.InRadius(task.AO, task.AORadius)))
                return;

            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                if (ship.IsTroopShip && ship.CanTakeFleetOrders && ship.AI.State is AIState.HoldPosition or AIState.AwaitingOrders)
                    ship.OrderToOrbit(task.TargetPlanet, clearOrders: true, MoveOrder.Aggressive);
            }
        }

        void DoRemnantEngagement(MilitaryTask task)
        {
            Planet target = FleetTask.TargetPlanet;
            switch (TaskStep)
            {
                case 1:
                    if (FleetInAreaInCombat(AveragePos, 50000) == CombatStatus.InCombat)
                        break;

                    FleetMoveToPosition(target.System.Position, target.System.Radius*2, MoveOrder.Regular);
                    if (TryCalcEtaToPlanet(task, out float eta))
                        Owner.Remnants.InitTargetEmpireDefenseActions(target, eta, GetStrength());

                    TaskStep = 2;
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    TaskStep = 3;
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
                case 3:
                    FleetMoveToPosition(task.AO, target.GravityWellRadius * 1.5f, MoveOrder.Regular);
                    TaskStep = 4;
                    break;
                case 4:
                    if (!ArrivedAtCombatRally(FinalPosition))
                    {
                        StartBombing(target);
                        break;
                    }

                    TaskStep = 5;
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
                case 5:
                    if (FleetInAreaInCombat(task.AO, task.AORadius) == CombatStatus.InCombat)
                    {
                        StartBombing(target);
                        AttackEnemyStrengthClumpsInAO(task);
                        if (target.Owner == null)
                            TaskStep = 7;

                        break;
                    }

                    OrderFleetOrbit(target, clearOrders:true);
                    TaskStep = 6;
                    break;
                case 6:
                    if (StartBombing(FleetTask.TargetPlanet))
                        break;

                    TaskStep = 7;
                    break;
                case 7:
                    OrderFleetOrbit(target, clearOrders:true);
                    break; // Change in task step is done from Remnant goals
                case 8: // Go back to portal, this step is set from the Remnant goal
                    ClearOrders();
                    task.SetTargetPlanet(null);
                    AutoArrange();
                    GatherAtAO(task, 500);
                    TaskStep = 9;  // Tasks steps below 9 are a signal that the remnant fleet still on target (GetRemnantEngagementsGoalsFor)
                    break;
                case 9:
                    // Find other targets automatically for this fleet since Remnant were defeated.
                    if (Owner.Remnants.NoPortals)
                    {
                        // Fight till death
                        Name = $"Ancient Extermination Fleet";
                        task.SetTargetPlanet(Owner.Remnants.GetTargetPlanetForFleetTaskWhenNoPortals(AveragePos));
                        task.ChangeAO(task.TargetPlanet.Position);
                        TaskStep = 1;
                    }

                    if (ArrivedAtCombatRally(FinalPosition, radiusMultiplier: 10))
                        TaskStep = 10;

                    break;
                case 10: // Goal will wait for fleet to be in this task to disband it.
                    if (Owner.Remnants.NoPortals)
                        TaskStep = 9;

                    break;
            }
        }

        void DoRemnantHelp(MilitaryTask task)
        {
            Planet target = FleetTask.TargetPlanet;
            switch (TaskStep)
            {
                case 1:
                    if (FleetInAreaInCombat(AveragePos, 50000) == CombatStatus.InCombat)
                        break;

                    GatherAtAO(task, target.System.Radius * 1.25f);
                    TaskStep = 2;
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    TaskStep = 3;
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
                case 3: // Goal should now do Loyalty change
                    if (Owner.Remnants.NoPortals)
                        TaskStep = 9;

                    break;
                case 8: // Go back to portal, this step is set from the Remnant goal
                    ClearOrders();
                    task.SetTargetPlanet(null);
                    AutoArrange();
                    GatherAtAO(task, 500);
                    TaskStep = 9;  // Tasks steps below 9 are a signal that the remnant fleet still on target (GetRemnantEngagementsGoalsFor)
                    break;
                case 9:
                    // Find other targets automatically for this fleet since Remnant were defeated.
                    // Fight till death
                    if (Owner.Remnants.NoPortals)
                    {
                        Name = $"Ancient Extermination Fleet";
                        task.SetTargetPlanet(Owner.Remnants.GetTargetPlanetForFleetTaskWhenNoPortals(AveragePos));
                        task.ChangeAO(task.TargetPlanet.Position);
                        TaskStep = 1;
                    }

                    if (ArrivedAtCombatRally(FinalPosition, radiusMultiplier: 10))
                        TaskStep = 10;

                    break;
                case 10: // Goal will wait for fleet to be in this task to disband it.
                    if (Owner.Remnants.NoPortals)
                        TaskStep = 9;

                    break;
            }
        }

        void DoPatrol(MilitaryTask task)
        {
            if (!HasPatrolPlan)
            {
                EndPatrolFleetTask();
                return;
            }

            switch (TaskStep)
            {
                case 1:
                    FinalPosition = task.AO;
                    FleetMoveToPosition(task.AO, 0, MoveOrder.Aggressive);
                    TaskStep = 2;
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(task.AO, 4))
                        break;

                    CancelFleetMoveInArea(FinalPosition, task.AORadius*2);
                    if (HasPatrolPlan)
                    {
                        Patrol.ChangeToNextWaypoint();
                        task.ChangeAO(Patrol.CurrentWaypoint);
                    }
                    TaskStep = 1;
                    break;
            }
        }

        void DoRemnantPortalDefense(MilitaryTask task)
        {
            if (RetaskFleetIfNoPortals())
                return;

            switch (TaskStep)
            {
                case 1:
                    if (task.TargetShip?.Active == true)
                        FleetMoveToPosition(task.TargetShip.Position, 20_000, MoveOrder.Aggressive);
                    else 
                        CombatMoveToAO(task, 10_000);

                    TaskStep = 2;
                    break;
                case 2:
                    if (task.TargetShip == null || task.TargetShip.Active || AveragePos.Distance(task.TargetShip.Position) < 50_000)
                    {
                        if (AttackEnemyStrengthClumpsInAO(task))
                            break;
                        else
                            TaskStep = 3;
                    }
                    break;
                case 3:// Waiting for AO change from RemnandDefendPortal Goal
                    break;
                case 4:
                    CombatMoveToAO(task, 10_000);
                    TaskStep = 5;
                    break;
                case 5:
                    if (ArrivedAtCombatRally(FinalPosition))
                        TaskStep = 6;

                    break;
                case 6:
                    Owner.Remnants.DisbandDefenseFleet(this);
                    FleetTask.EndTask();
                    break;
            }

            bool RetaskFleetIfNoPortals()
            {
                if (Owner.Remnants.NoPortals)
                {
                    Name = $"Ancient Extermination Fleet";
                    task.SetTargetPlanet(Owner.Remnants.GetTargetPlanetForFleetTaskWhenNoPortals(AveragePos));
                    task.ChangeAO(task.TargetPlanet.Position);
                    CreateRemnantEngagementFromPortalDefenseFleet(this, task, Owner);
                    return true;
                }

                return false;
            }
        }

        public bool IsInSystem(SolarSystem system) => AveragePosition().InRadius(system.Position, system.Radius);

        bool TryCalcEtaToPlanet(MilitaryTask task, out float starDateEta)
        {
            starDateEta = 0;
            if (task.TargetPlanet == null)
                return false;

            if (AveragePosition().InRadius(task.TargetPlanet.System.Position, task.TargetPlanet.System.Radius))
            {
                starDateEta = Owner.Universe.StarDate;
                return true; // already in the system: the AI might retaliate and the player is warned
            }

            float distanceToPlanet = AveragePosition().Distance(task.TargetPlanet.Position);
            float slowestWarpSpeed = Ships.Min(s => s.MaxFTLSpeed).LowerBound(1000);
            float secondsToTarget = distanceToPlanet / slowestWarpSpeed;
            float turnsToTarget = secondsToTarget / Owner.Universe.P.TurnTimer;
            starDateEta = (Owner.Universe.StarDate + turnsToTarget / 10).RoundToFractionOf10();

            return starDateEta.Greater(0);
        }

        void DoPreColonizationGuard(MilitaryTask task)
        {
            if (EndInvalidTask(task.TargetPlanet.Owner != null
                || Owner.KnownEnemyStrengthIn(task.TargetPlanet.System) * StayInFightEnemyShare
                    > task.MinimumTaskForceStrength / Owner.GetFleetStrEmpireMultiplier(task.TargetEmpire)))
                return;

            switch (TaskStep)
            {
                case 1:
                    GatherAtAO(task, 500);
                    TaskStep = 2;
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(task.AO, radiusMultiplier: 10))
                        break;

                    TaskStep = 3;
                    break;
            }

            OrderFleetOrbit(task.TargetPlanet, clearOrders:true);
        }

        void DoDefendVsRemnant(MilitaryTask task)
        {
            // Should we abort the fight against remnants taskforce?
            if (EndInvalidTask(!CanTakeThisFight(task.EnemyStrength, task, inCombat: TaskStep >= 2)))
                return;
            
            switch (TaskStep)
            {
                case 0:
                    GatherAtAO(task, 3000);
                    TaskStep = 1;
                    break;
                case 1:
                    if (!ArrivedAtCombatRally(task.AO, radiusMultiplier: 0.5f))
                        break;

                    TaskStep = 2; // Defend till death (or until the DefenseVsRemnant goal redirects or cancels us)!
                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    break;
            }
        }

        void DoAssaultPirateBase(MilitaryTask task)
        {
            if (EndInvalidTask(!CanTakeThisFight(task.EnemyStrength, task, inCombat: TaskStep >= 3)))
                return;

            if (EndInvalidTask(task.TargetShip == null || !task.TargetShip.Active)) // Pirate base is dead
                return;

            switch (TaskStep)
            {
                case 0:
                    FleetTaskGatherAtRally(task);
                    TaskStep = 1;
                    break;
                case 1:
                    if (!HasArrivedAtRallySafely(checkRadiusMultiplier: 5)
                        || Ships.Any(s => s?.System == task.RallyPlanet.System && s?.InCombat == true))
                    {
                        break;
                    }

                    FinalPosition = task.AO.OffsetTowards(task.AO, 200000);
                    FleetMoveToPosition(FinalPosition, 0, MoveOrder.Regular);
                    TaskStep = 2;
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    FinalPosition = task.AO;
                    FleetMoveToPosition(FinalPosition, 0, MoveOrder.Aggressive);
                    TaskStep = 3;
                    break;
                case 3:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    CancelFleetMoveInArea(task.AO, task.AORadius * 2);
                    TaskStep = 4;
                    break;
                case 4:
                    if (!AttackEnemyStrengthClumpsInAO(task))
                        TaskStep = 5;

                    break;
                case 5:
                    ClearOrders();
                    FleetTask?.EndTask();
                    break;
            }
        }

        void DoGlassPlanet(MilitaryTask task)
        {
            if (task.TargetPlanet.Owner == null)
            {
                task.IncreaseColonyLostValueByBombing();
                TaskStep = 6;
            }
            else if (!Owner.IsEmpireAttackable(task.TargetPlanet.Owner))
            {
                TaskStep = 6;
            }
            else
            {
                task.TargetEmpire = task.TargetPlanet.Owner;
            }

            task.AO = task.TargetPlanet.Position;
            switch (TaskStep)
            {
                case 0:
                    if (ShouldGatherAtRallyFirst(task))
                    {
                        FleetTaskGatherAtRally(task);
                        TaskStep = 1;
                    }
                    else
                    {
                        AddFleetProjectorGoal();
                        TaskStep = 2;
                    }

                    break;
                case 1:
                    MoveStatus moveStatus = FleetMoveStatus(task.RallyPlanet.System.Radius);
                    if (moveStatus.IsSet(MoveStatus.MajorityAssembled) && !task.RallyPlanet.System.DangerousForcesPresent(Owner))
                    {
                        AddFleetProjectorGoal();
                        TaskStep = 2;
                    }

                    break;
                case 2:
                    if (FleetProjectorGoalIsStillBuildingConstructor(task.TargetPlanet.System))
                        break;

                    GatherAtAO(task, 400000);
                    TaskStep = 3;
                    break;
                case 3:
                    if (!ArrivedAtCombatRally(FinalPosition))
                        break;

                    TaskStep = 4;
                    break;
                case 4:
                    if (!task.WentIn && HoldsForThirdParty(task))
                        return;

                    EngageCombatToPlanet(task.TargetPlanet.Position, MoveOrder.Aggressive);
                    StartBombing(task.TargetPlanet);
                    task.WentIn = true;
                    TaskStep = 5;
                    break;
                case 5:
                    if (ShipsOffMission(task))
                        TaskStep = 4;
                    StartBombing(task.TargetPlanet);
                    break;
                case 6:
                    Owner.DecreaseFleetStrEmpireMultiplier(task.TargetEmpire);
                    if (TryGetNewTargetPlanet(task, out Planet newTarget))
                    {
                        FinalPosition = task.TargetPlanet.Position;
                        task.AO       = task.TargetPlanet.Position;
                        bool inSystem = AveragePos.InRadius(newTarget.System.Position, newTarget.System.Radius);
                        if (inSystem)
                        {
                            TaskStep = 3;
                            GatherAtAO(task, distanceFromAO: 30000);
                        }
                        else
                        {
                            AddFleetProjectorGoal();
                            TaskStep = 2;
                        }

                        task.SetTargetPlanet(newTarget);
                        task.AO = newTarget.Position;
                    }
                    else
                    {
                        CreatePostInvasionFromCurrentTask(this, task, Owner, "Post Invasion Defense");
                    }

                    return;
            }

            bool remnantsTargeting = CommandShip?.System == task.TargetPlanet.System && RemnantsTargetingSystemOf(task);

            if (EndInvalidTask(task.TargetPlanet.Owner == null || remnantsTargeting
                               || !ThirdPartyAhead(task) && !StillCombatEffective(task, inCombat: TaskStep >= 3)))
                return;

            bool bombOk = Ships.Select(s => s.Bomb60SecStatus()).Any(bt => bt != Status.NotApplicable && bt != Status.Critical);
            if (!bombOk)
                EndInvalidTask(true);
        }

        void DoClearAreaOfEnemies(MilitaryTask task)
        {
            if (task.TargetEmpire == null && FleetTask.TargetSystem != null)
                task.TargetEmpire = Owner.AI.ThreatMatrix.GetStrongestHostileAt(FleetTask.TargetSystem);

            float enemyStrength = Owner.AI.ThreatMatrix.GetWeightedHostileStrengthAt(task.AO, task.AORadius);
            bool threatIncoming = Owner.IsSystemUnderThreatForUs(FleetTask.TargetSystem)
                || Owner.IsSystemUnderThreatForAllies(FleetTask.TargetSystem);

            // the fleet gives up a fight it cannot take
            if (EndInvalidTask(!CanTakeWeightedFight(enemyStrength * ClearAreaEnemyShare, task, inCombat: TaskStep >= 2)))
                return;

            float aoRadius = task.TargetSystem?.Radius * 2 ?? task.RallyPlanet.System.Radius * 2;

            switch (TaskStep)
            {
                // Find a rally planet closest to fleel average pos and move there first
                case 0:
                    if (AveragePos.InRadius(task.TargetSystem?.Position ?? task.AO, Owner.GetProjectorRadius()))
                    {
                        GatherAtAO(task, distanceFromAO: 30000);
                        TaskStep = 2;
                    }
                    else if (ShouldGatherAtRallyFirst(task))
                    {
                        FleetTaskGatherAtRally(task);
                        TaskStep = 1;
                    }
                    else
                    {
                        GatherAtAO(task, distanceFromAO: aoRadius);
                        TaskStep = 2;
                    }
                    break;
                case 1:
                    MoveStatus moveStatus = FleetMoveStatus(task.RallyPlanet.System.Radius);
                    if (moveStatus.IsSet(MoveStatus.MajorityAssembled) && !task.RallyPlanet.System.DangerousForcesPresent(Owner))
                    {
                        GatherAtAO(task, distanceFromAO: aoRadius);
                        TaskStep = 2;
                    }
                    break;
                case 2:
                    if (!ArrivedAtCombatRally(FinalPosition))
                    {
                        ClearPriorityOrderForShipsInAO(Ships, task.AO, aoRadius);
                        break;
                    }

                    TaskStep = 3;
                    break;
                case 3:
                    ClearPriorityOrderForShipsInAO(Ships, task.AO, aoRadius);
                    if (AttackEnemyStrengthClumpsInAO(task, Ships))
                        break;

                    TaskStep = 4;
                    task.PeakFleetStrength = 0f; // the fight won, a later one is counted on its own
                    break;
                case 4:
                    if (task.TargetPlanet == null)
                        task.SetTargetPlanet(task.TargetSystem.PlanetList.FindMax(p => p.ColonyBaseValue(Owner) + p.ColonyPotentialValue(Owner)));

                    if (task.TargetPlanet != null)
                        DoOrbitTaskArea(task);
                    else
                        DoCombatMoveToTaskArea(task, true);

                    if (threatIncoming)
                    {
                        if (enemyStrength < 1)
                        {
                            TaskStep = 6; // search and destroy the threat, which is parked somewhere, doing nothing
                            task.PeakFleetStrength = 0f; // the fight here won, the hunt is a fight of its own
                        }
                    }
                    else if (enemyStrength < 1) // No threats and no enemies
                    {
                        TaskStep = 5;
                        task.PeakFleetStrength = 0f; // the fight won, a later one is counted on its own
                    }
                    else
                    {
                        TaskStep = 3; // Attack in system again
                    }
                    break;
                case 5:
                    SolarSystem  system = task.TargetSystem;
                    if (!system.PlanetList.Any(p => p.Owner != null && Owner.IsAtWarWith(p.Owner)))
                    {
                        Ship enemyStation = system.ShipList.Find(s => (s.IsResearchStation || s.IsMiningStation) && s.Loyalty.IsAtWarWith(Owner));
                        if (enemyStation != null && enemyStation.Active)
                        {
                            task.AO = enemyStation.Position;
                            GatherAtAO(task, distanceFromAO: 20000);
                            TaskStep = 2;
                        }
                        else
                        {
                            EndInvalidTask(true);
                        }
                    }
                    else
                    {
                        Planet newTarget = system.PlanetList.FindMaxFiltered(p => p.Owner != null
                                                                                  && Owner.IsAtWarWith(p.Owner), p => p.ColonyPotentialValue(Owner));

                        if (task.GetMoreTroops(newTarget, out Array<Ship> troopShips))
                        {
                            task.SetTargetPlanet(newTarget);
                            task.AO = task.TargetPlanet.Position;
                            AddShips(troopShips);
                            AutoArrange();
                            CreateReclaimFromCurrentTask(this, task, Owner);
                            AddFleetProjectorGoal();
                            GatherAtAO(task, distanceFromAO: 20000);
                            TaskStep = 4; // This sets the step for the reclaim fleet (assault planet).
                        }
                        else
                        {
                            EndInvalidTask(true);
                        }
                    }

                    break;
                case 6:
                    var threat = Owner.SystemsWithThreat.Find(t => !t.ThreatTimedOut && t.TargetSystem == FleetTask.TargetSystem);
                    if (threat?.NearestFleet == null)
                    {
                        TaskStep = 5;
                        break;
                    }

                    Vector2 enemyFleetPos = threat.NearestFleet.FinalPosition;
                    task.AO = enemyFleetPos;
                    GatherAtAO(task, distanceFromAO: 20000);
                    TaskStep = 2;
                    break;
            }
        }

        /// Ends the patrol fleet task, clearing the FleetTask reference for player fleets.
        void EndPatrolFleetTask()
        {
            if (Owner.isPlayer)
                FleetTask = null;
            else
                FleetTask?.EndTask();
        }

        bool EndInvalidTask(bool condition)
        {
            if (!condition)
                return false;

            FleetTask?.EndTask();
            FleetTask = null;
            TaskStep  = 0;
            return true;
        }

        void OrderFleetOrbit(Planet planet, bool clearOrders)
        {
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                ship.OrderToOrbit(planet, clearOrders);
                ship.AI.SetPriorityOrder(false);
            }
        }

        void AddFleetProjectorGoal()
        {
            Planet targetPlanet = FleetTask?.TargetPlanet;
            if (targetPlanet != null && !targetPlanet.System.HasPlanetsOwnedBy(Owner))
                Owner.AI.AddGoalAndEvaluate(new DeployFleetProjector(this, FleetTask.TargetPlanet, Owner));
        }

        bool FleetProjectorGoalIsStillBuildingConstructor(SolarSystem targetSystem)
        {
            if (targetSystem.IsExclusivelyOwnedBy(Owner))
                return false; // no need for projector goal

            var deployGoal = Owner.AI.FindGoal(g => g.Type == GoalType.DeployFleetProjector
                                                    && g is FleetGoal fg && fg.Fleet == this);

            return deployGoal != null && deployGoal.FinishedShip == null;
        }

        /// @return true if order successful. Fails when enemies near.
        bool DoOrbitTaskArea(MilitaryTask task, bool excludeInvade = false)
        {
            TaskCombatStatus = FleetInAreaInCombat(task.AO, task.AORadius);

            if (TaskCombatStatus < CombatStatus.ClearSpace)
                return false;

            DoOrbitAreaRestricted(task.TargetPlanet, task.AO, task.AORadius, excludeInvade);
            return true;
        }

        bool DoCombatMoveToTaskArea(MilitaryTask task, bool excludeInvade = false)
        {
            TaskCombatStatus = FleetInAreaInCombat(task.AO, task.AORadius);

            if (TaskCombatStatus < CombatStatus.ClearSpace)
                return false;

            if (ArrivedAtCombatRally(task.AO))
                return true;
            CombatMoveToAO(task, 0);

            return false;
        }

        void CancelFleetMoveInArea(Vector2 pos, float radius)
        {
            foreach (Ship ship in Ships)
            {
                if (ship.CanTakeFleetOrders && !ship.Position.OutsideRadius(pos, radius) &&
                    ship.AI.State == AIState.FormationMoveTo)
                {
                    ship.AI.ChangeAIState(AIState.AwaitingOrders);
                    ship.AI.ClearPriorityOrderAndTarget();
                }
            }
        }

        public void ClearOrders()
        {
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                // back to the stance chosen for its slot, else its design's
                ship.AI.CombatState = ship.AI.FleetNode is { StanceChosen: true } slot && slot.Ship == ship ? slot.CombatState : ship.ShipData.DefaultCombatState;
                ship.AI.ClearOrders();
            }
        }

        void FleetTaskGatherAtRally(MilitaryTask task)
        {
            Planet planet       = task.RallyPlanet;
            Vector2 movePoint   = planet.Position;
            Vector2 finalFacing = movePoint.DirectionToTarget(task.AO);
            MoveTo(movePoint, finalFacing);
        }

        bool HasArrivedAtRallySafely(float checkRadiusMultiplier = 2)
        {
            float fleetRadius = GetRelativeSize().Length() * checkRadiusMultiplier;
            MoveStatus status = FleetMoveStatus(fleetRadius);

            // if the command ship is stuck, unstuck it. Since the fleet average position is the command ship's position
            if (CommandShip != null 
                && !CommandShip.Position.InRadius(FinalPosition, fleetRadius) 
                && CommandShip.AI.State is AIState.AwaitingOrders or AIState.HoldPosition)
            {
                MoveOrder order = CommandShip.IsInhibitedByUnfriendlyGravityWell ? MoveOrder.Aggressive : MoveOrder.Regular;
                CommandShip.AI.OrderMoveTo(FinalPosition, FinalDirection, order);
            }

            if (status.IsSet(MoveStatus.MajorityAssembled))
                return true;

            if (!status.IsSet(MoveStatus.Assembled))
                return false;

            if (EndInvalidTask(status.IsSet(MoveStatus.AssembledInCombat)))
                return false;

            return !status.IsSet(MoveStatus.Dispersed);
        }

        // Note - distance from AO is important to IncomingThreatDetector 
        // Fleet final position is checked against the system radius * 2~
        // Beyond that, the threat wont be registered.
        void GatherAtAO(MilitaryTask task, float distanceFromAO)
        {
            FleetMoveToPosition(task.AO, distanceFromAO, MoveOrder.Regular);
        }

        void CombatMoveToAO(MilitaryTask task, float distanceFromAO)
        {
            FleetMoveToPosition(task.AO, distanceFromAO, MoveOrder.Aggressive);
        }

        void FleetMoveToPosition(Vector2 position, float offsetToAO, MoveOrder order)
        {
            Vector2 averagePos = AveragePosition();
            Vector2 finalPos = position.OffsetTowards(averagePos, offsetToAO);
            Vector2 finalDir = averagePos.DirectionToTarget(position);
            MoveTo(finalPos, finalDir, order);
        }

        bool ArrivedAtCombatRally(Vector2 position, float radiusMultiplier = 2f, IReadOnlyList<Ship> ships = null)
        {
            ships ??= Ships;
            float radius = GetRelativeSize().Length() * radiusMultiplier;
            radius = Math.Max(1000, radius);
            MoveStatus status = FleetMoveStatus(radius, position, ships);

            if (status.IsSet(MoveStatus.AssembledInCombat))
                ClearPriorityOrderForShipsInAO(Ships, position, radius);
            
            if (status.IsSet(MoveStatus.Assembled))
            {
                float fleetRadius = radius * 0.5f;
                float size = 1;
                if (radius < fleetRadius)
                    size = radius / fleetRadius;
                
                for (int i = 0; i < ships.Count; i++)
                {
                    var ship = ships[i];
                    if (!ship.IsSpoolingOrInWarp
                        && !ship.InCombat
                        && (ship.AI.State == AIState.AwaitingOrders || ship.AI.State == AIState.HoldPosition && HasPatrolPlan)
                        && !ship.InRadius(position, radius))
                    {
                        Vector2 movePos = position + ship.AI.FleetNode.RelativeFleetOffset / size;
                        ship.AI.OrderMoveTo(movePos, position.DirectionToTarget(FleetTask.AO), AIState.AwaitingOrders, MoveOrder.Aggressive);
                    }
                }
            }

            return status.IsSet(MoveStatus.MajorityAssembled);
        }

        Ship[] AvailableShips => AllButRearShips.Filter(ship => !ship.AI.HasPriorityOrder);

        static bool CanBeSentAtGroup(Ship ship)
        {
            return !ship.AI.HasPriorityOrder
                && !ship.InCombat
                && ship.AI.State != AIState.AssaultPlanet
                && ship.AI.State != AIState.Bombard;
        }

        bool AttackEnemyStrengthClumpsInAO(MilitaryTask task)
        {
            return AttackEnemyStrengthClumpsInAO(task, AvailableShips);
        }

        bool AttackEnemyStrengthClumpsInAO(MilitaryTask task, IReadOnlyList<Ship> ships)
        {
            if (ships.Count == 0 && FlankPlans.IsEmpty)
                return false;

            ThreatCluster[] clusters = Owner.AI.ThreatMatrix.FindHostileClustersByDist(task.AO, task.AORadius);
            if (clusters.Length == 0)
            {
                DropFlankPlans();
                return false;
            }

            PruneFlankPlans(task, clusters);
            if (ships.Count == 0)
                return false;

            // from Hard the AI races and the Remnants split; at Insane the strongest group comes first, with half again its strength
            GameDifficulty difficulty = Owner.Universe.P.Difficulty;
            bool canSplit = difficulty > GameDifficulty.Normal && Flanks(Owner);
            bool concentrate = canSplit && difficulty == GameDifficulty.Insane;
            if (concentrate)
                StrongestGroupFirst(clusters);

            float freeStr = 0f;
            if (canSplit)
                for (int i = 0; i < ships.Count; i++)
                    if (CanBeSentAtGroup(ships[i]))
                        freeStr += ships[i].GetStrength();

            int clusterIndex = 0;
            float attackStr = 0;
            ThreatCluster currentCluster = clusters[0];
            float clusterStr = GroupStrength(currentCluster);
            float wantedStr = concentrate ? clusterStr * SplitAtStrength : clusterStr;
            var sent = new Array<Ship>();
            // a batch of one comes in head-on
            bool Splits() => canSplit && sent.Count > 1 && freeStr >= clusterStr * SplitAtStrength;
            int shipIndex = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                shipIndex = i;
                Ship ship = ships[i];
                if (!CanBeSentAtGroup(ship))
                    continue;

                sent.Add(ship);
                attackStr += ship.GetStrength();
                if (attackStr >= wantedStr)
                {
                    SendAtGroup(sent, currentCluster, Splits());
                    freeStr -= attackStr;
                    sent.Clear();
                    if (++clusterIndex < clusters.Length)
                    {
                        currentCluster = clusters[clusterIndex];
                        clusterStr = GroupStrength(currentCluster);
                        wantedStr = clusterStr;
                        attackStr = 0;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            if (sent.Count > 0)
                SendAtGroup(sent, currentCluster, Splits());

            // if some ships remaining, let them escort the rear ships (which are usually troop ships); only free ships, never the rear ships, take left-over orders, and drop any round they were to fly
            for (int i = shipIndex + 1, j = 0; i < ships.Count && j < RearShips.Count; i++)
            {
                Ship ship = ships[i];
                shipIndex = i;
                if (CanBeSentAtGroup(ship) && !RearShips.ContainsRef(ship))
                {
                    ship.AI.FleetRound = null;
                    ship.DoEscort(RearShips[j++]);
                }
            }

            // remaining free ships move to the area
            for (int i = shipIndex+1; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (CanBeSentAtGroup(ship) && !RearShips.ContainsRef(ship))
                {
                    ship.AI.FleetRound = null;
                    ship.AI.OrderMoveTo(task.AO, FinalPosition.DirectionToTarget(task.AO));
                }
            }

            return true;
        }

        bool ShipsOffMission(MilitaryTask task)
        {
            return AllButRearShips.Any(ship => ship.CanTakeFleetOrders &&
                                               !ship.AI.HasPriorityOrder &&
                                               !ship.InCombat &&
                                               ship.Position.OutsideRadius(task.AO, task.AORadius * 1.5f));
        }

        void SetOrdersRadius(Array<Ship> ships, float ordersRadius)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                ship.AI.FleetNode.OrdersRadius = ordersRadius;
            }
        }

        bool ReadyToInvade(MilitaryTask task)
        {
            float invasionSafeZone = (task.TargetPlanet.GravityWellRadius);
            return Ships.Any(ship => ship.Position.InRadius(task.TargetPlanet.Position, invasionSafeZone));
        }

        bool TroopsHoldBack(MilitaryTask task, bool bombing)
            => bombing && BombersStillLead(task) || PlanetDefensesStand(task.TargetPlanet);

        const float BombingLeadTurns = 5;

        bool BombersStillLead(MilitaryTask task)
        {
            float starDate = Owner.Universe.StarDate;
            if (task.TroopsFollowBombersAt == 0)
                task.TroopsFollowBombersAt = starDate + BombingLeadTurns * 0.1f;
            return starDate + 0.05f < task.TroopsFollowBombersAt;
        }

        bool PlanetDefensesStand(Planet target)
        {
            for (int i = 0; i < target.OrbitalStations.Count; ++i)
                if (IsLiveDefender(target.OrbitalStations[i], target))
                    return true;

            var ships = target.System.ShipList;
            for (int i = 0; i < ships.Count; ++i)
                if (ships[i]?.HomePlanet == target && IsLiveDefender(ships[i], target))
                    return true;

            return false;
        }

        bool IsLiveDefender(Ship ship, Planet target)
            => ship is { Active: true, Dying: false } && ship.Loyalty == target.Owner && Owner.IsEmpireAttackable(ship.Loyalty);

        /// <summary>
        /// Status of planetary assault.
        /// <para>NotApplicable if waiting for invasion to start</para>
        /// Good if invasion inProgress.
        /// <para></para>
        /// Critical if invasion should fail
        /// </summary>
        Status StatusOfPlanetAssault(MilitaryTask task)
        {
            bool bombing = task.Type != MilitaryTask.TaskType.Exploration && StartBombing(task.TargetPlanet); // bombs could wreck the event an exploration force came for
            bool readyToInvade = ReadyToInvade(task);

            if (readyToInvade)
            {
                if (TroopsHoldBack(task, bombing))
                    return Status.Good;

                bool invading = OrderShipsToInvade(RearShips, task, bombing);

                if (bombing || invading)
                    return Status.Good;
                return Status.Critical;
            }
            return Status.NotApplicable;
        }

        void DebugInfo(MilitaryTask task, string text)
            => Owner.Universe?.DebugWin?.DebugLogText($"{task.Type}: ({Owner.Name}) Planet: {task.TargetPlanet?.Name ?? "None"} {text}", DebugModes.Normal);

        public const float AssaultEnemyScanRadius = 100_000;

        // the enemy strength already carries each empire's own fleet strength multiplier
        public static bool CanTakeWeightedFight(Empire owner, float ourStrength, float weightedEnemyStrength)
            => weightedEnemyStrength < ourStrength * owner.PersonalityModifiers.CanWeTakeThisFightMultiplier;

        // the share of the enemy strength a fleet weighs in its fights once formed; forming a force, idle fleets and fleeing ships weigh it whole
        public const float StayInFightEnemyShare = 0.75f;

        // the share of the weighted hostiles in its area a fleet clearing it weighs, when it is formed and on its task
        public const float ClearAreaEnemyShare = 0.5f;

        // @return TRUE if we can take this fight, potentially, maybe...
        public bool CanTakeThisFight(float enemyFleetStrength, MilitaryTask task, bool inCombat)
            => CanStayInFight(enemyFleetStrength * Owner.GetFleetStrEmpireMultiplier(task.TargetEmpire), task, inCombat);

        // a fleet on its task weighs the share of the weighted enemy strength
        bool CanStayInFight(float weightedEnemyStrength, MilitaryTask task, bool inCombat)
            => CanTakeWeightedFight(weightedEnemyStrength * StayInFightEnemyShare, task, inCombat);

        bool CanTakeWeightedFight(float weightedEnemyStrength, MilitaryTask task, bool inCombat)
        {
            float strength = FightStrength(task, inCombat);
            if (CanTakeWeightedFight(Owner, strength, weightedEnemyStrength))
                return true;

            // a fight lost, not just one found too strong, asks for more strength next time
            if (LostItsFight(task, inCombat, strength))
                Owner.IncreaseFleetStrEmpireMultiplier(task.TargetEmpire);

            return false;
        }

        bool StillCombatEffective(MilitaryTask task, bool inCombat)
        {
            float enemyStrength = Owner.AI.ThreatMatrix.GetWeightedHostileStrengthAt(task.AO, task.AORadius);
            if (CanStayInFight(enemyStrength, task, inCombat))
                return true;

            DebugInfo(task, $"Enemy Strength too high. Them: {enemyStrength} Us: {GetStrength()}");
            return false;
        }

        const float ThirdPartyHoldSeconds = 120f;

        bool OutsideTargetSystem(MilitaryTask task)
        {
            SolarSystem system = task.TargetPlanet.System;
            return !AveragePosition().InRadius(system.Position, system.Radius);
        }

        // a fleet not yet gone in, with known ships of a third party hostile to it in its target system
        bool ThirdPartyAhead(MilitaryTask task)
            => !task.WentIn && OutsideTargetSystem(task) && Owner.HasThirdPartyIn(task.TargetPlanet.System, task.TargetEmpire);

        // before going in, a fleet waits outside for a third party to leave, unless it is at war with them all and can beat everyone there
        bool HoldsForThirdParty(MilitaryTask task)
        {
            if (!OutsideTargetSystem(task))
                return false;

            bool held = task.ThirdPartyHoldEndsAt > 0f;
            bool thirdParty = Owner.HasThirdPartyIn(task.TargetPlanet.System, task.TargetEmpire, out bool allAtWar);
            if (!thirdParty && !held)
                return false;

            float enemyStr = Owner.Threats.GetWeightedHostileStrengthAt(task.AO, AssaultEnemyScanRadius);
            bool canBeatAll = CanStayInFight(enemyStr, task, inCombat: false);
            if (!thirdParty || allAtWar && canBeatAll)
            {
                task.ThirdPartyHoldEndsAt = 0f;
                return EndInvalidTask(!canBeatAll); // after a hold the fleet goes in only if it can beat what is left
            }

            float starDate = Owner.Universe.StarDate;
            if (!held)
                task.ThirdPartyHoldEndsAt = starDate + ThirdPartyHoldSeconds / Owner.Universe.P.TurnTimer * 0.1f;

            if (starDate + 0.05f < task.ThirdPartyHoldEndsAt)
                return true;

            RetargetAwayFromThirdParty(task);
            return true;
        }

        // the same enemy's planet in one of the five closest systems without a known third party, in the system with the least known enemy strength
        void RetargetAwayFromThirdParty(MilitaryTask task)
        {
            if (EndInvalidTask(task.Type == MilitaryTask.TaskType.ReclaimPlanet)) // a reclaim fleet has no other planet to go to
                return;

            Empire enemy = task.TargetEmpire;
            bool IsTarget(Planet p) => p.Owner == enemy && !task.RepelledAWave(p) && !Owner.LeavesToBombers(p);
            SolarSystem[] systems = task.TargetPlanet.System.FiveClosestSystems.Filter(s => s.PlanetList.Any(IsTarget) && !Owner.HasThirdPartyIn(s, enemy)
                                                                                          && !Owner.RemnantsRaid(s));
            if (EndInvalidTask(systems.Length == 0))
                return;

            Planet newTarget = Owner.SafestToInvade(systems.FindMin(s => Owner.KnownEnemyStrengthIn(s)).PlanetList, IsTarget);
            // the fleet's own troops are topped up to the new planet's need when the empire has more
            if (task.Type != MilitaryTask.TaskType.GlassPlanet && task.GetMoreTroops(newTarget, out Array<Ship> troops, TroopStrengthAboard(newTarget)))
            {
                AddShips(troops);
                AutoArrange();
            }

            task.SetTargetPlanet(newTarget);
            task.AO = newTarget.Position;
            AddFleetProjectorGoal();
            TaskStep = 2;
        }

        float TroopStrengthAboard(Planet landingOn) => Ships.Sum(s => s.Carrier.PlanetAssaultStrengthOn(landingOn));

        // Most of out troop ships are committed (they are in te planet's gravity well)
        bool MajorityTroopShipsAreInWell(Planet p)
        {
            int numTroopShips    = 0;
            int troopShipsInWell = 0;
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                if (ship.IsTroopShip && ship.System == p.System)
                {
                    numTroopShips += 1;
                    // Checking in radius to make sure the well belongs to the correct planet
                    // Checking inhibition as well since some tech can affect grav well, so in radius is not enough.
                    if (ship.InRadius(p.Position, p.GravityWellRadius) && ship.IsInhibitedByUnfriendlyGravityWell)
                        troopShipsInWell += 1;
                }
            }

            return troopShipsInWell / (float)numTroopShips.LowerBound(1) > 0.75f;
        }

        bool StillInvasionEffective(MilitaryTask task)
        {
            bool troopsOnPlanet = task.TargetPlanet.AnyOfOurTroops(Owner);
            bool invasionTroops = Ships.Any(troops => troops.DesignRole == RoleName.troop || troops.Carrier.AnyAssaultOpsAvailable) && GetStrength() > 0;
            bool stillMissionEffective = troopsOnPlanet || invasionTroops;
            if (!stillMissionEffective)
                DebugInfo(task, " No Troops on Planet and No Ships.");
            return stillMissionEffective;
        }

        void InvadeTactics(IEnumerable<Ship> flankShips, InvasionTactics type, Vector2 moveTo, MoveOrder order)
        {
            foreach (Ship ship in flankShips)
            {
                ShipAI ai = ship.AI;
                ai.CombatState = ship.ShipData.DefaultCombatState;
                if (!ship.CanTakeFleetOrders)
                    continue;

                ai.CancelIntercept();
                ai.ClearOrders();

                float fleetSizeRatio = GetRelativeSize().Length();
                if (fleetSizeRatio > FleetTask.AORadius)
                    fleetSizeRatio /= FleetTask.AORadius;
                else fleetSizeRatio = 1;

                switch (type)
                {
                    case InvasionTactics.Rear when !ai.HasPriorityOrder:
                    case InvasionTactics.Screen:
                    case InvasionTactics.MainBattleGroup:
                    case InvasionTactics.FlankGuard:
                        TacticalMove(ship, moveTo, fleetSizeRatio, order);
                        break;
                    case InvasionTactics.Wait:
                        ai.OrderHoldPosition();
                        break;
                }
            }
        }

        void TacticalMove(Ship ship, Vector2 moveTo, float fleetSizeRatio, MoveOrder order)
        {
            Vector2 offset = ship.FleetOffset / fleetSizeRatio;
            Vector2 fleetMoveTo = moveTo + offset;
            FinalDirection = fleetMoveTo.DirectionToTarget(FleetTask.AO);

            ship.AI.OrderMoveToNoStop(fleetMoveTo, FinalDirection, AI.AIState.Pursue, order);
        }

        private enum InvasionTactics
        {
            /// <summary>
            /// Screen ships should engage combat targets attempting to screen the fleet from targets between the fleet and its objective. 
            /// </summary>
            Screen,
            /// <summary>
            /// The MBG should have the bigger damage dealing ships including carriers and captials. 
            /// </summary>
            MainBattleGroup,
            /// <summary>
            /// Flank Guard should protect sides of the main battle group and provide fire support. 
            /// </summary>
            FlankGuard,
            /// <summary>
            /// Rear ships should be reserve and protected ships. Troop Transports and other utility ships. 
            /// </summary>
            Rear,
            /// <summary>
            /// Wait should tell the ships to hold position for further orders. 
            /// </summary>
            Wait
        }

        void EscortingToPlanet(Vector2 position, MoveOrder order)
        {
            FinalPosition = position;
            FinalDirection = FinalPosition.DirectionToTarget(FinalPosition);

            InvadeTactics(ScreenShips, InvasionTactics.Screen, FinalPosition, order);
            InvadeTactics(CenterShips, InvasionTactics.MainBattleGroup, FinalPosition, order);

            InvadeTactics(RearShips, InvasionTactics.Wait, FinalPosition, order);
            
            InvadeTactics(RightShips, InvasionTactics.FlankGuard, FinalPosition, order);
            InvadeTactics(LeftShips, InvasionTactics.FlankGuard, FinalPosition, order);
        }

        void EngageCombatToPlanet(Vector2 position, MoveOrder order)
        {
            FinalPosition = position;
            FinalDirection = FinalPosition.DirectionToTarget(FinalPosition);

            InvadeTactics(ScreenShips, InvasionTactics.Screen, FinalPosition, order);
            InvadeTactics(CenterShips, InvasionTactics.MainBattleGroup, FinalPosition, order);
            InvadeTactics(RightShips, InvasionTactics.FlankGuard, FinalPosition, order);
            InvadeTactics(LeftShips, InvasionTactics.FlankGuard, FinalPosition, order);
        }

        // troops have been sent to this target or have landed on it
        static bool TroopsGoingIn(MilitaryTask task) => task.TroopsSent || task.TroopsLanded;

        // the fleet's task is to take this planet
        public bool Invades(Planet planet)
            => FleetTask is { Type: MilitaryTask.TaskType.AssaultPlanet or MilitaryTask.TaskType.StrikeForce or MilitaryTask.TaskType.ReclaimPlanet } task
               && task.TargetPlanet == planet;

        // while troops land, the warships orbit the target and fight what comes into reach instead of holding formation spots around it
        void OrbitWhileTroopsLand(MilitaryTask task)
        {
            Planet target = task.TargetPlanet;
            for (int i = 0; i < Ships.Count; ++i)
            {
                Ship ship = Ships[i];
                if (ship.IsSingleTroopShip || ship.IsBomber || !ship.CanTakeFleetOrders || ship.AI.OrbitedPlanet == target
                    || ship.AI.State is AIState.AssaultPlanet && ship.CanLandTroops // a ship landing troops keeps landing them while it can
                    || ship.AI.State is AIState.Bombard or AIState.ResupplyEscort or AIState.Flee)
                    continue;

                ship.OrderToOrbit(target, clearOrders: true, MoveOrder.Aggressive);
            }
        }

        void RearShipsToCombat(MoveOrder order)
        {
            var notBombersOrTroops = new Array<Ship>();
            foreach(var ship in RearShips)
            {
                if (!ship.IsSingleTroopShip && !ship.IsBomber && (ship.AI.State != AIState.AssaultPlanet || !ship.CanLandTroops)) // a ship landing troops keeps landing them while it can
                    notBombersOrTroops.Add(ship);
            }

            InvadeTactics(notBombersOrTroops, InvasionTactics.Screen, FinalPosition, order);
        }
        
        /// <summary>
        /// @return TRUE if any ships are bombing planet
        /// Bombing is done if possible.
        /// </summary>
        bool StartBombing(Planet planet)
        {
            if (planet.Owner == null)
                return false; // colony was destroyed

            bool anyShipsBombing = false;
            Ship[] ships = Ships.Filter(ship => ship.HasBombs 
                           && ship.Supply.ShipStatusWithPendingRearm() >= Status.Critical);
            
            for (int x = 0; x < ships.Length; x++)
            {
                Ship ship = ships[x];
                if (ship.HasBombs && !ship.AI.HasPriorityOrder && ship.AI.State != AIState.Bombard)
                {
                    ship.AI.OrderBombardPlanet(planet, clearOrders:true);
                    ship.AI.SetPriorityOrder(true);
                }
                anyShipsBombing |= ship.AI.State == AIState.Bombard;
            }

            return anyShipsBombing;
        }

        /// <summary>
        /// Sends any capable ships to invade task planet. Returns true if succesful. 
        /// <para></para>
        /// Invasion start success depends on the number of landing spots on the planet and the strength comparison
        /// between invasion forces and planet defenders. 
        /// </summary>
        bool OrderShipsToInvade(IEnumerable<Ship> ships, MilitaryTask task, bool targetBeingBombed)
        {
            int troopsLanding = task.TargetPlanet.ShipsLandingTroopsHere(Owner);
            float planetAssaultStrength = 0f;
            float theirGroundStrength = GetGroundStrOfPlanet(task.TargetPlanet);
            float ourGroundStrength = FleetTask.TargetPlanet.GetGroundStrength(Owner);
            if (ourGroundStrength > 0)
                task.TroopsLanded = true;
            var invasionShips = ships.ToArr();

            // collect current invasion stats from all ships in fleet. 
            for (int i = 0; i < Ships.Count; i++)
            {
                Ship ship = Ships[i];
                planetAssaultStrength += ship.Carrier.PlanetAssaultStrengthOn(task.TargetPlanet); 

                if (ship.AI.State == AIState.AssaultPlanet && !ship.IsLanding && ship.CanLandTroops && LandingOn(ship, task.TargetPlanet)) // one already touching down is counted by the planet
                    troopsLanding += ship.NumSquadsThatMayLandOn(task.TargetPlanet); // a carrier's troops still aboard hold their room
                troopsLanding += ShuttlesFlyingTroopsTo(ship, task.TargetPlanet);
            }

            planetAssaultStrength += ourGroundStrength;

            // we need at least 1 spot open. if we have bombers one should be there soon. 
            // else figure the base number by our strength ratio. if we have twice the strength then 
            // 2 landing spots might do the job. 
            float landingSpotRatio = theirGroundStrength / planetAssaultStrength.LowerBound(1);
            int landingSpotsNeeded = targetBeingBombed ? 0 : (int)(1 * landingSpotRatio).Clamped(1, 10);

            int freeLandingSpots = task.TargetPlanet.RoomForSquads(Owner);

            // If we arent bombing and no troops are fighting or on their way
            // and we dont have enough room to land brute force troops.
            // give up. 
            if (!targetBeingBombed && ourGroundStrength < 1 && troopsLanding < 1 && freeLandingSpots < landingSpotsNeeded)
                return false;

            int troopsToSend = freeLandingSpots - troopsLanding;

            // carriers first, as their shuttles land faster than troop ships flying in
            for (int pass = 0; pass < 2; ++pass)
            {
                for (int x = 0; x < invasionShips.Length && troopsToSend > 0; x++)
                {
                    Ship ship = invasionShips[x];
                    if ((ship.Carrier.AllTroopBays.Length > 0) == (pass == 0) && ship.CanLandTroops
                        && ship.IsTroopShip && ship.AI.State != AIState.AssaultPlanet && ship.Carrier.PlanetAssaultStrength > 0)
                    {
                        if (!ship.AI.OrderLandAllTroops(task.TargetPlanet, clearOrders:true))
                            continue;
                        task.TroopsSent = true;
                        int troops = ship.NumSquadsThatMayLandOn(task.TargetPlanet).LowerBound(1);
                        troopsToSend -= troops;
                        troopsLanding += troops;
                    }
                }
            }

            return troopsLanding > 0;
        }

        static bool LandingOn(Ship ship, Planet target)
            => ship.AI.FindGoal(ShipAI.Plan.LandTroop, out ShipAI.ShipGoal landing) && landing.TargetPlanet == target;

        static int ShuttlesFlyingTroopsTo(Ship carrier, Planet target)
        {
            int flying = 0;
            ShipModule[] bays = carrier.Carrier.AllTroopBays;
            for (int i = 0; i < bays.Length; ++i)
            {
                if (bays[i].TryGetHangarShipActive(out Ship shuttle) && shuttle.HasOurTroops && !shuttle.IsLanding
                    && shuttle.AI.FindGoal(ShipAI.Plan.LandTroop, out ShipAI.ShipGoal landing) && landing.TargetPlanet == target)
                    ++flying;
            }
            return flying;
        }

        float GetGroundStrOfPlanet(Planet p) => p.GetGroundStrengthOther(Owner) * p.InvasionResistance;

        void SetPostInvasionFleetCombat()
        {
            foreach (FleetDataNode node in DataNodes)
            {
                node.OrdersRadius = FleetTask.AORadius;
                node.AssistWeight = 1;
                node.DPSWeight = -1;
            }
        }

        public void UpdateAI(FixedSimTime timeStep)
        {
            MilitaryTask task = FleetTask;
            if (task != null)
            {
                if (Ships.IsEmpty)
                {
                    task.EndTask(); // this will set `FleetTask` to null
                }
                else
                {
                    EvaluateTask(task);
                }
            }
            else if (!Owner.isPlayer) // no fleet task
            {
                if (Kept)
                    UpdateIdle();
                else
                    Reset(fleeIfOutmatched: false);
            }
        }

        void RemoveFromAllSquads(Ship ship)
        {
            for (int i = 0; i < DataNodes.Count; ++i)
            {
                FleetDataNode node = DataNodes[i];
                if (node.Ship == ship)
                    node.Ship = null;
            }

            foreach (Array<Squad> flank in AllFlanks)
            {
                foreach (Squad squad in flank)
                {
                    squad.Ships.RemoveRef(ship);
                    for (int nodeId = 0; nodeId < squad.DataNodes.Count; ++nodeId)
                    {
                        FleetDataNode node = squad.DataNodes[nodeId];
                        if (node.Ship == ship)
                        {
                            node.Ship = null;

                            // dont know which one it's in... so this this dumb.
                            // this will be fixed later when flank stuff is refactored.
                            ScreenShips.RemoveRef(ship);
                            CenterShips.RemoveRef(ship);
                            LeftShips.RemoveRef(ship);
                            RightShips.RemoveRef(ship);
                            RearShips.RemoveRef(ship);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Removes the ship from this Fleet, performing error checks.
        /// If the ship does not belong to this fleet, its orders are not cleared nor returned to empire AI
        /// </summary>
        /// <param name="clearOrders">Clear any standing orders?</param>
        /// <returns>TRUE if this ship was actually removed from this Fleet</returns>
        public bool RemoveShip(Ship ship, bool clearOrders)
        {
            if (ship == null)
            {
                Log.Error($"Attempted to remove a null ship from Fleet {Name}");
                return false;
            }

            RemoveFromAllSquads(ship);
            bool removed = Ships.RemoveRef(ship);
            if (LongestSensorShip == ship)
                LongestSensorShip = null;

            if (ship.Fleet == this)
            {
                ship.Fleet = null;
                ship.CatchingUpToFleet = false; // don't carry catch-up state into the next fleet
                if (ship.AI != null)
                    ship.AI.FleetRound = null;
                if (ship.Active) // if ship is not dead, it means it's being transferred
                {
                    if (clearOrders)
                    {
                        ship.AI.ClearOrders();
                        ship.HyperspaceReturn(); // only exit hyperspace if we are clearing orders
                    }
                }
            }
            else
            {
                Log.Warning($"Fleet.RemoveShip: Ship was not part of this fleet: {this} ---- Ship: {ship} ");
            }

            return removed;
        }

        /// <summary>
        /// Removes all ships from their respective fleets.
        /// And optionally returns them to their empire's managed AI pool
        /// </summary>
        public static void RemoveShipsFromFleets(IReadOnlyList<Ship> ships, bool returnToManagedPools, bool clearOrders)
        {
            for (int i = 0; i < ships.Count; ++i)
                ships[i].ClearFleet(returnToManagedPools: returnToManagedPools, clearOrders: clearOrders);
        }

        /// <summary>
        /// Resets this entire fleet by removing all ships and clearing fleet tasks & goals
        /// </summary>
        public void Reset(bool fleeIfOutmatched, bool clearOrders = true)
        {
            Ship[] fleeing = fleeIfOutmatched ? ShipsFightingWhereOutmatched() : Empty<Ship>.Array; // before clearing orders ends their combat
            if (clearOrders)
                ClearPatrol();

            RemoveAllShips(clearOrders: clearOrders);
            for (int i = 0; i < fleeing.Length; ++i)
            {
                if (fleeing[i].Active)
                    fleeing[i].AI.OrderFlee();
            }

            Owner.AI?.RemoveFleetFromGoals(this);
            TaskStep = 0;
            FleetTask = null;
            DropFlankPlans();
            FlankPlansTask = null;
            Key = 0;
        }

        /// <summary>
        /// Removes all ships from this fleet, without resetting fleet goals
        /// </summary>
        public void RemoveAllShips(bool clearOrders)
        {
            while (Ships.Count > 0)
            {
                var ship = Ships.PopLast();
                RemoveShip(ship, clearOrders: clearOrders);
            }
        }

        // the fleet's ships in combat that cannot take their fight, each hostile empire weighed by its own multiplier
        Ship[] ShipsFightingWhereOutmatched() => ShipsFightingWhereOutmatched(Ships);

        // the ships in combat that cannot take their fight together with the others, each hostile empire weighed by its own multiplier
        Ship[] ShipsFightingWhereOutmatched(IReadOnlyList<Ship> ships)
        {
            var fleeing = new Array<Ship>();
            var canTakeSystem = new Map<SolarSystem, bool>(); // worked out once per system
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (!ship.Active || !ship.InCombat)
                    continue;

                bool canTake;
                if (ship.System is { } system)
                {
                    if (!canTakeSystem.TryGetValue(system, out canTake))
                    {
                        float hostiles = Owner.Threats.GetWeightedHostileStrengthAt(system.Position, system.Radius);
                        canTake = CanTakeWeightedFight(Owner, StrengthOfShipsIn(ships, system), hostiles);
                        canTakeSystem[system] = canTake;
                    }
                }
                else
                {
                    float hostiles = Owner.Threats.GetWeightedHostileStrengthAt(ship.Position, AssaultEnemyScanRadius);
                    canTake = CanTakeWeightedFight(Owner, StrengthOfShipsWithin(ships, ship.Position, AssaultEnemyScanRadius), hostiles);
                }

                if (!canTake)
                    fleeing.Add(ship);
            }
            return fleeing.ToArray();
        }

        static float StrengthOfShipsIn(IReadOnlyList<Ship> ships, SolarSystem system)
        {
            float strength = 0f;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (ship.Active && ship.System == system)
                    strength += ship.GetStrength();
            }
            return strength;
        }

        static float StrengthOfShipsWithin(IReadOnlyList<Ship> ships, Vector2 position, float radius)
        {
            float strength = 0f;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (ship.Active && ship.Position.InRadius(position, radius))
                    strength += ship.GetStrength();
            }
            return strength;
        }


        /// <summary>
        /// Gives the suitable formation speed for our Ship
        /// This ensures ships slow down or speed up depending on
        /// distance to their formation position
        /// </summary>
        public (float STLSpeed, float FTLSpeed) GetFormationSpeedFor(Ship ship)
        {
            // this is the desired position inside the fleet formation
            Vector2 desiredFormationPos = GetFormationPos(ship);

            ShipAI.ShipGoal goal = ship.AI.OrderQueue.PeekFirst;
            Vector2 nextWayPoint = goal?.MovePosition ?? FinalPosition;
            float distToWP = ship.Position.Distance(nextWayPoint);
            float distToSquadPos = ship.Position.Distance(desiredFormationPos);
            float distSquadPosToWP = desiredFormationPos.Distance(nextWayPoint);
            float speedSTL = STLSpeedLimit; // if these are 0, there is no cap
            float speedFTL = FTLSpeedLimit;
            float relevantSpeedLimit = ship.IsInWarp ? FTLSpeedLimit : STLSpeedLimit;
            float angleDiff = desiredFormationPos.AngleToTargetWithFacing(ship.Position, ship.RotationDegrees);

            // Outside of fleet formation
            if (distToWP > distSquadPosToWP + ship.CurrentVelocity + 75f)
            {
                (speedSTL, speedFTL) = (ship.MaxSTLSpeed, ship.MaxFTLSpeed);
            }
            // FINAL APPROACH
            else if (distToWP < ship.FleetOffset.Length()
                // NON FINAL: we are much further from the formation
                || distToSquadPos > distToWP)
            {
                (speedSTL, speedFTL) = (STLSpeedLimit*2, FTLSpeedLimit*2);
            }
            // We are close to formation
            else if (distToSquadPos + ship.CurrentVelocity < relevantSpeedLimit*2)
            {
                if (distToSquadPos > relevantSpeedLimit * 0.5)
                {
                    int speedAjustDir = distToWP < distSquadPosToWP ? -1 : 1;
                    speedSTL = (STLSpeedLimit + speedAjustDir * distToSquadPos).LowerBound(50);
                    speedFTL = (FTLSpeedLimit + speedAjustDir * distToSquadPos).LowerBound(Ship.LightSpeedConstant);
                }
            }
            // We are far from formation
            else if (distToWP < distSquadPosToWP) // anglediff will be below 90
            {
                if (distToSquadPos > 100_000 && angleDiff > 25)
                {
                    float limit = (angleDiff+10) * 0.01f;
                    // We are ahead, but at a wide angle that allows us to continue full speed
                    speedSTL = Math.Max(ship.MaxSTLSpeed * limit, STLSpeedLimit * 0.25f);
                    speedFTL = Math.Max(ship.MaxFTLSpeed * limit, FTLSpeedLimit * 0.25f);
                }
                else
                {
                    // SLOW DOWN MAN! but never slower than 25% of fleet speed
                    speedSTL = Math.Max(STLSpeedLimit - distToSquadPos * 2, STLSpeedLimit * 0.25f);
                    speedFTL = Math.Max(FTLSpeedLimit - distToSquadPos * 2, FTLSpeedLimit * 0.25f);
                }
            }

            return (speedSTL, speedFTL);
        }

        public bool FindShipNode(Ship ship, out FleetDataNode node)
        {
            node = DataNodes.Find(d=>d.Ship == ship);
            return node != null;
        }

        public bool GoalExists(Goal goal)
        {
            return DataNodes.Any(n => n.Goal == goal);
        }

        public bool FindNodeWithGoal(Goal goal, out FleetDataNode node)
        {
            return (node = DataNodes.Find(n => n.Goal == goal)) != null;
        }

        public void AssignGoal(FleetDataNode node, Goal goal)
        {
            node.Goal = goal;
        }

        public void RemoveGoalFromNode(FleetDataNode node)
        {
            if (node != null)
                AssignGoal(node, null);
        }

        public void RemoveGoal(Goal goal)
        {
            if (FindNodeWithGoal(goal, out FleetDataNode node))
                AssignGoal(node, null);
        }

        public void AssignShipName(FleetDataNode node, string name)
        {
            node.ShipName = name;
        }

        public void Update(FixedSimTime timeStep)
        {
            InFormationMove = false;
            HasRepair = false;
            if (Ships.Count == 0)
                return;

            if (MarkStragglersOnNextUpdate)
            {
                MarkStragglersOnNextUpdate = false;
                MarkShipsAwayFromTheBody();
                UpdateSpeedLimit();
            }

            // Surface-weighted warp readiness: the fleet warps once nearly all of the
            // established body is ready, instead of waiting for every last ship. This
            // stops a small number of out-of-position ships from holding the whole
            // fleet out of warp - they catch up on their own. Catching-up reinforcements
            // are excluded entirely (tracked separately as a fallback for the degenerate
            // case where the whole fleet is still assembling).
            int totalWarpSurface = 0;
            int readyWarpSurface = 0;
            int totalWarpSurfaceAll = 0;
            int readyWarpSurfaceAll = 0;
            Ship commandShip = null;
            var fleetTotals = new ShipAI.TargetParameterTotals();

            if (CommandShip?.Fleet != this || !CommandShip.CanTakeFleetMoveOrders())
                SetCommandShip(null);

            for (int i = Ships.Count - 1; i >= 0; --i)
            {
                Ship ship = Ships[i];

                // TODO: this is a concurrency issue, something has removed multiple items from the Ships array
                if (ship == null)
                    continue;

                if (!ship.Active || ship.IsLanding)
                {
                    RemoveShip(ship, clearOrders: false);
                    continue;
                }
                if (ship.Fleet != this)
                {
                    RemoveShip(ship, clearOrders: true);
                    Log.Warning("Fleet.Update: Removing invalid ship: ship.Fleet != this");
                    continue;
                }

                if (CommandShip == null && ship.CanTakeFleetOrders)
                {
                    if (commandShip == null || commandShip.SurfaceArea < ship.SurfaceArea)
                        commandShip = ship;
                }

                fleetTotals.AddTargetValue(ship);

                if (!InFormationMove)
                    InFormationMove = ship.AI.MovesInFormation;

                UpdateOurFleetShip(ship);

                // a reinforcement stops "catching up" once it reaches its formation slot
                if (ship.CatchingUpToFleet && IsShipInFormation(ship, 30_000))
                    ship.CatchingUpToFleet = false;

                bool readyToWarp = ship.ShipEngines.ReadyForFormationWarp == WarpStatus.ReadyToWarp;
                totalWarpSurfaceAll += ship.SurfaceArea;
                if (readyToWarp)
                    readyWarpSurfaceAll += ship.SurfaceArea;
                if (!ship.CatchingUpToFleet)
                {
                    totalWarpSurface += ship.SurfaceArea;
                    if (readyToWarp)
                        readyWarpSurface += ship.SurfaceArea;
                }
            }

            if (commandShip != null)
                SetCommandShip(commandShip);

            // if the whole fleet is still catching up (e.g. freshly built), fall back to all ships
            if (totalWarpSurface == 0)
            {
                totalWarpSurface = totalWarpSurfaceAll;
                readyWarpSurface = readyWarpSurfaceAll;
            }

            ReadyForWarp = totalWarpSurface > 0
                           && readyWarpSurface >= totalWarpSurface * WarpReadySurfaceRatio;
            TotalFleetAttributes = fleetTotals;
            AverageFleetAttributes = TotalFleetAttributes.GetAveragedValues();

            UpdateFocusClump(timeStep);
        }

        void UpdateFocusClump(FixedSimTime timeStep)
        {
            FocusClumpTimer -= timeStep.FixedTime;
            if (FocusClumpTimer > 0f)
                return;
            FocusClumpTimer += EmpireConstants.TargetSelectionInterval;

            Vector2 pos = AveragePosition();
            float searchRadius = AverageFleetAttributes.MaxSensorRange.LowerBound(MinFocusSearchRadius);
            ThreatCluster[] clusters = Owner.AI.ThreatMatrix.FindHostileClustersByDist(pos, searchRadius);
            if (clusters.Length == 0)
            {
                Focus = null;
                return;
            }

            // closest killable: clusters are distance-sorted, take the nearest we can favorably engage.
            // Weight enemy strength by the per-empire fleet multiplier (Remnants/difficulty scaling),
            // as every fleet fight check and the cluster-distribution code above do.
            float killable = GetStrength() * (Owner.PersonalityModifiers?.CanWeTakeThisFightMultiplier ?? 1f);
            ThreatCluster chosen = null;
            for (int i = 0; i < clusters.Length; i++)
            {
                if (clusters[i].Strength * Owner.GetFleetStrEmpireMultiplier(clusters[i].Loyalty) <= killable)
                {
                    chosen = clusters[i];
                    break;
                }
            }
            chosen ??= clusters[0]; // nothing killable -> still commit to the closest

            Focus = new FleetFocus(chosen.Position, chosen.Radius);
        }

        public void OffensiveTactic()
        {
            var fleetTactics = new CombatPreferences();
            fleetTactics.SetTacticDefense(ScreenShips);
            fleetTactics.SetTacticIntercept(LeftShips);
            fleetTactics.SetTacticIntercept(RightShips);
            fleetTactics.SetTacticIntercept(RearShips);
            fleetTactics.SetTacticAttack(CenterShips, CommandShip?.SensorRange ?? 150000);
        }

        public void DefensiveTactic()
        {
            var fleetTactics = new CombatPreferences();
            fleetTactics.SetTacticDefense(ScreenShips);
            fleetTactics.SetTacticIntercept(LeftShips);
            fleetTactics.SetTacticIntercept(RightShips);
            fleetTactics.SetTacticDefense(RearShips);
            fleetTactics.SetTacticDefense(CenterShips, CommandShip?.SensorRange ?? 150000);
        }

        public void AddFleetDataNodes(Array<FleetDataNode> nodes)
        {
            foreach (var node in nodes)
                DataNodes.AddUnique(node);
        }

        [StarDataType]
        public sealed class Squad
        {
            [StarData] public FleetDataNode MasterDataNode = new();
            [StarData] public Array<FleetDataNode> DataNodes = new();
            [StarData] public Array<Ship> Ships = new();
            [StarData] public Fleet Fleet;
            [StarData] public Vector2 Offset; // squad offset within fleet

            public const float SquadSpacing = ShipAI.FlockingSeparation + 100f;

            public float GetShipIndexDirection(int index)
            {
                switch (index)
                {
                    default:
                    case 0: return RadMath.RadiansUp;
                    case 1: return RadMath.RadiansLeft;
                    case 2: return RadMath.RadiansRight;
                    case 3: return RadMath.RadiansDown;
                }
            }

            public Vector2 GetSquadSize()
            {
                float x = 0;
                float y = 0;
                for (int i = 0; i < DataNodes.Count; i++)
                {
                    FleetDataNode n = DataNodes[i];
                    float width  = n.Ship?.GridWidth * 8f ?? 0;
                    float height = n.Ship?.GridHeight * 8f ?? 0;
                    float nodeX  = Math.Abs((n.RelativeFleetOffset - Offset).X);
                    float nodeY  = Math.Abs((n.RelativeFleetOffset - Offset).Y);

                    x = Math.Max(x, nodeX) + width + SquadSpacing;
                    y = Math.Max(y, nodeY) + height + SquadSpacing;
                }
                return new Vector2(x, y);
            }

            public void SetNodeOffsets(float facing = 0.0f)
            {
                int count = DataNodes.Count;
                if (count == 0)
                    return;

                float squadOffsetAngle = Offset.Normalized().ToRadians();
                float squadOffsetLen = Offset.Length();

                for (int i = 0; i < DataNodes.Count; ++i)
                {
                    FleetDataNode n = DataNodes[i];
                    Ship ship = n.Ship;
                    if (ship != null)
                    {
                        float radiansAngle = GetShipIndexDirection(i);
                        Vector2 offset = (facing + squadOffsetAngle).RadiansToDirection() * squadOffsetLen;
                        float spacing = (ship.Radius + SquadSpacing);

                        ship.FleetOffset = offset + (facing + radiansAngle).RadiansToDirection() * spacing;
                        ship.RelativeFleetOffset = Offset + radiansAngle.RadiansToDirection() * spacing;
                        n.RelativeFleetOffset = ship.RelativeFleetOffset; // update the node offset also !
                        if (!n.StanceChosen)
                            n.CombatState = n.Ship.AI.CombatState;
                    }
                }
            }

            void ClearSquadOffsets()
            {
                Offset = Vector2.Zero;
                for (int i = 0; i < DataNodes.Count; ++i)
                {
                    FleetDataNode n = DataNodes[i];
                    n.RelativeFleetOffset = Vector2.Zero;

                    if (n.Ship != null)
                    {
                        n.Ship.FleetOffset = Vector2.Zero;
                        n.Ship.RelativeFleetOffset = Vector2.Zero;
                        if (!n.StanceChosen)
                            n.CombatState = n.Ship.AI.CombatState;
                        n.OrdersRadius = n.Ship.SensorRange;
                    }
                }
            }

            public void SetOffSets(Vector2 offset)
            {
                ClearSquadOffsets();
                Offset = offset;
                SetNodeOffsets();
            }

            public void SetSquadTactics(Action<Ship> tactic)
            {
                for (int i = 0; i < Ships.Count; i++)
                {
                    var ship = Ships[i];
                    if (ship != null)
                        tactic(ship);
                }
            }
        }

        public static string GetDefaultFleetName(int index)
        {
            return GetFleetPrefix(index) + " Fleet";
        }

        // the name a player-addressable fleet key gets by default
        public static bool IsDefaultFleetName(string name)
        {
            for (int key = Empire.FirstFleetKey; key <= Empire.LastFleetKey; ++key)
                if (name == GetDefaultFleetName(key))
                    return true;
            return false;
        }
        
        static string GetFleetPrefix(int index)
        {
            switch (index)
            {
                case 1: return "First";
                case 2: return "Second";
                case 3: return "Third";
                case 4: return "Fourth";
                case 5: return "Fifth";
                case 6: return "Sixth";
                case 7: return "Seventh";
                case 8: return "Eighth";
                case 9: return "Ninth";
                // 10th, 11th, 12th, 13th
                case 10: return "10th";
                case 11: return "11th";
                case 12: return "12th";
                case 13: return "13th";
                default: // 14th, ..., 21st, 22nd, 23rd, 24th, ...
                {
                    string suffix = "th";
                    switch (index % 10)
                    {
                        case 1: suffix = "st"; break;
                        case 2: suffix = "nd"; break;
                        case 3: suffix = "rd"; break;
                    }
                    return index + suffix;
                }
            }
        }
    }
}
