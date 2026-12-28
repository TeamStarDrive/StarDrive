using SDGraphics;
using Ship_Game.AI;
using Ship_Game.Data.Serialization;
using Ship_Game.Ships;
using System;
using static Ship_Game.AI.ShipAI;

namespace Ship_Game.Commands.Goals
{
    [StarDataType]
    public class MiningOps : Goal
    {
        [StarData] public SolarSystem TargetSystem;
        [StarData] public override Planet TargetPlanet { get; set; }
        [StarData] public sealed override Ship TargetShip { get; set; }
        [StarData] IShipDesign StationToBuild; // specific station to build by player from deep space build menu
        [StarData] readonly Vector2 DynamicBuildPos;
        [StarData] bool InSupplyChain; // This station started getting production
        [StarData] int NumSupplyGoals = 1;
        [StarData] float SupplyDificit;
        Ship MiningStation => TargetShip;
        public override IShipDesign ToBuild => StationToBuild;
        string ResourceCargoName => TargetPlanet.Mining.CargoId;
        float RemainingConsumables => Owner.NonCybernetic ? MiningStation.GetFood() : MiningStation.GetProduction();
        float ActualRefiningRatio => TargetPlanet.Mining.RefineRatioFor(Owner);
        ExoticBonusType ExoticBonusType => TargetPlanet.Mining.ExoticBonusType;

        public override bool IsMiningOpsGoal(Planet planet) => planet != null && TargetPlanet == planet;

        [StarDataConstructor]
        public MiningOps(Empire owner) : base(GoalType.MiningOps, owner)
        {
            Steps = new Func<GoalStep>[]
            {
                BuildStationConstructor,
                WaitForConstructor,
                Mine
            };
        }

        public MiningOps(Empire owner, Planet planet): this(owner)
        {
            Setup(owner, planet);
        }

        // Deep space build orbiting a planet
        public MiningOps(Empire owner, Planet planet, IShipDesign stationToBuild, Vector2 tetherOffset)
            : this(owner)
        {
            Setup(owner, planet);
            StationToBuild = stationToBuild;
            DynamicBuildPos = tetherOffset;
        }

        // After boarding
        public MiningOps(Empire owner, Planet planet, Ship miningStation)
            : this(owner)
        {
            Setup(owner, planet);
            TargetShip = miningStation;

            if (owner.IsCybernetic && miningStation.GetFood() > 0)
                miningStation.UnloadFood();
            if (owner.NonCybernetic && miningStation.GetProduction() > 0)
                miningStation.UnloadProduction();

            ChangeToStep(Mine);
        }

        void Setup(Empire owner, Planet planet)
        {
            StarDateAdded = owner.Universe.StarDate;
            TargetPlanet = planet;
            Owner = owner;
        }

        GoalStep BuildStationConstructor()
        {
            if (StationToBuild == null)
            {
                bool picked = Owner.isPlayer && !Owner.AutoPickBestMiningStation;
                StationToBuild = picked
                    ? ShipBuilder.StationDesignOrNull(Owner.data.MiningStation)
                    : ShipBuilder.PickMiningStation(Owner) ?? ShipBuilder.BuildableStationOrNull(Owner, Owner.data.DefaultMiningStation);
                if (StationToBuild == null)
                {
                    if (!picked)
                    {
                        Log.Warning($"{Owner.Name}: no mining station design it can build");
                        return GoalStep.GoalFailed;
                    }
                    if (Owner.data.CurrentMiningStation.NotEmpty())
                    {
                        string stale = Owner.data.CurrentMiningStation;
                        Owner.data.CurrentMiningStation = "";
                        Log.Warning($"{Owner.Name}: mining station design '{stale}' no longer exists, the automation window falls back to '{Owner.data.MiningStation}'");
                        return GoalStep.TryAgain;
                    }
                    Log.Warning($"{Owner.Name}: no mining station design to build, the default '{Owner.data.MiningStation}' does not exist either");
                    return GoalStep.GoalFailed;
                }

                if (!Owner.CanBuildStation(StationToBuild))
                {
                    string unbuildable = StationToBuild.Name;
                    StationToBuild = ShipBuilder.BuildableStationOrNull(Owner, Owner.data.DefaultMiningStation)
                                     ?? ShipBuilder.PickBestMiningStation(Owner);
                    if (StationToBuild == null)
                    {
                        Log.Warning($"{Owner.Name}: cannot build mining station design '{unbuildable}', and no other mining station design it can build");
                        return GoalStep.GoalFailed;
                    }
                }
            }

            Owner.AddInProgressMiningsStation(ExoticBonusType);
            if (!Owner.FindPlanetToBuildShipAt(Owner.SafeSpacePorts, StationToBuild, out Planet planetToBuildAt, portQuality: 1f))
                return GoalStep.TryAgain;

            Owner.AI.AddGoal(new BuildOrbital(planetToBuildAt, TargetPlanet, StationToBuild.Name, Owner, DynamicBuildPos));
            return GoalStep.GoToNextStep;
        }

        GoalStep WaitForConstructor()
        {
            if (MiningStation != null) // Mining Station was deployed by a consturctor
            {
                if (MiningStation.IsMiningStation)
                {
                    if (Owner.isPlayer)
                        Owner.Universe.Notifications.AddMiningStationBuiltNotification(MiningStation,TargetPlanet);

                    Owner.AddBuiltMiningStation(ExoticBonusType);
                    return GoalStep.GoToNextStep; // consturction ship managed to deploy the orbital
                }

                Log.Warning($"Mining Ops Goal: {MiningStation.Name} is not a mining station");
                return GoalStep.GoalFailed;
            }
            else if (ConstructionGoalInProgress)
            {
                Owner.AddInProgressMiningsStation(ExoticBonusType);
                return GoalStep.TryAgain;
            }

            return GoalStep.GoalFailed; // construction goal was canceled
        }

        GoalStep Mine()
        {
            if (MiningStation == null || !MiningStation.Active)
                return GoalStep.GoalFailed;

            if (MiningStation.Loyalty != Owner) // Was probably boarded
            {
                TargetPlanet.Mining.ChangeOpsOwnerIfAllStationsBoarded(MiningStation.Loyalty);
                MiningStation.Loyalty.AI.AddGoalAndEvaluate(new MiningOps(MiningStation.Loyalty, TargetPlanet, MiningStation));
                return GoalStep.GoalComplete;
            }

            if (MiningStation.Dismantling) // it waits for its end, or for being called off
            {
                MiningStation.Carrier.MiningBays.DestroyEmmiters();
                MiningStation.Carrier.MiningBays.UpdateIsRefining(0);
                return GoalStep.TryAgain;
            }

            if (TargetPlanet.Mining.Owner != Owner) // We are not the owners of this mining Ops yet
            {
                AddMiningStationPlan(Plan.MiningStationNotOpsOwner);
                MiningStation.Carrier.MiningBays.DestroyEmmiters();
                MiningStation.Carrier.MiningBays.UpdateIsRefining(0);
                return GoalStep.TryAgain;
            }

            // Factions do not mine (for now) and pirate owners will set scuttle (see PiratePostChangeLoyalty)
            if (!Owner.IsFaction)
            {
                RefineResources(RemainingConsumables);
                CreateSupplyGoalIfNeeded();
                RefitifNeeded();
                AiCallForHelpIfNeeded();
            }
            else
            {
                MiningStation.Carrier.MiningBays.DestroyEmmiters();
                MiningStation.Carrier.MiningBays.UpdateIsRefining(0);
            }

            return GoalStep.TryAgain;
        }

        void RefineResources(float availableConsumables)
        {
            Owner.AddBuiltMiningStation(ExoticBonusType);
            float maxRefiningPotential = MiningStation.TotalRefining * ActualRefiningRatio;
            Owner.AddMaxPotentialRefining(ExoticBonusType, maxRefiningPotential);

            if (availableConsumables <= 0)
            {
                AddMiningStationPlan(Plan.ExoticStationNoSupply);
                AddSupplyDeficit(MiningStation.TotalRefining);
                MiningStation.Carrier.MiningBays.DestroyEmmiters();
                MiningStation.Carrier.MiningBays.UpdateIsRefining(0);
                return;
            }

            float numRawResources = MiningStation.GetOtherCargo(ResourceCargoName);
            float numRefiningNeeded = Owner.GetRefiningNeeded(ExoticBonusType);
            MiningStation.Carrier.MiningBays.ProcessMiningBays(numRawResources, TargetPlanet);

            if (numRefiningNeeded <= 0 || numRawResources <= 0 || MiningStation.Loyalty != TargetPlanet.Mining.Owner)
            {
                AddMiningStationPlan(Plan.MiningStationIdle);
                MiningStation.Carrier.MiningBays.DestroyEmmiters();
                MiningStation.Carrier.MiningBays.UpdateIsRefining(0);
                return;
            }

            Owner.AddActiveMiningStation(ExoticBonusType);
            InSupplyChain = true;
            float maximumRawResources = MiningStation.TotalRefining.UpperBound(numRawResources);
            float consumablesNeeded = maximumRawResources * GlobalStats.Defaults.MiningStationFoodPerOneRefining;
            float consumeableRatio = availableConsumables / consumablesNeeded;
            float maxRawResourcesToRefine = maximumRawResources * consumeableRatio.UpperBound(1);
            float maxConsumablesToConsume = maxRawResourcesToRefine * GlobalStats.Defaults.MiningStationFoodPerOneRefining;
            float maxRefinedResources = maxRawResourcesToRefine * ActualRefiningRatio;
            float protuctionRatio = (numRefiningNeeded / maxRefinedResources).UpperBound(1);
            Owner.AddRefinedResource(ExoticBonusType, maxRefinedResources * protuctionRatio);
            MiningStation.Carrier.MiningBays.UpdateIsRefining(protuctionRatio);

            if (Owner.NonCybernetic)
                MiningStation.UnloadFood(maxConsumablesToConsume * protuctionRatio);
            else
                MiningStation.UnloadProduction(maxConsumablesToConsume * protuctionRatio);

            MiningStation.UnloadCargo(ResourceCargoName, maxRawResourcesToRefine * protuctionRatio);
            AddSupplyDeficit(-maxConsumablesToConsume * protuctionRatio);
            if (MiningStation.AI.OrderQueue.PeekFirst?.Plan != Plan.MiningStationRefining)
                AddMiningStationPlan(Plan.MiningStationRefining);
        }

        void CreateSupplyGoalIfNeeded()
        {
            if (MiningStation.Supply.InTradeBlockade)
                return;

            if (NeedsConsumables(RemainingConsumables)
                && Owner.AI.CountGoals(g => g.IsSupplyingGoodsToStationStationGoal(MiningStation)) < NumSupplyGoals)
            {
                Owner.AI.AddGoal(new SupplyGoodsToStation(Owner, MiningStation, Owner.IsCybernetic ? Goods.Production : Goods.Food));
            }
        }

        void RefitifNeeded()
        {
            if (NeedsRefit(out IShipDesign stationToRefit))
                Owner.AI.AddGoalAndEvaluate(new RefitOrbital(MiningStation, stationToRefit, Owner));
        }

        void AddMiningStationPlan(Plan plan)
        {
            if (!MiningStation.InCombat && !MiningStation.DoingRefit)
                MiningStation.AI.AddMiningStationPlan(plan);
        }

        bool NeedsRefit(out IShipDesign betterStation)
        {
            betterStation = null;
            if (Owner.isPlayer && !Owner.AutoBuildMiningStations)
                return false;

            // BestMiningStationWeCanBuild is null until Empire.UpdateBestOrbitals has run, and
            // can also stay null if the mod's data.MiningStation no longer resolves (Combined Arms
            // renames designs). No candidate -> nothing to refit toward.
            string bestRefit = Owner.isPlayer && !Owner.AutoPickBestMiningStation
                ? Owner.data.CurrentMiningStation
                : Owner.BestMiningStationWeCanBuild?.Name;
            if (bestRefit.IsEmpty())
                return false;

            // Refit only one station of this resource type on this planet per refit
            if (MiningStation.Name != bestRefit 
                && Owner.NeedMoreMiningOpsOfThis(ExoticBonusType)
                && !Owner.AI.HasGoal(g => g is RefitOrbital && g.ToBuild.IsMiningStation && g.OldShip == MiningStation))
            {
                betterStation = ShipBuilder.BuildableStationOrNull(Owner, bestRefit);
            }

            return betterStation != null;
        }

        void AiCallForHelpIfNeeded()
        {
            if (Owner.isPlayer)
                return;
            SolarSystem system = TargetPlanet.System;
            float enemyStr     = Owner.KnownEnemyStrengthNoResearchStationsIn(system);
            if (enemyStr > 0 && MiningStation.AI.BadGuysNear && !Owner.HasWarTaskTargetingSystem(system) && HelperFunctions.WorthAFleetToClear(Owner, system))
                Owner.AddDefenseSystemGoal(system, Owner.KnownEnemyStrengthIn(system), AI.Tasks.MilitaryTaskImportance.Normal);
        }

        void AddSupplyDeficit(float value)
        {
            if (value < 0)
                InSupplyChain = true;

            if (InSupplyChain)
            {
                SupplyDificit = (SupplyDificit + value).LowerBound(0);
                NumSupplyGoals = ((int)Math.Ceiling(SupplyDificit / Owner.AverageFreighterCargoCap)).Clamped(1, 3);
            }
        }

        bool NeedsConsumables(float availableConsumables) =>
            MiningStation.MiningStationCargoSpaceMax - availableConsumables > Owner.AverageFreighterCargoCap
            || availableConsumables / MiningStation.MiningStationCargoSpaceMax < 0.75f
            || availableConsumables < MiningStation.MiningStationCargoSpaceMax && MiningStation.Carrier.MiningBays.RefiningOutput == 0;

        // Note we do not allow a planet to have more than one mining ship construction goal
        // Otherwize this wont work
        bool ConstructionGoalInProgress => Owner.AI.HasGoal(g => g.IsBuildingOrbitalFor(TargetPlanet) && g.ToBuild.IsMiningStation);
    }
}
