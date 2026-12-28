using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Audio;
using Ship_Game.Commands.Goals;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using System.Linq;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.Universe
{
    // Helper class for encapsulating Ship Movement commands
    public class ShipMoveCommands
    {
        readonly UniverseScreen Universe;
        readonly InputState Input;
        public ShipMoveCommands(UniverseScreen universe)
        {
            Universe = universe;
            Input = universe.Input;
        }

        /// Depending on User Input: Aggressive, Defensive, StandGround Movement Types
        public AI.MoveOrder GetMoveOrderType()
        {
            AI.MoveOrder addWayPoint = Input.QueueAction ? AI.MoveOrder.AddWayPoint : AI.MoveOrder.Regular;
            if (Input.IsCtrlKeyDown && Input.IsAltKeyDown && Universe.SelectedFleet != null)
                return addWayPoint|AI.MoveOrder.Regular|AI.MoveOrder.FullSpeed;
            return addWayPoint|GetStanceType();
        }

        public AI.MoveOrder GetStanceType()
        {
            if (Input.IsCtrlKeyDown) return AI.MoveOrder.Aggressive;
            if (Input.IsAltKeyDown)  return AI.MoveOrder.StandGround;
            return AI.MoveOrder.Regular;
        }

        public bool RightClickOnShip(Ship selectedShip, Ship targetShip)
        {
            if (targetShip == null 
                || selectedShip == targetShip 
                || !selectedShip.PlayerShipCanTakeFleetOrders(forAttack: true))
            {
                return false; 
            }

            if (targetShip.Loyalty.isPlayer)
            {
                if (!HelperFunctions.CanExitWarpForChangingDirectionByCommand([selectedShip], selectedShip.AI.PotentialTargets))
                {
                    GameAudio.NegativeClick();
                    return false;
                }
                if (selectedShip.DesignRole == RoleName.troop)
                {
                    if (targetShip.TroopCount < targetShip.TroopCapacity)
                        selectedShip.AI.OrderTroopToShip(targetShip);
                    else
                        selectedShip.AI.AddEscortGoal(targetShip);
                }
                else
                {
                    selectedShip.AI.AddEscortGoal(targetShip);
                }
            }
            else if (selectedShip.DesignRole == RoleName.troop)
            {
                if (!targetShip.CanBeBoardedBy(selectedShip.Loyalty) || selectedShip.Loyalty.MayNotBoard(targetShip.Loyalty)
                    || !selectedShip.HasOurBoarders)
                    return false;
                selectedShip.AI.OrderTroopToBoardShip(targetShip);
            }
            else if (Input.QueueAction)
                selectedShip.AI.OrderQueueSpecificTarget(targetShip);
            else
                selectedShip.AI.OrderAttackSpecificTarget(targetShip);

            return true;
        }

        // each selected ship takes the right click on a ship, but on an attack the warships take, support ships, carriers and bombers hold back
        public void RightClickOnShip(Array<Ship> selected, Ship target)
        {
            Ship[] ships = selected.ToArray();
            bool withWarships = target != null && !target.Loyalty.isPlayer && ShipGroup.HasWarshipForAttack(ships);
            for (int i = 0; i < ships.Length; ++i)
            {
                if (!(withWarships && ships[i].HoldsBackFromAttacks))
                    RightClickOnShip(ships[i], target);
            }

            if (!withWarships)
                return;

            bool holdBack = ShipGroup.WarshipTookTheAttack(ships, target);
            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (!ship.HoldsBackFromAttacks)
                    continue;
                if (holdBack)
                    HoldBackFromAttack(ship, target, target.Position, ship.Position.DirectionToTarget(target.Position));
                else
                    RightClickOnShip(ship, target);
            }
        }

        public void RightClickOnShipOrPlanet(Array<Ship> selected, Ship ship, Planet planet)
        {
            RightClickOnShip(selected, ship);
            if (ship != null && !ship.Loyalty.isPlayer)
            {
                SpreadGroupAttack(selected, ship);
                return;
            }

            if (planet != null)
                for (int i = 0; i < selected.Count; ++i)
                    RightClickOnPlanet(selected[i], planet, true);
        }

        // a queued attack leaves the ship's orders as they are
        void HoldBackFromAttack(Ship ship, Ship target, Vector2 toward, Vector2 finalDir)
        {
            if (!Input.QueueAction && ship.PlayerShipCanTakeFleetOrders(forAttack: true))
                ship.AI.OrderHoldBack(target, toward, finalDir);
        }

        public static void SpreadGroupAttack(Array<Ship> ships, Ship target)
        {
            Ship[] attackers = ships.Filter(s => s.AI.Target == target);
            if (attackers.Length == 0)
                return;

            Vector2 center = Vector2.Zero;
            foreach (Ship ship in attackers)
                center += ship.Position;
            center /= attackers.Length;

            Vector2 right = center.DirectionToTarget(target.Position).RightVector();
            foreach (Ship ship in attackers)
                ship.AI.GroupLateralOffset = (ship.Position - center).Dot(right);
        }

        public void RightClickOnPlanet(Ship ship, Planet planet, bool audio = false)
        {
            Log.Assert(planet != null, "RightClickOnPlanet: planet cannot be null!");
            if (ship.IsConstructor 
                || ship.IsPlatformOrStation 
                || ship.IsSubspaceProjector 
                || ship.WorksForSalvage
                || !HelperFunctions.CanExitWarpForChangingDirectionByCommand([ship], ship.AI.PotentialTargets))
            {
                if (audio)
                    GameAudio.NegativeClick();

                return;
            }

            if (ship.ShipData.IsColonyShip && !Input.IsAltKeyDown && planet.Owner == null && !planet.InSafeDistanceFromRadiation())
            {
                if (audio)
                    GameAudio.NegativeClick();

                return;
            }

            if (audio)
                GameAudio.AffirmativeClick();

            bool clearOrders = !Input.IsShiftKeyDown;

            // if ALT key is down, always Orbit the planet
            if (Input.IsAltKeyDown)
            {
                ship.OrderToOrbit(planet, clearOrders, GetStanceType());
                if (clearOrders)
                    CancelAbandonedColonizationGoal(ship);
            }
            else if (ship.ShipData.IsColonyShip)
                PlanetRightClickColonyShip(ship, planet, clearOrders); // This ship can colonize planets
            else if (ship.Carrier.AnyAssaultOpsAvailable)
                PlanetRightClickTroopShip(ship, planet, clearOrders, AI.MoveOrder.Regular); // This ship can assault planets
            else if (ship.HasBombs)
                PlanetRightClickBomber(ship, planet, clearOrders); // This ship can bomb planets
            else
                ship.OrderToOrbit(planet, clearOrders, GetStanceType()); // Default logic of right clicking
        }

        void PlanetRightClickColonyShip(Ship ship, Planet planet, bool clearOrders)
        {
            int graceTurns = planet.ColonyGraceTurnsLeft(Universe.Player, out Empire lostBy);
            if (planet.Owner == null && planet.Habitable && graceTurns == 0)
            {
                Universe.Player.AI.AddGoalAndEvaluate(new MarkForColonization(ship, planet, Universe.Player));
            }
            else
            {
                if (graceTurns > 0)
                    ToolTip.CreateFloatingText(Planet.ColonyGraceTip(lostBy, graceTurns), "", Input.CursorPosition, 5);

                ship.OrderToOrbit(planet, clearOrders);
                if (clearOrders)
                    CancelAbandonedColonizationGoal(ship);
            }
        }

        void CancelAbandonedColonizationGoal(Ship ship)
        {
            if (!ship.ShipData.IsColonyShip)
                return;

            var goal = Universe.Player.AI.FindGoal(g => g is MarkForColonization m
                                                     && m.IsManualColonizationOrder
                                                     && m.FinishedShip == ship);
            if (goal != null)
                Universe.Player.AI.RemoveGoal(goal);
        }

        void PlanetRightClickTroopShip(Ship ship, Planet planet, bool clearOrders, AI.MoveOrder order)
        {
            if (planet.Owner != null && planet.Owner == Universe.Player)
            {
                if (ship.IsDefaultTroopTransport)
                    // Rebase to this planet if it is ours and this is a single troop transport
                    ship.AI.OrderRebase(planet, clearOrders);
                else if (planet.ForeignTroopHere(ship.Loyalty))
                    // If our planet is being invaded, land the troops there
                    ship.AI.OrderLandAllTroops(planet, clearOrders);
                else
                    ship.OrderToOrbit(planet, clearOrders, order); // Just orbit
            }
            else if (planet.Habitable)
            {
                if (planet.Owner == null || ship.Loyalty.IsAtWarWith(planet.Owner))
                {
                    // Land troops on unclaimed planets or enemy planets
                    ship.AI.OrderLandAllTroops(planet, clearOrders, Input.CursorPosition);
                }
            }
            else
            {
                ship.OrderToOrbit(planet, clearOrders, order);
            }
        }

        void PlanetRightClickBomber(Ship ship, Planet planet, bool clearOrders)
        {
            if (ship?.Active != true) return;

            if (planet.Owner != Universe.Player)
            {
                if (Universe.Player.IsEmpireAttackable(planet.Owner))
                    ship.AI.OrderBombardPlanet(planet, clearOrders);
                else
                    ship.OrderToOrbit(planet, clearOrders);
            }
            else if (Input.IsShiftKeyDown) // Owner is player
            {
                ship.AI.OrderBombardPlanet(planet, clearOrders);
            }
            else
            {
                ship.OrderToOrbit(planet, clearOrders);
            }
        }

        bool MoveFleetToPlanet(Planet planetClicked, ShipGroup fleet)
        {
            if (planetClicked == null || fleet == null)
                return false;

            fleet.FinalPosition = planetClicked.Position; //fbedard: center fleet on planet
            foreach (Ship ship in fleet.Ships)
            {
                ResetShipsTargetAndPriorityOrders(ship);
                RightClickOnPlanet(ship, planetClicked, false);
            }

            GameAudio.AffirmativeClick();
            return true;
        }

        public bool AttackSpecificShip(Ship ship, Ship target)
        {
            if (ship.IsConstructor || ship.IsSupplyShuttle || ship.IsSalvagePlatform || ship.WorksForSalvage
                || ship.ShipData.Role == RoleName.troop && target.Loyalty != Universe.Player
                   && (!target.CanBeBoardedBy(ship.Loyalty) || ship.Loyalty.MayNotBoard(target.Loyalty) || !ship.HasOurBoarders))
            {
                GameAudio.NegativeClick();
                return false;
            }

            GameAudio.AffirmativeClick();
            if (target.Loyalty == Universe.Player)
            {
                if (ship.ShipData.Role == RoleName.troop)
                {
                    if (ship.TroopCount < ship.TroopCapacity)
                        ship.AI.OrderTroopToShip(target);
                    else
                        ship.AI.AddEscortGoal(target);
                }
                else
                    ship.AI.AddEscortGoal(target);
                return true;
            }

            {
                if (ship.ShipData.Role == RoleName.troop)
                    ship.AI.OrderTroopToBoardShip(target);
                else if (Input.QueueAction)
                    ship.AI.OrderQueueSpecificTarget(target);
                else
                    ship.AI.OrderAttackSpecificTarget(target);
            }
            return true;
        }

        bool TryFleetAttackShip(ShipGroup fleet, Ship shipToAttack)
        {
            fleet.FinalPosition = shipToAttack.Position;
            fleet.AssignPositions(Vectors.Up);
            Ship[] ships = fleet.Ships.ToArray();
            if (ships.Any(s => s.Active
                   && s.Position.Distance(shipToAttack.Position) > 7500f
                   && !HelperFunctions.CanExitWarpForChangingDirectionByCommand([s], s.AI.PotentialTargets)))
            {
                GameAudio.NegativeClick();
                return false;
            }

            bool withWarships = ShipGroup.HasWarshipForAttack(ships);
            for (int i = 0; i < ships.Length; ++i)
            {
                if (!(withWarships && ships[i].HoldsBackFromAttacks))
                    FleetShipAttacks(ships[i], shipToAttack);
            }

            if (withWarships)
            {
                bool holdBack = ShipGroup.WarshipTookTheAttack(ships, shipToAttack);
                for (int i = 0; i < ships.Length; ++i)
                {
                    Ship ship = ships[i];
                    if (!ship.HoldsBackFromAttacks)
                        continue;
                    if (holdBack)
                        HoldBackFromAttack(ship, shipToAttack, fleet.GetFinalPos(ship), Vectors.Up);
                    else
                        FleetShipAttacks(ship, shipToAttack);
                }
            }

            GameAudio.AffirmativeClick();
            return true;
        }

        void FleetShipAttacks(Ship ship, Ship target)
        {
            if (ship.PlayerShipCanTakeFleetOrders(forAttack: true))
            {
                ResetShipsTargetAndPriorityOrders(ship);
                AttackSpecificShip(ship, target);
            }
        }

        bool QueueFleetMovement(Vector2 movePosition, Vector2 direction, ShipGroup fleet)
        {
            if (Input.QueueAction && fleet.Ships[0].AI.HasWayPoints)
            {
                foreach (Ship ship in fleet.Ships)
                {
                    ResetShipsTargetAndPriorityOrders(ship);
                    ship.AI.ClearOrdersIfCombat();
                }

                fleet.MoveTo(movePosition, direction, GetMoveOrderType());
                GameAudio.AffirmativeClick();
                return true;
            }

            return false;
        }

        public void MoveFleetToLocation(Ship[] enemyShips, Ship shipClicked, Planet planetClicked,
            Vector2 movePosition, Vector2 facingDir, ShipGroup fleet = null)
        {
            fleet = fleet ?? Universe.SelectedFleet;
            if (shipClicked != null && !shipClicked.Loyalty.isPlayer)
            {
                TryFleetAttackShip(fleet, shipClicked);
                return;
            }

            if (MoveFleetToPlanet(planetClicked, fleet))
                return;

            GameAudio.AffirmativeClick();
            if (QueueFleetMovement(movePosition, facingDir, fleet))
                return;

            Vector2 corrected = HelperFunctions.GetCorrectedMovePosWithAudio(fleet, enemyShips, movePosition, facingDir);
            // ForceReassembly so AssembleFleet rotates every ship's FleetOffset to the
            // new facingDir even for ships already moving; without it, AssembleFleet
            // only touches AwaitingOrders ships and the fleet keeps its old formation
            // orientation after a right-drag rotate.
            fleet.MoveTo(corrected, facingDir, GetMoveOrderType() | AI.MoveOrder.ForceReassembly);
        }

        void ResetShipsTargetAndPriorityOrders(Ship ship)
        {
            ship.AI.Target = null;
            if (ship.PlayerShipCanTakeFleetOrders())
                ship.AI.ResetPriorityOrder(!Input.QueueAction);
        }

        public void MoveShipToLocation(Ship[] enemyShips, Vector2 pos, Vector2 direction, Ship ship)
        {
            if (ship.IsPlatformOrStation || ship.WorksForSalvage || !HelperFunctions.CanExitWarpForChangingDirectionByCommand([ship], enemyShips))
            {
                GameAudio.NegativeClick();
                return;
            }

            Vector2 corrected = HelperFunctions.GetCorrectedMovePosWithAudio(ship, enemyShips, pos);
            ship.AI.OrderMoveTo(corrected, direction, GetMoveOrderType());
            if (!Input.QueueAction) // a queued waypoint is not a change of mind
                CancelAbandonedColonizationGoal(ship);
        }
    }
}
