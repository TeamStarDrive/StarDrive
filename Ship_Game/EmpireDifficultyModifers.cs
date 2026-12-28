namespace Ship_Game
{
    public class DifficultyModifiers
    {
        public readonly int SysComModifier;
        public readonly int DiploWeightVsPlayer;
        public readonly float BaseColonyGoals;
        public readonly float ColonyGoalMultiplier; // Multiplier to the colony goals by rank
        public readonly float ShipBuildStrMin;
        public readonly float ShipBuildStrMax;
        public readonly int ColonyRankModifier;
        public readonly float TaskForceStrength;
        public readonly bool DataVisibleToPlayer;
        public readonly float AngerMultiplierVsPlayer;
        public readonly int ShipLevel;
        public readonly bool HideTacticalData;
        public readonly float MaxDesiredPlanets;
        public readonly float CreditsMultiplier;
        public readonly float EnemyTroopStrength;
        public readonly float AirDefenseLossCap; // The most the troops an invasion asks grow for the landing crafts the target's air defense is expected to shoot down
        public readonly int MineralDecayDivider;
        public readonly float PiratePayModifier;
        public readonly int MinStartingColonies; // Starting colonies what we want
        public readonly int ExpandSearchTurns; // For Expansion
        public readonly int RemnantTurnsLevelUp; // How many turns should pass before Remnants level up
        public readonly float RemnantResourceMod; // Multiplier to Remnant Prod generation
        public readonly float RemnantNumBombers; // Multiplier to Remnant bombers wanted
        public readonly float RemnantRaidStrength; // Multiplier to the share of the target's offensive strength a Remnant raid is sized from
        public readonly int RemnantPortalCreationMod; // Determines portal creation on a new remnant level
        public readonly int StandByColonyShips;
        public readonly int TrustLostStoleColony; // Vs players
        public readonly bool ClaimTheftWithoutWarning; // Vs players: settling a claimed system closer to us is theft even if we did not warn them
        public readonly float FleetStrModifier; // AI increase/decrease str of fleets needs, when they win or lose vs another empire
        public readonly int NumSystemsToSniff; // Number of system the AI will try to re-scout until it is fully explored
        public readonly int NumWarTasksPerWar;
        public readonly int WarTaskPriorityMod; // higher priority vs player if at war with them
        public readonly int WarSneakiness; // modifier to prepare for war detection by the player (player will need better spy network to detect war plot)
        public readonly float HullTechMultiplier; // used in ship progression to modify hull tech cost if needed
        public readonly int CombatShipGoalsPerPlanet;
        public readonly int MiningOpsTurnsPerRun; // Mining Ops planner turn timer
        public readonly int MinimumThreatStr; // This is the minimum str empires begin to assess threat (number is in 1K)
        public readonly float MinimumThreatStrVsPlayer; // The same minimum when the other empire is the player (number is in 1K)
        public readonly float WarBaitPenaltyMultiplier; // Multiplier to the anger and trust loss of a colony offer that would set us against a neighbour
        public readonly float SalvageStationTrustLossVsPlayer; // Multiplier to the trust we lose in a player who builds a salvage platform in a system where we have a colony
        public readonly float RecoveryChance; // Multiplier to the player's chance to recover a derelict ship, 1 for the AI
        public readonly bool ColonyShipsFirst; // AI only: the colony ship of the earliest goal for a system the AI holds no planet in goes first in the build queue, behind only an Outpost, a Capital or a food or production building the governor puts first, unless at war with a major empire or preparing a war of its own (not a reprisal)

        // A mod can set the general str of remnant designs. Default is 2 an this is a multiplier for starting fleet multiplier
        public readonly float RemnantStrModifier; 

        // AI Buffs/Nerfs
        public readonly float FlatMoneyBonus;
        public readonly float ProductionMod;
        public readonly float ResearchMod;
        public readonly float TaxMod;
        public readonly float ShipCostMod;
        public readonly float TroopCostMod;
        public readonly float ResearchTaxMultiplier;
        public readonly float ModHpModifier;
        public readonly float MaxCoreProductionBonus; // Share of the workers a young empire's colonies add to production while they build, fading as its planets develop

        /// <summary>
        /// Higher than 1 will decrease colonization pace and vice versa
        /// </summary>
        public readonly float ExpansionMultiplier;

        /// <summary>
        /// For lower difficulties, this interval will be higher
        /// For high difficulty, the AI keeps checking expansion more frequently
        /// </summary>
        public readonly int ExpansionCheckInterval;

        public DifficultyModifiers(Empire empire, GameDifficulty difficulty)
        {
            float remnantGeneralStr = GlobalStats.Defaults.RemnantDesignStr;

            DataVisibleToPlayer    = false;
            FlatMoneyBonus         = 0;
            ProductionMod          = 0;
            ResearchMod            = 0;
            TaxMod                 = 0;
            ShipCostMod            = 0;
            TroopCostMod           = 0;
            ModHpModifier          = 0;
            ResearchTaxMultiplier  = 1;
            MaxCoreProductionBonus = 0.2f;
            switch (difficulty)
            {
                default:
                case GameDifficulty.Normal:
                    ShipBuildStrMin      = 0.7f;
                    ShipBuildStrMax      = 0.9f;
                    ColonyRankModifier   = 0;
                    TaskForceStrength    = 1.25f;
                    ShipLevel            = 0;
                    MinimumThreatStr     = 5;
                    MinimumThreatStrVsPlayer = 2.5f;
                    HideTacticalData     = false;
                    MaxDesiredPlanets    = 0.5f;
                    CreditsMultiplier    = 0.2f;
                    EnemyTroopStrength   = 1.4f;
                    AirDefenseLossCap    = 1.25f;
                    MineralDecayDivider  = 80;
                    PiratePayModifier    = 0.75f;
                    ExpansionMultiplier  = 1.0f;
                    ExpansionCheckInterval = 7; // every 7 turns
                    MinStartingColonies  = 3;
                    ExpandSearchTurns    = 200;
                    RemnantTurnsLevelUp  = 350;
                    RemnantResourceMod   = 0.5f;
                    RemnantNumBombers    = 0.75f;
                    RemnantRaidStrength  = 1.25f;
                    BaseColonyGoals      = 2;
                    ColonyGoalMultiplier = 0.5f;
                    StandByColonyShips   = 0;
                    TrustLostStoleColony = 15;
                    FleetStrModifier     = 0.2f;
                    NumSystemsToSniff    = 2;
                    NumWarTasksPerWar    = 3;
                    WarTaskPriorityMod   = 1;
                    RemnantStrModifier   = remnantGeneralStr + 0.5f;
                    WarSneakiness        = 0;
                    HullTechMultiplier   = 1f;
                    MiningOpsTurnsPerRun = 10;
                    RemnantPortalCreationMod = 12;
                    CombatShipGoalsPerPlanet = 3;
                    break;
                case GameDifficulty.Hard:
                    ShipBuildStrMin      = 0.8f;
                    ShipBuildStrMax      = 1f;
                    ColonyRankModifier   = 1;
                    TaskForceStrength    = 1.5f;
                    ShipLevel            = 2;
                    MinimumThreatStr     = 10;
                    MinimumThreatStrVsPlayer = 5;
                    HideTacticalData     = true;
                    MaxDesiredPlanets    = 0.75f;
                    CreditsMultiplier    = empire.isPlayer ? 0.3f : 0.1f;
                    EnemyTroopStrength   = 1.6f;
                    AirDefenseLossCap    = 1.5f;
                    MineralDecayDivider  = 60;
                    PiratePayModifier    = 1f;
                    ExpansionMultiplier  = 0.5f;
                    ExpansionCheckInterval = 5; // every 5 turns
                    MinStartingColonies  = 5;
                    ExpandSearchTurns    = 150;
                    RemnantTurnsLevelUp  = 325;
                    RemnantResourceMod   = 1f;
                    RemnantNumBombers    = 1f;
                    RemnantRaidStrength  = 1.5f;
                    BaseColonyGoals      = 4;
                    ColonyGoalMultiplier = 0.75f;
                    StandByColonyShips   = 3;
                    TrustLostStoleColony = 30;
                    FleetStrModifier     = 0.3f;
                    NumSystemsToSniff    = 3;
                    NumWarTasksPerWar    = 4;
                    WarTaskPriorityMod   = 1;
                    RemnantStrModifier   = remnantGeneralStr + 1;
                    WarSneakiness        = 10;
                    HullTechMultiplier   = 0.85f;
                    MiningOpsTurnsPerRun = 7;
                    RemnantPortalCreationMod = 10;
                    CombatShipGoalsPerPlanet = 4;
                    ColonyShipsFirst     = true;
                    if (!empire.isPlayer)
                    {
                        FlatMoneyBonus = 10;
                        ProductionMod  = 0.25f;
                        ResearchMod    = 0.5f;
                        TaxMod         = 0.5f;
                        ShipCostMod    = -0.2f;
                        TroopCostMod   = -0.2f;
                        MaxCoreProductionBonus = 0.4f;
                    }

                    break;
                case GameDifficulty.Brutal:
                    ShipBuildStrMin      = 0.9f;
                    ShipBuildStrMax      = 1f;
                    ColonyRankModifier   = 2;
                    TaskForceStrength    = 1.75f;
                    ShipLevel            = 3;
                    MinimumThreatStr     = 15;
                    MinimumThreatStrVsPlayer = 2.5f;
                    HideTacticalData     = true;
                    MaxDesiredPlanets    = 1f;
                    CreditsMultiplier    = empire.isPlayer ? 0.4f : 0.075f;
                    EnemyTroopStrength   = 1.8f;
                    AirDefenseLossCap    = 2f;
                    MineralDecayDivider  = 40;
                    PiratePayModifier    = 1.5f;
                    ExpansionMultiplier  = 0.25f; 
                    ExpansionCheckInterval = 3; // every 3 turns
                    MinStartingColonies  = 6;
                    ExpandSearchTurns    = 100;
                    RemnantTurnsLevelUp  = 300;
                    RemnantResourceMod   = 1.5f;
                    RemnantNumBombers    = 1.25f;
                    RemnantRaidStrength  = 1.75f;
                    BaseColonyGoals      = 5;
                    ColonyGoalMultiplier = 1;
                    StandByColonyShips   = 4;
                    TrustLostStoleColony = 45;
                    FleetStrModifier     = 0.4f;
                    NumSystemsToSniff    = 4;
                    NumWarTasksPerWar    = 5;
                    WarTaskPriorityMod   = 2;
                    RemnantStrModifier   = remnantGeneralStr + 1.5f;
                    WarSneakiness        = 25;
                    HullTechMultiplier   = 0.7f;
                    MiningOpsTurnsPerRun = 5;
                    RemnantPortalCreationMod = 6;
                    CombatShipGoalsPerPlanet = 5;
                    ColonyShipsFirst     = true;
                    if (!empire.isPlayer)
                    {
                        FlatMoneyBonus = 20;
                        ProductionMod  = 0.6f;
                        ResearchMod    = 1.2f;
                        TaxMod         = 1f;
                        ShipCostMod    = -0.4f;
                        ModHpModifier  = 0.1f;
                        TroopCostMod   = -0.4f;
                        ResearchTaxMultiplier  = 0.75f;
                        MaxCoreProductionBonus = 0.6f;
                    }

                    break;
                case GameDifficulty.Insane:
                    ShipBuildStrMin      = 0.9f;
                    ShipBuildStrMax      = 1f;
                    ColonyRankModifier   = 2;
                    TaskForceStrength    = 1.75f;
                    ShipLevel            = 5;
                    MinimumThreatStr     = 20;
                    MinimumThreatStrVsPlayer = 2.5f;
                    HideTacticalData     = true;
                    MaxDesiredPlanets    = 1f;
                    CreditsMultiplier    = empire.isPlayer ? 0.5f : 0.05f;
                    EnemyTroopStrength   = 1.8f;
                    AirDefenseLossCap    = 4f;
                    MineralDecayDivider  = 40;
                    PiratePayModifier    = 1.5f;
                    ExpansionMultiplier  = 0.1f; // 10x lower threshold, Insane AI can expand as much as it wants!
                    ExpansionCheckInterval = 1; // every turn, there is no limit!
                    MinStartingColonies  = 6;
                    ExpandSearchTurns    = 100;
                    RemnantTurnsLevelUp  = 275;
                    RemnantResourceMod   = 2f;
                    RemnantNumBombers    = 1.5f;
                    RemnantRaidStrength  = 1.75f;
                    BaseColonyGoals      = 6;
                    ColonyGoalMultiplier = 1;
                    StandByColonyShips   = 5;
                    TrustLostStoleColony = 60;
                    ClaimTheftWithoutWarning = true;
                    FleetStrModifier     = 0.5f;
                    NumSystemsToSniff    = 5;
                    NumWarTasksPerWar    = 5;
                    WarTaskPriorityMod   = 2;
                    RemnantStrModifier   = remnantGeneralStr + 2f;
                    WarSneakiness        = 40;
                    HullTechMultiplier   = 0.6f;
                    MiningOpsTurnsPerRun = 3;
                    RemnantPortalCreationMod = 5;
                    CombatShipGoalsPerPlanet = 6;
                    ColonyShipsFirst     = true;
                    if (!empire.isPlayer)
                    {
                        FlatMoneyBonus         = 30;
                        ProductionMod          = 1.2f;
                        ResearchMod            = 2f;
                        TaxMod                 = 1.5f;
                        ShipCostMod            = -0.6f;
                        TroopCostMod           = -0.6f;
                        ModHpModifier          = 0.25f;
                        ResearchTaxMultiplier  = 0.3f;
                        MaxCoreProductionBonus = 0.8f;
                    }

                    break;
            }

            SysComModifier      = (int)(((int)difficulty + 1) * 0.5f + 0.5f);
            DiploWeightVsPlayer = (int)difficulty + 1;
            AngerMultiplierVsPlayer = 1 + ((int)difficulty) * 0.25f;
            WarBaitPenaltyMultiplier = ((int)difficulty + 1) * 0.5f;
            SalvageStationTrustLossVsPlayer = 1 + ((int)difficulty) * 0.25f;
            RecoveryChance = empire.isPlayer ? 1 - ((int)difficulty) * 0.25f : 1;

            if (empire.isPlayer)
            {
                BaseColonyGoals    = 5;
                ShipBuildStrMin    = 1f;
                ShipBuildStrMax    = 1f;
                ColonyRankModifier = 0;
                TaskForceStrength  = 1f;
                MiningOpsTurnsPerRun = 3;
                ExpansionCheckInterval = 2;
                ColonyShipsFirst   = false;
                if (empire.Universe.P.FixedPlayerCreditCharge && difficulty > GameDifficulty.Normal)
                    CreditsMultiplier = 0.2f;
            }
        }
    }
}
