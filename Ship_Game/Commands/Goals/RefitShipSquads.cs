using System;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.AI.ShipMovement;
using Ship_Game.Data.Serialization;
using Ship_Game.Ships;

namespace Ship_Game.Commands.Goals
{
    [StarDataType]
    public class RefitShipSquads : Goal
    {
        [StarData] public sealed override Ship OldShip { get; set; }
        [StarData] public sealed override Planet PlanetBuildingAt { get; set; }
        [StarData] Vector2 LeftFrom;
        [StarData] Planet LeftOrbit;

        [StarDataConstructor]
        public RefitShipSquads(Empire owner) : base(GoalType.RefitShipSquads, owner)
        {
            Steps = new Func<GoalStep>[]
            {
                GoToColony,
                WaitForSquads
            };
        }

        public RefitShipSquads(Ship ship, Planet colony) : this(ship.Loyalty)
        {
            OldShip = ship;
            PlanetBuildingAt = colony;
            LeftFrom = ship.Position;
            LeftOrbit = ship.AI.State == AIState.Orbit ? ship.AI.OrbitTarget : null;
        }

        public override Vector2 MovePosition => PlanetBuildingAt?.Position ?? Vector2.Zero;

        bool ShipOurs => OldShip is { Active: true, Dying: false } ship && StillOurs(ship);

        bool Tethered => OldShip.GetTether() == PlanetBuildingAt;

        bool OnTrip
        {
            get
            {
                if (Tethered)
                    return true;
                foreach (ShipAI.ShipGoal order in OldShip.AI.OrderQueue)
                    if (order is { Plan: ShipAI.Plan.Orbit } && order.TargetPlanet == PlanetBuildingAt)
                        return true;
                return false;
            }
        }

        public bool ShipNear
        {
            get
            {
                Planet colony = PlanetBuildingAt;
                float orbit = Math.Max(colony.Radius + 1000f * colony.Scale, OrbitPlan.OrbitRadius(colony, OldShip) + 1000f);
                return Tethered || OldShip.IsOrbiting(colony) || OldShip.Position.InRadius(colony.Position, orbit);
            }
        }

        public bool TakesSquadsBack => Step == 1 && ShipOurs && PlanetBuildingAt.Owner == Owner && OnTrip;

        public void Order()
        {
            OldShip.OnSquadRefitTrip = true;
            if (!Tethered)
                OldShip.AI.OrderToOrbit(PlanetBuildingAt, clearOrders: true);
        }

        GoalStep GoToColony()
        {
            if (!ShipOurs || !OnTrip)
                return GoalStep.GoalFailed;
            if (!Owner.TakesSquadRefitsAt(PlanetBuildingAt))
            {
                Planet colony = Tethered ? null : Owner.SquadRefitColonyFor(OldShip, travelBack: true);
                if (colony == null)
                {
                    Return();
                    return GoalStep.GoalFailed;
                }
                PlanetBuildingAt = colony;
                Order();
                return GoalStep.TryAgain;
            }
            if (!Tethered && !OldShip.IsOrbiting(PlanetBuildingAt))
                return GoalStep.TryAgain;

            if (Owner.HandSquadsForRefit(OldShip, PlanetBuildingAt, this) == 0)
            {
                Return();
                return GoalStep.GoalComplete;
            }
            return GoalStep.GoToNextStep;
        }

        GoalStep WaitForSquads()
        {
            if (PlanetBuildingAt.Construction.SquadsRefittingFor(this) > 0)
                return TakesSquadsBack ? GoalStep.TryAgain : GoalStep.GoalFailed;
            Return();
            return GoalStep.GoalComplete;
        }

        public override void OnRemoved()
        {
            if (OldShip != null)
                OldShip.OnSquadRefitTrip = false;
            if (PlanetBuildingAt != null && Step == 1)
                PlanetBuildingAt.Construction.ReleaseSquadsOf(this);
        }

        void Return()
        {
            if (!ShipOurs || !OnTrip || Tethered)
                return;
            Ship ship = OldShip;
            if (ship.Fleet is { } fleet)
                ship.AI.OrderMoveTo(fleet.GetFinalPos(ship), fleet.FinalDirection);
            else if (LeftOrbit?.Owner == Owner)
                ship.AI.OrderToOrbit(LeftOrbit, clearOrders: true);
            else
                ship.AI.OrderMoveTo(LeftFrom, ship.Direction);
        }
    }
}
