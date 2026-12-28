using Ship_Game.Fleets;
using Ship_Game.Ships;
using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.AI.Tasks
{
    public partial class MilitaryTask
    {
        [StarData] public int FleetCount = 1;
        [StarData] public float Completeness = 1f;
        RequisitionStatus ReqStatus = RequisitionStatus.None;

        float GetHostileStrengthAtAO()
        {
            // RedFox: I removed ClampMin(minimumStrength) because this was causing infinite
            //         Create-Destroy-Create loop of ClearAreaOfEnemies MilitaryTasks
            //         Lets just report what the actual strength is.
            return GetHostileStrengthAt(AO, AORadius);
        }
        float GetHostileStrengthAt(Vector2 pos, float radius)
        {
            return Owner.AI.ThreatMatrix.GetHostileStrengthAt(pos, radius);
        }

        // a planet nobody has owned yet has no level
        int TargetLevel => TargetPlanet.Level.LowerBound(1);

        // the troops asked for a planet count its ground strength times its level, so more come for a developed world,
        // and the landing crafts its air defense is expected to shoot down
        private int GetTargetPlanetGroundStrength(int minimumStrength)
        {
            float strength = (TargetPlanet.GetGroundStrengthOther(Owner) * TargetPlanet.InvasionResistance * TargetLevel).LowerBound(minimumStrength);
            return (int)(strength * AirDefense.LossFactor(TargetPlanet, Owner));
        }

        public const int LeastInvasionSquads = 4;
        const int LeastTroopStrengthOffEnemyPlanets = 40;

        public static int LeastInvasionTroopStrength(Empire empire)
            => empire.GetTypicalTroopStrength() * LeastInvasionSquads;

        int LeastTroopStrengthFor(Planet target)
            => target.Owner != null && target.Owner != Owner
                ? LeastInvasionTroopStrength(Owner)
                : LeastTroopStrengthOffEnemyPlanets;

        Array<Troop> GetTroopsOnPlanets(Vector2 rallyPoint, float strengthNeeded, out float totalStrength,
                                        bool troopPriorityHigh)
        {
            var potentialTroops = new Array<Troop>();
            totalStrength = 0;
            if (strengthNeeded <= 0) return potentialTroops;

            var defenseDict     = Owner.AI.DefensiveCoordinator.DefenseDict;
            var troopSystems    = Owner.GetOwnedSystems().Sorted(dist => dist.Position.SqDist(rallyPoint));
            
            for (int x = 0; x < troopSystems.Length; x++)
            {
                SolarSystem system = troopSystems[x];

                if (!defenseDict.TryGetValue(system, out SystemCommander sysCom)
                    || !sysCom.IsEnoughTroopStrength && !troopPriorityHigh)
                {
                    continue;
                }
                
                for (int i = 0; i < system.PlanetList.Count; i++)
                {
                    Planet planet = system.PlanetList[i];
                    if (planet.Owner != Owner || planet.RecentCombat || planet.SpaceCombatNearPlanet) 
                        continue;

                    float planetMinStr                 = sysCom.PlanetTroopMin(planet);
                    float planetDefendingTroopStrength = planet.GetDefendingTroopCount();
                    float maxCanTake                   = troopPriorityHigh && !planet.System.HostileForcesPresent(Owner)
                        ? 5 
                        : (planetDefendingTroopStrength - (planetMinStr - 3)).LowerBound(0);

                    if (maxCanTake > 0)
                    {
                        potentialTroops.AddRange(planet.GetEmpireTroops(Owner, (int)maxCanTake));
                        totalStrength = potentialTroops.Sum(t => t.ActualStrengthMax);
                        if (strengthNeeded <= totalStrength)
                            break;
                    }
                }

                if (potentialTroops.Count > 50)
                {
                    break;
                }
            }

            return potentialTroops;
        }

        void CreateFleet(Array<Ship> ships, string name)
        {
            Fleet = Owner.CreateFleet(Owner.CreateFleetKey(), name);
            Fleet.FleetTask = this;
            foreach (Ship ship in ships)
            {
                ship.RemoveFromPoolAndFleet(clearOrders: true);
                Fleet.AddShip(ship);
            }

            Fleet.AutoArrange();
        }

        public void CreateRemnantFleet(Empire remnants, Ship ship, string name, out Fleet newFleet)
        {
            Fleet = newFleet = remnants.CreateFleet(remnants.CreateFleetKey(), name);
            newFleet.FleetTask = this;
            ship.AI.ClearOrders();
            newFleet.AddShip(ship);
        }

        private bool AreThereEnoughTroopsToInvade(float invasionTroopStrength, out Array<Troop> troopsOnPlanetNeeded,
                                                  Vector2 rallyPoint, bool troopPriorityHigh = false)
        {
            troopsOnPlanetNeeded = new Array<Troop>();
            if (NeededTroopStrength <= 0)
                return true;

            if (invasionTroopStrength < NeededTroopStrength)
            {
                troopsOnPlanetNeeded   = GetTroopsOnPlanets(rallyPoint, NeededTroopStrength, out float planetsTroopStrength, troopPriorityHigh);
                invasionTroopStrength += planetsTroopStrength;
            }
            return invasionTroopStrength >= NeededTroopStrength;
        }

        /// <summary>
        /// The concept here is to calculate how much bomb power is needed.
        /// this set into minutes of bombing. 
        /// </summary>
        /// <returns></returns>
        private int BombTimeNeeded()
        {
            //ground landing spots. if we dont have a significant space to land troops. create them. 
            int bombTime =  TargetPlanet.TotalDefensiveStrength * TargetLevel / 20  ;

            //shields are a real pain. this may need a lot more code to deal with. 
            bombTime += (int)TargetPlanet.ShieldStrengthMax / 50;
            bombTime += AirDefense.BombMinutesAgainst(TargetPlanet, Owner);
            return bombTime;
        }

        // glassing bombs out the ground defenses, times the planet's level, and its people
        int GlassBombTimeNeeded()
            => (TargetPlanet.TotalDefensiveStrength * TargetLevel / 5).LowerBound(5) + (int)Math.Ceiling(TargetPlanet.PopulationBillion) * 2;

        void RequisitionDefenseForce()
        {
            if (!Owner.IsSystemUnderThreatForUs(TargetSystem) 
                && !Owner.IsSystemUnderThreatForAllies(TargetSystem)
                && !TargetSystem.DangerousForcesPresent(Owner))
            {
                EndTask();
                return;
            }

            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            AO = TargetPlanet?.Position ?? AO;
            EnemyStrength = Owner.KnownEnemyStrengthIn(TargetSystem).LowerBound(EnemyStrength);
            UpdateMinimumTaskForceStrength();
            if (CreateTaskFleet(Completeness) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionClaimForce()
        {
            if (TargetPlanet.Owner != null
                && TargetPlanet.Owner != Owner.Universe.Unknown && !TargetPlanet.Owner.data.IsRebelFaction)
            {
                Owner.GetRelations(TargetPlanet.Owner, out Relationship rel);
                if (rel != null && !rel.AtWar)
                {
                    EndTask();
                    return;
                }
            }

            if (AO.AlmostZero())
                throw new Exception("AO cannot be empty");

            if (Owner.ShipsReadyForFleet.CurrentUseableFleets < 0)
                return;

            int requiredTroopStrength = 0;
            if (TargetPlanet != null)
            {
                AO = TargetPlanet.Position;
                requiredTroopStrength = (int)(TargetPlanet.GetGroundStrengthOther(Owner) * TargetPlanet.InvasionResistance) - (int)TargetPlanet.GetGroundStrength(Owner);
                EnemyStrength = (Owner.KnownEnemyStrengthIn(TargetPlanet.System) + TargetPlanet.BuildingGeodeticOffense).LowerBound(100);
                UpdateMinimumTaskForceStrength();
            }

            if (requiredTroopStrength > 0) // If we need troops, we must have a minimum
                requiredTroopStrength = requiredTroopStrength.LowerBound(LeastTroopStrengthFor(TargetPlanet));

            InitFleetRequirements(minFleetStrength: MinimumTaskForceStrength, minTroopStrength: requiredTroopStrength, minBombMinutes: 0);
            float battleFleetSize = MinimumTaskForceStrength < 100 ? 0 : 1f;
            if (CreateTaskFleet(Completeness * battleFleetSize, true) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionGuardBeforeColonize()
        {
            if (TargetPlanet.Owner != null ||
                Owner.KnownEnemyStrengthIn(TargetPlanet.System)
                > MinimumTaskForceStrength / Owner.GetFleetStrEmpireMultiplier(TargetEmpire))
            {
                EndTask();
                return;
            }

            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            InitFleetRequirements(MinimumTaskForceStrength, minTroopStrength: 0, minBombMinutes: 0);
            if (CreateTaskFleet(0.1f) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionAssaultPirateBase()
        {
            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            if (TargetShip == null || !TargetShip.Active)
            {
                EndTask();
                return;
            }

            EnemyStrength = GetHostileStrengthAt(TargetShip.Position, 40000).LowerBound(100);

            UpdateMinimumTaskForceStrength();
            InitFleetRequirements(MinimumTaskForceStrength, minTroopStrength: 0, minBombMinutes: 0);
            if (CreateTaskFleet(Completeness, false) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionDefendVsRemnants()
        {
            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            if (TargetPlanet.Owner != Owner || TargetEmpire == null
                || TargetEmpire.AI.GetRemnantEngagementGoalsFor(TargetPlanet).Length == 0)
            {
                EndTask();
                return;
            }

            float raidStrength = MinimumTaskForceStrength;
            float wanted = raidStrength.UpperBound(MinimumStrengthUpperBoundByImportance());
            float divider = (Owner.TotalPopBillion / 30).LowerBound(1);
            InitFleetRequirements(wanted / divider, minTroopStrength: 0, minBombMinutes: 0);

            if (CreateTaskFleet(Completeness) == RequisitionStatus.Complete)
            {
                Owner.AI.AddGoal(new DefendVsRemnants(TargetPlanet, TargetPlanet.Owner, Fleet));
                NeedEvaluation = false;
            }

            MinimumTaskForceStrength = raidStrength;
        }

        void RequisitionExplorationForce()
        {
            if (!PlanetLeftToExplore)
            {
                EndTask();
                return;
            }

            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            AO = TargetPlanet.Position;
            AORadius = TargetPlanet.System.Radius;
            float buildingGeodeticOffense = TargetPlanet.Owner != Owner ? TargetPlanet.BuildingGeodeticOffense : 0;
            // what the task asks falls at most to half of what it asked the time before
            float knownStrength = GetHostileStrengthAtAO();
            float askedBefore = float.IsFinite(EnemyStrength) ? EnemyStrength : 0f;
            float wantedStrength = (float.IsFinite(knownStrength) ? knownStrength : 0f).LowerBound(askedBefore * 0.5f).LowerBound(100);
            EnemyStrength = wantedStrength;

            float minTroopStr = TargetPlanet.Owner == null ? 10 : (TargetPlanet.GetGroundStrengthOther(Owner) * TargetPlanet.InvasionResistance).LowerBound(LeastTroopStrengthFor(TargetPlanet));
            UpdateMinimumTaskForceStrength(buildingGeodeticOffense);
            InitFleetRequirements(MinimumTaskForceStrength, (int)minTroopStr, minBombMinutes: 0);
            EnemyStrength = wantedStrength;
            float battleFleetSize = MinimumTaskForceStrength < 100 ? 0.1f : 1f;
            if (CreateTaskFleet(Completeness * battleFleetSize, true) == RequisitionStatus.Complete)
            {
                NeedEvaluation = false;
            }
        }

        void RequisitionAssaultForces()
        {
            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            Empire enemy = TargetPlanet.Owner;
            if (enemy == null 
                || enemy == Owner 
                || Owner.IsPeaceTreaty(enemy) 
                || !Owner.IsEmpireHostile(enemy) && !Owner.IsPreparingForWarWith(enemy) )
            {
                EndTask();
                return;
            }

            AO = TargetPlanet.Position;
            float geodeticOffense = TargetPlanet.BuildingGeodeticOffense;
            float lowerBound = GetMinimumStrLowerBound(geodeticOffense, enemy);
            EnemyStrength = (GetHostileStrengthAtAO() + geodeticOffense).LowerBound(EnemyStrength);

            UpdateMinimumTaskForceStrength(lowerBound);
            InitFleetRequirements(MinimumTaskForceStrength, minTroopStrength: LeastTroopStrengthFor(TargetPlanet), minBombMinutes: 3);
            if (CreateTaskFleet(Completeness, true) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionGlassForce()
        {
            Empire enemy = TargetPlanet.Owner;
            if (!Owner.CanBuildBombers 
                || enemy == null 
                || enemy == Owner 
                || Owner.IsPeaceTreaty(TargetPlanet.Owner) 
                || !Owner.IsEmpireHostile(TargetPlanet.Owner))
            {
                EndTask();
                return;
            }

            if (AO.AlmostZero())
                Log.Error($"no area of operation set for task: {Type}");

            AO = TargetPlanet.Position;
            float geodeticOffense = TargetPlanet.BuildingGeodeticOffense;
            float lowerBound      = GetMinimumStrLowerBound(geodeticOffense, enemy);
            EnemyStrength         = (GetHostileStrengthAtAO() + geodeticOffense).LowerBound(EnemyStrength);

            UpdateMinimumTaskForceStrength(lowerBound);
            InitFleetRequirements(minFleetStrength: MinimumTaskForceStrength, minTroopStrength: 0, minBombMinutes: GlassBombTimeNeeded());

            if (CreateTaskFleet(Completeness) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        void RequisitionInvestigation()
        {
            UpdateMinimumTaskForceStrength();
            InitFleetRequirements(minFleetStrength: MinimumTaskForceStrength, minTroopStrength: 0, minBombMinutes: 0);
            if (CreateTaskFleet(Completeness) == RequisitionStatus.Complete)
                NeedEvaluation = false;
        }

        float GetMinimumStrLowerBound(float geodeticOffense, Empire enemy)
        {
            float initialStr     = geodeticOffense + Owner.KnownEmpireStrength(enemy) / 10;
            float enemyStrNearby = geodeticOffense + GetKnownEnemyStrInClosestSystems(TargetPlanet.System, Owner, enemy);
            // Todo advanced tasks also get multiplier;
            float multiplier     = Type == TaskType.StrikeForce || Type == TaskType.StageFleet ? 2 : 1; 
            return initialStr.LowerBound(enemyStrNearby).LowerBound(Owner.OffensiveStrength/10) * multiplier;
        }

        public bool ForceTooWeakToGoIn(float fleetStrength)
        {
            float enemyNear;
            if (Type == TaskType.DefendClaim && TargetPlanet?.System is { } system)
            {
                // no claim fleet is formed or taken against the hostiles known anywhere in the claimed system unless it can take them on whole
                enemyNear = Owner.AI.ThreatMatrix.GetWeightedHostileStrengthAt(system.Position, system.Radius);
            }
            else if (Type is TaskType.StrikeForce or TaskType.AssaultPlanet && Owner.IsEmpireAttackable(TargetPlanet?.Owner))
            {
                enemyNear = Owner.AI.ThreatMatrix.GetWeightedHostileStrengthAt(AO, Ship_Game.Fleets.Fleet.AssaultEnemyScanRadius);
            }
            else if (Type == TaskType.ClearAreaOfEnemies)
            {
                // no defense fleet is formed that would give up its fight on its first update
                enemyNear = Owner.AI.ThreatMatrix.GetWeightedHostileStrengthAt(AO, AORadius) * Ship_Game.Fleets.Fleet.ClearAreaEnemyShare;
            }
            else
            {
                return false;
            }

            if (Ship_Game.Fleets.Fleet.CanTakeWeightedFight(Owner, fleetStrength, enemyNear))
                return false;

            Log.Info($"{Owner.Name} TaskForce {GetFleetName()} not formed, outmatched Strength={fleetStrength} EnemyNear={enemyNear} Target={TargetPlanet?.Name ?? TargetSystem?.Name}");
            return true;
        }

        void UpdateMinimumTaskForceStrength(float lowerBound = 0)
        {
            if (EnemyStrength.AlmostEqual(100) && TargetShip != null)
                EnemyStrength += TargetShip.BaseStrength;

            MinimumTaskForceStrength = EnemyStrength.LowerBound(lowerBound) *  Owner.GetFleetStrEmpireMultiplier(TargetEmpire);
            MinimumTaskForceStrength = MinimumTaskForceStrength.UpperBound(MinimumStrengthUpperBoundByImportance());

            float lifeTimeMax = LifeTimeMax;
            float goalLifeTime = Goal?.LifeTime ?? 0;
            MinimumTaskForceStrength *= (lifeTimeMax - goalLifeTime).LowerBound(lifeTimeMax*0.5f) / lifeTimeMax;
        }

        float LifeTimeMax => IsWarTask ? Owner.PersonalityModifiers.WarTasksLifeTime : 10;

        // an empire that builds bombers waits for them through the first half of the task's life: for all the bombing a planet with guns needs, half of it for one without
        bool WaitsForBombers(int bombSecs)
        {
            if (!Owner.CanBuildBombers || Goal == null || Goal.LifeTime >= LifeTimeMax * 0.5f)
                return false;
            float wanted = TargetPlanet?.GunReach() > 0f ? TaskBombTimeNeeded : TaskBombTimeNeeded * 0.5f;
            return bombSecs < wanted;
        }

        float MinimumStrengthUpperBoundByImportance()
        {
            float minStr;
            switch (Importance)
            {
                default:
                case MilitaryTaskImportance.Normal:    minStr = MinimumTaskForceStrength;       break;
                case MilitaryTaskImportance.Important: minStr = Owner.OffensiveStrength * 0.5f; break;
            }

            return minStr * GetBuildCapacityMultiplier();
        }

        // If our build capacity is better, limit the minimum str needed so we will have some left for more fleets
        float GetBuildCapacityMultiplier()
        {
            if (TargetEmpire == null || TargetEmpire.IsFaction)
                return 1f;

            float ownerBuildCapacity = Owner.AI.BuildCapacity;
            float enemyBuildCapacity = TargetEmpire.AI.BuildCapacity;
            if (ownerBuildCapacity <= 0f || enemyBuildCapacity <= 0f)
                return 1f; // a capacity of 0 is one not yet set, before that empire's budget has run, so the strength stays as asked
            return (enemyBuildCapacity / ownerBuildCapacity).UpperBound(1);
        }

        string GetFleetName()
        {
            switch (Type)
            {
                default:                            return "General Fleet";
                case TaskType.StrikeForce:          return "Strike Fleet";
                case TaskType.AssaultPlanet:        return "Invasion Fleet";
                case TaskType.GlassPlanet:          return "Doom Fleet";
                case TaskType.Exploration:          return $"Exploration Force - {TargetPlanet.Name}";
                case TaskType.DefendVsRemnants:     return "Defense Task Force";
                case TaskType.AssaultPirateBase:    return "Assault Fleet";
                case TaskType.GuardBeforeColonize:  return "Pre-Colonization Force";
                case TaskType.DefendClaim:          return "Scout Fleet";
                case TaskType.ClearAreaOfEnemies:   return "Defensive Fleet";
                case TaskType.InhibitorInvestigate: return "Investigation Fleet";
                case TaskType.StageFleet when TargetEmpire.isPlayer && Owner.Universe.P.Difficulty > GameDifficulty.Normal: return "Investigation Fleet";
                case TaskType.StageFleet:           return "Stage Fleet";
            }
        }

        /// <summary>
        /// this creates a task fleet from task parameters.
        /// AO, EnemyStrength, NeededTroopStrength, TaskBombTimeNeeded
        /// </summary>
        /// <param name="battleFleetSize">The ratio of a full fleet required. Best to keep this low. 
        /// a full fleet is each role count in the fleet ratios being fulfilled.
        /// if a full fleet is not found but the needed strength is found it will create a fleet
        /// slightly larger than needed.
        /// technically the enemy strength requirement could be 0 and fleetSize set 1 and it would bring
        /// as close to a main battle fleet as it can.
        /// </param>
        /// <returns>The return is either complete for success or the type of failure in fleet creation.</returns>
        RequisitionStatus CreateTaskFleet(float battleFleetSize, bool highTroopPriority = false)
        {
            // where the fleet will gather after requisition before moving to target AO.
            Planet rallyPoint = TargetPlanet ?? Owner.FindNearestRallyPoint(AO); 
            if (rallyPoint == null)
                return ReqStatus = RequisitionStatus.NoRallyPoint;

            if (Owner.KeepsFleets)
            {
                if (UsesKeptFleets(Type))
                    return ReqStatus = FindKeptForce(rallyPoint, battleFleetSize, highTroopPriority);

                if (IdleFleetForSmallTask() is { } idle)
                    return ReqStatus = TakeKeptForce(idle, null, rallyPoint, highTroopPriority);
            }

            if (!RoomForMoreFleets())
                return ReqStatus = RequisitionStatus.NotEnoughAvailableFleets;

            return ReqStatus = FormFleetFromPool(rallyPoint, battleFleetSize, highTroopPriority, WantedNumberOfFleets());
        }

        // a new fleet of pool ships, the troops it lacks gathered from planets
        RequisitionStatus FormFleetFromPool(Planet rallyPoint, float battleFleetSize, bool highTroopPriority, int wantedFleets,
                                            bool endIfOutmatched = true)
        {
            FleetShips fleetShips = Owner.ShipsReadyForFleet;
            fleetShips.WantedFleetCompletePercentage = battleFleetSize;
            RequisitionStatus needs = CheckSupportNeeds(fleetShips, forceBombSecs: 0, forceTroopStrength: 0f, rallyPoint,
                                                        highTroopPriority, out Array<Troop> troopsOnPlanets);
            if (needs != RequisitionStatus.Complete)
                return needs;

            TaskForce = fleetShips.ExtractShipSet(MinimumTaskForceStrength, troopsOnPlanets, wantedFleets, this,
                                                  out int fleetSetsGot, out bool outmatched);
            if (outmatched)
            {
                if (endIfOutmatched)
                    EndTask();
                return RequisitionStatus.NotEnoughShipStrength;
            }

            if (TaskForce.IsEmpty)
                return RequisitionStatus.FailedToCreateAFleet;

            Log.Info($"{Owner.Name} Formed TaskForce {GetFleetName()} NumShips={TaskForce.Count} Strength={GetTaskForceStrength()} MinStrength={MinimumTaskForceStrength}");
            CreateFleet(TaskForce, GetFleetName());
            fleetShips.RemoveUsableFleets(fleetSetsGot);
            return RequisitionStatus.Complete;
        }

        // the pool and planets have the bombing and troops the force lacks, troops making up for missing bombing unless the task waits for bombers
        RequisitionStatus CheckSupportNeeds(FleetShips pool, int forceBombSecs, float forceTroopStrength, Planet rallyPoint,
                                            bool highTroopPriority, out Array<Troop> troopsOnPlanets)
        {
            troopsOnPlanets = new Array<Troop>();
            int bombSecs = pool.BombSecsAvailable + forceBombSecs;
            if (WaitsForBombers(bombSecs))
                return RequisitionStatus.NotEnoughBomberStrength;

            if (NeededTroopStrength > 0)
            {
                CoverMissingBombingWithTroops(bombSecs);
                if (!AreThereEnoughTroopsToInvade(pool.InvasionTroopStrength + forceTroopStrength, out troopsOnPlanets,
                                                  rallyPoint.Position, highTroopPriority))
                {
                    return RequisitionStatus.NotEnoughTroopStrength;
                }
            }
            else if (TaskBombTimeNeeded > bombSecs)
            {
                return RequisitionStatus.NotEnoughBomberStrength;
            }
            return RequisitionStatus.Complete;
        }

        // the bombing time the bombers cannot cover is made up with troops, at a standard troop strength of 10,
        // all but the time asked against air defense, whose losses the troops asked already count
        void CoverMissingBombingWithTroops(int bombSecsAvailable)
        {
            int bombDeficit = (TaskBombTimeNeeded - bombSecsAvailable).LowerBound(0);
            int airDefense = TargetPlanet != null ? AirDefense.BombMinutesAgainst(TargetPlanet, Owner) : 0;
            NeededTroopStrength += (bombDeficit - airDefense).LowerBound(0) * 10;
            TaskBombTimeNeeded -= bombDeficit;
        }

        float GetTaskForceStrength()
        {
            return TaskForce.Sum(s => s.GetStrength());
        }
            
        // troops still aboard the fleet count toward the planet's need, so only what they fall short of is gathered
        public bool GetMoreTroops(Planet p, out Array<Ship> moreTroops, float troopStrengthAboard = 0f)
        {
            Planet previousTarget = TargetPlanet;
            if (GatherMoreTroops(p, out moreTroops, troopStrengthAboard))
                return true;

            TargetPlanet = previousTarget;
            return false;
        }

        bool GatherMoreTroops(Planet p, out Array<Ship> moreTroops, float troopStrengthAboard)
        {
            moreTroops = new Array<Ship>();
            if (p == null)
                return false;

            TargetPlanet = p;
            NeededTroopStrength = (int)(GetTargetPlanetGroundStrength(LeastTroopStrengthFor(p)) * Owner.DifficultyModifiers.EnemyTroopStrength);
            float wanted = NeededTroopStrength - troopStrengthAboard;
            if (wanted <= 0f || !AreThereEnoughTroopsToInvade(Owner.ShipsReadyForFleet.InvasionTroopStrength + troopStrengthAboard, out _, TargetPlanet.Position, true))
                return false;

            moreTroops = Owner.ShipsReadyForFleet.ExtractTroops((int)Math.Ceiling(wanted), TargetPlanet);
            float troopStr = moreTroops.Count == 0 ? 0 : moreTroops.Sum(s => s.OurStrengthThatMayLandOn(TargetPlanet));

            while (troopStr < wanted)
            {
                Owner.GetTroopShipForRebase(out Ship troopShip, TargetPlanet.Position, taken: moreTroops, landingOn: TargetPlanet);
                if (troopShip == null)
                    break; // No more troops

                Vector2 dir = troopShip.Position.DirectionToTarget(TargetPlanet.System.Position);
                troopShip.AI.OrderMoveTo(TargetPlanet.System.Position, dir);
                troopStr += troopShip.OurStrengthThatMayLandOn(TargetPlanet);
                moreTroops.Add(troopShip);
            }

            return moreTroops.Count > 0;
        }

        int WantedNumberOfFleets()
        {
            int maxFleets = Owner.ShipsReadyForFleet.CurrentUseableFleets;
            int wantedNumberOfFleets = FleetCount;
            if (TargetPlanet?.Owner != null && (Type != TaskType.Exploration || TargetPlanet.Owner != Owner))
            {
                wantedNumberOfFleets +=(int)Math.Floor(Owner.GetFleetStrEmpireMultiplier(TargetPlanet.Owner) + 0.5f);
                wantedNumberOfFleets += TargetPlanet.System.PlanetList.Max(p =>
                {
                    if (p.Owner == TargetPlanet.Owner)
                    {
                        int extraFleets = TargetPlanet.Level > 4 ? 1 : 0;
                        extraFleets += TargetPlanet.HasWinBuilding ? 1 : 0;
                        extraFleets += TargetPlanet.HasCapital ? 1 : 0;
                        extraFleets += TargetPlanet.Owner.CurrentMilitaryStrength > Owner.CurrentMilitaryStrength ? 1 : 0;

                        return extraFleets;
                    }

                    return 0;
                });
            }

            return wantedNumberOfFleets.Clamped(1, maxFleets);
        }

        void InitFleetRequirements(float minFleetStrength, int minTroopStrength, int minBombMinutes)
        {
            if (minTroopStrength > 0 || minBombMinutes > 0)
            {
                if (TargetPlanet == null)
                {
                    Log.Error($"Sending troops with no planet to assault");
                }
                else
                {
                    if (minTroopStrength > 0)
                        NeededTroopStrength = (int)(GetTargetPlanetGroundStrength(minTroopStrength) 
                                                    * Owner.DifficultyModifiers.EnemyTroopStrength); 

                    if (minBombMinutes > 0)
                        TaskBombTimeNeeded = BombTimeNeeded().LowerBound(minBombMinutes);
                }
            }

            EnemyStrength = GetHostileStrengthAtAO();
            MinimumTaskForceStrength = minFleetStrength;
        }

        public enum RequisitionStatus
        {
            None,
            NoRallyPoint,
            NoEmpireAreasOfOperation,
            NotEnoughAvailableFleets,
            NotEnoughShipStrength,
            NotEnoughTroopStrength,
            NotEnoughBomberStrength,
            FailedToCreateAFleet,
            Complete
        }
    }
}