using System;
using System.Collections.Generic;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;

namespace Ship_Game
{
    public readonly struct SquadForRefit
    {
        public readonly Troop Squad;
        public readonly bool Now;

        public SquadForRefit(Troop squad, bool now)
        {
            Squad = squad;
            Now = now;
        }
    }

    public partial class Empire
    {
        public const float TroopRefitOverhead = 0.1f;
        public const float AutomaticRefitGain = 1.25f;
        public const float AutomaticRefitShare = 0.1f;

        AutomaticTroopDesigns CheckedAutomaticDesigns;
        bool SquadRefitCheckDue;
        int CheckedTrainingColonies;

        internal bool SquadRefitCheckDueForTesting => SquadRefitCheckDue;

        public float TroopRefitCost(Troop squad, TroopDesign design)
        {
            float newCost = TroopDesignActualCost(design);
            float oldCost = squad.ActualCost(this);
            if (squad.Name != design.Troop)
                oldCost *= 0.5f;
            return Math.Max(newCost - oldCost, 0f) + newCost * TroopRefitOverhead;
        }

        public static bool CanRefitTo(Troop squad, TroopDesign design)
        {
            if (squad == null || design?.Troop == null || design.IsCreature || squad.IsCreature)
                return false;
            if (!ResourceManager.GetTroopTemplate(design.Troop, out Troop body) || body.IsVehicle != squad.IsVehicle)
                return false;
            return !squad.Wears(design);
        }

        public bool CanRefitSquadsAt(Planet planet)
            => planet != null && planet.Owner == this && planet.CanBuildInfantry && !planet.Troops.TroopsHereAreEnemies(this);

        public bool TakesSquadRefitsAt(Planet planet) => CanRefitSquadsAt(planet) && (isPlayer || planet.Safe);

        public Array<SquadForRefit> SquadsForRefit(TroopDesign design)
        {
            var squads = new Array<SquadForRefit>();
            if (design == null)
                return squads;
            IReadOnlyList<Planet> planets = Universe.Planets;
            for (int i = 0; i < planets.Count; ++i)
            {
                Planet planet = planets[i];
                if (!planet.Troops.WeHaveTroopsHere(this))
                    continue;
                bool now = CanRefitSquadsAt(planet);
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                    if (CanRefitTo(squad, design))
                        squads.Add(new(squad, now));
            }
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (!ship.HasOurTroops)
                    continue;
                bool now = AI.HasGoal(GoalType.RefitShipSquads, ship) || ShipTakesSquadsNow(ship) && RefitColonyForShip(ship) != null;
                IReadOnlyList<Troop> aboard = ship.GetOurTroops();
                for (int j = 0; j < aboard.Count; ++j)
                    if (CanRefitTo(aboard[j], design))
                        squads.Add(new(aboard[j], now));
            }
            return squads;
        }

        public static bool ShipTakesSquadsNow(Ship ship)
        {
            if (ship.InCombat)
                return false;
            if (ship.IsPlatformOrStation)
                return true;
            bool idle = ship.AI.State is AIState.AwaitingOrders or AIState.HoldPosition
                        || ship.AI.State == AIState.Orbit && ship.AI.OrbitTarget is { } orbited && ship.IsOrbiting(orbited);
            return idle && !ship.IsLanding && ship.Fleet?.FleetTask == null;
        }

        static bool IsLoneTroopShip(Ship ship) => ship.IsDefaultTroopShip || ship.IsDefaultAssaultShuttle && !ship.IsHangarShip;

        static bool TrainsSquads(Planet planet, Empire owner) => planet?.Owner == owner && planet.CanBuildInfantry;

        Planet RefitColonyForShip(Ship ship)
        {
            if (IsLoneTroopShip(ship))
                return SquadRefitColonyFor(ship, travelBack: false, needsRoom: true);
            if (ship.IsPlatformOrStation)
            {
                if (ship.GetTether() is { } tether && TrainsSquads(tether, this))
                    return TakesSquadRefitsAt(tether) ? tether : null;
                return SquadRefitColonyFor(ship, travelBack: true, needsRoom: true);
            }
            return SquadRefitColonyFor(ship, travelBack: true);
        }

        static bool HasMarkedSquads(Ship ship)
        {
            IReadOnlyList<Troop> aboard = ship.GetOurTroops();
            for (int i = 0; i < aboard.Count; ++i)
                if (aboard[i].RefitTo != null)
                    return true;
            return false;
        }

        float MarkedRefitCost(Ship ship)
        {
            float cost = 0f;
            IReadOnlyList<Troop> aboard = ship.GetOurTroops();
            for (int i = 0; i < aboard.Count; ++i)
                if (aboard[i].RefitTo != null && RefitTargetOf(aboard[i]) is { } design)
                    cost += TroopRefitCost(aboard[i], design);
            return cost;
        }

        public Planet SquadRefitColonyFor(Ship ship, bool travelBack, bool needsRoom = false)
        {
            float cost = MarkedRefitCost(ship);
            Planet best = null;
            float bestTime = float.MaxValue;
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                if (!CanRefitSquadsAt(planet) || !planet.Safe || needsRoom && planet.RoomForSquadsWithRebaseOnTheWay(this) == 0)
                    continue;
                float turns = Math.Max(cost - planet.ProdHere, 0f) / Math.Max(planet.CurrentProductionToQueue, 0.01f);
                float time = turns + SquadTripTurns(ship, planet) * (travelBack ? 2f : 1f);
                if (time < bestTime)
                {
                    best = planet;
                    bestTime = time;
                }
            }
            return best;
        }

        internal float SquadTripTurns(Ship ship, Planet planet)
        {
            if (!ship.IsPlatformOrStation || !ResourceManager.Ships.GetDesign(GetAssaultShuttleName(), out IShipDesign shuttle))
                return ship.GetAstrogateTimeTo(planet);
            float distance = ship.Position.Distance(planet.Position);
            float slow = Math.Min(planet.GravityWellForEmpire(this), distance);
            return ((distance - slow) / Math.Max(ShipStats.GetFTLSpeed(shuttle, this), 1f)
                    + slow / Math.Max(ShipStats.GetSTLSpeed(shuttle, this), 1f)) / Universe.P.TurnTimer;
        }

        void SendSquadsForRefit(Ship ship)
        {
            if (RefitColonyForShip(ship) is not { } colony)
                return;
            if (IsLoneTroopShip(ship))
            {
                ship.AI.OrderRebase(colony, clearOrders: true);
                return;
            }
            if (ship.IsPlatformOrStation && ship.GetTether() != colony)
            {
                SendStationSquadsForRefit(ship, colony);
                return;
            }
            var trip = new RefitShipSquads(ship, colony);
            trip.Order();
            AI.AddGoal(trip);
        }

        void SendStationSquadsForRefit(Ship station, Planet colony)
        {
            int room = colony.RoomForSquadsWithRebaseOnTheWay(this);
            IReadOnlyList<Troop> aboard = station.GetOurTroops();
            var marked = new Array<Troop>();
            for (int i = 0; i < aboard.Count; ++i)
                if (aboard[i].RefitTo != null)
                    marked.Add(aboard[i]);
            for (int i = 0; i < marked.Count && room > 0; ++i)
            {
                Troop squad = marked[i];
                if (RefitDesignOf(squad) == null || !station.LaunchSquadTo(squad, colony))
                    continue;
                squad.RefitHome = station;
                station.OnSquadRefitTrip = true;
                --room;
            }
        }

        bool IsLiveHome(Ship home) => home is { Active: true, Dying: false } && home.Loyalty == this;

        void SendSquadHome(Planet planet, Troop squad)
        {
            Ship home = squad.RefitHome;
            if (home.TroopCount >= home.TroopCapacity || squad.IsVehicle && !home.HasFreeTroopBay)
            {
                squad.RefitHome = null;
                return;
            }
            if (squad.Launch() is not { } shuttle)
                return;
            squad.RefitHome = home;
            shuttle.AI.OrderRebaseToShip(home);
        }

        void UpdateRefitHolds()
        {
            var holds = new HashSet<Ship>();
            RefitShipSquads[] trips = AI.FindGoals<RefitShipSquads>();
            for (int i = 0; i < trips.Length; ++i)
                if (trips[i].OldShip != null)
                    holds.Add(trips[i].OldShip);
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                {
                    if (squad.RefitHome == null)
                        continue;
                    if (!IsLiveHome(squad.RefitHome))
                        squad.RefitHome = null;
                    else if (squad.RefitTo == null || !planet.CanBuildInfantry)
                        SendSquadHome(planet, squad);
                    else
                        holds.Add(squad.RefitHome);
                }
                planet.Construction.HoldRefitHomes(holds, IsLiveHome);
            }
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                IReadOnlyList<Troop> aboard = ships[i].GetOurTroops();
                for (int j = 0; j < aboard.Count; ++j)
                {
                    Troop squad = aboard[j];
                    if (squad.RefitHome == null)
                        continue;
                    if (squad.RefitHome == ships[i] || !IsLiveHome(squad.RefitHome))
                        squad.RefitHome = null;
                    else
                        holds.Add(squad.RefitHome);
                }
            }
            for (int i = 0; i < ships.Count; ++i)
                ships[i].OnSquadRefitTrip = holds.Contains(ships[i]);
        }

        public int HandSquadsForRefit(Ship ship, Planet colony, Goal trip)
        {
            IReadOnlyList<Troop> aboard = ship.GetOurTroops();
            var marked = new Array<Troop>();
            for (int i = 0; i < aboard.Count; ++i)
                if (aboard[i].RefitTo != null)
                    marked.Add(aboard[i]);
            int handed = 0;
            for (int i = 0; i < marked.Count; ++i)
            {
                Troop squad = marked[i];
                if (RefitDesignOf(squad) is not { } design)
                    continue;
                float cost = TroopRefitCost(squad, design);
                ship.RemoveAnyTroop(squad);
                squad.SetShip(null);
                colony.Construction.EnqueueTroopRefit(squad, design, cost, trip);
                ++handed;
            }
            return handed;
        }

        TroopDesign RefitTargetOf(Troop squad)
        {
            string mark = squad.RefitTo;
            string body = mark != null && mark.StartsWith(AutomaticDesignMark) ? mark.Substring(AutomaticDesignMark.Length) : null;
            if (!isPlayer)
                return AITroopDesign(body ?? (ResourceManager.GetTroopDesign(mark, out TroopDesign marked) ? marked.Troop : null));
            if (body != null)
                return AutomaticTroopDesign(body);
            return ResourceManager.GetTroopDesign(mark, out TroopDesign design) ? design : null;
        }

        TroopDesign RefitDesignOf(Troop squad)
        {
            TroopDesign design = RefitTargetOf(squad);
            if (design == null || !CanBuildTroopDesign(design) || !CanRefitTo(squad, design))
            {
                squad.RefitTo = null;
                return null;
            }
            return design;
        }

        bool GainsFromAutomaticRefit(Troop squad, Map<string, Troop> fresh)
        {
            TroopDesign design = AITroopDesign(squad.Name);
            if (!CanRefitTo(squad, design) || !CanBuildTroopDesign(design))
                return false;
            if (!fresh.TryGetValue(squad.Name, out Troop rated))
            {
                if (ResourceManager.GetTroopTemplate(squad.Name, out Troop body))
                {
                    rated = body.Clone();
                    rated.FillUnits(design);
                }
                fresh[squad.Name] = rated;
            }
            if (rated == null)
                return false;
            rated.Level = Math.Max(squad.Level, data.MinimumTroopLevel);
            return rated.StrengthFor(this) >= squad.StrengthFor(this) * AutomaticRefitGain;
        }

        bool KeepsAutomaticMark(Troop squad, Ship ship)
            => squad.RefitHome != null || ship != null && (AI.HasGoal(GoalType.RefitShipSquads, ship)
                                                             || IsLoneTroopShip(ship) && ship.AI.State == AIState.Rebase);

        int TrainingColoniesKey()
        {
            int key = 17;
            for (int i = 0; i < OwnedPlanets.Count; ++i)
                if (OwnedPlanets[i].CanBuildInfantry)
                    key = key * 31 + OwnedPlanets[i].Id;
            return key;
        }

        void MarkSquadsForAutomaticRefit()
        {
            AutomaticTroopDesigns designs = AutomaticDesigns();
            int training = TrainingColoniesKey();
            if (!ReferenceEquals(designs, CheckedAutomaticDesigns) || training != CheckedTrainingColonies)
            {
                CheckedAutomaticDesigns = designs;
                CheckedTrainingColonies = training;
                SquadRefitCheckDue = true;
            }
            if (!SquadRefitCheckDue)
                return;

            int squads = 0;
            int refitting = 0;
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                int queued = planet.Construction.SquadsRefitting;
                squads += queued;
                refitting += queued;
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                {
                    ++squads;
                    if (squad.RefitTo != null && !KeepsAutomaticMark(squad, null) && !TakesSquadRefitsAt(planet))
                        squad.RefitTo = null;
                    if (squad.RefitTo != null)
                        ++refitting;
                }
            }
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                if (HasBarracks(ships[i]))
                    continue;
                IReadOnlyList<Troop> aboard = ships[i].GetOurTroops();
                for (int j = 0; j < aboard.Count; ++j)
                {
                    ++squads;
                    if (aboard[j].RefitTo != null && !KeepsAutomaticMark(aboard[j], ships[i]))
                        aboard[j].RefitTo = null;
                    if (aboard[j].RefitTo != null)
                        ++refitting;
                }
            }

            int cap = Math.Max(1, (int)(squads * AutomaticRefitShare));
            int room = cap - refitting;
            if (room <= 0)
                return;
            var fresh = new Map<string, Troop>();
            var gaining = new Array<Troop>();
            int waiting = 0;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (!ship.HasOurTroops || HasBarracks(ship))
                    continue;
                gaining.Clear();
                IReadOnlyList<Troop> aboard = ship.GetOurTroops();
                for (int j = 0; j < aboard.Count; ++j)
                    if (aboard[j].RefitTo == null && GainsFromAutomaticRefit(aboard[j], fresh))
                        gaining.Add(aboard[j]);
                if (gaining.Count == 0)
                    continue;
                if (!ShipTakesSquadsNow(ship) || AI.HasGoal(GoalType.RefitShipSquads, ship) || gaining.Count > room && room < cap)
                {
                    waiting += gaining.Count;
                    continue;
                }
                int taken = Math.Min(gaining.Count, room);
                for (int j = 0; j < taken; ++j)
                    gaining[j].RefitTo = RefitMarkOf(AITroopDesign(gaining[j].Name));
                if (RefitColonyForShip(ship) == null)
                {
                    for (int j = 0; j < taken; ++j)
                        gaining[j].RefitTo = null;
                    waiting += gaining.Count;
                    continue;
                }
                waiting += gaining.Count - taken;
                room -= taken;
                if (room <= 0)
                    return;
            }
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                if (!TrainsSquads(planet, this))
                    continue;
                bool takes = TakesSquadRefitsAt(planet);
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                {
                    if (squad.RefitTo != null || !GainsFromAutomaticRefit(squad, fresh))
                        continue;
                    if (!takes)
                    {
                        ++waiting;
                        continue;
                    }
                    squad.RefitTo = RefitMarkOf(AITroopDesign(squad.Name));
                    if (--room == 0)
                        return;
                }
            }
            SquadRefitCheckDue = waiting > 0;
        }

        public void SetRefitMarks(IReadOnlyList<Troop> marked, IReadOnlyList<Troop> cleared, string designName)
        {
            for (int i = 0; i < marked.Count; ++i)
                if (marked[i].Loyalty == this)
                    marked[i].RefitTo = designName;
            for (int i = 0; i < cleared.Count; ++i)
                if (cleared[i].Loyalty == this && cleared[i].RefitTo == designName)
                    cleared[i].RefitTo = null;
        }

        public void StartMarkedRefits()
        {
            if (IsFaction)
                return;
            UpdateRefitHolds();
            CheckDoctrineTechs();
            if (!isPlayer)
                MarkSquadsForAutomaticRefit();
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                if (!TakesSquadRefitsAt(planet))
                    continue;
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                    if (squad.RefitTo != null)
                        TryStartRefit(squad, planet);
            }
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (ship.HasOurTroops && HasMarkedSquads(ship) && ShipTakesSquadsNow(ship)
                    && !AI.HasGoal(GoalType.RefitShipSquads, ship))
                    SendSquadsForRefit(ship);
            }
        }

        bool TryStartRefit(Troop squad, Planet planet)
        {
            if (RefitDesignOf(squad) is not { } design)
                return false;
            float cost = TroopRefitCost(squad, design);
            if (!planet.Troops.TryRemoveTroopToLaunch(squad))
                return false;
            squad.SetPlanet(null);
            planet.Construction.EnqueueTroopRefit(squad, design, cost);
            return true;
        }
    }
}
