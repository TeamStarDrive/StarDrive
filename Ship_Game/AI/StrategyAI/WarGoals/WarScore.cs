using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game.AI.StrategyAI.WarGoals
{
    [StarDataType]
    public class WarScore
    {
        [StarData] readonly War OwnerWar;
        [StarData] readonly Empire Us;
        Empire Them => OwnerWar.Them;

        int StartingNumContestedSystems => OwnerWar.StartingNumContestedSystems;
        public SolarSystem[] ContestedSystems => OwnerWar.ContestedSystems;
        float LostColonyPercent => OwnerWar.LostColonyPercent;
        float TotalThreatAgainst => OwnerWar.TotalThreatAgainst;
        float SpaceWarKd => OwnerWar.SpaceWarKd;

        [StarDataConstructor]
        public WarScore(War war, Empire us)
        {
            OwnerWar = war;
            Us       = us;
        }

        public WarState GetBorderConflictState() => GetBorderConflictState(null);

        public WarState GetBorderConflictState(Array<Planet> coloniesOffered)
        {
            if (StartingNumContestedSystems == 0)
                return GetWarScoreState();

            int contestedSystemDifference = GetContestedSystemDifferential(coloniesOffered);

            if (contestedSystemDifference == 0)
                return WarState.EvenlyMatched;

            //winning
            if (contestedSystemDifference > 0)
            {
                if (contestedSystemDifference >= StartingNumContestedSystems)
                    return WarState.Dominating;
                return WarState.WinningSlightly;
            }

            //losing
            if (contestedSystemDifference <= -StartingNumContestedSystems)
                return WarState.LosingBadly;

            return WarState.LosingSlightly;
        }

        public int GetContestedSystemDifferential(Array<Planet> coloniesOffered)
        {
            // -- if we arent there
            // ++ if they arent there but we are
            int reclaimedSystems = 0;
            int lostSystems = 0;
            foreach (SolarSystem system in ContestedSystems)
            {
                bool theyStay   = system.OwnerList.Contains(Them);
                bool weAreThere = system.OwnerList.Contains(Us);
                if (theyStay && coloniesOffered?.Count > 0)
                {
                    // a system where they offer every planet they hold there counts as won back
                    bool anyOffered = false;
                    bool allOffered = true;
                    foreach (Planet planet in system.PlanetList)
                    {
                        if (planet.Owner != Them)
                            continue;

                        if (coloniesOffered.ContainsRef(planet))
                            anyOffered = true;
                        else
                            allOffered = false;
                    }

                    weAreThere |= anyOffered;
                    theyStay = !(anyOffered && allOffered);
                }

                if (weAreThere && !theyStay)
                    ++reclaimedSystems;
                else if (!weAreThere && theyStay)
                    ++lostSystems;
            }

            return reclaimedSystems - lostSystems;
        }

        public WarState GetWarScoreState()
        {
            float lostColonyPercent = LostColonyPercent;
            float spaceWarKd = SpaceWarKd;

            //They Are weaker than us
            if (TotalThreatAgainst <= 1f)
            {
                if (lostColonyPercent > 0.5f)  return WarState.LosingBadly;
                if (lostColonyPercent > 0.25f) return WarState.LosingSlightly;
                if (lostColonyPercent > 0.1f)  return WarState.EvenlyMatched;

                if (spaceWarKd.AlmostZero()) return WarState.ColdWar;
                if (spaceWarKd > 1.5f)       return WarState.Dominating;
                if (spaceWarKd > 0.75f)      return WarState.WinningSlightly;
                if (spaceWarKd > 0.35f)      return WarState.EvenlyMatched;
                if (spaceWarKd > 0.15)       return WarState.LosingSlightly;
                return WarState.LosingBadly;
            }

            if (lostColonyPercent > 0.5f) return WarState.LosingBadly;

            if (lostColonyPercent.AlmostZero() && spaceWarKd.AlmostZero())
                return WarState.ColdWar;

            if (spaceWarKd.AlmostZero()) return WarState.ColdWar;
            if (spaceWarKd > 1.25f)      return WarState.Dominating;
            if (spaceWarKd > 1.0f)       return WarState.WinningSlightly;
            if (spaceWarKd > 0.85f)      return WarState.EvenlyMatched;
            if (spaceWarKd > 0.5)        return WarState.LosingSlightly;

            return WarState.LosingBadly;
        }
    }
}