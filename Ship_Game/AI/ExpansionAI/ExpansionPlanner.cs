using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.AI.ExpansionAI
{
    [StarDataType]
    public class ExpansionPlanner // Refactored by Crunchy Gremlin and Fat Bastard - Jun 22, 2020
    {
        [StarData] readonly Empire Owner;
        [StarData] readonly Array<SolarSystem> MarkedForExploration = new();
        [StarData] public int ExpandSearchTimer { get; private set; }
        [StarData] public int MaxSystemsToCheckedDiv { get; private set; }
        [StarData] int ExpansionIntervalTimer = 100_000; // how often to check for expansion?
        // planets our ships explored this turn, and those of the turn before, compared once the threat memory has seen what the scouts saw
        [StarData] readonly Array<Planet> PlanetsFoundThisTurn = new();
        [StarData] readonly Array<Planet> PlanetsFoundLastTurn = new();
        // a found planet takes a colony target's place only when worth more than a quarter more
        const float SwitchTargetValueRatio = 1.25f;

        [StarDataConstructor] ExpansionPlanner() {}

        public ExpansionPlanner(Empire empire)
        {
            Owner = empire;
            SetMaxSystemsToCheckedDiv(Owner.IsExpansionists ? 8 : 10);
            ResetExpandSearchTimer();
        }

        public void InitExpansionIntervalTimer(int id)
        {
            ExpansionIntervalTimer = Owner.DifficultyModifiers.ExpansionCheckInterval - id + 1;
        }

        public Planet[] GetColonizationGoalPlanets()
        {
            return Owner.AI.SelectFromGoals((MarkForColonization c) => c.TargetPlanet);
        }

        public int GetNumOfBlockedColonyGoals()
        {
            int count = 0;
            foreach (var g in Owner.AI.Goals)
            {
                if (g is MarkForColonization c)
                {
                    float blocker = Owner.KnownEnemyStrengthIn(c.TargetPlanet.System);
                    if (blocker > Owner.CurrentMilitaryStrength / 10)
                        count++;
                }
            }

            return count;
        }

        public MarkForColonization[] GetColonizationGoals()
        {
            return Owner.AI.FindGoals<MarkForColonization>();
        }

        int DesiredColonyGoals()
        {
            float goals = Owner.DifficultyModifiers.BaseColonyGoals;
            if (Owner.isPlayer) 
                return (int)goals; // BaseColonyGoals for player

            goals += Owner.GetExpansionRatio();

            if (Owner.IsCybernetic)
                goals += 2;

            goals += GoalsModifierByRank();
            return (int)goals;
        }

        int GoalsModifierByRank() // increase goals if we are behind other empires
        {
            if (Owner.Universe.StarDate < 1002)
                return 0;

            var empires = Owner.Universe.ActiveMajorEmpires.SortedDescending(e => e.GetPlanets().Count);
            return (int)(empires.IndexOf(Owner) * Owner.DifficultyModifiers.ColonyGoalMultiplier);
        }

        bool CanConsiderExpanding(float popRatio, int numPlanets)
        {
            // expansion check limit applies to AI only
            ++ExpansionIntervalTimer;
            if (ExpansionIntervalTimer < Owner.DifficultyModifiers.ExpansionCheckInterval)
                return false;

            ExpansionIntervalTimer = 0;

            // if we have more than enough starting colonies, we can check required pop ratio
            if (numPlanets >= Owner.DifficultyModifiers.MinStartingColonies)
            {
                // required pop ratio balances current population against MAX possible population
                // before we have enough population across all planets, the AI will not consider expanding
                float requiredPopRatio = GlobalStats.Defaults.RequiredExpansionPopRatio
                                       * Owner.DifficultyModifiers.ExpansionMultiplier;

                // expansionist empires are willing to accept a -25% lower ratio before expanding
                if (Owner.IsExpansionists)
                    requiredPopRatio -= requiredPopRatio*0.25f;

                if (popRatio < requiredPopRatio)
                    return false; // we are still below required population ratio
            }

            return true;
        }

        /// <summary>
        /// create a list or planets ranked by the colonization priority.
        /// colonize ones that can be.
        /// send fleets to ones that need protection. 
        /// </summary>
        public void RunExpansionPlanner()
        {
            if (Owner.isPlayer && !Owner.AutoColonize)
                return;

            if (ExpandSearchTimer > 0)
                --ExpandSearchTimer;

            if (ExpandSearchTimer <= 0 && MaxSystemsToCheckedDiv > 1)
            {
                ResetExpandSearchTimer();
                MaxSystemsToCheckedDiv = (MaxSystemsToCheckedDiv - 1).LowerBound(1);
            }

            int ourPlanetsNum = Owner.GetPlanets().Count;
            if (!Owner.isPlayer)
            {
                var goals = Owner.AI.CountGoals(g => g.Type == GoalType.StandbyColonyShip);
                if (goals < Owner.DifficultyModifiers.StandByColonyShips.UpperBound(ourPlanetsNum - 1))
                    Owner.AI.AddGoal(new StandbyColonyShip(Owner));
            }

            float popRatio = Owner.TotalPopBillion / Owner.MaxPopBillion.LowerBound(1);
            if (!CanConsiderExpanding(popRatio, ourPlanetsNum))
                return;

            Planet[] currentColonizationGoals = GetColonizationGoalPlanets();
            if (AtColonyGoalCap(currentColonizationGoals.Length))
                return;

            Log.Info(ConsoleColor.Magenta, $"Running Expansion for {Owner.Name}, PopRatio: {popRatio.String(2)}");

            // We are going to keep a list of wanted planets.
            // We are limiting the number of foreign systems to check based on galaxy size and race traits
            var allSystems = Owner.Universe.Systems;
            int maxCheckedSystems = (allSystems.Count / MaxSystemsToCheckedDiv).LowerBound(3);
            Vector2 empireCenter  = Owner.WeightedCenter;

            Array<Planet> potentialPlanets = GetPotentialPlanetsFromOwnedSystems();
            var potentialSystems = allSystems.Filter(CanBeColonized);
            if (potentialSystems.Length > 0)
            {
                potentialSystems.Sort(s => empireCenter.Distance(s.Position));
                potentialSystems = potentialSystems.TakeItems(maxCheckedSystems);
                potentialPlanets.AddRange(GetPotentialPlanetsNonLocal(potentialSystems));
            }

            // Rank all known planets near the empire
            if (!GatherAllPlanetRanks(potentialPlanets, currentColonizationGoals, empireCenter, out Array<PlanetRanker> allPlanetsRanker))
            {
                // Nothing found this tick. Widening is handled at the top of the function
                // based solely on ExpandSearchTimer, so there's nothing else to do here.
                return;
            }

            ResetExpandSearchTimer();
            if (allPlanetsRanker.Count > 0)
            {
                PlanetRanker bestValuePlanet = allPlanetsRanker.FindMax(pr => pr.Value);
                CreateColonyGoals(bestValuePlanet.Planet, currentColonizationGoals.Length);
            }
        }

        bool AtColonyGoalCap(int numColonyGoals)
        {
            // we are going to ignore some of the blocked colony goals based on difficulty.
            // at brutal no blocked colony goals will be counted.
            int blockedColonyGoals = GetNumOfBlockedColonyGoals();
            blockedColonyGoals = (int)(blockedColonyGoals * Owner.DifficultyModifiers.ColonyGoalMultiplier);
            return numColonyGoals - blockedColonyGoals >= DesiredColonyGoals();
        }

        // one of our ships explored this planet; called from the parallel ship updates
        public void AddFoundPlanet(Planet p)
        {
            if (Owner.IsFaction || Owner.isPlayer && !Owner.AutoColonize)
                return;

            lock (PlanetsFoundThisTurn)
                PlanetsFoundThisTurn.AddUnique(p);
        }

        // at the cap, each planet found a turn ago, best first, may take the place of the weakest colony target it beats by more than a quarter
        public void SwitchColonyGoalsToFoundPlanets()
        {
            Planet[] found = PlanetsFoundLastTurn.ToArray();
            PlanetsFoundLastTurn.Clear();
            lock (PlanetsFoundThisTurn)
            {
                PlanetsFoundLastTurn.AddRange(PlanetsFoundThisTurn);
                PlanetsFoundThisTurn.Clear();
            }

            if (found.Length == 0 || Owner.isPlayer && !Owner.AutoColonize)
                return;

            Planet[] targets = GetColonizationGoalPlanets();
            if (!AtColonyGoalCap(targets.Length))
                return;

            var candidates = new Array<Planet>();
            foreach (Planet p in found)
            {
                if (!targets.Contains(p) && CanSwitchTo(p))
                    candidates.Add(p);
            }

            if (candidates.Count == 0)
                return;

            MarkForColonization[] goals = GetColonizationGoals();
            Vector2 empireCenter = Owner.WeightedCenter;
            float longestDistance = 1f;
            foreach (Planet p in candidates)
                longestDistance = Math.Max(longestDistance, p.Position.Distance(empireCenter));
            foreach (MarkForColonization goal in goals)
                longestDistance = Math.Max(longestDistance, goal.TargetPlanet.Position.Distance(empireCenter));

            var ranked = new Array<PlanetRanker>();
            foreach (Planet p in candidates)
            {
                var pr = new PlanetRanker(Owner, p, longestDistance, empireCenter);
                if (pr.CanColonize)
                    ranked.Add(pr);
            }

            ranked.Sort(pr => -pr.Value);
            foreach (PlanetRanker best in ranked)
            {
                MarkForColonization weakest = WeakestSwitchableGoal(goals, longestDistance, empireCenter, out float weakestValue);
                if (weakest == null || best.Value <= weakestValue * SwitchTargetValueRatio)
                    return; // the rest are worth less

                Planet oldTarget = weakest.TargetPlanet;
                Log.Info(ConsoleColor.Magenta, $"Colonize switch {oldTarget} -> {best.Planet} | {Owner}");
                weakest.SwitchTargetPlanet(best.Planet);
                if (Owner.isPlayer)
                    Owner.Universe.Screen?.NotificationManager?.AddColonyTargetSwitchedNotification(oldTarget, best.Planet);
            }
        }

        // the planner's own rules for a target, and no enemies known there
        bool CanSwitchTo(Planet p)
        {
            SolarSystem system = p.System;
            return CanBeColonized(p)
                && (system.HasPlanetsOwnedBy(Owner) ? StrongEnoughToClaim(system) : CanBeColonized(system))
                && !MarkForColonization.PositiveEnemyPresence(Owner, p, out _);
        }

        MarkForColonization WeakestSwitchableGoal(MarkForColonization[] goals, float longestDistance, Vector2 empireCenter,
                                                  out float weakestValue)
        {
            MarkForColonization weakest = null;
            weakestValue = float.MaxValue;
            foreach (MarkForColonization goal in goals)
            {
                if (!goal.CanSwitchTarget)
                    continue;

                float value = new PlanetRanker(Owner, goal.TargetPlanet, longestDistance, empireCenter).Value;
                if (value < weakestValue)
                {
                    weakest = goal;
                    weakestValue = value;
                }
            }

            return weakest;
        }

        /// <summary>
        /// Send colony ships to best targets;
        /// </summary>
        void CreateColonyGoals(Planet planet, int currentColonizationGoals)
        {
                Log.Info(ConsoleColor.Magenta,
                    $"Colonize {currentColonizationGoals + 1}/{DesiredColonyGoals()} | {planet} | {Owner}");

                Owner.AI.AddGoalAndEvaluate(new MarkForColonization(planet, Owner));
        }

        bool CanBeColonized(SolarSystem s)
        {
            return s.IsExploredBy(Owner)
                && !s.HasPlanetsOwnedBy(Owner)
                && s.PlanetList.Any(p => p.Habitable && p.InSafeDistanceFromRadiation())
                && !s.OwnerList.Any(o => !o.IsFaction && Owner.IsAtWarWith(o))
                && StrongEnoughToClaim(s);
        }

        bool CanBeColonized(Planet p)
        {
            return p.IsExploredBy(Owner) 
                   && p.Habitable 
                   && p.InSafeDistanceFromRadiation()
                   && p.ColonyGraceTurnsLeft(Owner) == 0
                   && (p.Owner == null 
                       || p.Owner.IsFaction && (p.Owner.ParentEmpire == null
                                                || p.Owner.ParentEmpire == Owner
                                                || Owner.IsAtWarWith(p.Owner.ParentEmpire)));
        }

        Array<Planet> GetPotentialPlanetsNonLocal(SolarSystem[] systems)
        {
            var potentialPlanets = new Array<Planet>();
            foreach (SolarSystem system in systems)
            {
                foreach (Planet p in system.PlanetList)
                    if (CanBeColonized(p))
                        potentialPlanets.Add(p);
            }
            return potentialPlanets;
        }

        Array<Planet> GetPotentialPlanetsFromOwnedSystems()
        {
            var ownedSystems = Owner.GetOwnedSystems();
            var potentialPlanets = new Array<Planet>();
            foreach (SolarSystem system in ownedSystems)
            {
                foreach (Planet p in system.PlanetList)
                    if (CanBeColonized(p) && StrongEnoughToClaim(p.System))
                        potentialPlanets.Add(p);
            }
            return potentialPlanets;
        }

        bool StrongEnoughToClaim(SolarSystem s)
        {
            return Owner.KnownEnemyStrengthIn(s) 
                * Owner.GetFleetStrEmpireMultiplier(Owner.AI.ThreatMatrix.GetStrongestHostileAt(s))
                            <= Owner.OffensiveStrength;
        }

        /// Go through the filtered planet list and rank them.
        bool GatherAllPlanetRanks(Array<Planet> planetList, Planet[] markedPlanets, Vector2 empireCenter, out Array<PlanetRanker> planetRanker)
        {
            planetRanker = new();
            if (planetList.Count == 0)
                return false;

            float longestDistance  = planetList.Last().Position.Distance(empireCenter);

            for (int i = 0; i < planetList.Count; i++)
            {
                Planet p = planetList[i];
                // The planet ranker does the ranking
                if (markedPlanets.Contains(p)) // Don't include planets we are already trying to colonize
                    continue;

                var pr = new PlanetRanker(Owner, p, longestDistance, empireCenter);
                if (pr.CanColonize)
                    planetRanker.Add(pr);
            }

            return planetRanker.Count > 0;
        }

        public void CheckClaim(Empire thievingEmpire, Relationship thiefRelationship, Planet claimedPlanet)
        {
            SolarSystem system = claimedPlanet.System;
            if (!Owner.isPlayer
                && !Owner.IsFaction
                && thievingEmpire != Owner
                && thiefRelationship.Known
                && !thiefRelationship.AtWar
                && system.HasPlanetsOwnedBy(thievingEmpire)
                && !OnlyReturnedToLostColonies(thievingEmpire, system))
            {
                bool warnedThem = thiefRelationship.WarnedSystemsList.Contains(claimedPlanet.System);
                float distanceToUs   = system.Position.SqDist(Owner.WeightedCenter);
                float distanceToThem = system.Position.SqDist(thievingEmpire.WeightedCenter) 
                                       * Owner.PersonalityModifiers.CloserToUsClaimWarn;

                bool closerToUs = thievingEmpire.isPlayer
                                  && Owner.DifficultyModifiers.ClaimTheftWithoutWarning
                                  && distanceToUs < distanceToThem;
                if (warnedThem || closerToUs)
                {
                    thiefRelationship.StoleOurColonyClaim(Owner, claimedPlanet, out bool newTheft);
                    if (thievingEmpire.isPlayer && newTheft)
                        thiefRelationship.WarnClaimThiefPlayer(claimedPlanet, Owner);
                }
            }
        }

        bool OnlyReturnedToLostColonies(Empire empire, SolarSystem system)
        {
            foreach (Planet p in system.PlanetList)
            {
                if (p.Owner == empire && !p.ReturnedWithinFullColonyGrace(empire, Owner))
                    return false;
            }

            return true;
        }

        public bool AssignScoutSystemTarget(Ship ship, out SolarSystem targetSystem)
        {
            targetSystem = Owner.Random.ItemFilter(
                ship.Universe.Systems,
                sys => ship.System != sys && sys.IsFullyExploredBy(Owner)
                    && Owner.KnownEnemyStrengthIn(sys) > 10 && sys.ShipList.Any(s => s.IsGuardian || s.Loyalty.WeArePirates));

            return targetSystem != null;
        }

        // called from the parallel ship updates
        public bool AssignExplorationTargetSystem(Ship ship, out SolarSystem targetSystem)
        {
            targetSystem = null;
            var potentials = new Array<SolarSystem>();
            var potentialHostiles = new Array<SolarSystem>();

            lock (MarkedForExploration)
            {
                for (int i = 0; i < ship.Universe.Systems.Count; i++)
                {
                    SolarSystem s = ship.Universe.Systems[i];
                    if (!s.IsFullyExploredBy(Owner) && !MarkedForExploration.Contains(s))
                    {
                        if (Owner.KnownEnemyStrengthIn(s) < 10)
                            potentials.Add(s);
                        else
                            potentialHostiles.Add(s);
                    }
                }

                if (potentials.Count == 0 && potentialHostiles.Count == 0)
                    return false; // All systems were explored or are marked by someone else

                // Sort by distance from explorer center
                potentials.Sort(s => ship.Position.SqDist(s.Position));
                potentialHostiles.Sort(s => ship.Position.SqDist(s.Position));
                potentials.AddRange(potentialHostiles); // revisit hostile not full explored lastly

                targetSystem = potentials.First();

                MarkedForExploration.Add(targetSystem);
                return true;
            }
        }

        // called from the parallel ship updates
        public void RemoveExplorationTargetFromList(SolarSystem system)
        {
            if (system != null)
                lock (MarkedForExploration)
                    MarkedForExploration.Remove(system);
        }

        public void SetMaxSystemsToCheckedDiv(int value)
        {
            MaxSystemsToCheckedDiv = value;
        }

        void ResetExpandSearchTimer()
        {
            ExpandSearchTimer = Owner.DifficultyModifiers.ExpandSearchTurns;
        }
    }
}