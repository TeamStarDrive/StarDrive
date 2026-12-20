using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.AI.Budget;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.Ships;

namespace Ship_Game
{
    public partial class Planet 
    {
        [StarData] public byte WantedPlatforms { get; private set; }
        [StarData] public byte WantedStations  { get; private set; }
        [StarData] public byte WantedShipyards { get; private set; }
        [StarData] public bool GovOrbitals      = false;
        [StarData] public bool GovGroundDefense = false;
        [StarData] public bool AutoBuildTroops  = false;
        [StarData] public bool ManualOrbitals   = false;
        [StarData] public int GarrisonSize;
        [StarData] public float ManualCivilianBudget { get; private set; } = 0; // 0 is Auto Budget
        [StarData] public float ManualGrdDefBudget   { get; private set; } = 0; // 0 is Auto Budget
        [StarData] public float ManualSpcDefBudget   { get; private set; } = 0; // 0 is Auto Budget

        private void BuildPlatformsAndStations(PlanetBudget budget) // Rewritten by Fat Bastard
        {
            if (CType == ColonyType.Colony 
                || OwnerIsPlayer && (!GovOrbitals || SpecializedTradeHub)
                || SpaceCombatNearPlanet
                || !HasSpacePort)
            {
                return;
            }

            int rank             = GetColonyRank();
            var currentPlatforms = FilterOrbitals(RoleName.platform);
            var currentStations  = FilterOrbitals(RoleName.station);
            UpdateWantedOrbitals(rank);

            BuildOrScrapShipyard(WantedShipyards, budget.RemainingSpaceDef);
            BuildOrScrapStations(currentStations, WantedStations, budget.RemainingSpaceDef, budget.SpaceDefTolerance);
            BuildOrScrapPlatforms(currentPlatforms, WantedPlatforms, budget.RemainingSpaceDef, budget.SpaceDefTolerance);
        }

        public int GetColonyRank()
        {
            int rank = (int)Math.Round(ColonyValue/Owner.MaxColonyValue * 10, 0);
            return ApplyRankModifiers(rank);
        }

        void BuildOrScrapStations(Array<Ship> orbitals, byte wanted, float budget, float tolerance)
            => BuildOrScrapOrbitals(orbitals, wanted, RoleName.station, budget, tolerance);

        void BuildOrScrapPlatforms(Array<Ship> orbitals, byte wanted, float budget, float tolerance)
            => BuildOrScrapOrbitals(orbitals, wanted, RoleName.platform, budget, tolerance);

        bool GovernorShouldNotScrapBuilding => OwnerIsPlayer && DontScrapBuildings;

        // What the player placed by hand is off limits to the governor, whatever the scrap
        // setting says - unless the blueprints are exclusive, which is the player asking for
        // the plan and nothing but the plan
        public bool PlayerBuiltIsProtected => OwnerIsPlayer && !HasExclusiveBlueprints;

        private Array<Ship> FilterOrbitals(RoleName role)
        {
            var orbitalList = new Array<Ship>();
            foreach (Ship orbital in OrbitalStations)
            {
                if (orbital.ShipData.Role == role && !orbital.ShipData.IsShipyard  // shipyards are not defense stations
                                                  && !orbital.ShipData.IsHabitat   // nor are orbital habitats: never scrapped, refit or replaced here
                                                  && !orbital.IsConstructor)
                {
                    orbitalList.Add(orbital);
                }
            }
            return orbitalList;
        }

        public int OrbitalsBeingBuilt(RoleName role) => OrbitalsBeingBuilt(role, Owner);

        int OrbitalsBeingBuilt(RoleName role, Empire owner)
        {
            if (owner == null)
                return 0;

            // this also counts construction ships on the way, by checking the empire goals
            int numOrbitals = 0;
            var goals = owner.AI.Goals;
            for (int i = 0; i < goals.Count; i++)
            {
                Goal g = goals[i];
                if (g is DeepSpaceBuildGoal bg && bg.IsBuildingOrbitalFor(this))
                {
                    IShipDesign orbital = bg.ToBuild;
                    if (orbital.Role == role && !orbital.IsShipyard && !orbital.IsHabitat)
                        ++numOrbitals;
                }
            }

            return numOrbitals;
        }

        // every new orbital on its way here, whatever its role, shipyards included. A refit
        // replaces an orbital that is already counted
        int AllOrbitalsBeingBuilt(Empire owner)
            => owner?.AI.CountGoals(g => g is DeepSpaceBuildGoal b && b.OldShip == null && b.IsBuildingOrbitalFor(this)) ?? 0;

        bool OrbitalsCapReached => OrbitalStations.Count + AllOrbitalsBeingBuilt(Owner) >= ShipBuilder.OrbitalsLimit;

        public int ShipyardsBeingBuilt() => ShipyardsBeingBuilt(Owner);

        private int ShipyardsBeingBuilt(Empire owner)
        {
            if (owner == null)
                return 0;

            int shipyardsInQ = owner.AI.CountGoals(g => g is DeepSpaceBuildGoal b
                                                     && b.IsBuildingOrbitalFor(this)
                                                     && b.ToBuild.IsShipyard);
            return shipyardsInQ;
        }

        // Orbital habitats queued for this planet, counted like ShipyardsBeingBuilt
        int HabitatsBeingBuilt(Empire owner)
        {
            if (owner == null)
                return 0;

            // a refit replaces a habitat that is already counted
            return owner.AI.CountGoals(g => g is DeepSpaceBuildGoal b
                                         && b.OldShip == null
                                         && b.IsBuildingOrbitalFor(this)
                                         && b.ToBuild.IsHabitat);
        }

        // Max orbital habitats per planet (built + queued), Globals.yaml MaxHabitatsPerPlanet; 0 = no limit
        public static int HabitatsLimit => GlobalStats.Defaults.MaxHabitatsPerPlanet;

        // "Max {N} habitats per planet", shown when another habitat can't be queued
        public static string HabitatsLimitText => string.Format(Localizer.Token(GameText.MaxHabitatsPerPlanet), HabitatsLimit);

        // Orbital habitats `owner` has at this planet: built ones it owns + ones it has queued here.
        // Only habitats count: platforms, stations and shipyards without a habitat module never do.
        int NumHabitats(Empire owner)
        {
            return OrbitalStations.Count(s => s.ShipData.IsHabitat && s.Loyalty == owner) + HabitatsBeingBuilt(owner);
        }

        // true if `ship` is an orbital habitat and this planet's owner already has the max number of them here.
        // extraHabitatsPending: habitats queued earlier in the same batch, not yet in the goals list
        public bool IsOutOfHabitatsLimit(IShipDesign ship, int extraHabitatsPending = 0)
            => IsOutOfHabitatsLimit(ship, Owner, 0, extraHabitatsPending);

        bool IsOutOfHabitatsLimit(IShipDesign ship, Empire owner, int overLimit, int extraHabitatsPending)
        {
            if (!ship.IsHabitat)
                return false;
            if (owner == null || !Universe.P.OrbitalHabitats)
                return true; // orbital habitats only at an owned planet, and only with the Orbital Habitats rule on
            int limit = HabitatsLimit;
            if (limit <= 0)
                return false;
            return NumHabitats(owner) + extraHabitatsPending >= limit + overLimit;
        }

        private void BuildOrScrapOrbitals(Array<Ship> orbitalList, byte orbitalsWeWant, RoleName role, float budget, float tolerance)
        {
            int orbitalsWeHave = orbitalList.Filter(o => !o.ShipData.IsShipyard).Length + OrbitalsBeingBuilt(role);
            if (IsPlanetExtraDebugTarget())
                Log.Info($"{role}s we have: {orbitalsWeHave}, {role}s we want: {orbitalsWeWant}");
            var eAI = Owner.AI;

            if (orbitalList.NotEmpty && (orbitalsWeHave > orbitalsWeWant || budget < tolerance))
            {
                Ship weakest = orbitalList.FindMin(s => s.ShipData.GetStrength(Owner));
                if (weakest != null)
                    ScrapOrbital(weakest);
                return;
            }

            if (budget > 0)
            {
                if (orbitalsWeHave < orbitalsWeWant && !OrbitalsCapReached) // lets build an orbital
                    BuildOrbital(role, budget);
                else if (orbitalList.Count > 0)
                    ReplaceOrbital(orbitalList, role, budget);  // check if we can replace an orbital with a better one
            }
        }

        // it comes apart where it stands, and its refund goes into this planet once it is gone; another empire's in our orbit is removed at once
        private void ScrapOrbital(Ship orbital)
        {
            if (IsPlanetExtraDebugTarget())
                Log.Info(ConsoleColor.Magenta,$"{Name}, {Owner.Name} - SCRAPPED Orbital ----- {orbital.Name}" +
                         $", STR: {orbital.BaseStrength}");

            if (orbital.Loyalty == Owner)
            {
                Owner.AI.AddGoalAndEvaluate(new DismantleOrbital(orbital, Owner));
                return;
            }

            float expectedStorage = Storage.Prod + orbital.GetCost(Owner) / 2;
            if (expectedStorage > Storage.Max) // taxed excess cost will go to empire treasury
            {
                Storage.Prod = Storage.Max;
                Owner.AddMoney((expectedStorage - Storage.Max) * Owner.data.TaxRate);
            }
            else
            {
                Storage.Prod = expectedStorage;
            }
            orbital.QueueTotalRemoval();
        }

        private void BuildOrbital(RoleName role, float budget)
        {
            if (OrbitalsInTheWorks)
                return;

            IShipDesign orbital = PickOrbitalToBuild(role, budget);
            if (orbital == null)
                return;

            AddOrbital(orbital);
        }

        private int TimeVsCostThreshold => (int)(40 + EstimatedAverageProduction*Level + Owner.Money/250);

        public const int OrbitalsPerRing = 9;
        public const int OrbitalRings = ShipBuilder.OrbitalsLimit / OrbitalsPerRing + 1; // FB - limit on rings, based on Orbitals Limit

        public float OrbitalRingRadius(int ring) => 2000 + 1000 * ring * Scale;

        // Adds an Orbital to ConstructionQueue
        public void AddOrbital(IShipDesign orbital)
        {
            if (IsPlanetExtraDebugTarget())
                Log.Info(ConsoleColor.Green,$"{Name}, {Owner.Name} - ADDED Orbital ----- {orbital.Name}, " +
                         $"cost: {orbital.GetCost(Owner)}, STR: {orbital.GetStrength(Owner)}");

            Goal buildOrbital = new BuildOrbital(this, orbital.Name, Owner);
            Owner.AI.AddGoal(buildOrbital);
        }

        private void ReplaceOrbital(Array<Ship> orbitalList, RoleName role, float budget)
        {
            if (orbitalList.IsEmpty || OrbitalsInTheWorks)
                return;

            Ship weakestWeHave = orbitalList.FindMin(s => s.ShipData.GetStrength(Owner));
            if (weakestWeHave.AI.State == AIState.Refit)
                return; // refit one orbital at a time

            float weakestMaint  = weakestWeHave.GetMaintCost(Owner);
            IShipDesign bestWeCanBuild = PickOrbitalToBuild(role, budget + weakestMaint);

            if (bestWeCanBuild == null)
                return;

            if (bestWeCanBuild.GetStrength(Owner).Less(weakestWeHave.ShipData.GetStrength(Owner) * 1.1f))
                return; // replace only if str is 10% more than the current weakest orbital

            string debugReplaceOrRefit;
            if (weakestWeHave.DesignRole == bestWeCanBuild.Role)
            {
                Goal refitOrbital = new RefitOrbital(weakestWeHave, bestWeCanBuild, Owner);
                Owner.AI.AddGoalAndEvaluate(refitOrbital);
                debugReplaceOrRefit = "REFITTING";
            }
            else
            {
                ScrapOrbital(weakestWeHave);
                AddOrbital(bestWeCanBuild);
                debugReplaceOrRefit = "REPLACING";
            }

            if (IsPlanetExtraDebugTarget())
                Log.Info(ConsoleColor.Cyan, $"{Name}, {Owner.Name} - {debugReplaceOrRefit} Orbital ----- {weakestWeHave.Name}" +
                         $" with {bestWeCanBuild.Name}, STR: {weakestWeHave.ShipData.GetStrength(Owner)} to {bestWeCanBuild.GetStrength(Owner)}");
        }

        private IShipDesign PickOrbitalToBuild(RoleName role, float budget)
        {
            IShipDesign orbital = GetBestOrbital(role, budget);
            if (IsPlanetExtraDebugTarget())
                Log.Info($"Orbitals Budget: {budget}");

            if (orbital != null)
            {
                // If we can build the selected orbital in a timely, select it.
                if (LogicalBuiltTimeVsCost(orbital.GetCost(Owner), TimeVsCostThreshold))
                    return orbital;
            }

            // We cannot build the best in the empire, lets try building something cheaper for now
            // and check if this can be built in a timely manner.
            float maxCost = EstimatedAverageProduction * TimeVsCostThreshold + Storage.Prod;
            maxCost /= ShipCostModifier;
            orbital = GetBestOrbital(role, budget, maxCost);

            return orbital;
        }

        // This returns the best orbital the empire can build
        private IShipDesign GetBestOrbital(RoleName role, float budget)
        {
            if (budget < 0)
                return null;

            IShipDesign orbital = null;
            switch (role)
            {
                case RoleName.platform: orbital = Owner.BestPlatformWeCanBuild; break;
                case RoleName.station: orbital = Owner.BestStationWeCanBuild; break;
            }

            if (orbital != null)
            {
                budget = (float)Math.Ceiling(budget);
                float cost = orbital.GetMaintenanceCost(Owner);
                if (cost > budget)
                    orbital = null;
            }
            return orbital;
        }

        //This returns the best orbital the Planet can build based on cost
        IShipDesign GetBestOrbital(RoleName role, float budget, float maxCost)
        {
            IShipDesign orbital = null;
            switch (role)
            {
                case RoleName.station:
                case RoleName.platform: orbital = ShipBuilder.PickCostEffectiveShipToBuild(role, Owner, maxCost, budget); break;
            }
            return orbital;
        }

        private bool LogicalBuiltTimeVsCost(float cost, int threshold)
        {
            float netCost = (cost - Storage.Prod).LowerBound(0) * ShipCostModifier;
            float ratio   = netCost / EstimatedAverageProduction;
            return ratio < threshold;
        }

        int ApplyRankModifiers(int currentRank)
        {
            int rank = currentRank + ((int)(Owner.Money / 10000)).Clamped(-3, 3);
            if      (Owner.Money < 500)  rank -= 2;
            else if (Owner.Money < 1000) rank -= 1;

            if (MaxPopulationBillion.LessOrEqual(3))
                rank -= 2;

            switch (CType)
            {
                case ColonyType.Core:     rank += 1; break;
                case ColonyType.Military: rank += 3; break;
            }

            rank += Owner.DifficultyModifiers.ColonyRankModifier;
            return rank.Clamped(0, 15);
        }

        // a governed colony builds an orbital habitat once its population reaches this share of its max
        public const float HabitatPopRatio = 0.9f;

        // Orbital habitats are an economic build: a governed colony near its max population, with no
        // fighting on the planet or in space near it, orders one at a time while under the habitat limit,
        // if its civilian budget covers the upkeep. Does nothing if the empire has no habitat design.
        // the governor's habitat never takes the orbital room it still wants for its platforms, stations and shipyards
        bool HabitatLeavesRoomForDefense
            => OrbitalStations.Count + AllOrbitalsBeingBuilt(Owner) + 1 + DefenseOrbitalsStillWanted() <= ShipBuilder.OrbitalsLimit;

        int DefenseOrbitalsStillWanted()
        {
            if (OwnerIsPlayer && (!GovOrbitals || SpecializedTradeHub))
                return 0;
            int platforms = FilterOrbitals(RoleName.platform).Count + OrbitalsBeingBuilt(RoleName.platform);
            int stations  = FilterOrbitals(RoleName.station).Count + OrbitalsBeingBuilt(RoleName.station);
            int shipyards = NumShipyards + ShipyardsBeingBuilt(Owner);
            return Math.Max(0, WantedPlatforms - platforms) + Math.Max(0, WantedStations - stations)
                 + Math.Max(0, WantedShipyards - shipyards);
        }

        void TryBuildHabitat(PlanetBudget budget)
        {
            if (!Universe.P.OrbitalHabitats // the rule option is off: habitats are ignored
                || CType == ColonyType.Colony || RecentCombat || SpaceCombatNearPlanet || !HasSpacePort
                || MaxPopulation <= 0 || Population < MaxPopulation * HabitatPopRatio
                || HabitatsBeingBuilt(Owner) > 0 // one at a time: a finished one raises the max population
                || !HabitatLeavesRoomForDefense)
            {
                return;
            }

            IShipDesign habitat = ShipBuilder.PickHabitat(Owner, this); // best value here, under this planet's caps
            if (habitat == null
                || IsOutOfOrbitalsLimit(habitat) // the habitat limit and the orbitals cap
                || habitat.GetMaintenanceCost(Owner) > budget.RemainingCivilian
                || !LogicalBuiltTimeVsCost(habitat.GetCost(Owner), TimeVsCostThreshold))
            {
                return;
            }

            AddOrbital(habitat);
        }

        private void BuildOrScrapShipyard(int numWantedShipyards, float budget)
        {
            if (numWantedShipyards == 0 || OrbitalsInTheWorks
                                        || !Owner.CanBuildShip(Owner.data.DefaultShipyard)
                                        || !HasSpacePort)
            {
                return;
            }

            int totalShipyards = NumShipyards + ShipyardsBeingBuilt();
            if (totalShipyards < numWantedShipyards)
            {
                string shipyardName = Owner.data.DefaultShipyard;
                if (ResourceManager.Ships.GetDesign(shipyardName, out IShipDesign shipyard)
                    && !IsOutOfOrbitalsLimit(shipyard)
                    && shipyard.GetMaintenanceCost(Owner) < budget
                    && LogicalBuiltTimeVsCost(shipyard.GetCost(Owner), TimeVsCostThreshold))
                {
                    AddOrbital(shipyard);
                }
            }
            else if (totalShipyards > numWantedShipyards)
            {
                if (!Construction.CancelShipyard())
                {
                    Ship shipyard = OrbitalStations.Where(o => o.ShipData.IsShipyard).LastOrDefault();
                    if (shipyard != null)
                        ScrapOrbital(shipyard);
                    else
                        Log.Warning("BuildOrScrapShipyard: could not find shipyard in OrbitalStations.");
                }
            }
        }

        public int NumPlatforms => FilterOrbitals(RoleName.platform).Count;
        public int NumStations  => FilterOrbitals(RoleName.station).Count;

        // extraPending: orbitals already queued in the same batch that the marshalled goal-add
        // (RunOnSimThread) hasn't applied to the empire goals list yet, so the pending build goals
        // still under-count them. Callers that enqueue in a tight loop pass it.
        // Assumes a homogeneous batch (one design repeated): extraPending is added to both the orbital
        // and shipyard counts, which is only safe because the unused count's gate can't fire for that
        // design (a platform never trips the shipyard branch). Mixed-design batches would miscount.
        // extraHabitatsPending: the habitats among them, counted separately so only habitats count for the habitat limit
        public bool IsOutOfOrbitalsLimit(IShipDesign ship, int extraPending = 0, int extraHabitatsPending = 0)
            => IsOutOfOrbitalsLimit(ship, Owner, 0, extraPending, extraHabitatsPending);
        public bool IsOverOrbitalsLimit(IShipDesign ship)  => IsOutOfOrbitalsLimit(ship, Owner, 1, 0, 0);

        bool IsOutOfOrbitalsLimit(IShipDesign ship, Empire owner, int overLimit, int extraPending, int extraHabitatsPending)
        {
            int numOrbitals  = OrbitalStations.Count + AllOrbitalsBeingBuilt(owner) + extraPending;
            int numShipyards = OrbitalStations.Count(s => s.ShipData.IsShipyard) + ShipyardsBeingBuilt(owner) + extraPending;
            if (numOrbitals >= ShipBuilder.OrbitalsLimit + overLimit && ship.IsPlatformOrStation)
                return true;

            if (numShipyards >= ShipBuilder.ShipYardsLimit + overLimit && ship.IsShipyard)
                return true;

            // orbital habitats: their own per-planet limit, and the Orbital Habitats rule (does nothing for other designs)
            if (IsOutOfHabitatsLimit(ship, owner, overLimit, extraHabitatsPending))
                return true;

            return false;
        }

        // a habitat deployed at a planet its empire doesn't own, e.g. one invaded while the constructor was on its way
        public bool IsMisplacedHabitat(Ship orbital) => orbital.IsHabitat && Owner != orbital.Loyalty;

        // Used when mostly the player places orbital in orbit of unowned planet
        public void TryRemoveExcessOrbital(Ship orbital)
        {
            if (!IsMisplacedHabitat(orbital) && (Owner == orbital.Loyalty || !IsOverOrbitalsLimit(orbital.ShipData)))
                return;

            float cost = orbital.GetCost(orbital.Loyalty) * orbital.Loyalty.DifficultyModifiers.CreditsMultiplier;
            orbital.Loyalty.AddMoney(cost);
            if (orbital.Loyalty == Universe.Player)
                Universe.Notifications.AddOrbitalOverLimit(this, (int)cost, orbital.BaseHull.IconPath);

            orbital.QueueTotalRemoval();
        }

        public void BuildTroopsForEvents()
        {
            if (Troops.Count > 0 || OwnerIsPlayer || TroopsInTheWorks || !EventsOnTiles())
                return;

            if (CanBuildInfantry)
                BuildSingleMilitiaTroop();
        }

        public void BuildTroops() // Relevant only for players with the Garrison Checkbox checked.
        {
            if (!OwnerIsPlayer || !AutoBuildTroops || RecentCombat)
                return;

            int numTroopsInTheWorks = NumTroopsInTheWorks;
            if (numTroopsInTheWorks > 0)
                return; // We are already building troops

            int troopsWeHave = Troops.Count; // No need to filter our troops here since the planet must not be in RecentCombat
            if (troopsWeHave < GarrisonSize && GetFreeTiles(Owner) > 0)
            {
                if (CanBuildInfantry)
                    BuildSingleMilitiaTroop();
                else
                    TryBuildMilitaryBase();
            }
        }

        void TryBuildMilitaryBase()
        {
            if (MilitaryBuildingInTheWorks)
                return;

            var cheapestInfantryBuilding = BuildingsCanBuild.FindMinFiltered(b => b.AllowInfantry, b => b.ActualCost(Owner));
            if (cheapestInfantryBuilding != null)
                Construction.Enqueue(cheapestInfantryBuilding);
        }

        void BuildSingleMilitiaTroop()
        {
            if (TroopsInTheWorks)
                return;  // Build one militia at a time

            // CanBuildInfantry only checks the building flag; the empire may
            // still have zero unlocked troop templates (no troop tech, or a
            // race whose troops are all locked in the active mod). Skip the
            // build instead of throwing inside the sim thread.
            Troop[] templates = ResourceManager.GetTroopTemplatesFor(Owner);
            if (templates.Length == 0)
                return;
            Construction.Enqueue(templates[0], QueueItemType.Troop);
        }

        void BuildAndScrapMilitaryBuildings(float budget, float tolerance)
        {
            if (OwnerIsPlayer && !GovGroundDefense && !HasBlueprints
                || MilitaryBuildingInTheWorks)
            {
                return;
            }

            if (budget < tolerance && (HasBlueprints || GovGroundDefense || !OwnerIsPlayer))
            {
                TryScrapMilitaryBuilding();
                return;
            }

            // if the scrap was refused, the blueprints still need building, so fall through
            // instead of leaving the plan stuck behind a scrap that will never happen
            if ((HasExclusiveBlueprints || HasBlueprints && !Blueprints.Exclusive && FreeHabitableTiles == 0 && !Blueprints.IsAchievableCompleted)
                && BuildingList.Any(b => b.IsMilitary && !RequiredInBlueprints(b))
                && TryScrapMilitaryBuilding())
            {
                return;
            }

            if (GovGroundDefense || !OwnerIsPlayer || HasBlueprints)
            {
                TryBuildMilitaryBuilding(budget);
            }
        }

        void TryBuildMilitaryBuilding(float budget)
        {
            if (FreeHabitableTiles == 0)
                return;

            Building best = null;
            if (HasBlueprints)
            {
                best = BuildingsCanBuild.FindMaxFiltered(b => b.IsMilitary && RequiredInBlueprints(b) && b.ActualMaintenance(this) <= budget,
                                                         b => b.CostEffectiveness);
            }

            if (best == null)
            {
                if (!HasExclusiveBlueprints && (!OwnerIsPlayer || GovGroundDefense))
                    best = BuildingsCanBuild.FindMaxFiltered(b => b.IsMilitary && b.ActualMaintenance(this) <= budget,
                                                             b => b.CostEffectiveness);
            }

            if (best != null)
                Construction.Enqueue(best);
        }
        
        internal bool TryScrapMilitaryBuilding()
        {
            if (GovernorShouldNotScrapBuilding)
                return false; // this is the only path that scraps a military building, so the setting binds here

            Building weakest = null;
            if (HasBlueprints)
            {
                weakest = BuildingList.FindMinFiltered(b => b.IsMilitary && b.Scrappable
                                                            && !(b.IsPlayerAdded && PlayerBuiltIsProtected) && !RequiredInBlueprints(b),
                                                       b => b.CostEffectiveness);
            }

            if (weakest == null)
                weakest = BuildingList.FindMinFiltered(b => b.IsMilitary && b.Scrappable && !(b.IsPlayerAdded && PlayerBuiltIsProtected),
                                                       b => b.CostEffectiveness);

            if (weakest == null)
                return false;

            ScrapBuilding(weakest);
            return true;
        }

        public void AddTroop(Troop troop, PlanetGridSquare tile)
        {
            Troops.AddTroop(tile, troop);
            troop.SetPlanet(this);
        }

        public void UpdateWantedOrbitals(int rank)
        {
            if (ManualOrbitals)
                return;

            switch (rank)
            {
                case 1:  WantedPlatforms = 0; WantedStations = 0; WantedShipyards = 0; break;
                case 2:  WantedPlatforms = 0; WantedStations = 0; WantedShipyards = 0; break;
                case 3:  WantedPlatforms = 3; WantedStations = 1; WantedShipyards = 0; break;
                case 4:  WantedPlatforms = 3; WantedStations = 1; WantedShipyards = 1; break;
                case 5:  WantedPlatforms = 4; WantedStations = 2; WantedShipyards = 2; break;
                case 6:  WantedPlatforms = 4; WantedStations = 2; WantedShipyards = 3; break;
                case 7:  WantedPlatforms = 5; WantedStations = 3; WantedShipyards = 3; break;
                case 8:  WantedPlatforms = 5; WantedStations = 3; WantedShipyards = 3; break;
                case 9:  WantedPlatforms = 6; WantedStations = 3; WantedShipyards = 3; break;
                case 10: WantedPlatforms = 7; WantedStations = 4; WantedShipyards = 3; break;
                case 11: WantedPlatforms = 8; WantedStations = 4; WantedShipyards = 3; break;
                case 12: WantedPlatforms = 9; WantedStations = 5; WantedShipyards = 3; break;
                case 13: WantedPlatforms = 9; WantedStations = 5; WantedShipyards = 3; break;
                case 14: WantedPlatforms = 9; WantedStations = 6; WantedShipyards = 3; break;
                case 15: WantedPlatforms = 9; WantedStations = 6; WantedShipyards = 3; break;
                default: WantedPlatforms = 0; WantedStations = 0; WantedShipyards = 0; break;
            }

            // Research planets are not a good platform for building ships
            if (CType == ColonyType.Research)
                WantedShipyards = 0;

            if (!Owner.IsAtWarWithMajorEmpire)
            {
                WantedPlatforms /= 2;
                WantedStations  /= 2;
            }
        }

        public void SetWantedPlatforms(byte num)
        {
            WantedPlatforms = num;
        }

        public void SetWantedShipyards(byte num)
        {
            WantedShipyards = num;
        }

        public void SetWantedStations(byte num)
        {
            WantedStations = num;
        }


        public void SetManualCivBudget(float num)
        {
            ManualCivilianBudget = num;
        }

        public void SetManualGroundDefBudget(float num)
        {
            ManualGrdDefBudget = num;
        }

        public void SetManualSpaceDefBudget(float num)
        {
            ManualSpcDefBudget = num;
        }
    }
}