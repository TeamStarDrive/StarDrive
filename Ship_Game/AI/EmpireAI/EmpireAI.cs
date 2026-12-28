using Ship_Game.AI.Tasks;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using SDGraphics;
using SDUtils;
using Ship_Game.AI.Components;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.Debug;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Fleets;

// ReSharper disable once CheckNamespace
namespace Ship_Game.AI
{
    [StarDataType]
    public sealed partial class EmpireAI : IDisposable
    {
        [StarData] int NumberOfShipGoals = 6;
        [StarData] public float BuildCapacity { get; private set; }
        public float CivShipBudget => OwnerEmpire.AI.FreightBudget;
        public float AllianceBuildCapacity { get; private set; }

        UniverseState UState => OwnerEmpire.Universe;

        [StarData] readonly Empire OwnerEmpire;

        public DefensiveCoordinator DefensiveCoordinator;
        public IReadOnlyList<Goal> Goals => GoalsList;

        [StarData] readonly Array<Goal> GoalsList;
        [StarData] public ThreatMatrix ThreatMatrix;
        [StarData] public ExpansionAI.ExpansionPlanner ExpansionAI;
        [StarData] public ExpansionAI.ResearchStationPlanner ResearchStationsAI;
        [StarData] public ExpansionAI.MiningOpsPlanner MiningOpsAI;
        [StarData] public ExpansionAI.SalvageOpsPlanner SalvageOpsAI;
        [StarData] public EspionageManager EspionageManager;
        [StarData] public SpaceRoadsManager SpaceRoadsManager;
        BudgetPriorities BudgetSettings;

        // Debug settings
        public bool Disabled; // disables EmpireAI and FleetAI

        [StarDataConstructor]
        EmpireAI() {}

        public EmpireAI(Empire e)
        {
            OwnerEmpire = e;
            ThreatMatrix = new(e);
            ExpansionAI = new(OwnerEmpire);
            ResearchStationsAI = new(OwnerEmpire);
            MiningOpsAI = new(OwnerEmpire);
            SalvageOpsAI = new(OwnerEmpire);
            GoalsList = new();

            InitializeManagers(e);
            SpaceRoadsManager = new(e);
            if (OwnerEmpire.data.EconomicPersonality != null)
                NumberOfShipGoals += OwnerEmpire.data.EconomicPersonality.ShipGoalsPlus;

            if (OwnerEmpire.IsFaction && OwnerEmpire.data.IsPirateFaction)
                OwnerEmpire.SetAsPirates(this);

            if (OwnerEmpire.IsFaction && OwnerEmpire.data.IsRemnantFaction)
                OwnerEmpire.SetAsRemnants(this);

            if (!OwnerEmpire.isPlayer && OwnerEmpire.NewEspionageEnabled)
                EspionageManager = new(e);
        }

        void InitializeManagers(Empire e)
        {
            DefensiveCoordinator = new(e.Universe.CreateId(), e, "DefensiveCoordinator");
            TechChooser = new(e);
            BudgetSettings = new(e);
        }

        ~EmpireAI() { Dispose(false); }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        void Dispose(bool disposing)
        {
            DefensiveCoordinator.Dispose();
        }

        [StarDataDeserialized]
        void OnDeserialized()
        {
            InitializeManagers(OwnerEmpire);
            ScrubNullGoalSlots();
        }

        void ScrubNullGoalSlots()
        {
            if (GoalsList == null) return;
            int removed = 0;
            for (int i = GoalsList.Count - 1; i >= 0; i--)
            {
                if (GoalsList[i] == null)
                {
                    GoalsList.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0)
                Log.Warning($"{OwnerEmpire?.Name ?? "<unknown>"}: dropped {removed} null Goal slot(s) " +
                            "from GoalsList after deserialize (likely a Goal type removed/renamed since the save was written).");
        }

        public void Update()
        {
            if (Disabled) // AI has been disabled for debugging purposes
                return;

            if (!OwnerEmpire.IsFaction)
                RunManagers();
            else
                ApplyPendingChanges();

            UpdateFleetsPosAndSpeed();
            OwnerEmpire.UpdateExoticConsumpsions(); // must be done after RunManager since
                                                    // this resets data needed or managers (like mining ops num)
            for (int i = GoalsList.Count - 1; i >= 0; i--)
            {
                GoalsList[i].Evaluate();
                if (GoalsList.Count == 0)
                    break; // setting an empire as defeated within a goal clears the goals
            }
        }

        void UpdateFleetsPosAndSpeed()
        {
            foreach (Fleet fleet in OwnerEmpire.ActiveFleets)
            {
                fleet.AveragePosition();
                fleet.UpdateSpeedLimit();
            }
        }

        void RunManagers()
        {
            if (OwnerEmpire.data.IsRebelFaction || OwnerEmpire.IsDefeated)
                return;

            if (!OwnerEmpire.IsFaction)
            {
                DefensiveCoordinator.ManageForcePool();
                RunEconomicPlanner();
                ExpansionAI.RunExpansionPlanner();
                ExpansionAI.SwitchColonyGoalsToFoundPlanets();

                if (ResearchStationsAI == null)
                    ResearchStationsAI = new(OwnerEmpire);

                if (MiningOpsAI == null)
                    MiningOpsAI = new(OwnerEmpire);

                if (SalvageOpsAI == null)
                    SalvageOpsAI = new(OwnerEmpire);

                ResearchStationsAI.RunResearchStationPlanner();
                MiningOpsAI.RunMiningOpsPlanner();
                SalvageOpsAI.RunSalvageOpsPlanner();
                SpaceRoadsManager.Update();
                RunDiplomaticPlanner();
                RunResearchPlanner();

                if (OwnerEmpire.LegacyEspionageEnabled)
                    RunAgentManager();
                else if (!OwnerEmpire.isPlayer)
                    EspionageManager.Update();


                if (OwnerEmpire.Universe?.Debug == true && OwnerEmpire.Universe?.StarDate % 50 == 0)
                {
                    int techScore     = 0;
                    int totalStrength = 0;
                    int maxStrength   = 0;
                    int maxTechScore  = 0;
                    Log.Write($"------- ship list -----{OwnerEmpire.Universe?.StarDate} Ship list for {OwnerEmpire.Name}");
                    foreach (IShipDesign design in OwnerEmpire.ShipsWeCanBuildSnapshot)
                    {
                        Log.Write(ConsoleColor.Green ,$"{design.BaseHull.Role}, {design.Role}, '{design}'");
                        int strength   = (int)design.GetStrength(OwnerEmpire);
                        techScore     += design.TechsNeeded.Count;
                        totalStrength += strength;
                        maxStrength    = Math.Max(maxStrength, strength);
                        maxTechScore   = Math.Max(maxTechScore, techScore);
                    }
                    Log.Write($"ShipTechCount= {techScore} MaxShipTechs={maxTechScore} MaxShipStrength= {maxStrength}");
                    Log.Write($"PlanetBudget= {ColonyBudget:0.0}/{OwnerEmpire.TotalBuildingMaintenance:0.0} Population= {OwnerEmpire.TotalPopBillion:0.0} Planets= {OwnerEmpire.NumPlanets}");
                    Log.Write($"------- ship list -----{OwnerEmpire.Universe?.StarDate} Ship list for {OwnerEmpire.Name}");
                }
            }

            RunMilitaryPlanner();
            RunWarPlanner();
        }

        static bool LoggedNullGoalSlot;

        public void RemoveTaskFromGoals(MilitaryTask task)
        {
            if (GoalsList == null) return;
            foreach (Goal goal in Goals)
            {
                if (goal == null) { WarnNullGoalSlot(nameof(RemoveTaskFromGoals)); continue; }
                goal.RemoveTask(task);
            }
        }

        public void RemoveFleetFromGoals(Fleet fleet)
        {
            if (GoalsList == null) return;
            foreach (Goal goal in Goals)
            {
                if (goal == null) { WarnNullGoalSlot(nameof(RemoveFleetFromGoals)); continue; }
                goal.RemoveFleet(fleet);
            }
        }

        void WarnNullGoalSlot(string from)
        {
            if (LoggedNullGoalSlot) return;
            LoggedNullGoalSlot = true;
            Log.Warning($"Null Goal slot in {OwnerEmpire.Name}.GoalsList from {from}; " +
                        "defensive guard skipping. Likely mod-defined goal type that didn't deserialize.");
        }

        public void DebugRunResearchPlanner()
        {
            // unlock 5 techs with a focus on ship tech
            int shipTechCount = OwnerEmpire.ShipTechs.Count + 3;
            int wantedTechs = 3;
            for (int i = 0; i < 15 && wantedTechs > 0; i++)
            {
                OwnerEmpire.data.TechDelayTime = 2;
                RunResearchPlanner();
                OwnerEmpire.Research.Update();
                OwnerEmpire.Research.Current.Unlock(OwnerEmpire);
                OwnerEmpire.Research.Reset();
                OwnerEmpire.UpdateShipsWeCanBuild();
                if (OwnerEmpire.ShipTechs.Count > shipTechCount)
                    wantedTechs--;
            }
        }

        public Array<Planet> GetKnownPlanets(UniverseState universe)
        {
            var knownPlanets = new Array<Planet>();
            foreach (SolarSystem s in universe.Systems)
            {
                if (s.IsExploredBy(OwnerEmpire))
                    knownPlanets.AddRange(s.PlanetList);
            }
            return knownPlanets;
        }

        public void CheckColonizationClaims(Empire them, Relationship usToThem)
        {
            if (OwnerEmpire.isPlayer
                || OwnerEmpire.IsFaction
                || !usToThem.Known
                || usToThem.AtWar)
            {
                return;
            }

            if (!GetColonizationGoalsList(OwnerEmpire, out MarkForColonization[] ourColonizationGoals) ||
                !GetColonizationGoalsList(them, out MarkForColonization[] theirColonizationGoals))
            {
                return;
            }

            // Xenophobic empires will warn about claims
            // even if they decided to colonize a planet after another empire did so
            bool warnAnyway       = OwnerEmpire.IsXenophobic && usToThem.Posture != Posture.Friendly;
            Relationship themToUs = them.GetRelations(OwnerEmpire);
            foreach (MarkForColonization ourGoal in ourColonizationGoals)
            {
                Planet ourColonizeP = ourGoal.TargetPlanet;
                var system = ourColonizeP.System;
                if (usToThem.WarnedSystemsList.Contains(system))
                    continue; // Already warned them

                // Non allied empires will always warn if the system is exclusively owned by them
                bool warnExclusive = !usToThem.Treaty_Alliance && system.IsExclusivelyOwnedBy(OwnerEmpire);
                foreach (MarkForColonization theirGoal in theirColonizationGoals)
                {
                    Planet theirColonizeP = theirGoal.TargetPlanet;
                    if (theirColonizeP.System != system)
                        continue;

                    if (theirColonizeP.LostBy == them && theirColonizeP.ColonyGraceTurnsLeft(OwnerEmpire) > 0)
                        continue; // They are returning to a colony they just lost

                    if (DetectAndWarn(theirGoal, warnExclusive))
                    {
                        if (system.HasPlanetsOwnedBy(them)
                            && theirColonizeP.System == them.Capital?.System
                            && theirColonizeP != ourColonizeP
                            && !warnAnyway)
                        {
                            continue; // They already have colonies in this system and targeting a different planet, or its their home system
                        }

                        if (them.isPlayer)
                            DiplomacyScreen.Show(OwnerEmpire, "Claim System", system);

                        usToThem.WarnedSystemsList.AddUnique(system);
                    }
                }
            }

            bool GetColonizationGoalsList(Empire empire, out MarkForColonization[] planetList)
            {
                planetList = empire.AI.ExpansionAI.GetColonizationGoals();
                return planetList.Length > 0;
            }

            bool DetectAndWarn(Goal goal, bool warnExclusive)
            {
                if (goal.FinishedShip?.KnownByEmpires.KnownBy(OwnerEmpire) == true || OwnerEmpire.Random.RollDice(DetectChanceByTreaty()))
                {
                    // Detected their colonization efforts
                    if (warnExclusive || warnAnyway)
                        return true;

                    if (themToUs.WarnedSystemsList.Contains(goal.TargetPlanet.System))
                        return false; // They warned us, so no need to warn them

                    // If they stole planets from us, we will value our targets more.
                    // If we have more max pop then them, we will cut them some slack and vice versa
                    // If we have nice relations, we will cut them some slack as well
                    // If the planet is closer to them, consider that as well
                    Planet p = goal.TargetPlanet;
                    float sqDistToUs = p.System.Position.SqDist(OwnerEmpire.WeightedCenter);
                    float sqDistToThem = p.System.Position.SqDist(them.WeightedCenter);
                    float distRatio = (sqDistToThem / sqDistToUs.LowerBound(1)).Clamped(0.1f, 3);
                    float popRatio = them.MaxPopBillion / OwnerEmpire.MaxPopBillion.LowerBound(1);
                    float valueToUs = p.ColonyPotentialValue(OwnerEmpire) * (usToThem.NumberStolenClaims + 1)
                        * popRatio * distRatio * ValueToUsMultiplerByRelations();
                    float valueToThem = p.ColonyPotentialValue(them);
                    float ratio = valueToUs / valueToThem.LowerBound(1);

                    return ratio > OwnerEmpire.PersonalityModifiers.ColonizationClaimRatioWarningThreshold;
                }

                return false;
            }

            float ValueToUsMultiplerByRelations()
            {
                float multiplier = 1;
                if      (usToThem.Treaty_Alliance)    multiplier = 0.25f;
                else if (usToThem.Treaty_OpenBorders) multiplier = 0.5f;
                else if (usToThem.Treaty_Trade)       multiplier = 0.75f;
                return multiplier;
            }

            float DetectChanceByTreaty()
            {
                float chance = 0.075f;
                if      (usToThem.Treaty_Alliance)    chance = 0.75f;
                else if (usToThem.Treaty_OpenBorders) chance = 0.5f;
                else if (usToThem.Treaty_Trade)       chance = 0.25f;
                else if (usToThem.Treaty_NAPact)      chance = 0.15f;
                return chance;

            }
        }

        public void TriggerRefit()
        {
            if (OwnerEmpire.isPlayer)
                return;

            foreach (Fleet fleet in OwnerEmpire.ActiveFleets)
                fleet.RefitCheckOnNewTech();

            var offPool = OwnerEmpire.EmpireShips.OwnedShips;
            for (int i = offPool.Length - 1; i >= 0; i--)
            {
                Ship ship = offPool[i];
                if (ship.Fleet != null || !MayRefit(ship))
                    continue;

                IShipDesign newShip = ShipBuilder.PickShipToRefit(ship, OwnerEmpire);
                if (newShip != null)
                    StartRefit(ship, newShip);
            }
        }

        // no enemies near, no priority order or target, and a ship the AI refits: no freighter, station, colony or work ship
        static bool MayRefit(Ship ship)
        {
            return !ship.AI.BadGuysNear
                && !ship.IsFreighter
                && !ship.AI.HasPriorityOrder
                && !ship.AI.HasPriorityTarget
                && ship.CanBeRefitted
                && !ship.IsResearchStation
                && !ship.IsMiningStation
                && !ship.IsHabitat
                && !ship.IsSalvageShip
                && !ship.IsMiningShip
                && !ship.ShipData.IsColonyShip
                && !ship.IsConstructor;
        }

        void StartRefit(Ship ship, IShipDesign newShip)
        {
            AddGoalAndEvaluate(new RefitShip(ship, newShip, OwnerEmpire));
            foreach (Planet p in OwnerEmpire.GetPlanets())
                p.Construction.RefitShipsBeingBuilt(ship, newShip);
        }

        public void AddScrapShipGoal(Ship ship, bool immediateScuttle, bool refund = true)
        {
            AddGoalAndEvaluate(new ScrapShip(ship, OwnerEmpire, immediateScuttle) { NoRefund = !refund });
        }

        public void AddPlanetaryRearmGoal(Ship ship, Planet p, Ship existingSupplyShip = null)
        {
            if (existingSupplyShip == null)
                AddGoal(new RearmShipFromPlanet(ship, p, OwnerEmpire));
            else
                AddGoal(new RearmShipFromPlanet(ship, existingSupplyShip, p, OwnerEmpire));
        }

        public void CancelColonization(Planet p)
        {
            Goal goal = FindGoal(g => g.IsColonizationGoal(p));
            if (goal != null)
            {
                (goal as MarkForColonization)?.OurColonyShip?.AI.OrderOrbitNearest(true);
                goal.PlanetBuildingAt?.Construction.Cancel(goal);
                RemoveGoal(goal);
            }
        }

        public void CancelResearchStation(Planet p)
        {
            Goal stationGoal = FindGoal(g => g.IsResearchStationGoal(p));
            if (stationGoal != null)
                RemoveGoal(stationGoal);

            Goal constructionGoal = FindGoal(g => g.IsBuildingOrbitalFor(p) && g.Build.Template.IsResearchStation);
            if (constructionGoal != null)
            {
                constructionGoal.FinishedShip?.AI.OrderScrapShip();
                constructionGoal.PlanetBuildingAt?.Construction.Cancel(constructionGoal);
                RemoveGoal(constructionGoal);
            }
        }

        public void CancelMiningStation(Planet p)
        {
            Goal stationGoal = FindGoal(g => g.IsMiningOpsGoal(p) && g.TargetShip == null);
            if (stationGoal != null)
                RemoveGoal(stationGoal);

            Goal constructionGoal = FindGoal(g => g.IsBuildingOrbitalFor(p) && g.Build.Template.IsMiningStation);
            if (constructionGoal != null)
            {
                constructionGoal.FinishedShip?.AI.OrderScrapShip();
                constructionGoal.PlanetBuildingAt?.Construction.Cancel(constructionGoal);
                RemoveGoal(constructionGoal);
            }
        }

        // a salvage station a save still holds on order is never built: its queue item is canceled and a constructor on its way scrapped
        public void CancelSalvageStationBuilds()
        {
            Goal[] builds = GoalsList.Filter(g => g is BuildOrbital && g.ToBuild?.IsSalvageStation == true);
            for (int i = 0; i < builds.Length; ++i)
            {
                builds[i].FinishedShip?.AI.OrderScrapShip();
                builds[i].PlanetBuildingAt?.Construction.Cancel(builds[i]);
                RemoveGoal(builds[i]);
            }
        }

        public IReadOnlyList<Goal> SearchForGoals(GoalType type)
        {
            var goals = new Array<Goal>();
            for (int i = 0; i < GoalsList.Count; i++)
            {
                Goal goal = GoalsList[i];
                if (goal.Type == type)
                    goals.Add(goal);
            }
            return goals;
        }

        public int NumTroopGoals() => GoalsList.Filter(g => g.Type == GoalType.BuildTroop).Length;

        public bool AnyProjectorBridgeGoalTargetingSystem(SolarSystem system, Empire loyalty)
            => GoalsList.Any(g => g.Type == GoalType.ProjectorBridge
               && g.BuildPosition.InRadius(system.Position, loyalty.AI.SpaceRoadsManager.ProjectorBridgeRadiusThreshold * 1.025f));

        public bool HasGoal(GoalType type)
        {
            for (int i = 0; i < GoalsList.Count; ++i)
                if (GoalsList[i].Type == type) return true;
            return false;
        }

        public bool HasGoal(Goal goal)
        {
            for (int i = 0; i < GoalsList.Count; ++i)
                if (GoalsList[i] == goal) return true;
            return false;
        }

        public bool HasGoal(GoalType type, Ship oldShip)
        {
            for (int i = 0; i < GoalsList.Count; ++i)
                if (GoalsList[i] is { } g && g.Type == type && g.OldShip == oldShip) return true;
            return false;
        }

        public bool HasGoal(Predicate<Goal> predicate)
        {
            return GoalsList.Any(predicate);
        }

        public Goal FindGoal(Predicate<Goal> predicate)
        {
            return GoalsList.Find(predicate);
        }

        public Goal[] FindGoals(Predicate<Goal> predicate)
        {
            return GoalsList.Filter(predicate);
        }

        public T[] FindGoals<T>() where T : Goal
        {
            return GoalsList.FilterSelect(g => g is T, g => (T)g);
        }

        public V[] SelectFromGoals<T, V>(Func<T, V> selector) where T : Goal
        {
            return GoalsList.FilterSelect(g => g is T, g => selector((T)g));
        }

        public int CountGoals(Predicate<Goal> predicate)
        {
            return GoalsList.Count(predicate);
        }

        // GoalsList is owned by the simulation thread (it's iterated & evaluated in Update()).
        // Any caller NOT on the sim thread must not mutate it directly or the sim thread's
        // snapshot reads a torn slot (null) -> NRE. Off-thread callers are the UI windows
        // (build/scrap/refit) and the parallel ship-update path (Ship.Update -> Die ->
        // AddGoalAndEvaluate runs on a Parallel.For worker). Marshal those onto the sim thread
        // via the pending-action queue; sim-thread callers (the common case) run inline with no
        // closure allocation, so ordering and hot-path performance are preserved.
        UniverseScreen MarshalScreen => UState?.Screen is { IsOnSimThread: false } s ? s : null;

        public void AddGoal(Goal goal)
        {
            if (MarshalScreen is { } screen)
                screen.RunOnSimThread(() => GoalsList.Add(goal));
            else
                GoalsList.Add(goal);
        }

        public void AddGoalAndEvaluate(Goal goal)
        {
            if (MarshalScreen is { } screen)
                screen.RunOnSimThread(() => { GoalsList.Add(goal); goal.Evaluate(); });
            else
            {
                GoalsList.Add(goal);
                goal.Evaluate();
            }
        }

        public void RemoveGoal(Goal goal)
        {
            if (MarshalScreen is { } screen)
                screen.RunOnSimThread(() => { goal.OnRemoved(); GoalsList.Remove(goal); });
            else
            {
                goal.OnRemoved();
                GoalsList.Remove(goal);
            }
        }

        public void ClearGoals()
        {
            // Fire per-goal cleanup so universe-state registrations (e.g. portal-system
            // cache) released — RemoveGoal is otherwise the sole chokepoint.
            for (int i = 0; i < GoalsList.Count; ++i)
                GoalsList[i]?.OnRemoved();
            GoalsList.Clear();
        }

        public void FindAndRemoveGoal(GoalType type, Predicate<Goal> removeIf)
        {
            for (int i = 0; i < GoalsList.Count; ++i)
            {
                Goal g = GoalsList[i];
                if (g.Type == type && removeIf(g))
                {
                    RemoveGoal(g);
                    return;
                }
            }
        }

        public void DebugDrawTasks(ref DebugTextBlock debug, Empire enemy, bool warTasks)
        {
            var prioritizedTasks = TaskList.Sorted(t => t.Priority);
            for (int i = 0; i < prioritizedTasks.Length; i++)
            {
                MilitaryTask task = prioritizedTasks[i];
                if (warTasks && (!task.IsWarTask || task.TargetEmpire != enemy))
                    continue;

                task.DebugDraw(ref debug);
            }
        }
    }
}