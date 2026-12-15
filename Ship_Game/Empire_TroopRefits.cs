using System;
using System.Collections.Generic;
using SDUtils;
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
                IReadOnlyList<Troop> aboard = ships[i].GetOurTroops();
                for (int j = 0; j < aboard.Count; ++j)
                    if (CanRefitTo(aboard[j], design))
                        squads.Add(new(aboard[j], now: false));
            }
            return squads;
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
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                if (!CanRefitSquadsAt(planet))
                    continue;
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                    if (squad.RefitTo != null)
                        TryStartRefit(squad, planet);
            }
        }

        bool TryStartRefit(Troop squad, Planet planet)
        {
            if (!ResourceManager.GetTroopDesign(squad.RefitTo, out TroopDesign design)
                || !CanBuildTroopDesign(design) || !CanRefitTo(squad, design))
            {
                squad.RefitTo = null;
                return false;
            }
            float cost = TroopRefitCost(squad, design);
            if (!planet.Troops.TryRemoveTroopToLaunch(null, squad))
                return false;
            squad.SetPlanet(null);
            planet.Construction.EnqueueTroopRefit(squad, design, cost);
            return true;
        }
    }
}
