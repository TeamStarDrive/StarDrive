using System;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;

namespace Ship_Game.AI
{
    public static class ShipBuilder  // Created by Fat Bastard to support ship picking for build
    {
        public const int OrbitalsLimit  = 27; // FB - Maximum of 27 stations or platforms (or shipyards)
        public const int ShipYardsLimit = 3; // FB - Maximum of 3 shipyards

        // forHangar ranks by the strength without empire bonuses
        public static IShipDesign PickFromCandidates(
            RoleName role, Empire empire, int maxSize = 0,
            HangarOptions designation = HangarOptions.General, bool forHangar = false)
        {
            // The AI will pick ships to build based on their Strength and game difficulty level.
            // This allows it to choose the toughest ships to build. This is normalized by ship total slots
            // so ships with more slots of the same role wont get priority (bigger ships also cost more to build and maintain.
            return PickFromCandidatesByStrength(role, empire, maxSize, designation, forHangar);
        }

        private struct MinMaxStrength
        {
            private readonly float Min;
            private readonly float Max;

            public MinMaxStrength(float maxStrength, Empire empire)
            {
                float max = empire.DifficultyModifiers.ShipBuildStrMax;
                float min = empire.isPlayer ? max : empire.DifficultyModifiers.ShipBuildStrMin;
                Min = min * maxStrength;
                Max = max * maxStrength;
            }

            public bool InRange(float strength) => strength.InRange(Min, Max);

            public override string ToString() => $"[{Min.String(2)} .. {Max.String(2)}]";
        }

        private static void Debug(string message)
        {
            Log.DebugInfo(ConsoleColor.Blue, message);
        }

        static Array<IShipDesign> ShipsWeCanBuild(Empire empire, Predicate<IShipDesign> filter)
        {
            var ships = new Array<IShipDesign>();
            // COW snapshot is lock-free in the common case and stable across iteration
            // even if another thread mutates ShipsWeCanBuild.
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (filter(design))
                    ships.Add(design);
            }
            return ships;
        }

        // Pick the strongest ship to build with a cost limit and a role
        public static IShipDesign PickCostEffectiveShipToBuild(RoleName role, Empire empire, 
            float maxCost, float maintBudget)
        {
            Array<IShipDesign> potentialShips = ShipsWeCanBuild(empire,
                s => s.Role == role && s.GetCost(empire).LessOrEqual(maxCost) 
                                          && s.GetMaintenanceCost(empire).Less(maintBudget)
                                          && !s.IsShipyard
                                          && !s.IsSubspaceProjector
                                          && !s.IsDysonSwarmController
                                          && !s.IsResearchStation
                                          && !s.IsMiningStation
                                          && !s.IsHabitat // orbital habitats are not defense orbitals
                                          && !s.IsSalvageShip);

            if (potentialShips.Count == 0)
            {
                if (role == RoleName.drone)
                    return GetDefaultEventDrone();
                return null;
            }

            return potentialShips.FindMax(s => s.GetStrength(empire));
        }

        // Try to get a pre-defined default drone for event buildings which can launch drones
        static IShipDesign GetDefaultEventDrone()
        {
            IShipDesign drone = ResourceManager.Ships.GetDesign(GlobalStats.Defaults.DefaultEventDrone, false);
            if (drone == null)
                Log.Warning($"Could not find default drone - {GlobalStats.Defaults.DefaultEventDrone} - in Vanilla SavedDesigns folder");

            return drone;
        }
        
        static IShipDesign PickFromCandidatesByStrength(RoleName role, Empire empire,
            int maxSize, HangarOptions designation, bool forHangar)
        {
            float Strength(IShipDesign s) => forHangar ? s.BaseStrength : s.GetStrength(empire);

            Array<IShipDesign> potentialShips = ShipsWeCanBuild(empire, design => design.Role == role && !design.IsSalvageShip
                && !design.IsHabitat // orbital habitats are never picked as combat ships or defense orbitals
                && (maxSize == 0 || design.SurfaceArea <= maxSize)
                && (designation == HangarOptions.General || designation == design.HangarDesignation)
            );

            if (potentialShips.Count == 0)
                return null;

            if (potentialShips.Count == 1)
                return potentialShips.First;

            float maxStrength = Strength(potentialShips.FindMax(Strength));
            var levelAdjust   = new MinMaxStrength(maxStrength, empire);
            var bestShips     = potentialShips.Filter(ship => levelAdjust.InRange(Strength(ship)));

            if (bestShips.Length == 0)
            {
                // If ther are ships which not in the level adjust range, take them all instead of
                // returning nothing. Better to get something and maybe refit later.
                if (potentialShips.Count > 0) 
                    bestShips = potentialShips.ToArray(); 
                else
                    return null;
            }

            // We choose the first item for the player to overcome edge case where several ships have the same str
            // because for the player - min str and max str is set to be the same to get the best ship)
            IShipDesign pickedShip = empire.isPlayer ? bestShips[0] : empire.Random.Item(bestShips);

            if (false && empire.Universe?.Debug == true)
            {
                Debug($"    Sorted Ship List ({bestShips.Length})");
                foreach (IShipDesign loggedShip in bestShips)
                {
                    Debug($"    -- Name: {loggedShip.Name}, Strength: {Strength(loggedShip)}");
                }
                Debug($"    Chosen Role: {pickedShip.Role}  Chosen Hull: {pickedShip.Hull}\n" +
                      $"    Strength: {Strength(pickedShip)}\n" +
                      $"    Name: {pickedShip.Name}. Range: {levelAdjust}");
            }
            return pickedShip;
        }

        // a better colony ship may take this many more turns (times production pace) to build than the quickest one
        public const int ColonyShipExtraBuildTurns = 5;

        internal static float ColonyShipMaxExtraTurns(Empire empire) => ColonyShipExtraBuildTurns * empire.Universe.ProductionPace;

        internal static float GetColonyShipScore(IShipDesign s, Empire empire)
        {
            float maxFTL = ShipStats.GetFTLSpeed(s, empire);
            return s.StartingColonyGoods + s.NumBuildingsDeployed * 20 + maxFTL / 1000;
        }

        internal static IShipDesign PickBestColonyShip(Array<IShipDesign> ships, Func<IShipDesign, int> turnsToBuild,
                                                       Func<IShipDesign, float> score, float maxExtraTurns)
        {
            if (ships.Count <= 1)
                return ships.Count == 1 ? ships[0] : null;

            var turns = new int[ships.Count];
            int quickest = int.MaxValue;
            for (int i = 0; i < ships.Count; i++)
            {
                turns[i] = turnsToBuild(ships[i]);
                quickest = Math.Min(quickest, turns[i]);
            }

            IShipDesign best = null;
            float bestScore = float.MinValue;
            for (int i = 0; i < ships.Count; i++)
            {
                if (turns[i] - quickest > maxExtraTurns)
                    continue;

                float s = score(ships[i]);
                if (s > bestScore)
                {
                    bestScore = s;
                    best = ships[i];
                }
            }
            return best;
        }

        public static bool PickColonyShip(Empire empire, out IShipDesign colonyShip)
        {
            if (empire.isPlayer && !empire.AutoPickBestColonizer)
            {
                ResourceManager.Ships.GetDesign(empire.data.CurrentAutoColony, out colonyShip);
            }
            else
            {
                Planet[] ports = null;
                colonyShip = PickBestColonyShip(ShipsWeCanBuild(empire, s => s.IsColonyShip),
                                                s => empire.TurnsToBuildShipAt(ports ??= empire.BestPortsToBuildShips(), s),
                                                s => GetColonyShipScore(s, empire), ColonyShipMaxExtraTurns(empire));
            }

            if (colonyShip == null)
            {
                if (!ResourceManager.Ships.GetDesign(empire.data.DefaultColonyShip, out colonyShip))
                {
                    Log.Error($"{empire} failed to find a ColonyShip template! AutoColony:{empire.data.CurrentAutoColony}" +
                              $"  Default:{empire.data.DefaultColonyShip}");

                    return false;
                }
            }
            return true;
        }

        public static IShipDesign PickShipToRefit(Ship oldShip, Empire empire)
        {
            Array<IShipDesign> ships = ShipsWeCanBuild(empire, s => s.Hull == oldShip.ShipData.Hull
                                                            && s.Role == oldShip.DesignRole
                                                            && !s.IsSalvageShip
                                                            && s.IsHabitat == oldShip.IsHabitat
                                                            && s.GetStrength(empire).Greater(oldShip.ShipData.GetStrength(empire) * 1.1f)
                                                            && s.Name != oldShip.Name);
            if (ships.Count == 0)
                return null;

            IShipDesign picked = empire.Random.Item(ships);
            Log.Info(ConsoleColor.DarkCyan, $"{empire.Name} Refit: {oldShip.Name}, Strength: {oldShip.ShipData.GetStrength(empire)}" +
                                            $" refit to --> {picked.Name}, Strength: {picked.GetStrength(empire)}");
            return picked;
        }

        
        public static IShipDesign StationDesignOrNull(string name)
            => name.NotEmpty() && ResourceManager.Ships.GetDesign(name, out IShipDesign design) ? design : null;

        public static IShipDesign PickResearchStation(Empire empire)
        {
            if (empire.isPlayer && !empire.AutoPickBestResearchStation)
            {
                if (!empire.CanBuildResearchStations)
                    return null;

                ResourceManager.Ships.GetDesign(empire.data.CurrentResearchStation, out IShipDesign reseaechStation);
                return reseaechStation;
            }

            var potentialResearchStations = new Array<IShipDesign>();
            float maxResearchPerTurn = 0;
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (design.IsResearchStation && ShipResupply.HasGoodTotalSupplyForResearch(design))
                {
                    potentialResearchStations.Add(design);
                    if (design.BaseResearchPerTurn > maxResearchPerTurn)
                        maxResearchPerTurn = design.BaseResearchPerTurn;
                }
            }

            IShipDesign bestResearchStation = null;
            if (potentialResearchStations.Count > 0)
            {
                var researchStations = potentialResearchStations.
                    Filter(s  => s.BaseResearchPerTurn.InRange(maxResearchPerTurn * 0.8f, maxResearchPerTurn));

                bestResearchStation = researchStations.FindMax(s => s.GetStrength(empire) / s.SurfaceArea);
            }

            if (empire.Universe?.Debug == true)
                Log.Info(ConsoleColor.Cyan, $"----- Picked {bestResearchStation?.Name ?? empire.data.ResearchStation}");

            return bestResearchStation ?? StationDesignOrNull(empire.data.ResearchStation);
        }

        // what +1 billion max population is worth per turn next to food, credits and research:
        // about a billion workers' output plus their taxes
        public const float HabitatValuePerBillionPop = 2f;

        // A habitat's total value per turn from all four bonuses. Food and research count at face value, food
        // nothing for a cybernetic empire, which doesn't eat; credits are taxed like a building's Income, so they
        // count at the empire's tax rate. With a planet, a bonus counts only up to the room left under its cap.
        public static float HabitatValue(IShipDesign design, Empire empire, Planet planet = null)
        {
            GamePlayGlobals g = GlobalStats.Defaults;
            float pop      = HabitatRoom(design.HabitatMaxPopIncrease, g.MaxHabitatPopPerPlanet, planet?.HabitatsPopBonus);
            float food     = empire.IsCybernetic ? 0f : HabitatRoom(design.HabitatFood, g.MaxHabitatFoodPerPlanet, planet?.HabitatsFoodBonus);
            float credits  = HabitatRoom(design.HabitatCredits, g.MaxHabitatCreditsPerPlanet, planet?.HabitatsCreditsBonus);
            float research = HabitatRoom(design.HabitatResearch, g.MaxHabitatResearchPerPlanet, planet?.HabitatsResearchBonus);
            return pop / 1000f * HabitatValuePerBillionPop + food + credits * empire.data.TaxRate + research;
        }

        // the part of a habitat bonus that still counts at a planet, under its cap (0 = no cap)
        static float HabitatRoom(float bonus, float cap, float? planetHas)
            => cap > 0 && planetHas != null ? Math.Min(bonus, (cap - planetHas.Value).LowerBound(0)) : bonus;

        // The orbital habitat the empire can build with the best total value per cost (HabitatValue),
        // null if it has none worth anything, or the Orbital Habitats rule option is off.
        // With a planet, bonuses already at that planet's caps are worth nothing.
        public static IShipDesign PickHabitat(Empire empire, Planet planet = null)
        {
            if (!empire.Universe.P.OrbitalHabitats)
                return null;

            IShipDesign best = null;
            float bestScore = 0;
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (!design.IsHabitat)
                    continue;
                float score = HabitatValue(design, empire, planet) / design.GetCost(empire).LowerBound(1);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = design;
                }
            }
            return best;
        }

        public static IShipDesign PickMiningStation(Empire empire)
        {
            if (empire.isPlayer && !empire.AutoPickBestMiningStation)
            {
                if (!empire.CanBuildMiningStations)
                    return null;

                ResourceManager.Ships.GetDesign(empire.data.CurrentMiningStation, out IShipDesign miningStation);
                return miningStation;
            }

            var potentialMiningStations = new Array<IShipDesign>();
            float highestScore = 0;
            float minimumRefiningTurns = ShipResupply.NumTurnsForGoodRefiningSupply;
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (design.IsMiningStation && ShipResupply.HasGoodTotalSupplyForRefining(design))
                {
                    float score = GetRefiningScore(design);
                    if (score >= highestScore)
                    {
                        highestScore = score;
                        potentialMiningStations.Add(design);
                    }
                }
            }

            IShipDesign bestMiningStation = null;
            if (potentialMiningStations.Count > 0)
            {
                // Get the best of the stations (since some stations can have the same score)
                var miningStations = potentialMiningStations.
                    Filter(s => GetRefiningScore(s).InRange(highestScore * 0.98f, highestScore));

                bestMiningStation = miningStations.FindMax(s => s.GetStrength(empire) / s.SurfaceArea);
            }

            if (empire.Universe?.Debug == true)
                Log.Info(ConsoleColor.Cyan, $"----- Picked {bestMiningStation?.Name ?? empire.data.MiningStation}");

            return bestMiningStation ?? StationDesignOrNull(empire.data.MiningStation);

            float GetRefiningScore(IShipDesign design)
            {
                float refiningRatio = design.BaseCargoSpace*0.5f / minimumRefiningTurns;
                return design.BaseRefiningPerTurn * (refiningRatio * refiningRatio).UpperBound(1f);
            }
        }

        // the most salvage modules up to the derelicts to work, then the fewest beyond them, then the most cargo room, then the sturdiest per slot
        static bool IsBetterSalvageShip(IShipDesign a, IShipDesign b, Empire empire, int derelicts)
        {
            int aAtWork = Math.Min(a.NumSalvageModules, derelicts);
            int bAtWork = Math.Min(b.NumSalvageModules, derelicts);
            if (aAtWork != bAtWork)
                return aAtWork > bAtWork;
            if (a.NumSalvageModules != b.NumSalvageModules)
                return a.NumSalvageModules < b.NumSalvageModules;
            if (a.BaseCargoSpace != b.BaseCargoSpace)
                return a.BaseCargoSpace > b.BaseCargoSpace;
            return a.GetStrength(empire) / a.SurfaceArea > b.GetStrength(empire) / b.SurfaceArea;
        }

        // the player's Automation window design with auto pick off, else the race's default, as long as it can be built, has the warp range the AI needs, and holds a salvage platform's load for each of its salvage units and the ordnance a launch takes; otherwise the best pick for the derelicts the empire could work in the system, or with no system the most salvage units
        public static IShipDesign PickSalvageShip(Empire empire, SolarSystem system = null)
        {
            if (empire.isPlayer && !empire.AutoPickBestSalvageShip)
            {
                IShipDesign chosen = BuildableSalvageShip(empire, empire.data.CurrentSalvageShip)
                                  ?? BuildableSalvageShip(empire, empire.data.DefaultSalvageShip);
                if (chosen != null)
                    return chosen;
            }
            return BestSalvageShip(empire, system != null ? SalvageMission.DerelictsToWorkIn(empire, system) : int.MaxValue);
        }

        // a salvage ship holding a salvage platform's load for each of its salvage units and the ordnance a launch of its empire's constructor takes, and good to build for the empire, as with the warp range the AI needs
        public static bool IsUsableSalvageShip(IShipDesign design, Empire empire, float launchCost)
        {
            return design.IsSalvageShip && ShipResupply.HasRoomForSalvageLoads(design) && design.BaseOrdnanceMax >= launchCost
                && design.IsShipGoodToBuild(empire);
        }

        public static bool HasUsableSalvageShip(Empire empire)
        {
            float launchCost = SalvageDerelict.ConstructorLaunchCost(empire);
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
                if (IsUsableSalvageShip(design, empire, launchCost))
                    return true;
            return false;
        }

        static IShipDesign BuildableSalvageShip(Empire empire, string name)
        {
            if (name.IsEmpty())
                return null;
            float launchCost = SalvageDerelict.ConstructorLaunchCost(empire);
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
                if (design.Name == name && IsUsableSalvageShip(design, empire, launchCost))
                    return design;
            return null;
        }

        // the best of those it can build as IsBetterSalvageShip ranks them; null until one can be built
        static IShipDesign BestSalvageShip(Empire empire, int derelicts)
        {
            IShipDesign best = null;
            float launchCost = SalvageDerelict.ConstructorLaunchCost(empire);
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (IsUsableSalvageShip(design, empire, launchCost) && (best == null || IsBetterSalvageShip(design, best, empire, derelicts)))
                    best = design;
            }
            return best;
        }

        static float FreighterValue(IShipDesign s, Empire empire, float fastVsBig, int levelsOfPiratesAtWarWithUs)
        {
            float maxKFTL  = ShipStats.GetFTLSpeed(s, empire) * 0.001f;
            float maxDSTL  = ShipStats.GetSTLSpeed(s, empire) * 0.1f;
            float cargo    = s.BaseCargoSpace;
            float turnRate = ShipStats.GetTurnRadsPerSec(s).ToDegrees();
            float fastVsBigWeight = fastVsBig * 10;
            float costWeight      = s.GetCost(empire) * (1 + levelsOfPiratesAtWarWithUs*0.1f);
            float movementWeight  = (maxKFTL + maxDSTL + turnRate) * fastVsBigWeight;
            float cargoWeight     = cargo * (10 - fastVsBigWeight);
            float score           = movementWeight + cargoWeight - costWeight;

            // For faster, cheaper ships vs big and maybe slower ships
            return score;
        }


        public static IShipDesign PickFreighter(Empire empire)
        {
            float fastVsBig = empire.FastVsBigFreighterRatio;
            int levelsOfPiratesAtWarWithUs = empire.TotalLevelsOfPirateFactionsAtWar;
            if (empire.isPlayer 
                && !empire.Universe.Player.AutoPickBestFreighter 
                && ResourceManager.Ships.GetDesign(empire.data.CurrentAutoFreighter, out IShipDesign freighter))
            {
                return freighter;
            }

            var freighters = new Array<IShipDesign>();
            foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
            {
                if (!design.IsCandidateForTradingBuild && design.Name != empire.data.DefaultMiningShip)
                    continue;

                freighters.Add(design);
                if (empire.Universe?.Debug == true)
                {
                    Log.Info(ConsoleColor.Cyan,
                        $"pick freighter: {design.Name}: Value: {FreighterValue(design, empire, fastVsBig, levelsOfPiratesAtWarWithUs)}");
                }
            }

            freighter = freighters.FindMax(ship => FreighterValue(ship, empire, fastVsBig, levelsOfPiratesAtWarWithUs));
            if (empire.Universe?.Debug == true)
                Log.Info(ConsoleColor.Cyan, $"----- Picked {freighter?.Name ?? "null"} (fast vs big: {fastVsBig.String()}/{(1-fastVsBig).String()})");

            return freighter;
        }

        static float GetConstructorValue(IShipDesign s, Empire empire, float buildCost, bool belowDiscountThreshold)
        {
            if (!s.IsConstructor)
                return float.MinValue;

            float cost = s.GetCost(empire);
            if (buildCost < cost *2
                ||  belowDiscountThreshold && cost > GlobalStats.Defaults.ConstructionShipOrbitalDiscount)  
            {
                return -cost;
            }

            float maxFTLValue = ShipStats.GetFTLSpeed(s, empire) * 0.001f;
            float maxSTLValue = ShipStats.GetSTLSpeed(s, empire) * 0.1f;
            float turnRate = ShipStats.GetTurnRadsPerSec(s);
            float score = maxFTLValue + maxSTLValue + turnRate.ToDegrees() 
                + s.NumConstructionModules*GlobalStats.Defaults.ConstructionModuleBuildRate;
            
            return score;
        }

        public static IShipDesign PickConstructor(Empire empire, float buildCost, bool GetCheapest)
        {
            IShipDesign constructor = null;
            if (empire.isPlayer && !empire.AutoPickConstructors)
            {
                string constructorId = empire.data.ConstructorShip;
                if (!ResourceManager.Ships.GetDesign(constructorId, out constructor))
                {
                    Log.Warning($"PickConstructor: no construction ship with uid={constructorId}, falling back to default");
                    constructorId = empire.data.DefaultConstructor;
                    if (!ResourceManager.Ships.GetDesign(constructorId, out constructor))
                    {
                        Log.Warning($"PickConstructor: no construction ship with uid={constructorId}");
                        return null;    
                    }
                }
            }
            else
            {
                var constructors = new Array<IShipDesign>();
                foreach (IShipDesign design in empire.ShipsWeCanBuildSnapshot)
                    if (design.IsConstructor)
                        constructors.Add(design);

                if (constructors.Count == 0)
                {
                    Log.Warning($"PickConstructor: no construction ship were found for {empire.Name}");
                    return null;
                }

                constructor = constructors.FindMax(s => GetConstructorValue(s, empire, buildCost, GetCheapest));
            }

            return constructor;
        }

        public static float GetModifiedStrength(int shipSize, int numOffensiveSlots, float offense, float defense)
        {
            float offenseRatio = (float)numOffensiveSlots / shipSize;
            float modifiedStrength;

            if (defense > offense && offenseRatio < 0.1f)
                modifiedStrength = offense + offense + defense*0.1f;
            else
                modifiedStrength = offense + defense;

            return modifiedStrength;
        }

        public static Color GetHangarTextColor(string shipName)
        {
            DynamicHangarOptions dynamicHangarType = GetDynamicHangarOptions(shipName);
            switch (dynamicHangarType)
            {
                case DynamicHangarOptions.DynamicLaunch:      return Color.Gold;
                case DynamicHangarOptions.DynamicInterceptor: return Color.Cyan;
                case DynamicHangarOptions.DynamicAntiShip:    return Color.OrangeRed;
                default:                                      return Color.Wheat;
            }
        }

        public static DynamicHangarOptions GetDynamicHangarOptions(string compare)
        {
            if (Enum.TryParse(compare, out DynamicHangarOptions result))
                return result;

            return DynamicHangarOptions.Static;
        }

        public static bool IsDynamicHangar(string compare)
        {
            if (Enum.TryParse(compare, out DynamicHangarOptions result))
                return result != DynamicHangarOptions.Static;

            return false;
        }

        public static IShipDesign BestShipWeCanBuild(RoleName role, Empire empire)
        {
            IShipDesign bestShip = PickFromCandidates(role, empire);
            if (bestShip == null
                || bestShip.IsShipyard
                || bestShip.IsSubspaceProjector
                || bestShip.IsResearchStation
                || bestShip.IsMiningStation
                || bestShip.IsDysonSwarmController)
            {
                return null;
            }

            return bestShip;
        }
    }
   
    public enum DynamicHangarOptions
    {
        Static,
        DynamicLaunch,
        DynamicInterceptor,
        DynamicAntiShip
    }
}