using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Debug;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Empires.Components;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.Fleets;
using Ship_Game.Universe;
using Ship_Game.Utils;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.AI.Tasks;

namespace Ship_Game
{
    using static ShipBuilder;

    public enum TechUnlockType
    {
        Normal,
        Spy,
        Diplomacy,
        Event
    }

    [StarDataType]
    public sealed partial class Empire : IDisposable, IEmpireShipLists
    {
        [StarData] public Map<string, TechEntry> TechnologyDict;

        [StarData] public readonly Map<string, bool> UnlockedHullsDict;
        [StarData] readonly Map<string, bool> UnlockedTroopDict;
        [StarData] readonly Map<string, bool> UnlockedBuildingsDict;
        [StarData] readonly Map<string, bool> UnlockedModulesDict;

        [StarData] readonly Array<Troop> UnlockedTroops;
        [StarData] readonly HashSet<string> UnlockedGroundWeapons = new();
        [StarData] readonly HashSet<string> UnlockedGroundGear = new();
        [StarData] public Array<Ship> Inhibitors;

        public const float StartingMoney = 1000f;
        float MoneyValue = StartingMoney;
        [StarData] public float Money
        {
            get => MoneyValue;
            set => MoneyValue = value.NaNChecked(MoneyLastTurn, "Empire.Money");
        }

        [StarData] readonly Array<Planet> OwnedPlanets;
        [StarData] readonly Array<SolarSystem> OwnedSolarSystems;
        // the systems with salvageable derelicts it knows of, so it knows every derelict in them; on the sim thread, rebuilt on load
        public readonly HashSet<SolarSystem> DerelictSystems = new();
        public IReadOnlyList<Ship> OwnedShips => EmpireShips.OwnedShips;
        public IReadOnlyList<Ship> OwnedProjectors => EmpireShips.OwnedProjectors;

        [StarData] public IncomingThreatDetector ThreatDetector;
        public IncomingThreat[] SystemsWithThreat => ThreatDetector.SystemsWithThreat;

        [StarData] int TurnCount = 1;

        [StarData] public EmpireData data;
        public DiplomacyDialog dd;
        public string PortraitName => data.PortraitName;

        // its race's Skilled or Haphazard Engineers, which derelict recovery goes by, read again only when its traits change
        public float RaceEngineers
        {
            get
            {
                string traits = data.SelectedTraitSet;
                if (!ReferenceEquals(traits, EngineersReadFrom))
                {
                    Engineers = DerelictRecovery.EngineersOf(traits);
                    EngineersReadFrom = traits;
                }
                return Engineers;
            }
        }
        string EngineersReadFrom;
        float Engineers;
        public bool ScanComplete = true;

        [StarData] public bool AutoTaxes;

        // faction means it's not an actual Empire like Humans or Kulrathi
        // it doesn't normally colonize or make war plans.
        // it gets special instructions, usually event based, for example Corsairs
        [StarData] public bool IsFaction;

        // For Pirate Factions. This will allow the Empire to be pirates
        [StarData] public Pirates Pirates { get; private set; }

        // For Remnants Factions. This will allow the Empire to be Remnants
        [StarData] public Remnants Remnants { get; private set; }

        [StarData] public Color EmpireColor;

        // the player's ships take the empire color while the player's box is on, every opponent's and the pirates' while the opponents' box is; other factions keep their look
        bool WearsOwnColor => isPlayer ? Universe.P.PlayerHullColors : Universe.P.OpponentHullColors && (!IsFaction || WeArePirates);

        public Microsoft.Xna.Framework.Vector4 HullTint => HullTintOf(data.HullColors, EmpireColor, WearsOwnColor);

        // on the tint-mapped paint of any hull, when its race paints its ships; W = 0 for none
        public static Microsoft.Xna.Framework.Vector4 HullTintOf(HullColorParts parts, Color color, bool worn)
            => worn && parts == HullColorParts.Paint ? new(color.ToVector3(), 1f) : default;

        [StarData] public UniverseState Universe;

        [StarData] public EmpireAI AI;
        public ThreatMatrix Threats => AI.ThreatMatrix;

        [StarData] internal float UpdateTimer;

        [StarData] public bool isPlayer;
        [StarData] public bool IsDefeated { get; private set; }
        public float TotalShipMaintenance { get; private set; }
        public float TotalWarShipMaintenance { get; private set; }
        public float TotalCivShipMaintenance { get; private set; }
        public float TotalEmpireSupportMaintenance { get; private set; }
        public float TotalOrbitalMaintenance { get; private set; }
        public float TotalMaintenanceInScrap { get; private set; }
        public float TotalTroopShipMaintenance { get; private set; }
        public float NetPlanetIncomes { get; private set; }
        public float ExoticCreditsBonus { get; private set; } = 1;
        public float TroopCostOnPlanets { get; private set; } // Maintenance in all Owned planets
        public float TroopInSpaceFoodNeeds { get; private set; }
        public float TotalFoodPerColonist { get; private set; }
        public float GrossPlanetIncome { get; private set; }
        public float PotentialIncome { get; private set; }
        public float ExcessGoodsMoneyAddedThisTurn { get; private set; } // money tax from excess goods
        [StarData] public float ExcessCargoMoney { get; private set; } // tax on food and production a full colony store could not take from a ship, and on a refund no colony could take, since the last turn's income
        float ExcessCargoMoneyCollected; // that tax as the last turn's income collected it
        public float MoneyLastTurn;
        [StarData] public float AllTimeTradeIncome;
        [StarData] public bool AutoBuildSpaceRoads;
        [StarData] public bool AutoExplore;
        [StarData] public bool AutoColonize;
        [StarData] public bool AutoResearch;
        [StarData] public bool AutoBuildResearchStations;
        [StarData] public bool AutoBuildMiningStations;
        [StarData("AutoBuildSalvageStations")] public bool AutoSalvage;
        [StarData] public int TotalScore;
        [StarData] public float TechScore;
        [StarData] public float ExpansionScore;
        [StarData] public float MilitaryScore;
        [StarData] public float IndustrialScore;

        // This is the original capital of the empire. It is used in capital elimination and 
        // is used in capital elimination and also to determine if another capital will be moved here if the
        // empire retakes this planet. This value should never be changed after it was set.
        [StarData] public Planet Capital { get; private set; } 

        public int EmpireShipCombat { get; private set; }    //fbedard
        public int EmpirePlanetCombat { get; private set; }  //fbedard
        public bool CanBuildCapitals { get; private set; }
        public bool CanBuildBattleships { get; private set; }
        public bool CanBuildCruisers { get; private set; }
        public bool CanBuildFrigates { get; private set; }
        public bool CanBuildCorvettes { get; private set; }
        public bool CanBuildCarriers { get; private set; }
        public bool CanBuildBombers { get; private set; }
        public bool CanBuildTroopShips { get; private set; }
        public bool CanBuildSupportShips { get; private set; }
        public bool CanBuildPlatforms { get; private set; }
        public bool CanBuildStations { get; private set; }
        public bool CanBuildShipyards { get; private set; }
        public bool CanBuildResearchStations { get; private set; }
        public bool CanBuildMiningStations { get; private set; }
        // its race's salvage ship, or null for a race without one
        public IShipDesign SalvageShipDesign => ResourceManager.SalvageShipDesignOf(data);
        // a salvage ship with a platform's load of cargo room for each salvage unit, the ordnance a launch takes, and the warp range the AI needs, is among the designs it can build
        public bool CanBuildSalvageShips { get; private set; }
        [StarData] public float CurrentMilitaryStrength;
        [StarData] public float OffensiveStrength; // No Orbitals
        [StarData] public LoyaltyLists EmpireShips;
        public float CurrentTroopStrength { get; private set; }
        public Color ThrustColor0;
        public Color ThrustColor1;
        public float MaxColonyValue { get; private set; }
        public float TotalColonyValues { get; private set; }
        public float TotalColonyPotentialValues { get; private set; }
        // share of workers a core world adds to production while it builds, fading as the empire's planets develop
        public float CoreProductionBonus { get; private set; }
        public IShipDesign BestPlatformWeCanBuild { get; private set; }
        public IShipDesign BestStationWeCanBuild { get; private set; }
        public IShipDesign BestResearchStationWeCanBuild { get; private set; }
        public IShipDesign BestMiningStationWeCanBuild { get; private set; }
        public HashSet<string> ShipTechs = new();
        [StarData] public Vector2 WeightedCenter;
        [StarData] public bool RushAllConstruction;

        [StarDataType]
        public class DiplomacyQueueItem
        {
            [StarData] public int EmpireId;
            [StarData] public string Dialog;
        }

        // Empire IDs, for player only
        [StarData] public Array<DiplomacyQueueItem> DiplomacyContactQueue { get; private set; }
        [StarData] public bool AutoPickBestColonizer;
        [StarData] public bool AutoPickConstructors;
        [StarData] public bool AutoBuildTerraformers;
        [StarData] public bool AutoPickBestResearchStation;
        [StarData] public bool AutoPickBestMiningStation;
        [StarData] public bool AutoPickBestSalvageShip;
        [StarData] public bool SymmetricDesignMode = true;
        [StarData] public Array<string> ObsoletePlayerShipModules;

        public int AtWarCount;

        public const string DefaultBoardingShuttleName = "Assault Shuttle";
        public const string DefaultSupplyShuttleName   = "Supply Shuttle";
        public const string DefaultMiningShipName      = "Mining Ship";
        public Ship BoardingShuttle => ResourceManager.GetShipTemplate(DefaultBoardingShuttleName, false);
        public Ship SupplyShuttle   => ResourceManager.GetShipTemplate(DefaultSupplyShuttleName);
        public bool IsCybernetic  => data.Traits.Cybernetic != 0;
        public bool NonCybernetic => data.Traits.Cybernetic == 0;
        public bool WeArePirates  => Pirates != null; // Use this to figure out if this empire is pirate faction
        public bool WeAreRemnants => Remnants != null; // Use this to figure out if this empire is pirate faction

        public bool HavePackMentality => data.Traits.Pack > 0;

        public float MaximumIncome       => PotentialIncome + TotalTradeMoneyAddedThisTurn + ExcessGoodsMoneyAddedThisTurn + data.FlatMoneyBonus; // + AverageTradeIncome + data.FlatMoneyBonus;
        public float MaximumStableIncome => PotentialIncome + AverageTradeIncome + data.FlatMoneyBonus;
        // Income this turn before deducting ship maintenance
        public float GrossIncome                 => GrossPlanetIncome + TotalTradeMoneyAddedThisTurn + ExcessGoodsMoneyAddedThisTurn + data.FlatMoneyBonus + TotalMoneyLeechedLastTurn;
        public float NetIncome                   => GrossIncome - AllSpending;
        public float TotalBuildingMaintenance    => GrossPlanetIncome - NetPlanetIncomes;
        public float BuildingAndShipMaint        => TotalBuildingMaintenance + TotalShipMaintenance;
        public float AllSpending                 => BuildingAndShipMaint + MoneySpendOnProductionThisTurn + TroopCostOnPlanets + EspionageCostLastTurn;
        public bool IsExpansionists              => data.EconomicPersonality?.Name == "Expansionists";
        public bool IsIndustrialists             => data.EconomicPersonality?.Name == "Industrialists";
        public bool IsGeneralists                => data.EconomicPersonality?.Name == "Generalists";
        public bool IsMilitarists                => data.EconomicPersonality?.Name == "Militarists";
        public bool IsTechnologists              => data.EconomicPersonality?.Name == "Technologists";
        public bool Rebels => data.IsRebelFaction;

        [StarData] public Empire ParentEmpire { get; private set; }
        public float MoneySpendOnProductionThisTurn { get; private set; }
        public float MoneySpendOnProductionNow { get; private set; }

        [StarData] public readonly EmpireResearch Research;
        public float TotalPopBillion { get; private set; }
        public float MaxPopBillion { get; private set; }
        public DifficultyModifiers DifficultyModifiers { get; private set; }
        public PersonalityModifiers PersonalityModifiers { get; private set; }

        // the colony ship of our earliest goal for a system we hold no planet in goes first in our build queues, unless we are at war with a major empire or preparing a war of our own (not a reprisal)
        public bool ColonyShipsGoFirst => DifficultyModifiers.ColonyShipsFirst && !IsAtWarWithMajorEmpire && OwnWarPreparations == 0;

        // per-faction pseudo-random source
        public readonly RandomBase Random = new ThreadSafeRandom();

        // picked as the empire is made and saved, for the draws a reload must not change
        [StarData] public int LuckSeed { get; private set; }

        // a draw from 0 to 1 that is this empire's own for what it rolls, the same after every load: the key names what is rolled, such as an object's id, and the index which of its draws
        public float Luck(int key, int index)
        {
            ulong x = Mix(((ulong)(uint)LuckSeed << 32) | (uint)Id);
            x = Mix(x ^ (uint)key);
            x = Mix(x ^ (uint)index);
            return (x >> 40) / (float)(1 << 24); // 24 bits make a float in [0, 1)
        }

        // the SplitMix64 finish, so seeds, ids and keys next to each other draw unalike
        static ulong Mix(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        /// <summary>
        /// Empire unique ID. If this is 0, then this empire is invalid!
        /// Set in UniverseState_Empires.cs
        /// Also: UniverseState.Empires.IndexOf(this) == (Id - 1)
        /// </summary>
        [StarData] public int Id;

        public string Name => data.Traits.Name;

        // @note This is used as a placeholder empire for entities that have no logical allegiance
        //       withing the known universe. They belong to the mythical `Void` -- pure Chaos of nothingness
        public static Empire Void = new(null)
        {
            Id = -1, data = new() { Traits = new() { Name = "Void" } }
        };

        [StarDataConstructor] Empire() { }

        public Empire(UniverseState us)
        {
            Universe = us;
            LuckSeed = Random.Int(1, int.MaxValue - 1);
            Research = new(this);

            EmpireShips = new(this);

            TechnologyDict = new();
            UnlockedHullsDict = new();
            UnlockedTroopDict = new();
            UnlockedBuildingsDict = new();
            UnlockedModulesDict = new();
            UnlockedTroops = new();

            Inhibitors = new();
            OwnedPlanets = new();
            OwnedSolarSystems = new();

            ThreatDetector = new();

            ShipsWeCanBuild = new();
            SpaceStationsWeCanBuild = new();

            DiplomacyContactQueue = new();
            ObsoletePlayerShipModules = new();

            ExoticBonuses = new();
            foreach (Good good in ResourceManager.TransportableGoods.Filter(g => g.IsGasGiantMineable))
                ExoticBonuses.Add(good.ExoticBonusType, new EmpireExoticBonuses(this, good));
        }

        // Create REBELS
        public Empire(UniverseState us, Empire parentEmpire, EmpireData data) : this(us)
        {
            this.data = data;
            IsFaction = true;
            LuckSeed = parentEmpire.LuckSeed; // so a reload that raises them again draws the same for them; their id keeps their draws their own
            EmpireColor = new Color(128, 128, 128, 255);

            // clone the entire tech tree
            foreach (var tech in parentEmpire.TechnologyDict)
                TechnologyDict[tech.Key] = new TechEntry(clone: tech.Value, newOwner:this);

            ExoticBonuses = new();
            foreach (Good good in ResourceManager.TransportableGoods.Filter(g => g.IsGasGiantMineable))
                ExoticBonuses.Add(good.ExoticBonusType, new EmpireExoticBonuses(this, good));

            Initialize();
            UpdatePopulation();
            ParentEmpire = parentEmpire;
        }

        [StarDataDeserialized(typeof(TechEntry), typeof(EmpireData), typeof(UniverseParams), typeof(Planet), typeof(ShipDesign))]
        void OnDeserialized(UniverseState us)
        {
            RemoveResetFleets();
            dd = ResourceManager.GetDiplomacyDialog(data.DiplomacyDialogPath);
            GroundWeaponsSnapshot = SnapshotOfGroundWeapons();
            GroundGearSnapshot = SnapshotOfGroundGear();
            CommonInitialize();
            if (!data.IsRebelFaction)
                RecomputeRefiningRatioMultiplier();
        }

        void RecomputeRefiningRatioMultiplier()
        {
            float multiplier = 1f;
            foreach (TechEntry entry in TechEntries)
                multiplier += entry.ResearchedRefiningRatioBonus(this);
            data.RefiningRatioMultiplier = multiplier;
        }

        public float GetProjectorRadius()
        {
            return Universe.DefaultProjectorRadius * data.SensorModifier;
        }

        public void SetAsPirates(EmpireAI ai)
        {
            if (IsDefeated)
                return;

            if (Universe.P.DisablePirates)
            {
                IsDefeated = true;
            }
            else
            {
                Pirates = new Pirates(this, ai);
            }
        }

        public void SetAsRemnants(EmpireAI ai)
        {
            Remnants = new Remnants(this, ai);
        }

        // Factions skip the major-opponent setup in UniverseGenerator that copies
        // DifficultyModifiers.ShipCostMod onto Traits.ShipCostMod (the field GetCost reads),
        // so without this their ship costs would ignore the difficulty modifier. Call from
        // faction setup so faction ship pricing tracks the rest of the game.
        public void ApplyFactionShipCostMod()
        {
            data.Traits.ShipCostMod += DifficultyModifiers.ShipCostMod;
        }

        public void AddMoney(float moneyDiff)
        {
            Money += moneyDiff;
        }

        // paid with the next turn's income, among the excess goods
        public void AddExcessCargoMoney(float money)
        {
            ExcessCargoMoney += money;
        }

        public void TriggerAllShipStatusUpdate()
        {
            foreach (Ship ship in OwnedShips) //@todo can make a global ship unlock flag.
                ship.ShipStatusChanged = true;
        }

        public bool GetCurrentCapital(out Planet capital)
        {
            capital      = null;
            var capitals = OwnedPlanets.Filter(p => p.HasCapital);
            if (capitals.Length > 0)
                capital = capitals.First();

            return capitals.Length > 0;
        }

        // this will get the name of an Assault Shuttle if defined in race.xml or use default one
        public string GetAssaultShuttleName()
        {
            if (data.DefaultAssaultShuttle.NotEmpty() &&
                ResourceManager.ShipTemplateExists(data.DefaultAssaultShuttle))
            {
                return data.DefaultAssaultShuttle;
            }
            return BoardingShuttle.Name;
        }

        // this will get the name of a Supply Shuttle if defined in race.xml or use default one
        public string GetSupplyShuttleName()
        {
            if (data.DefaultSupplyShuttle.NotEmpty() && 
                ResourceManager.ShipTemplateExists(data.DefaultSupplyShuttle))
            {
                return data.DefaultSupplyShuttle;
            }
            return DefaultSupplyShuttleName;
        }

        // this will get the name of a Mining Ship if defined in race.xml or use default one
        public string GetMiningShipName()
        {
            if (data.DefaultMiningShip.NotEmpty() &&
                ResourceManager.ShipTemplateExists(data.DefaultMiningShip))
            {
                return data.DefaultMiningShip;
            }
            return DefaultMiningShipName;
        }

        public float KnownEnemyStrengthIn(SolarSystem s, Empire e) => AI.ThreatMatrix.GetHostileStrengthAt(e, s.Position, s.Radius);
        public float KnownEnemyStrengthIn(SolarSystem s) => AI.ThreatMatrix.GetHostileStrengthAt(s.Position, s.Radius);
        public ThreatMatrix.HostilePresence KnownEnemyPresenceIn(SolarSystem s) => AI.ThreatMatrix.GetHostilePresenceAt(s.Position, s.Radius);
        public float KnownEnemyStrengthNoResearchStationsIn(Vector2 pos, float radius) 
            => AI.ThreatMatrix.GetHostileStrengthNoResearchStationsAt(pos, radius);

        public float KnownEnemyStrengthNoResearchStationsIn(SolarSystem s) 
            => AI.ThreatMatrix.GetHostileStrengthNoResearchStationsAt(s.Position, s.Radius);
        public float KnownEmpireStrength(Empire e) => AI.ThreatMatrix.KnownEmpireStrength(e);

        public WeaponTagModifier WeaponBonuses(WeaponTag which) => data.WeaponTags[which];

        public int GetTypicalTroopStrength()
        {
            IReadOnlyList<Troop> unlockedTroops = GetUnlockedTroops();
            float str = 0f;
            for (int i = 0; i < unlockedTroops.Count; ++i)
                str = Math.Max(str, unlockedTroops[i].StrengthFor(this));
            return (int)str.LowerBound(1);
        }

        /// <summary>
        /// Returns the Player's Environment Modifier based on a planet's category.
        /// </summary>
        public float PlayerEnvModifier(PlanetCategory category) => RacialEnvModifer(category, Universe.Player);

        /// <summary>
        /// Returns the Player's Preferred Environment Modifier.
        /// </summary>
        public float PlayerPreferredEnvModifier
            => RacialEnvModifer(Universe.Player.data.PreferredEnvPlanet, Universe.Player);


        /// <summary>
        /// Returns the preferred Environment Modifier of a given empire.This is null Safe.
        /// </summary>
        public static float PreferredEnvModifier(Empire empire)
            => empire == null ? 1 : RacialEnvModifer(empire.data.PreferredEnvPlanet, empire);


        /// <summary>
        /// Returns the preferred Environment Modifier of a given empire. This is null Safe.
        /// </summary>
        public static float RacialEnvModifer(PlanetCategory category, Empire empire)
        {
            float modifer = 1f; // If no Env tags were found, the multiplier is 1.
            if (empire == null)
                return modifer;

            switch (category)
            {
                case PlanetCategory.Terran:   modifer = empire.data.Traits.EnvTerran;   break;
                case PlanetCategory.Oceanic:  modifer = empire.data.Traits.EnvOceanic;  break;
                case PlanetCategory.Steppe:   modifer = empire.data.Traits.EnvSteppe;   break;
                case PlanetCategory.Tundra:   modifer = empire.data.Traits.EnvTundra;   break;
                case PlanetCategory.Swamp:    modifer = empire.data.Traits.EnvSwamp;    break;
                case PlanetCategory.Desert:   modifer = empire.data.Traits.EnvDesert;   break;
                case PlanetCategory.Ice:      modifer = empire.data.Traits.EnvIce;      break;
                case PlanetCategory.Barren:   modifer = empire.data.Traits.EnvBarren;   break;
                case PlanetCategory.Volcanic: modifer = empire.data.Traits.EnvVolcanic; break;
            }

            return modifer;
        }

        public void SetAsDefeated()
        {
            if (IsDefeated)
                return;

            IsDefeated = true;
            ClearInfluenceList();
            foreach (SolarSystem solarSystem in Universe.Systems)
                solarSystem.OwnerList.Remove(this);

            if (IsFaction)
            {
                DisbandShips();
                return;
            }

            foreach (Relationship rel in ActiveRelations)
            {
                BreakAllTreatiesWith(rel.Them, includingPeace: true);
                GetRelations(rel.Them).AtWar = false;
                rel.Them.GetRelations(this).AtWar = false;
            }

            foreach (Ship ship in OwnedShips)
            {
                ship.AI.ClearOrders();
            }
            AI.ClearGoals();
            AI.EndAllTasks();
            ResetFleets();

            foreach (Ship s in OwnedShips)
            {
                if (s.IsResearchStation|| s.IsMiningStation)
                    s.QueueTotalRemoval();
            }
            DisbandShips();
            data.AgentList.Clear();
        }

        // a defeated empire or faction, or the rebels of a defeated empire holding no planets, whose ships disband
        public bool HasEnded => IsDefeated || data.IsRebelFaction && OwnedPlanets.Count == 0 && RisenFromADefeatedEmpire;

        // every empire whose rebels these are has been defeated; races in a mod can share one rebel faction
        bool RisenFromADefeatedEmpire
        {
            get
            {
                bool risen = false;
                var empires = Universe.Empires;
                for (int i = 0; i < empires.Count; ++i)
                {
                    if (empires[i].IsFaction || empires[i].data.RebelName != data.Traits.Name)
                        continue;
                    if (!empires[i].IsDefeated)
                        return false;
                    risen = true;
                }
                return risen;
            }
        }

        // each ship of an empire that has ended self-destructs within a few minutes, a subspace projector at once
        public void DisbandShips()
        {
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship.Active && ship.ScuttleTimer < 0f)
                    ship.ScuttleTimer = Random.Float(30f, 180f);
            }
            IReadOnlyList<Ship> projectors = OwnedProjectors;
            for (int i = 0; i < projectors.Count; i++)
            {
                Ship projector = projectors[i];
                if (projector.Active && projector.ScuttleTimer < 0f)
                    projector.ScuttleTimer = 0.01f;
            }
        }

        public void SetAsMerged()
        {
            if (IsDefeated)
                return;

            IsDefeated = true;
            ClearInfluenceList();
            foreach (SolarSystem solarSystem in Universe.Systems)
                solarSystem.OwnerList.Remove(this);

            if (IsFaction)
                return;

            foreach (Relationship rel in ActiveRelations)
            {
                BreakAllTreatiesWith(rel.Them, includingPeace: true);
            }

            AI.ClearGoals();
            AI.EndAllTasks();
            ResetFleets();
            EmpireShips.Clear();
            data.AgentList.Clear();
        }

        public string[] GetUnlockedHulls() => UnlockedHullsDict.FilterSelect((hull,unlocked) => unlocked,
                                                                             (hull,unlocked) => hull);
        public bool IsHullUnlocked(string hullName) => UnlockedHullsDict.Get(hullName, out bool unlocked) && unlocked;

        public IReadOnlyList<Troop> GetUnlockedTroops() => UnlockedTroops;

        public bool IsBuildingUnlocked(string name) => UnlockedBuildingsDict.TryGetValue(name, out bool unlocked) && unlocked;
        public bool IsBuildingUnlocked(int bid) => ResourceManager.GetBuilding(bid, out Building b)
                                                        && IsBuildingUnlocked(b.Name);

        public IEnumerable<Building> GetUnlockedBuildings()
        {
            foreach (KeyValuePair<string, bool> kv in UnlockedBuildingsDict)
                if (kv.Value && ResourceManager.GetBuilding(kv.Key, out Building b))
                    yield return b;
        }

        public bool CanTerraformVolcanoes   => IsBuildingUnlocked(Building.TerraformerId) && data.Traits.TerraformingLevel >= 1;
        public bool CanTerraformPlanetTiles => IsBuildingUnlocked(Building.TerraformerId) && data.Traits.TerraformingLevel >= 2;
        public bool CanFullTerraformPlanets => IsBuildingUnlocked(Building.TerraformerId) && data.Traits.TerraformingLevel >= 3;

        public float AverageSystemDistanceFromCenter => OwnedSolarSystems.Count == 0 ? 0 : OwnedSolarSystems.Average(s => s.Position.Distance(WeightedCenter));

        public bool IsModuleUnlocked(string moduleUID) => UnlockedModulesDict.TryGetValue(moduleUID, out bool found) && found;

        public Map<string, TechEntry>.ValueCollection TechEntries => TechnologyDict.Values;
        public TechEntry[] UnlockedTechs => TechEntries.Filter(e => e.Unlocked);

        public TechEntry GetTechEntry(string uid)
        {
            if (TechnologyDict.TryGetValue(uid, out TechEntry techEntry))
                return techEntry;
            Log.Error($"Empire GetTechEntry: Failed To Find Tech: ({uid})");
            return TechEntry.None;
        }

        public bool TryGetTechEntry(string uid, out TechEntry techEntry)
        {
            return TechnologyDict.TryGetValue(uid, out techEntry);
        }

        public bool HasTechEntry(string uid) => TechnologyDict.ContainsKey(uid);

        public Array<TechEntry> TechsAvailableForTrade()
        {
            var tradeTechs = new Array<TechEntry>();
            foreach (TechEntry entry in TechEntries)
            {
                if (entry.Unlocked && !entry.IsMultiLevel) // FB: Multi level techs trade will not work well for now
                    tradeTechs.Add(entry);
            }
            return tradeTechs;
        }

        public Array<TechEntry> CurrentTechsResearchable()
        {
            var availableTechs = new Array<TechEntry>();

            foreach (TechEntry tech in TechEntries)
            {
                if (tech.CanBeResearched
                    && tech.Discovered
                    && !tech.IsHidden(this)
                    && (tech.shipDesignsCanuseThis || tech.Tech.BonusUnlocked.NotEmpty)
                    && HavePreReq(tech.UID))
                {
                    availableTechs.Add(tech);
                    tech.SetLookAhead(this);
                }
            }
            return availableTechs;
        }

        public bool HasUnlocked(string uid)       => GetTechEntry(uid).Unlocked;
        public bool HasDiscovered(string techId)  => GetTechEntry(techId).Discovered;
        public float TechCost(string techId)      => GetTechEntry(techId).TechCost;

        /// <summary>
        /// this appears to be broken.
        /// </summary>
        public IReadOnlyList<SolarSystem> GetOwnedSystems() => OwnedSolarSystems;
        public IReadOnlyList<Planet> GetPlanets()           => OwnedPlanets;
        public int NumPlanets                               => OwnedPlanets.Count;
        public int NumSystems                               => OwnedSolarSystems.Count;
        public int GetTotalPlanetsWarValue() => (int)OwnedPlanets.Sum(p => p.ColonyWarValueTo(this));

        public void RemovePlanet(Planet planet, Empire attacker)
        {
            // No relationship when attacker == us (e.g. a meteor wiping an Unknown-faction
            // colony, attributed to Universe.Unknown): skip the colony-loss bookkeeping.
            if (GetRelations(attacker, out Relationship rel))
                rel.LostAColony(planet, attacker);
            RemovePlanet(planet);

            if (!isPlayer && attacker.data.IsRebelFaction)
                MilitaryTask.CreateClaimTask(this, planet, KnownEnemyStrengthIn(planet.System), attacker, 1);
        }

        public void RemovePlanet(Planet planet)
        {
            planet.SetPrioritizedPort(false);
            OwnedPlanets.Remove(planet);
            planet.SetSpecializedTradeHub(false);
            if (!planet.System.HasPlanetsOwnedBy(this)) // system no more in owned planets?
                OwnedSolarSystems.Remove(planet.System);

            Universe.OnPlanetOwnerRemoved(this, planet);
            if (planet.System.EmpireOwnsDysonSwarm(this) && !planet.System.HasPlanetsOwnedBy(this))
                planet.System.KillDysonSwarm();

            CalcWeightedCenter(calcNow: true);
            UpdateRallyPoints(); // update rally points every time OwnedPlanets changes
            AI.SpaceRoadsManager.RemoveRoadIfNeeded(planet.System);
            if (planet.HasBuilding(b => b.BuildOnlyOnce))
                UpdateBlueprintsCompletion();
        }

        // the BIDs of the one-per-empire buildings on our planets, null until looked up again after one is placed, removed or changes hands
        HashSet<int> OnePerEmpireStanding;
        int OnePerEmpireChanges;

        public bool OnePerEmpireBuildingStands(int bid)
        {
            HashSet<int> standing = OnePerEmpireStanding;
            if (standing == null)
            {
                int changes = OnePerEmpireChanges;
                standing = new();
                for (int i = 0; i < OwnedPlanets.Count; ++i)
                {
                    foreach (Building b in OwnedPlanets[i].Buildings)
                        if (b.BuildOnlyOnce)
                            standing.Add(b.BID);
                }
                if (changes == OnePerEmpireChanges) // kept only if nothing changed while it was gathered
                    OnePerEmpireStanding = standing;
            }
            return standing.Contains(bid);
        }

        // a one-per-empire building counts toward the plans of all the empire's planets
        public void UpdateBlueprintsCompletion()
        {
            ++OnePerEmpireChanges;
            OnePerEmpireStanding = null;
            RefreshBlueprints();
        }

        void RefreshBlueprints()
        {
            if (Universe?.Screen is { IsOnSimThread: false } screen)
            {
                screen.RunOnSimThread(RefreshBlueprints);
                return;
            }
            foreach (Planet planet in OwnedPlanets)
                planet.Blueprints?.UpdateCompletion();
        }

        public void ClearAllPlanets()
        {
            OwnedPlanets.Clear();
            OwnedSolarSystems.Clear();
        }

        public void HandleRebelPlanetTaken(Empire planetTaker)
        {
            if (this != planetTaker
                && !IsDefeated
                && !IsAtWarWith(planetTaker))
            {
                if (IsAlliedWith(planetTaker))
                    BreakAllianceWith(planetTaker);

                AI.DeclareWarOn(planetTaker, WarType.BorderConflict);
            }
        }

        public void AddPlanet(Planet planet, Empire loser)
        {
            GetRelations(loser).WonAColony(planet, loser);
            AddPlanet(planet);
            loser.ParentEmpire?.HandleRebelPlanetTaken(this);
        }

        public void AddPlanet(Planet planet)
        {
            if (planet == null)
                throw new ArgumentNullException(nameof(planet));

            if (planet.System == null)
                throw new ArgumentNullException(nameof(planet.System));

            OwnedPlanets.Add(planet);
            OwnedSolarSystems.AddUniqueRef(planet.System);
            planet.RemoveBlueprints();
            Universe.OnPlanetOwnerAdded(this, planet);
            if (planet.System.GetPotentialOpsOwner(out Empire potentialMiningOpsOwner))
            {
                foreach (Planet mineable in planet.System.PlanetList.Filter(p => p.IsMineable))
                    mineable.Mining.ChangeOwnershipIfNeeded(potentialMiningOpsOwner);
            }

            CalcWeightedCenter(calcNow: true);
            UpdateRallyPoints(); // update rally points every time OwnedPlanets changes
            planet.SetDysonSwarmWeapon(loadWeapon: planet.System.HasDysonSwarm && planet.Owner == planet.System.DysonSwarm.Owner);
            if (planet.HasBuilding(b => b.BuildOnlyOnce))
                UpdateBlueprintsCompletion();
        }

        void IEmpireShipLists.AddNewShipAtEndOfTurn(Ship s) => EmpireShips.Add(s);

        void InitDifficultyModifiers()
        {
            DifficultyModifiers = new DifficultyModifiers(this, Universe.P.Difficulty);
        }

        void InitPersonalityModifiers()
        {
            PersonalityModifiers = new PersonalityModifiers(Personality);
        }

        public void TestInitModifiers() // For UnitTests only
        {
            InitDifficultyModifiers();
            //InitPersonalityModifiers(); // TODO: crashes in tests
        }

        public void TestSetPersonality(string personality) // For UnitTests only
        {
            data.DiplomaticPersonality = new DTrait { Name = personality };
            InitPersonalityModifiers();
        }

        void CommonInitialize()
        {
            CreateEmpireTechTree(); // update or init the tech tree
            KnownEmpires.Set(Id); // we know ourselves - FB: there might be a bug here where the ID is still 0 at this stage in a new game.
            InitDifficultyModifiers();
            InitPersonalityModifiers();
            CreateThrusterColors();

            if (data.DefaultTroopShip.IsEmpty())
                data.DefaultTroopShip = data.PortraitName + " " + "Troop";

            Research.Initialize();
            InitEmpireUnlocks();
            UpdateRallyPoints();
        }

        // initializes an empire
        public void Initialize()
        {
            CommonInitialize();

            data.TechDelayTime = 0;
            if (Universe.NumEmpires == 0)
                UpdateTimer = 0;

            AI = new(this);
        }

        private void CreateThrusterColors()
        {
            ThrustColor0 = new Color(data.ThrustColor0R, data.ThrustColor0G, data.ThrustColor0B);
            ThrustColor1 = new Color(data.ThrustColor1R, data.ThrustColor1G, data.ThrustColor1B);
            if (ThrustColor0 == Color.Black)
                ThrustColor0 = Color.LightBlue;

            if (ThrustColor1 == Color.Black)
                ThrustColor1 = Color.OrangeRed;
        }

        public void ResetTechsAndUnlocks()
        {
            UpdateShipDesignTechUse();

            foreach (TechEntry entry in TechEntries)
            {
                AddToShipTechLists(entry);
            }

            // now unlock the techs again to populate lists
            foreach (TechEntry entry in UnlockedTechs)
            {
                entry.UnlockFromSave(this, unlockBonuses: false);
            }
        }

        // a tech that unlocks modules and no hull is of use while a design of the race, shipyards and the salvage platform left out, has one of them, or it leads to a tech of use
        void UpdateShipDesignTechUse()
        {
            IShipDesign[] ourShips = AllFactionShipDesigns.Filter(d => !d.IsShipyard && !d.IsSalvagePlatform);

            foreach (TechEntry entry in TechEntries)
            {
                var tech = entry.Tech;
                bool modulesNotHulls = tech.ModulesUnlocked.Count > 0 && tech.HullsUnlocked.Count == 0;
                entry.shipDesignsCanuseThis = !modulesNotHulls || WeCanUseThisInDesigns(entry, ourShips);
            }

            foreach (TechEntry entry in TechEntries)
            {
                if (!entry.shipDesignsCanuseThis)
                    entry.shipDesignsCanuseThis = WeCanUseThisLater(entry);
            }
        }

        // the race's designs read again, and what they use, on the sim thread as research reads it
        public void ShipDesignsChanged()
        {
            if (Universe?.Screen is { IsOnSimThread: false } screen)
            {
                screen.RunOnSimThread(ShipDesignsChanged);
                return;
            }
            FactionDesignsCache = null;
            UpdateShipDesignTechUse();
        }

        void CreateEmpireTechTree()
        {
            foreach (Technology tech in ResourceManager.TechsList)
            {
                // double check ALL technologies, if one is missing because it's a
                // new tech probably added in a patch, it needs to be inserted and rediscovered
                // TODO: should we remove technologies which no longer exist?
                if (!TechnologyDict.ContainsKey(tech.UID))
                {
                    var entry = new TechEntry(tech.UID, Universe, this);
                    if (entry.IsHidden(this))
                    {
                        entry.SetDiscovered(false);
                    }
                    else
                    {
                        bool secret = tech.Secret || (tech.ComesFrom.Count == 0 && !tech.IsRootNode);
                        if (tech.IsRootNode && !secret)
                            entry.ForceFullyResearched();
                        else
                            entry.ForceNeedsFullResearch();
                        entry.SetDiscovered(!secret);
                    }

                    if (IsFaction || data.Traits.Prewarp == 1)
                        entry.ForceNeedsFullResearch();

                    TechnologyDict.Add(tech.UID, entry);
                }
                else if (TechnologyDict[tech.UID] is { } saved && saved.IsHidden(this)) // hidden since the save, as a mod turned its feature off
                {
                    if (Research.IsQueued(tech.UID))
                        Research.RemoveFromQueue(tech.UID);
                    if (saved.Locked)
                        saved.SetDiscovered(false);
                }
            }
        }

        void ResetUnlocks()
        {
            UnlockedBuildingsDict.Clear();
            UnlockedModulesDict.Clear();
            UnlockedHullsDict.Clear();
            UnlockedTroopDict.Clear();
            UnlockedTroops.Clear();
            UnlockedGroundWeapons.Clear();
            GroundWeaponsSnapshot = Empty<string>.Array;
            UnlockedGroundGear.Clear();
            GroundGearSnapshot = Empty<string>.Array;
            ClearShipsWeCanBuild();
        }

        void InitEmpireUnlocks()
        {
            foreach (string building in data.unlockBuilding)
                UnlockedBuildingsDict[building] = true;

            foreach (string ship in data.unlockShips)
            {
                IShipDesign design = ResourceManager.Ships.GetDesign(ship);
                AddBuildableShip(design);
            }

            foreach (TechEntry entry in TechEntries) // unlock racial techs
            {
                // save compatibility: first 1.41 savegames didn't have TechEntry.Owner
                entry.Owner ??= this;

                if (entry.Discovered)
                    data.Traits.UnlockAtGameStart(entry, this);
            }

            // Added by gremlin Figure out techs with modules that we have ships for.
            ResetTechsAndUnlocks();
            UpdateShipsWeCanBuild();

            foreach (Troop t in UnlockedTroops)
                UnlockEmpireTroop(t.Name);

            if (!IsFaction)
            {
                if (UnlockedBuildingsDict.Count == 0) Log.Error($"Empire UnlockedBuildingsDict is empty! {this}");
                if (UnlockedModulesDict.Count == 0) Log.Error($"Empire UnlockedModulesDict is empty! {this}");
                if (UnlockedHullsDict.Count == 0) Log.Error($"Empire UnlockedHullsDict is empty! {this}");
                if (UnlockedTroopDict.Count == 0) Log.Error($"Empire UnlockedTroopDict is empty! {this}");
                if (UnlockedTroops.Count == 0) Log.Error($"Empire UnlockedTroops is empty! {this}");
                if (ShipsWeCanBuild.Count == 0) Log.Error($"Empire ShipsWeCanBuild is empty! {this}");
                if (SpaceStationsWeCanBuild.Count == 0 && ShipsWeCanBuild.Any(s => s.Role <= RoleName.station))
                    Log.Error($"Empire SpaceStationsWeCanBuild is empty! {this}");
            }
        }

        void AddToShipTechLists(TechEntry tech)
        {
            if (tech.Unlocked)
            {
                Array<Technology.UnlockedMod> mods = tech.GetUnlockableModules(this);
                if (mods.Count > 0)
                    ShipTechs.Add(tech.UID);
            }
        }

        IShipDesign[] FactionDesignsCache;

        public IShipDesign[] AllFactionShipDesigns
        {
            get
            {
                // This is quite slow if we have hundreds/thousands of designs, so we need to cache them
                return FactionDesignsCache ??= ResourceManager.Ships.Designs.Filter(design => ShipStyleMatch(design.ShipStyle));
            }
        }

        public bool ShipStyleMatch(string shipStyle)
        {
            if (shipStyle == data.Traits.ShipType || shipStyle == "Platforms" || shipStyle == "Misc")
                return true;

            foreach (Empire empire in Universe.MajorEmpires)
            {
                if (empire.data.AbsorbedBy == data.Traits.Name && shipStyle == empire.data.Traits.ShipType)
                    return true;
            }

            return false;
        }

        bool WeCanUseThisLater(TechEntry tech)
        {
            foreach (Technology.LeadsToTech leadsToTech in tech.Tech.LeadsTo)
            {
                if (!TryGetTechEntry(leadsToTech.UID, out TechEntry entry))
                    continue;
                if (entry.shipDesignsCanuseThis || WeCanUseThisLater(entry))
                    return true;
            }
            return false;
        }

        public string[] GetTroopsWeCanBuild() => UnlockedTroopDict.FilterSelect((k,v) => v, (k,v) => k);

        public bool WeCanBuildTroop(string id) => UnlockedTroopDict.TryGetValue(id, out bool canBuild) && canBuild;

        public bool CanBuildTroopDesign(TroopDesign design)
            => IsTroopDesignUnlocked(design) && !ResourceManager.TroopDesignCannotMove(design);

        public bool IsTroopDesignUnlocked(TroopDesign design)
        {
            if (design?.Troop == null || design.IsFactionDesign || !WeCanBuildTroop(design.Troop))
                return false;
            if (design.IsPremade)
                return true;
            for (int i = 0; i < design.Weapons.Length; ++i)
                if (design.Weapons[i].NotEmpty() && !IsGroundWeaponAvailableForDesigns(design.Weapons[i]))
                    return false;
            for (int i = 0; i < design.Gear.Length; ++i)
                if (design.Gear[i].NotEmpty() && !IsGroundGearUnlocked(design.Gear[i]))
                    return false;
            for (int i = 0; i < design.MoreWeapons.Length; ++i)
            {
                string[] slots = design.MoreWeapons[i];
                for (int s = 0; slots != null && s < slots.Length; ++s)
                    if (slots[s].NotEmpty() && !IsGroundWeaponAvailableForDesigns(slots[s]))
                        return false;
            }
            for (int i = 0; i < design.MoreGear.Length; ++i)
            {
                string[] slots = design.MoreGear[i];
                for (int s = 0; slots != null && s < slots.Length; ++s)
                    if (slots[s].NotEmpty() && !IsGroundGearUnlocked(slots[s]))
                        return false;
            }
            return true;
        }

        public bool IsGroundWeaponAvailableForDesigns(string weaponUID)
        {
            if (IsGroundWeaponUnlocked(weaponUID))
                return true;
            for (int i = 0; i < UnlockedTroops.Count; ++i)
                if (!UnlockedTroops[i].IsCreature && ResourceManager.PremadeTroopDesign(UnlockedTroops[i].Name)?.Carries(weaponUID) == true)
                    return true;
            return false;
        }

        public void UnlockEmpireShipModule(string moduleUID)
        {
            UnlockedModulesDict[moduleUID] = true;
        }

        public void UnlockEmpireHull(string hullName, string techUID = "")
        {
            UnlockedHullsDict[hullName] = true;
            ShipTechs.Add(techUID);
        }

        public void UnlockEmpireTroop(string troopName)
        {
            if (!ResourceManager.GetTroopTemplate(troopName, out Troop template))
                return;

            UnlockedTroopDict[troopName] = true;

            for (int i = 0; i < UnlockedTroops.Count; ++i)
            {
                if (UnlockedTroops[i].Name == template.Name)
                {
                    UnlockedTroops[i] = template; // update existing template
                    return;
                }
            }

            // if it didn't exist, add it
            UnlockedTroops.Add(template);
        }

        public void UnlockEmpireBuilding(string buildingName) => UnlockedBuildingsDict[buildingName] = true;

        string[] GroundWeaponsSnapshot = Empty<string>.Array;

        string[] SnapshotOfGroundWeapons()
        {
            var snapshot = new string[UnlockedGroundWeapons.Count];
            UnlockedGroundWeapons.CopyTo(snapshot);
            return snapshot;
        }

        public void UnlockEmpireGroundWeapon(string weaponUID)
        {
            if (UnlockedGroundWeapons.Add(weaponUID))
                GroundWeaponsSnapshot = SnapshotOfGroundWeapons();
        }

        public bool IsGroundWeaponUnlocked(string weaponUID) => Array.IndexOf(GroundWeaponsSnapshot, weaponUID) >= 0;

        string[] GroundGearSnapshot = Empty<string>.Array;

        string[] SnapshotOfGroundGear()
        {
            var snapshot = new string[UnlockedGroundGear.Count];
            UnlockedGroundGear.CopyTo(snapshot);
            return snapshot;
        }

        public void UnlockEmpireGroundGear(string gearUID)
        {
            if (UnlockedGroundGear.Add(gearUID))
                GroundGearSnapshot = SnapshotOfGroundGear();
        }

        public bool IsGroundGearUnlocked(string gearUID) => Array.IndexOf(GroundGearSnapshot, gearUID) >= 0;

        int GroundWeaponBonusVersion;

        public void GroundWeaponBonusesChanged() => System.Threading.Interlocked.Increment(ref GroundWeaponBonusVersion);

        public float BuildingPickDamagePerSecond(IWeaponTemplate weapon) => BuildingPickDps(weapon, hard: false) * GroundFight.SoldierHitShare(weapon);

        float BuildingPickDps(IWeaponTemplate weapon, bool hard)
        {
            float dps = WeaponTemplate.GroundDamagePerSecondWithTechs(weapon, data, hard);
            float speed = hard ? GroundFight.ReferenceVehicleSpeed : GroundFight.ReferenceSoldierSpeed;
            float chance = GroundFight.AtLeastLeastChance(GroundFight.HitChanceAt(weapon, GroundFight.BuildingPickDistance, 0f, speed), out _);
            return weapon.HitChance > 0f ? dps * chance / weapon.HitChance : 0f;
        }

        public float BuildingPickDamagePerSecond(IWeaponTemplate weapon, ArmorAndResist armor)
        {
            float damage = WeaponTemplate.GroundDamageWithTechs(weapon, data, hard: true);
            float dealt = GroundFight.DamageThroughArmor(damage, armor.Armor, armor.Resist, GroundFight.ArmorPiercingOf(weapon, this), critical: false);
            if (!(damage > 0f))
                return 0f;
            float dps = BuildingPickDps(weapon, hard: true) * GroundFight.VehicleHitShare(weapon, airborneShooter: false, armor.AirShare);
            return dealt >= damage ? dps : dps * Math.Max(0f, dealt) / damage;
        }

        public void SetEmpireTechDiscovered(string techUID)
        {
            TechEntry tech = GetTechEntry(techUID);
            if (tech != TechEntry.None)
                tech.SetDiscovered(this);
        }

        public void IncreaseEmpireShipRoleLevel(RoleName role, int bonus)
        {
            IncreaseEmpireShipRoleLevel(new[] { role }, bonus);
        }

        public void IncreaseEmpireShipRoleLevel(RoleName[] role, int bonus)
        {
            for (int i = 0; i < OwnedShips.Count; i++)
            {
                Ship ship = OwnedShips[i];
                if (role.Contains(ship.ShipData.Role))
                    ship.AddToShipLevel(bonus);
            }
        }

        public void UnlockTech(string techId, TechUnlockType techUnlockType)
        {
            TechEntry techEntry = GetTechEntry(techId);
            UnlockTech(techEntry, techUnlockType, null);
        }

        public void UnlockTech(string techId, TechUnlockType techUnlockType, Empire otherEmpire)
        {
            TechEntry techEntry = GetTechEntry(techId);
            UnlockTech(techEntry, techUnlockType, otherEmpire);
        }

        public void UnlockTech(TechEntry techEntry, TechUnlockType techUnlockType, Empire otherEmpire)
        {
            switch (techUnlockType)
            {
                case TechUnlockType.Normal    when techEntry.Unlock(this):
                case TechUnlockType.Event     when techEntry.Unlock(this):
                case TechUnlockType.Diplomacy when techEntry.UnlockFromDiplomacy(this, otherEmpire):
                case TechUnlockType.Spy       when techEntry.UnlockFromSpy(this, otherEmpire):
                    AddToShipTechLists(techEntry);
                    UpdateForNewTech();
                    TriggerRemoveGovernorQueuedBuildingsTechUnlock(techEntry);
                    break;
            }
        }

        public void UnLockHullReverseEngineered(TechEntry techEntry, Empire otherEmpire, string hullName)
        {
            if (techEntry.UnlockFromScrap(this, otherEmpire, hullName))
                UpdateForNewTech();
        }

        public void UpdateForNewTech()
        {
            UpdateShipsWeCanBuild();
            AI.SpaceRoadsManager.UpdateAllRoadsMaintenance();
            AI.TriggerRefit();
            TriggerFreightersRefit();
            UpdateBlueprintsForNewTech();
        }

        void TriggerRemoveGovernorQueuedBuildingsTechUnlock(TechEntry techEntry)
        {
            if (NonCybernetic && techEntry.UnlocksFoodBuilding || techEntry.UnlocksProdBuilding)
            {
                foreach (Planet p in OwnedPlanets)
                    p.Construction.RemoveGovernorQueuedBuildingsTechnUnlock();
            }
        }

        void UpdateBlueprintsForNewTech()
        {
            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                Planet p = OwnedPlanets[i];
                p.Blueprints?.UpdatePercentAchievable();
                p.Blueprints?.UpdateCompletion(); // a Skip Unresearched plan may now be done
            }
        }

        public void AssimilateTech(Empire conqueredEmpire, bool fromSave)
        {
            foreach (TechEntry conquered in conqueredEmpire.TechEntries)
            {
                TechEntry ourTech = GetTechEntry(conquered.UID);
                ourTech.UnlockByConquest(this, conqueredEmpire, conquered, fromSave);
            }
        }

        //Added by McShooterz: this is for techs obtain via espionage or diplomacy
        public void AcquireTech(string techID, Empire target, TechUnlockType techUnlockType)
        {
            UnlockTech(techID, techUnlockType, target);
        }

        /// <summary>Return TRUE if Empire Turn update was triggered</summary>
        public bool Update(UniverseState us, FixedSimTime timeStep)
        {
            #if PLAYERONLY
                if(!this.isPlayer && !this.isFaction)
                    foreach (Ship ship in this.OwnedShips)
                        ship.GetAI().OrderScrapShip();
                if (this.OwnedShips.Count == 0)
                    return false;
            #endif

            bool didUpdate = false;
            UpdateTimer -= timeStep.FixedTime;
            if (UpdateTimer <= 0f && !IsDefeated)
            {
                UpdateTimer = us.P.TurnTimer + (Id - 1) * timeStep.FixedTime;
                FixedSimTime elapsedTurnTime = new(UpdateTimer);

                AssessSystemsInDanger(elapsedTurnTime);
                if (isPlayer)
                {
                    UpdateStats();
                    ThreatDetector.AssessHostilePresenceForPlayerWarnings(this);
                    EmpirePlanetCombat = GetNumPlanetsWithTroopCombat();
                    EmpireShipCombat = GetNumShipsInCombat(EmpireShips.OwnedShips);
                }

                UpdateInhibitors(EmpireShips.OwnedShips);
                UpdateHeavyTeams();
                StartMarkedRefits();
                UpdateEmpirePlanets();
                UpdatePopulation();
                UpdateTroopsInSpaceConsumption();
                UpdateRallyPoints(); // rally points must exist before AI Update
                AssignNewHomeWorldIfNeeded();

                ShipsReadyForFleet = new FleetShips(this, AllFleetReadyShips());
                AI.Update(); // Must be done before DoMoney and Take turn
                GovernPlanets(); // this does the governing after getting the budgets from UpdateAI when loading a game
                DoMoney();
                TryDisableInfluence();
                CalculateExoticBonuses();
                TakeTurn(us);

                didUpdate = true;
            }

            // TODO: should this even be here? Maybe we should try a Component oriented design?
            //       so that components are updated automatically
            UpdateFleets(timeStep);

            return didUpdate;
        }

        // called every time Player empire update is triggered
        void UpdateStats()
        {
            Universe.Screen.UpdateStarDateAndTriggerEvents(Universe.StarDate + 0.1f);
            Universe.Stats.StatUpdateStarDate(Universe.StarDate);
            if (Universe.StarDate.AlmostEqual(1000.09f))
            {
                foreach (Empire empire in Universe.Empires)
                {
                    foreach (Planet planet in empire.OwnedPlanets)
                        Universe.Stats.StatAddPlanetNode(Universe.StarDate, planet);
                }
            }
        }

        void UpdateInhibitors(Ship[] ourShips)
        {
            // NOTE: Regarding Inhibitors, they should only be added here, to avoid bugs
            Inhibitors.Clear();
            foreach (Ship s in ourShips)
                if (s.InhibitionRadius > 0.0f)
                    Inhibitors.Add(s);
        }

        int GetNumShipsInCombat(Ship[] ourShips)
        {
            int inCombat = 0;
            foreach (Ship s in ourShips)
                if (s.Fleet == null && s.InCombat && !s.IsHangarShip) //fbedard: total ships in combat
                    ++inCombat;
            return inCombat;
        }

        int GetNumPlanetsWithTroopCombat() //fbedard: Number of planets where you have combat
        {
            int inCombat = 0;
            foreach (SolarSystem system in Universe.Systems)
            {
                foreach (Planet p in system.PlanetList)
                {
                    if (p.IsExploredBy(Universe.Player) && p.RecentCombat)
                    {
                        if (p.Owner == Universe.Player)
                            ++inCombat;
                        else if (p.Troops.WeHaveTroopsHere(Universe.Player))
                            ++inCombat;
                    }
                }
            }
            return inCombat;
        }

        // FB - for unittest only!
        public void TestAssignNewHomeWorldIfNeeded() => AssignNewHomeWorldIfNeeded();

        void AssignNewHomeWorldIfNeeded()
        {
            if (isPlayer || IsFaction)
                return;

            if (!Universe.P.EliminationMode 
                && Capital?.Owner != this 
                && !OwnedPlanets.Any(p => p.IsHomeworld))
            {
                var potentialHomeworld = OwnedPlanets.FindMaxFiltered(p => p.FreeHabitableTiles > 0, p => p.ColonyPotentialValue(this));
                potentialHomeworld?.BuildCapitalHere();
            }
        }

        public void UpdateTroopsInSpaceConsumption()
        {
            int numTroops         = OwnedShips.Sum(s => s.TroopCount);
            TroopInSpaceFoodNeeds = numTroops * Troop.Consumption * (1 + data.Traits.ConsumptionModifier);
        }

        public void UpdatePopulation()
        {
            TotalPopBillion = GetTotalPop(out float maxPopBillion);
            MaxPopBillion   = maxPopBillion;
        }

        /// <summary>
        /// Initializes non-serialized empire values after save load
        /// </summary>
        public void InitEmpireFromSave(UniverseState us) // todo FB - why is this called on new game?
        {
            Universe = us;
            EmpireShips.UpdatePublicLists();
            EndSalvageStationWork();
            Research.UpdateNetResearch();

            UpdateNetPlanetIncomes();
            for (int i = 0; i < OwnedPlanets.Count; ++i)
                OwnedPlanets[i].UpdateIncomingTradeGoods();

            UpdateMilitaryStrengths();
            ShipsReadyForFleet = new FleetShips(this, AllFleetReadyShips()); // fleets read it before the empire's first turn after a load
            CalculateScore(fromSave: true);
            UpdateRelationships(takeTurn: false);
            UpdateHeavyTeams();
            UpdateShipMaintenance();
            UpdateMaxColonyValues();
            CalcWeightedCenter(calcNow: true);
            AI.RunEconomicPlanner(fromSave: true);
        }

        // a save with salvage stations at work: they leave the designs it can build, hauls from them are called off, a freighter that loaded keeping its cargo for trade, their builds are canceled, and an AI empire scraps its stations
        void EndSalvageStationWork()
        {
            bool removed = false;
            foreach (IShipDesign design in ShipsWeCanBuildSnapshot.Concat(SpaceStationsWeCanBuildSnapshot))
                if (design.IsSalvageStation)
                    removed |= RemoveBuildableShip(design);
            if (removed)
                UpdateBestOrbitals();

            var ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                if (ship.AI.OrderQueue.Any(g => g.Trade is { ExportFrom: null, TargetStation: null }))
                    ship.AI.CancelTradePlan(FindNearestRallyPoint(ship.Position));
                else if (ship.IsSalvageStation && !isPlayer && !IsFaction && !ship.Dismantling)
                    AI.AddGoal(new DismantleOrbital(ship, this));
            }
            AI.CancelSalvageStationBuilds();
        }

        public void UpdateMilitaryStrengths()
        {
            CurrentMilitaryStrength = 0;
            CurrentTroopStrength = 0;
            OffensiveStrength = 0;

            var ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
            {
                Ship ship = ships[i];
                CurrentTroopStrength += ship.Carrier.MaxTroopStrengthInShipToCommit;
                if (ship.IsHangarShip)
                    continue;

                float str = ship.GetStrength();
                CurrentMilitaryStrength += str;
                if (!ship.IsPlatformOrStation)
                    OffensiveStrength += str;
            }

            for (int x = 0; x < OwnedPlanets.Count; x++)
            {
                var planet = OwnedPlanets[x];
                CurrentTroopStrength += planet.Troops.OwnerTroopStrength;
            }
        }

        public void AssessSystemsInDanger(FixedSimTime timeStep)
        {
            ThreatDetector ??= new(); // savegame compatibility
            if (InfluenceActive)
                ThreatDetector.Update(this, timeStep);
        }

        // Using memory to save CPU time. the question is how often is the value used and
        // How often would it be calculated.
        internal void UpdateMaxColonyValues()
        {
            MaxColonyValue             = 0;
            TotalColonyValues          = 0;
            TotalColonyPotentialValues = 0;
            int planetLevels = 0;

            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                Planet planet = OwnedPlanets[i];
                TotalColonyValues          += planet.ColonyValue;
                TotalColonyPotentialValues += planet.ColonyPotentialValue(this, useBaseMaxFertility: false);
                if (planet.ColonyValue > MaxColonyValue)
                    MaxColonyValue = planet.ColonyValue;
                planetLevels += planet.Level;
            }

            float maxCoreBonus = DifficultyModifiers.MaxCoreProductionBonus;
            const float fullBonusLevels = 5;
            const float noBonusLevels = 50;
            CoreProductionBonus = (maxCoreBonus * (noBonusLevels - planetLevels) / (noBonusLevels - fullBonusLevels)).Clamped(0, maxCoreBonus);
        }

        private void UpdateBestOrbitals()
        {
            // FB - this is done here for more performance. Cached values here prevents calling shipbuilder by every planet every turn
            BestPlatformWeCanBuild = BestShipWeCanBuild(RoleName.platform, this);
            BestStationWeCanBuild  = BestShipWeCanBuild(RoleName.station, this);
            BestResearchStationWeCanBuild = PickResearchStation(this);
            BestMiningStationWeCanBuild   = PickMiningStation(this);
        }

        public void UpdateDefenseShipBuildingOffense()
        {
            for (int i = 0 ; i < OwnedPlanets.Count; i++)
            {
                Planet p = OwnedPlanets[i];
                p.UpdateDefenseShipBuildingOffense();
            }
        }
        
        public void MarkShipRolesUsableForEmpire(IShipDesign s)
        {
            switch (s.Role)
            {
                case RoleName.bomber:     CanBuildBombers      = true; break;
                case RoleName.carrier:    CanBuildCarriers     = true; break;
                case RoleName.support when !s.IsSalvageShip: CanBuildSupportShips = true; break;
                case RoleName.troopShip:  CanBuildTroopShips   = true; break;
                case RoleName.corvette:   CanBuildCorvettes    = true; break;
                case RoleName.frigate:    CanBuildFrigates     = true; break;
                case RoleName.cruiser:    CanBuildCruisers     = true; break;
                case RoleName.battleship: CanBuildBattleships  = true; break;
                case RoleName.capital:    CanBuildCapitals     = true; break;
                case RoleName.platform:   CanBuildPlatforms    = true; break;
                case RoleName.station:    CanBuildStations     = true; break;
            }
            if (s.IsShipyard)
                CanBuildShipyards = true;

            if (s.IsResearchStation)
                CanBuildResearchStations= true;

            if (s.IsMiningStation)
                CanBuildMiningStations= true;

            // a lighter constructor can make a salvage ship it already builds usable
            if (!CanBuildSalvageShips && (s.IsSalvageShip || s.IsConstructor) && ShipBuilder.HasUsableSalvageShip(this))
                CanBuildSalvageShips = true;
        }

        public void ApplyModuleHealthTechBonus(float bonus)
        {
            var ships = OwnedShips;
            for (int i = 0 ; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                ship.ApplyModuleHealthTechBonus(bonus);
            }
        }

        public DebugTextBlock DebugEmpireTradeInfo()
        {
            int foodShips      = NumFreightersTrading(Goods.Food);
            int prodShips      = NumFreightersTrading(Goods.Production);
            int colonistsShips = NumFreightersTrading(Goods.Colonists);

            int foodImportPlanets = OwnedPlanets.Count(p => p.FoodImportSlots > 0);
            int prodImportPlanets = OwnedPlanets.Count(p => p.ProdImportSlots > 0);
            int coloImportPlanets = OwnedPlanets.Count(p => p.ColonistsImportSlots > 0);
            int foodExportPlanets = OwnedPlanets.Count(p => p.FoodExportSlots > 0);
            int prodExportPlanets = OwnedPlanets.Count(p => p.ProdExportSlots > 0);
            int coloExportPlanets = OwnedPlanets.Count(p => p.ColonistsExportSlots > 0);

            var debug = new DebugTextBlock();
            debug.AddLine($"Total Freighters / Cap: {TotalFreighters}/{FreighterCap}");
            debug.AddLine($"Freighter Types: F: {foodShips}  P: {prodShips} C: {colonistsShips}");
            debug.AddLine($"Freighters in Queue / Max: {FreightersBeingBuilt}/{MaxFreightersInQueue}");
            debug.AddLine($"Idle Freighters: {GetIdleFreighters(false).Length}");
            debug.AddLine($"Fast or Big Ratio: {FastVsBigFreighterRatio}");
            debug.AddLine("");
            debug.AddLine("Planet Trade:");
            debug.AddLine($"Importing Planets: F: {foodImportPlanets}  P: {prodImportPlanets}  C: {coloImportPlanets}");
            debug.AddLine($"Exporting Planets: F: {foodExportPlanets}  P: {prodExportPlanets}  C: {coloExportPlanets}");
            debug.AddLine("");
            debug.AddLine("Planets List:");
            debug.AddLine("");
            foreach (Planet p in OwnedPlanets)
            {
                int importSlots = p.FoodImportSlots + p.ProdImportSlots + p.ColonistsImportSlots;
                int exportSlots = p.FoodExportSlots + p.ProdExportSlots + p.ColonistsExportSlots;
                string incoming = p.NumIncomingFreighters.ToString();
                string outgoing = p.NumOutgoingFreighters.ToString();
                string starving = p.Storage.Food.AlmostZero() && p.Food.NetIncome < 0 ? " (Starving!)" : "";
                debug.AddLine($"{p.System.Name} : {p.Name}{starving}");
                debug.AddLine($"Incoming / Import Slots: {incoming}/{importSlots}");
                debug.AddLine($"Outgoing / Export Slots: {outgoing}/{exportSlots}");
                debug.AddLine("");
            }
            debug.Header = Name;
            debug.HeaderColor = EmpireColor;
            return debug;
        }

        public DebugTextBlock DebugEmpirePlanetInfo()
        {
            var debug = new DebugTextBlock();
            foreach (Planet p in OwnedPlanets)
            {
                var lines = new Array<string>();
                string food = $"{(int)p.FoodHere}(%{100*p.Storage.FoodRatio:00.0}) {p.FS}";
                string prod = $"{(int)p.ProdHere}(%{100*p.Storage.ProdRatio:00.0}) {p.PS}";
                debug.AddLine($"{p.System.Name} : {p.Name} ", Color.Yellow);
                debug.AddLine($"FoodHere: {food} ", Color.White);
                debug.AddLine($"ProdHere: {prod}");
                debug.AddRange(lines);
                debug.AddLine("");
            }
            debug.Header = Name;
            debug.HeaderColor = EmpireColor;
            return debug;
        }

        public void DoMoney()
        {
            MoneyLastTurn = Money;
            ++TurnCount;

            UpdateTradeIncome();
            ExcessCargoMoneyCollected = ExcessCargoMoney; // once a turn, as the budget screen updates incomes between turns too
            ExcessCargoMoney = 0f;
            UpdateNetPlanetIncomes();
            UpdateShipMaintenance();
            UpdatePlanetStorageStats();
            UpdateMoneyLeechedLastTurn();
            EspionageCostLastTurn = LegacyEspionageEnabled ? 0 : GetEspionageCost();
            // AllSpending already includes EspionageCostLastTurn, so NetIncome
            // has it subtracted. Don't subtract again here.
            AddMoney(MoneyAfterLeech(NetIncome));
        }

        float MoneyAfterLeech(float money)
        {
            if (LegacyEspionageEnabled || money <= 0)
                return money;

            float remainingMoney = money;
            foreach (Empire leecher in Universe.ActiveMajorEmpires.Filter(e => e != this))
            {
                Espionage espionage = leecher.GetEspionage(this);
                if (espionage.CanLeechMoney)
                {
                    float moneyToLeech = money * Espionage.PercentMoneyLeech;
                    espionage.AddLeechedMoney(moneyToLeech);
                    remainingMoney -= moneyToLeech;
                }
            }

            return remainingMoney;
        }

        void ResetMoneySpentOnProduction()
        {
            MoneySpendOnProductionThisTurn = 0; // reset for next turn
            MoneySpendOnProductionNow = 0;
        }

        public void UpdateNetPlanetIncomes()
        {
            NetPlanetIncomes              = 0;
            TroopCostOnPlanets            = 0;
            GrossPlanetIncome             = 0;
            ExcessGoodsMoneyAddedThisTurn = ExcessCargoMoneyCollected;
            PotentialIncome               = 0;
            TotalFoodPerColonist          = 0;

            ExoticCreditsBonus = GetStaticExoticBonusMuliplier(ExoticBonusType.Credits);
            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                Planet p = OwnedPlanets[i];
                p.UpdateIncomes();
                NetPlanetIncomes              += p.Money.NetRevenue;
                GrossPlanetIncome             += p.Money.GrossRevenue;
                PotentialIncome               += p.Money.PotentialRevenue;
                ExcessGoodsMoneyAddedThisTurn += p.ExcessGoodsIncome;
                TroopCostOnPlanets            += p.Money.TroopMaint;

                if      (p.IsCybernetic && p.Prod.NetMaxPotential.Greater(0))  TotalFoodPerColonist += p.Prod.NetMaxPotential;
                else if (p.NonCybernetic && p.Food.NetMaxPotential.Greater(0)) TotalFoodPerColonist += p.Food.NetMaxPotential;
            }
        }

        public void UpdateEmpirePlanets()
        {
            var random = new SeededRandom();

            ResetMoneySpentOnProduction();
            // expensive lock with several loops.
            Planet[] planetsToUpdate = OwnedPlanets.Sorted(p => p.ColonyPotentialValue(this));

            TotalProdExportSlots = OwnedPlanets.Sum(p => p.FreeProdExportSlots); // Done before UpdateOwnedPlanet
            for (int i = 0; i < planetsToUpdate.Length; i++)
            {
                Planet planet = planetsToUpdate[i];
                planet.UpdateOwnedPlanet(random);
            }
        }

        public void GovernPlanets()
        {
            if (!IsFaction && !IsDefeated)
            {
                UpdateMaxColonyValues();
                UpdateTerraformerBudget();
            }

            OnePerEmpireThisPass = GatherOnePerEmpireBuildings();
            try
            {
                foreach (Planet planet in OwnedPlanets)
                    planet.DoGoverning();
            }
            finally
            {
                OnePerEmpireThisPass = null;
            }
        }

        // the one-per-empire buildings standing or queued on our planets, for the governors of one pass on the sim thread
        HashSet<int> OnePerEmpireThisPass;

        bool OnSimThread => Universe?.Screen?.IsOnSimThread != false;

        // null outside a governing pass, where the planets are searched instead
        public bool? OnePerEmpireBuiltOrQueued(int bid) => OnSimThread ? OnePerEmpireThisPass?.Contains(bid) : null;

        public void OnePerEmpireQueued(int bid)
        {
            if (OnSimThread)
                OnePerEmpireThisPass?.Add(bid);
        }

        // one search of the planets per pass, which also renews the standing ones the blueprints read
        HashSet<int> GatherOnePerEmpireBuildings()
        {
            int changes = OnePerEmpireChanges;
            var standing = new HashSet<int>();
            var builtOrQueued = new HashSet<int>();
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                foreach (Building b in planet.Buildings)
                {
                    if (b.BuildOnlyOnce)
                    {
                        standing.Add(b.BID);
                        builtOrQueued.Add(b.BID);
                    }
                }
                IReadOnlyList<QueueItem> queue = planet.ConstructionQueue;
                for (int j = 0; j < queue.Count; ++j)
                {
                    if (queue[j] is { isBuilding: true, Building.BuildOnlyOnce: true } q)
                        builtOrQueued.Add(q.Building.BID);
                }
            }
            if (changes == OnePerEmpireChanges)
                OnePerEmpireStanding = standing;
            return builtOrQueued;
        }

        void UpdateTerraformerBudget()
        {
            if (isPlayer && !AutoBuildTerraformers)
                return;

            Building terraformer = ResourceManager.GetBuildingTemplate(Building.TerraformerId);
            float maint = terraformer.Maintenance * data.Traits.MaintMultiplier;
            if (CanTerraformVolcanoes && AI.TerraformBudget >= maint)
            {
                float remainingBudget = AI.TerraformBudget;
                // Better potential planets will get the budget first
                // We continue the loop even when the budget is finished so other planets will short circuit reset budgets
                foreach (Planet planet in OwnedPlanets.SortedDescending(p => p.ColonyPotentialValue(this)))
                    planet.UpdateTerraformBudget(ref remainingBudget, maint);
            }
        }

        private void UpdateShipMaintenance()
        {
            float totalShipMaintenance          = 0;
            float totalWarShipMaintenance       = 0;
            float totalCivShipMaintenance       = 0;
            float totalOrbitalMaintenance       = 0;
            float totalEmpireSupportMaintenance = 0;
            float totalMaintenanceInScrap       = 0;
            float totalTroopShipMaintenance     = 0;
            float totalShipSurfaceArea          = 0;
            float totalShipWarpThrustK          = 0;

            foreach (Ship ship in OwnedShips)
            {
                float maintenance = ship.GetMaintCost();
                if (!ship.Active || ship.AI.State == AIState.Scrap)
                {
                    totalMaintenanceInScrap += maintenance;
                    continue;
                }

                switch (ship.DesignRoleType)
                {
                    case RoleType.WarSupport:
                    case RoleType.Warship:       totalWarShipMaintenance       += maintenance; break;
                    case RoleType.Civilian:      totalCivShipMaintenance       += maintenance; break;
                    case RoleType.EmpireSupport: totalEmpireSupportMaintenance += maintenance; break;
                    case RoleType.Orbital:       totalOrbitalMaintenance       += maintenance; break;
                    case RoleType.Troop:         totalTroopShipMaintenance     += maintenance; break;
                    case RoleType.NotApplicable: break;
                    default:
                        Log.Warning($"Type not included in maintenance and not in notapplicable {ship.DesignRoleType}\n    {ship} ");
                        break;
                }

                totalShipMaintenance += maintenance;
                totalShipSurfaceArea += ship.SurfaceArea;
                totalShipWarpThrustK += ship.Stats.WarpThrust;
            }

            for (int i = 0; i < OwnedProjectors.Count; i++)
            {
                Ship ship = OwnedProjectors[i];
                totalShipMaintenance += ship.GetMaintCost();
                totalShipSurfaceArea += ship.SurfaceArea;
            }

            TotalShipMaintenance          = totalShipMaintenance;
            TotalWarShipMaintenance       = totalWarShipMaintenance;
            TotalCivShipMaintenance       = totalCivShipMaintenance;
            TotalOrbitalMaintenance       = totalOrbitalMaintenance;
            TotalEmpireSupportMaintenance = totalEmpireSupportMaintenance;
            TotalMaintenanceInScrap       = totalMaintenanceInScrap;
            TotalTroopShipMaintenance     = totalTroopShipMaintenance;
            TotalShipSurfaceArea          = totalShipSurfaceArea;
            TotalShipWarpThrustK          = totalShipWarpThrustK * 0.001f;
        }

        public float EstimateNetIncomeAtTaxRate(float rate)
        {
            float plusNetIncome = (rate-data.TaxRate) * NetPlanetIncomes;
            return GrossIncome + plusNetIncome - AllSpending - MoneySpendOnProductionNow;
        }

        public float GetActualNetLastTurn() => Money - MoneyLastTurn;

        // @return TRUE if ship did not already exist and was actually added

        // @return TRUE if the ship was actually found and removed

        // this is a fixup method for salvaging corrupted savegames due to a ShipDesignScreen flaw

        // remove duplicates, assume all designs are valid

        // TODO: this should be cached as well, because it is super intensive

        public void QueueTroopShipTo(Planet target, Action<Ship> order, Action noShip)
        {
            Universe.Screen.RunOnSimThread(() =>
            {
                if (GetTroopShipForRebase(out Ship troopShip, target.Position, target.Name, landingOn: target))
                    order(troopShip);
                else
                    noShip();
            });
        }

        public bool GetTroopShipForRebase(out Ship troopShip, Vector2 pos, string planetName = "", Array<Ship> taken = null,
                                          Planet landingOn = null)
        {
            // Try free troop ships first if there is not one free, launch a troop from the nearest planet to space if possible
            return NearestFreeTroopShip(out troopShip, pos, taken, landingOn) || LaunchNearestTroopForRebase(out troopShip, pos, planetName, landingOn);
        }

        public bool GetTroopShipForRebase(out Ship troopShip, Ship ship, bool vehicles)
        {
            // Try free troop ships first if there is not one free, launch a troop from the nearest planet to space if possible
            return NearestFreeTroopShip(out troopShip, ship.Position, null, null, vehicles)
                || LaunchNearestTroopForRebase(out troopShip, ship.Position, vehicles: vehicles);
        }

        // TODO: this is a really bad idea to iterate through all ships
        //       would be better to use Spatial.FindNearby perhaps to find closest ships?
        bool NearestFreeTroopShip(out Ship troopShip, Vector2 objectCenter, Array<Ship> taken, Planet landingOn, bool vehicles = true)
        {
            // a ship already taken still looks free until its orders arrive
            troopShip = EmpireShips.OwnedShips.FindMinFiltered(
                s => s.IsIdleSingleTroopship && (taken == null || !taken.ContainsRef(s))
                     && (landingOn == null || s.HasSquadThatMayLandOn(landingOn))
                     && (vehicles || !s.CarriesVehicleSquad),
                s => s.Position.SqDist(objectCenter));
            return troopShip != null;
        }

        public bool HasFreeAttacker()
        {
            if (OwnedShips.Any(s => s is { IsIdleSingleTroopship: true } && s.GetOurFirstTroop(out Troop t) && !t.BelowFallBackShare(defending: false)))
                return true;

            var planets = OwnedPlanets;
            for (int i = 0; i < planets.Count; ++i)
            {
                if (planets[i].NumTroopsCanLaunch <= 0)
                    continue;
                foreach (Troop troop in planets[i].Troops.GetLaunchableTroops(this))
                    if (!troop.BelowFallBackShare(defending: false))
                        return true;
            }
            return false;
        }

        public int NumFreeTroops()
        {
            return OwnedShips.Filter(s => s.IsIdleSingleTroopship).Length 
                   + OwnedPlanets.Sum(p => p.NumTroopsCanLaunch);
        }

        public int TotalTroops()
        {
            return OwnedShips.Sum(s => s.NumPlayerTroopsOnShip)
                   + OwnedPlanets.Sum(p => p.CountEmpireTroops(this));
        }

        private bool LaunchNearestTroopForRebase(out Ship troopShip, Vector2 objectCenter, string planetName = "", Planet landingOn = null,
                                                 bool vehicles = true)
        {
            troopShip = null;
            Planet[] candidatePlanets = OwnedPlanets.Filter(p => p.NumTroopsCanLaunch > 0 && p.Name != planetName);
            candidatePlanets.Sort(p => p.Position.SqDist(objectCenter));
            Troop toLaunch = null;
            for (int i = 0; i < candidatePlanets.Length && toLaunch == null; ++i)
            {
                foreach (Troop troop in candidatePlanets[i].Troops.GetLaunchableTroops(this))
                {
                    if ((landingOn == null || troop.MayLandOn(landingOn)) && (vehicles || !troop.IsVehicle))
                    {
                        toLaunch = troop;
                        break;
                    }
                }
            }

            troopShip = toLaunch?.Launch();
            return troopShip != null;
        }

        public bool TroopsMayLandOn(Planet planet) => planet.Owner == null || planet.Owner == this || IsAtWarWith(planet.Owner);

        public bool InvasionBlockedNotEnoughWarmup(Empire target)
        {
            if (!isPlayer || target == null || target == this) 
                return false;

            Relationship relations = GetRelations(target);
            return relations.AtWar && relations.TurnsAtWar < 5; 
        }

        public int GetSpyDefense()
        {
            if (NewEspionageEnabled)
                throw new InvalidOperationException("Tried getting spy defense while legacy espionage is disabled." +
                    " Check Empire_Espionage.cs for new espionage logic");

            float defense = 0;
            for (int i = 0; i < data.AgentList.Count; i++)
            {
                if (data.AgentList[i].Mission == AgentMission.Defending)
                    defense += data.AgentList[i].Level;
            }

            defense *= ResourceManager.AgentMissionData.DefenseLevelBonus;
            defense /= (OwnedPlanets.Count / 3).LowerBound(1);
            defense += data.SpyModifier;
            defense += data.DefensiveSpyBonus;

            return (int)defense;
        }

        public bool DetectPrepareForWarVsPlayer(Empire ai)
        {
            if (!isPlayer) // Only for the Player
                return false;

            if (LegacyEspionageEnabled)
            {
                int playerSpyDefense = GetSpyDefense();
                int aiSpyDefense = ai.GetSpyDefense() + ai.DifficultyModifiers.WarSneakiness + ai.PersonalityModifiers.WarSneakiness;
                int rollModifier = playerSpyDefense - aiSpyDefense; // higher modifier will make the roll smaller, which is better
                return Random.RollDie(100 - rollModifier) <= playerSpyDefense;
            }
            else
            {
                Espionage espionage = GetEspionage(ai);
                float detectionChance = espionage.EffectiveLevel*20;
                if (ai.GetEspionage(this).IsCounterEspionageActive)
                    detectionChance *= 0.5f;

                detectionChance += data.OffensiveSpyBonus + data.SpyModifier 
                                - ai.data.DefensiveSpyBonus - ai.data.SpyModifier 
                                - ai.DifficultyModifiers.WarSneakiness - ai.PersonalityModifiers.WarSneakiness;

                return Random.RollDice(detectionChance);
            }
        }

        /// <summary>
        /// Transfer the capital to the new planet if this planet was the original capital of the empire
        /// It will not transfer original capital worlds of other races, so federations can keep several capitals
        /// </summary>
        public void TryTransferCapital(Planet newHomeworld)
        {
            if (newHomeworld != Capital)
                return;

            foreach (Planet p in OwnedPlanets)
            {
                if (p.IsHomeworld && Universe.MajorEmpires.Any(e => e.Capital != p))
                {
                    if (p.RemoveCapital() && isPlayer)
                        Universe.Notifications.AddCapitalTransfer(p, newHomeworld);
                }
            }

            newHomeworld.BuildCapitalHere();
        }

        /// <summary>
        /// Gets the total population in billions and option for max pop
        /// </summary>
        float GetTotalPop(out float maxPop)
        {
            float num = 0f;
            maxPop    = 0f;
            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                num    += OwnedPlanets[i].PopulationBillion;
                maxPop += OwnedPlanets[i].MaxPopulationBillion;
            }

            var ships = OwnedShips;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = OwnedShips[i];
                num += ship.GetCargo(Goods.Colonists) / 1000;
            }

            return num;
        }

        /// <summary>
        /// Gets the total potential population in billions (with biospheres/Terraformers if researched)
        /// </summary>
        public float GetTotalPopPotential()
        {
            float num = 0.0f;
            for (int i = 0; i < OwnedPlanets.Count; i++)
                num += OwnedPlanets[i].PotentialMaxPopBillionsFor(this);
            return num;
        }

        public float GetGrossFoodPerTurn()
        {
            float num = 0.0f;
            foreach (Planet p in OwnedPlanets)
                num += p.Food.GrossIncome;
            return num;
        }

        public void SwitchRushAllConstruction(bool rush)
        {
            foreach (Planet planet in OwnedPlanets)
                planet.Construction.SwitchRushAllConstruction(rush);
        }

        public Planet.ColonyType AssessColonyNeeds2(Planet p)
        {
            float richness  = p.MineralRichness;
            float fertility = IsCybernetic ? richness : p.FertilityFor(this);
            float maxPop    = p.MaxPopulationBillionFor(this);

            if (richness >= 1 && fertility >= 1 && maxPop >= 7)
                return Planet.ColonyType.Core;

            if (fertility > 0.5f && fertility <= 1 && richness <= 1 && maxPop > 3)
                 return Planet.ColonyType.Research;

            if (fertility > 1 && richness < 1 && maxPop >= 2)
                 return Planet.ColonyType.Agricultural;

            if (richness >= 1 )
                 return Planet.ColonyType.Industrial;

            return Planet.ColonyType.Colony;
        }

        public Planet.ColonyType AssessColonyNeeds(Planet p)
        {
            Planet.ColonyType type  = AssessColonyNeeds2(p);
            if (type != Planet.ColonyType.Colony)
                return type;

            float mineralWealth     = 0.0f;
            float popSupport        = 0.0f;
            float researchPotential = 0.0f;
            float militaryPotential = 0.0f;
            float maxPopBillion     = p.MaxPopulationBillionFor(this);
            float fertility         = p.FertilityFor(this);

            if (p.MineralRichness > 0.5f)
                mineralWealth += p.MineralRichness + maxPopBillion;
            else
                mineralWealth += p.MineralRichness;

            if (maxPopBillion > 1)
            {
                researchPotential += maxPopBillion;
                if (IsCybernetic)
                {
                    if (p.MineralRichness > 1)
                        popSupport += maxPopBillion + p.MineralRichness;
                }
                else
                {
                    if (fertility > 1f)
                    {
                        if (p.MineralRichness > 1)
                            popSupport += maxPopBillion + fertility + p.MineralRichness;
                        fertility += fertility + maxPopBillion;
                    }
                }
            }
            else // maxPop <= 1bn
            {
                militaryPotential += fertility + p.MineralRichness + maxPopBillion;
                if (maxPopBillion >= 0.5f && Research.HasTopic) // pop within [0.5, 1.0] bn
                {
                    float techCost = Research.Current.TechCost;
                    float resourcePotential = (fertility * 2 + p.MineralRichness + (maxPopBillion / 0.5f));
                    researchPotential = (techCost - Research.NetResearch) / techCost * resourcePotential;
                }
            }

            if (IsCybernetic)
                fertility = 0;

            int coreCount         = 0;
            int industrialCount   = 0;
            int agriculturalCount = 0;
            int militaryCount     = 0;
            int researchCount     = 0;
            foreach (Planet planet in OwnedPlanets)
            {
                switch (planet.CType)
                {
                    case Planet.ColonyType.Agricultural: ++agriculturalCount; break;
                    case Planet.ColonyType.Core:         ++coreCount;         break;
                    case Planet.ColonyType.Industrial:   ++industrialCount;   break;
                    case Planet.ColonyType.Research:     ++researchCount;     break;
                    case Planet.ColonyType.Military:     ++militaryCount;     break;
                }
            }

            float assignedFactor = (coreCount + industrialCount + agriculturalCount + militaryCount + researchCount)
                                   / (OwnedPlanets.Count + 0.01f);

            float coreDesire        = popSupport        + (assignedFactor - coreCount) ;
            float industrialDesire  = mineralWealth     + (assignedFactor - industrialCount);
            float agricultureDesire = fertility         + (assignedFactor - agriculturalCount);
            float militaryDesire    = militaryPotential + (assignedFactor - militaryCount);
            float researchDesire    = researchPotential + (assignedFactor - researchCount);

            (Planet.ColonyType, float)[] desires =
            {
                (Planet.ColonyType.Core,         coreDesire),
                (Planet.ColonyType.Industrial,   industrialDesire),
                (Planet.ColonyType.Agricultural, agricultureDesire),
                (Planet.ColonyType.Military,     militaryDesire),
                (Planet.ColonyType.Research,     researchDesire),
            };

            // get the type with maximum desire
            Planet.ColonyType maxDesireType = desires.FindMax(typeAndDesire => typeAndDesire.Item2).Item1;
            return maxDesireType;
        }

        public void TryCreateAssaultBombersGoal(Empire enemy, Planet planet)
        {
            if (enemy == this  || AI.HasGoal(g => g is AssaultBombers && g.PlanetBuildingAt == planet))
                return;

            AI.AddGoalAndEvaluate(new AssaultBombers(planet, this, enemy));
        }

        void TakeTurn(UniverseState us)
        {
            if (UpdateIsEmpireDefeated())
                return;

            UpdateBuildingSwitch();

            var list1 = new Array<Planet>();
            foreach (Planet planet in OwnedPlanets)
            {
                if (planet.Owner == null)
                    list1.Add(planet);
            }
            foreach (Planet planet in list1)
                OwnedPlanets.Remove(planet);

            if (LegacyEspionageEnabled)
            {
                for (int index = 0; index < data.AgentList.Count; ++index)
                    data.AgentList[index].Update(this);
            }

            if (Money < 0.0 && !IsFaction)
            {
                float ratio = ((AllSpending - Money) / PotentialIncome.LowerBound(1));
                data.TurnsBelowZero += (short)(ratio);
            }
            else
            {
                --data.TurnsBelowZero;
                if (data.TurnsBelowZero < 0)
                    data.TurnsBelowZero = 0;
            }

            if (!data.IsRebelFaction)
            {
                if (Universe.Stats.GetSnapshot(Universe.StarDate, this, out Snapshot snapshot))
                {
                    snapshot.ShipCount = OwnedShips.Count;
                    snapshot.MilitaryStrength = CurrentMilitaryStrength;
                    snapshot.TaxRate = data.TaxRate;
                    snapshot.Population = OwnedPlanets.Sum(p => p.Population);
                }
            }

            if (isPlayer)
            {
                ExecuteDiplomacyContacts();
                CheckFederationVsPlayer(us);
                Universe.Events.UpdateEvents(Universe);

                if ((Money / AllSpending.LowerBound(1)) < 2)
                    Universe.Notifications.AddMoneyWarning();

                if (!Universe.NoEliminationVictory)
                {
                    bool allEmpiresDead = true;
                    foreach (Empire empire in Universe.Empires)
                    {
                        var planets = empire.GetPlanets();
                        if (planets.Count > 0 && !empire.IsFaction && empire != this)
                        {
                            allEmpiresDead = false;
                            break;
                        }
                    }

                    if (allEmpiresDead)
                    {
                        Empire remnants = Universe.Remnants;
                        if (remnants.Remnants.Story == Remnants.RemnantStory.None 
                            || remnants.Remnants.NoPortals 
                            || !remnants.Remnants.Activated)
                        {
                            Universe.Screen.OnPlayerWon();
                        }
                        else
                        {
                            remnants.Remnants.TriggerOnlyRemnantsLeftEvent();
                        }
                    }
                }

                for (int i = 0; i < OwnedPlanets.Count; i++)
                {
                    Planet planet = OwnedPlanets[i];
                    if (planet.HasWinBuilding)
                    {
                        Universe.Screen.OnPlayerWon(GameText.AsTheRemnantExterminatorsSweep);
                        return;
                    }
                }
            }

            if (!IsFaction && !data.IsRebelFaction)
            {
                Research.Update();
                UpdateEspionage();
            }

            if (data.TurnsBelowZero > 0 && Money < 0.0 && (!Universe.Debug || !isPlayer))
                Bankruptcy();

            if ((Universe.StarDate % 1).AlmostZero())
                CalculateScore();

            UpdateRelationships(takeTurn: true);

            if (!IsFaction)
            {
                CalcWeightedCenter();
                DispatchBuildAndScrapFreighters();
                AssignSniffingTasks();
                AssignExplorationTasks();
            }
        }

        void ExecuteDiplomacyContacts()
        {
            if (DiplomacyContactQueue.Count == 0)
                return;

            Empire empire = Universe.GetEmpireById(DiplomacyContactQueue[0].EmpireId);
            string dialog = DiplomacyContactQueue[0].Dialog;

            if (dialog == "DECLAREWAR")
                empire.AI.DeclareWarOn(this, WarType.ImperialistWar);
            else
                DiplomacyScreen.ContactPlayerFromDiplomacyQueue(empire, dialog);

            DiplomacyContactQueue.RemoveAt(0);
        }


        void CheckFederationVsPlayer(UniverseState us)
        {
            if (us.P.PreventFederations || us.StarDate < 1100f || us.StarDate % 10 > 0)
                return;

            float playerScore    = TotalScore;
            var aiEmpires        = Universe.ActiveNonPlayerMajorEmpires.Filter(e => !e.MeetsDefeatConditions);
            float aiTotalScore   = aiEmpires.Sum(e => e.TotalScore);
            float allEmpireScore = aiTotalScore + playerScore;
            Empire biggestAI     = aiEmpires.FindMax(e => e.TotalScore);
            float biggestAIScore = biggestAI?.TotalScore ?? playerScore;

            if (playerScore < allEmpireScore / 2 || playerScore < biggestAIScore * 2 || aiEmpires.Length < 2)
                return;

            var leaders = new Array<Empire>();
            foreach (Empire e in aiEmpires)
            {
                if (e != biggestAI && e.IsKnown(biggestAI) && biggestAIScore * 0.6f > e.TotalScore)
                    leaders.Add(e);
            }

            if (leaders.Count > 0)
            {
                Empire strongest = leaders.FindMax(emp => biggestAI.GetRelations(emp).GetStrength());
                if (!biggestAI.IsAtWarWith(strongest))
                    Universe.Notifications.AddPeacefulMergerNotification(biggestAI, strongest);
                else
                    Universe.Notifications.AddSurrendered(biggestAI, strongest);

                biggestAI.AbsorbEmpire(strongest);
                if (biggestAI.GetRelations(this).ActiveWar == null)
                    biggestAI.AI.DeclareWarOn(this, WarType.ImperialistWar);
            }
        }

        void Bankruptcy()
        {
            if (data.TurnsBelowZero >= Random.RollDie(8))
            {
                Log.Info($"Rebellion for: {data.Traits.Name}");

                Empire rebels = Universe.GetEmpireByName(data.RebelName)
                                ?? Universe.FindRebellion(data.RebelName)
                                ?? Universe.CreateRebelsFromEmpireData(data, this);

                if (rebels != null)
                {
                    if (OwnedPlanets.FindMax(out Planet planet, p => WeightedCenter.SqDist(p.Position)))
                    {
                        if (isPlayer)
                            Universe.Notifications.AddRebellionNotification(planet);

                        for (int index = 0; index < planet.PopulationBillion * 2; ++index)
                        {
                            Troop troop = Universe.CreateRebelTroop(rebels);
                            var chance = (planet.TileArea - planet.RoomForSquads(this)) / planet.TileArea;
                            if (planet.Troops.Count > 0 && Random.Roll3DiceAvg(chance * 50))
                            {
                                // convert some random troops to rebels
                                var troops = planet.Troops.GetLaunchableTroops(this).ToArr();
                                if (troops.Length != 0)
                                {
                                    Random.Item(troops).ChangeLoyalty(rebels);
                                }
                            }

                            if (planet.NumBuildings > 0 && Random.Roll3DiceAvg(chance * 50))
                            {
                                // an uprise is an uprise: rebels wreck a building, they do not sell
                                // it back to the colony they are rebelling against
                                planet.DestroyBuildingInUprise(UpriseBuildingType.Random, out _);
                            }

                            troop.TryLandTroop(planet);
                        }
                    }
                }
                else Log.Error($"Rebellion failed: {data.RebelName}");

                data.TurnsBelowZero = 0;
            }
        }

        public bool MeetsDefeatConditions => OwnedPlanets.Count == 0
                                             || Universe.P.EliminationMode && Capital != null && Capital.Owner != this;

        /// <summary>Returns TRUE if empire is defeated</summary>
        public bool UpdateIsEmpireDefeated()
        {
            if (IsFaction) return false;
            if (IsDefeated) return true;
            if (!MeetsDefeatConditions)
                return false;

            SetAsDefeated();
            if (!isPlayer)
            {
                if (Universe.Player.IsKnown(this))
                    Universe.Notifications?.AddEmpireDiedNotification(this);
                return true;
            }

            Universe.Screen.OnPlayerDefeated();
            return true;
        }

        public void MassScrap(Ship ship)
        {
            var shipList = ship.IsSubspaceProjector ? OwnedProjectors : OwnedShips;
            for (int i = 0; i < shipList.Count; i++)
            {
                Ship s = shipList[i];
                if (s.Name == ship.Name)
                    s.AI.OrderScrapShip();
            }
        }

        public void TryUnlockByScrap(Ship ship)
        {
            string hullName = ship.ShipData.Hull;
            if (IsHullUnlocked(hullName) || ship.ShipData.Role == RoleName.prototype)
                return; // It's ours or we got it elsewhere

            if (!TryReverseEngineer(ship, out TechEntry hullTech, out Empire empire))
                return; // We could not reverse engineer this, too bad

            UnLockHullReverseEngineered(hullTech, empire, hullName);

            if (isPlayer)
            {
                string modelIcon  = ship.BaseHull.IconPath;
                string hullString = ship.BaseHull.VisibleName;
                if (hullTech.Unlocked)
                {
                    string message = $"{hullString}{Localizer.Token(GameText.ReverseEngineered)}";
                    Universe.Notifications?.AddScrapUnlockNotification(message, modelIcon);
                }
                else
                {
                    string message = $"{hullString}{Localizer.Token(GameText.HullScrappedAdvancingResearch)}";
                    Universe.Notifications?.AddScrapProgressNotification(message, modelIcon, hullTech.UID);
                }
            }
        }

        private bool TryReverseEngineer(Ship ship, out TechEntry hullTech, out Empire empire)
        {
            if (!TryGetTechFromHull(ship, out hullTech, out empire))
                return false;

            if (hullTech.Locked)
                return true; // automatically advance in research

            float unlockChance;
            switch (ship.ShipData.HullRole)
            {
                case RoleName.fighter:    unlockChance = 90; break;
                case RoleName.corvette:   unlockChance = 80; break;
                case RoleName.frigate:    unlockChance = 60; break;
                case RoleName.cruiser:    unlockChance = 40; break;
                case RoleName.battleship: unlockChance = 30; break;
                case RoleName.capital:    unlockChance = 20; break;
                default:                  unlockChance = 50; break;
            }

            unlockChance *= 1 + data.Traits.ModHpModifier; // skilled or bad engineers
            return Random.RollDice(unlockChance);
        }

        bool TryGetTechFromHull(Ship ship, out TechEntry techEntry, out Empire empire)
        {
            techEntry        = null;
            empire           = null;
            string hullName  = ship.ShipData.Hull;
            foreach (string techName in ship.ShipData.TechsNeeded)
            {
                techEntry = GetTechEntry(techName);
                foreach (var hull in techEntry.Tech.HullsUnlocked)
                {
                    if (hull.Name == hullName)
                    {
                        empire = ship.Universe.GetEmpireByShipType(hull.ShipType);
                        if (empire == null)
                        {
                            Log.Warning("Unlock by Scrap - tried to unlock from an empire which does" +
                                        $"not exist in this game ({hull.ShipType}), probably " +
                                        "due to debug spawn ships or fleets.");

                            return false;
                        }

                        return true;
                    }
                }
            }

            return false;
        }

        public void AddBoardSuccessNotification(Ship ship)
        {
            if (!isPlayer)
                return;
            Universe.Notifications?.AddBoardNotification(Localizer.Token(GameText.ShipCapturedByYou),
                                                              ship.BaseHull.IconPath, "SnapToShip", ship, null);
        }

        public void AddBoardedNotification(Ship ship, Empire boarder)
        {
            if (!isPlayer)
                return;

            string message = $"{Localizer.Token(GameText.YourShipWasCaptured)} {boarder.Name}!";
            Universe.Notifications?.AddBoardNotification(message, ship.BaseHull.IconPath, "SnapToShip", ship, boarder);
        }

        public void AddMutinyNotification(Ship ship, GameText text, Empire initiator)
        {
            if (!isPlayer)
                return;

            string message = $"{Localizer.Token(text)} {initiator.Name}!";
            Universe.Notifications.AddBoardNotification(message, ship.BaseHull.IconPath, "SnapToShip", ship, initiator);
        }

        void CalculateScore(bool fromSave = false)
        {
            TechScore = TechEntries.Sum(e => e.Unlocked ? e.TechCost : 0) * 0.1f / Universe.P.Pace;
            IndustrialScore = 0;
            ExpansionScore  = 0;
            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                Planet p = OwnedPlanets[i];
                ExpansionScore  += p.Fertility*10 + p.MineralRichness*10 + p.PopulationBillion;
                IndustrialScore += p.SumBuildings(b => b.Cost);
            }
            IndustrialScore *= 0.05f;
            ExpansionScore *= 10;

            MilitaryScore = HelperFunctions.ExponentialMovingAverage(MilitaryScore, CurrentMilitaryStrength*0.01f);
            TotalScore = (int)(MilitaryScore + IndustrialScore + TechScore + ExpansionScore);
        }

        void AbsorbAllEnvPreferences(Empire target)
        {
            data.Traits.EnvTerran   = GetBonus(target.data.Traits.EnvTerran,   data.Traits.EnvTerran);
            data.Traits.EnvOceanic  = GetBonus(target.data.Traits.EnvOceanic,  data.Traits.EnvOceanic);
            data.Traits.EnvSteppe   = GetBonus(target.data.Traits.EnvSteppe,   data.Traits.EnvSteppe);
            data.Traits.EnvTundra   = GetBonus(target.data.Traits.EnvTundra,   data.Traits.EnvTundra);
            data.Traits.EnvSwamp    = GetBonus(target.data.Traits.EnvSwamp,    data.Traits.EnvSwamp);    
            data.Traits.EnvDesert   = GetBonus(target.data.Traits.EnvDesert,   data.Traits.EnvDesert);
            data.Traits.EnvIce      = GetBonus(target.data.Traits.EnvIce,      data.Traits.EnvIce);
            data.Traits.EnvBarren   = GetBonus(target.data.Traits.EnvBarren,   data.Traits.EnvBarren);
            data.Traits.EnvVolcanic = GetBonus(target.data.Traits.EnvVolcanic, data.Traits.EnvVolcanic);

            float GetBonus(float theirBonus, float ourBonus)
            {
                float bonusDiff = theirBonus - ourBonus;
                return bonusDiff > 0 ? ourBonus + bonusDiff*0.5f : ourBonus;
            }
        }

        public void AbsorbEmpire(Empire target)
        {
            if (Universe.Screen is { IsOnSimThread: false } screen) // a federation accepted in the diplomacy screen
            {
                screen.RunOnSimThread(() => AbsorbEmpire(target));
                return;
            }

            AbsorbAllEnvPreferences(target);
            var planets = target.GetPlanets();
            Planet[] absorbed = target.OwnedPlanets.ToArray();
            for (int i = planets.Count-1; i >= 0; i--)
            {
                Planet planet = planets[i];
                planet.SetOwner(this);
                planet.DropOnePerEmpireDuplicates();
                if (!planet.System.OwnerList.Contains(this))
                {
                    planet.System.OwnerList.Add(this);
                    planet.System.OwnerList.Remove(target);
                }
            }

            UpdateMaxColonyValues();
            for (int i = 0; i < absorbed.Length; i++)
                absorbed[i].CreateAndOrUpdateBudget();

            foreach (Planet planet in Universe.Planets)
            {
                foreach (Troop troop in planet.Troops.GetTroopsOf(target))
                    troop.ChangeLoyalty(this);
            }

            for (int i = 0; i < absorbed.Length; i++)
                absorbed[i].LaunchNonOwnerTroops();

            target.ClearAllPlanets();
            var ships = target.OwnedShips;
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                Ship ship = ships[i];
                ship.LoyaltyChangeByGift(this, addNotification: false);
                if (ship.IsMiningStation)
                {
                    Planet planet = ship.GetTether();
                    if (planet?.IsMineable == true)
                    {
                        AI.AddGoal(new MiningOps(this, planet, ship));
                        planet.Mining.ChangeOwner(this);
                    }
                    else
                    {
                        ship.AI.OrderScuttleShip();
                    }
                }

                if (ship.IsConstructor || ship.IsSupplyShuttle && !ship.IsHangarShip)
                    ship.AI.OrderScrapShip();

                ship.AI.ClearOrders();
                if (ship.IsResearchStation || ship.IsMiningShip)
                    ship.AI.OrderScuttleShip();
            }

            AssimilateTech(target, fromSave: false);
            foreach (TechEntry techEntry in target.TechEntries)
            {
                if (techEntry.Unlocked && !techEntry.IsMultiLevel) // a multi-level tech came to its level in AssimilateTech
                    AcquireTech(techEntry.UID, target, TechUnlockType.Normal);
            }
            foreach (KeyValuePair<string, bool> kv in target.UnlockedHullsDict)
            {
                if (kv.Value)
                    UnlockedHullsDict[kv.Key] = true;
            }
            foreach (KeyValuePair<string, bool> kv in target.UnlockedTroopDict)
            {
                if (kv.Value && ResourceManager.GetTroopTemplate(kv.Key, out Troop template))
                {
                    UnlockedTroopDict[kv.Key] = true;
                    UnlockedTroops.AddUniqueRef(template);
                }
            }
            foreach (string groundWeapon in target.GroundWeaponsSnapshot)
                UnlockEmpireGroundWeapon(groundWeapon);
            foreach (string groundGear in target.GroundGearSnapshot)
                UnlockEmpireGroundGear(groundGear);
            foreach (Artifact artifact in target.data.OwnedArtifacts)
            {
                AddArtifact(artifact);
            }

            ResetTechsAndUnlocks();

            target.data.OwnedArtifacts.Clear();
            if (target.Money > 0.0)
            {
                Money += target.Money;
                target.Money = 0.0f;
            }
            ExcessCargoMoney += target.ExcessCargoMoney; // its credits still to come with a turn's income
            target.ExcessCargoMoney = 0f;

            target.AI.SpaceRoadsManager.RemoveSpaceRoadsByAbsorb();
            target.SetAsMerged();
            ResetBorders();
            UpdateShipsWeCanBuild();

            if (this != Universe.Player)
            {
                AI.EndAllTasks();
                AI.DefensiveCoordinator.DefenseDict.Clear();
            }

            AI.DefensiveCoordinator.ManageForcePool();
            target.data.AgentList.Clear();
            target.data.AbsorbedBy = data.Traits.Name;
            ThirdPartyAbsorb(target);
            ShipDesignsChanged(); // its race's designs are ours now too
            CalculateScore();
        }

        // If we are absorbing an empire which absorbed another empire in the past
        // their absorbed empires will become absobred by us - to get all relevant tech content (like hulls and troops)
        void ThirdPartyAbsorb(Empire target)
        {
            foreach (Empire e in Universe.MajorEmpires)
            {
                if (e.data.AbsorbedBy == target.data.Traits.Name)
                    e.data.AbsorbedBy = data.Traits.Name;
            }
        }

        public bool HavePreReq(string techId) => GetTechEntry(techId).HasPreReq(this);

        public Vector2 GetCenter()
        {
            Vector2 center;
            if (OwnedPlanets.Count > 0)
            {
                int planets = 0;
                var avgPlanetCenter = new Vector2();
                for (int i = 0; i < OwnedPlanets.Count; i++)
                {
                    Planet planet = OwnedPlanets[i];
                    ++planets;
                    avgPlanetCenter += planet.Position;
                }

                center = avgPlanetCenter / planets;
            }
            else
            {
                int items = 0;
                var avgEmpireCenter = new Vector2();
                var ships = OwnedShips;
                for (int i = 0; i < ships.Count; i++)
                {
                    var planet = ships[i];
                    ++items;
                    avgEmpireCenter += planet.Position;
                }
                center =avgEmpireCenter / items.LowerBound(1);
            }
            return center;
        }

        // This is also done when a planet is added or removed
        public void CalcWeightedCenter(bool calcNow = false)
        {
            if (!calcNow && (Universe.StarDate % 1).Greater(0))
                return; // Once per year

            float popRatio = 0;
            var avgPlanetCenter = new Vector2();

            for (int i = 0; i < OwnedPlanets.Count; i++)
            {
                Planet planet = OwnedPlanets[i];
                popRatio += planet.PopulationBillion;
                avgPlanetCenter += planet.Position * planet.PopulationBillion;
            }

            WeightedCenter = avgPlanetCenter / popRatio.LowerBound(1);
        }

        public void TheyKilledOurShip(Empire they, Ship killedShip)
        {
            AddMoney(data.Traits.PenaltyPerKilledSlot * killedShip.SurfaceArea * -1);
            if (KillsForRemnantStory(they, killedShip))
                return;

            if (GetRelations(they, out Relationship rel))
                rel.LostAShip(killedShip);
        }

        public void WeKilledTheirShip(Empire they, Ship killedShip)
        {
            AddMoney(data.Traits.CreditsPerKilledSlot * killedShip.SurfaceArea);
            if (!GetRelations(they, out Relationship rel))
                return;
            rel.KilledAShip(killedShip);
        }

        public bool KillsForRemnantStory(Empire they, Ship killedShip)
        {
            if (!WeAreRemnants)
                return false;

            if (Universe.P.DisableRemnantStory)
                return false;

            ShipRole.Race killedExpSettings = ShipRole.GetExpSettings(killedShip);
            Remnants.IncrementKillsForStory(they, (int)killedExpSettings.KillExp);
            return true;
        }

        void AssignSniffingTasks()
        {
            if (!isPlayer && AI.CountGoals(g => g.Type == GoalType.ScoutSystem) < DifficultyModifiers.NumSystemsToSniff)
                AI.AddGoal(new ScoutSystem(this));
        }

        void AssignExplorationTasks()
        {
            if (isPlayer && !AutoExplore)
                return;

            int unexplored = Universe.Systems.Count(s => !s.IsFullyExploredBy(this)).UpperBound(12);
            var ships = OwnedShips;
            if (unexplored == 0 && isPlayer)
            {
                // FB: Done exploring, flag can be removed. Maybe add a notification for the player?
                // We also might be able to turn off AutoExplore for the AI and save the system count
                // for unexplored (but dont scrap the scouts for the AI, they are needed for sniffing
                // remnant systems
                AutoExplore = false; 
                for (int i = 0; i < ships.Count; i++)
                {
                    Ship ship = ships[i];
                    if (ship.IsIdleScout() && ship.DesignRole == RoleName.scout && ship.ShipData.HullRole is RoleName.scout or RoleName.fighter) // a big Recon ship or an armed pick stays
                        ship.AI.OrderScrapShip();
                }

                return;
            }

            float desiredScouts = unexplored * Research.Strategy.ExpansionRatio;
            if (!isPlayer)
                desiredScouts *= ((int)Universe.P.Difficulty).LowerBound(1);

            int numScouts = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship.IsGoodScout())
                {
                    // FB: log the num for determining is should build more scouts
                    // If the player built excess scouts, assign them too, that is why
                    // we are not exiting the loop when desired scouts num was reached
                    numScouts += 1; 
                    if (ship.IsIdleScout())
                        ship.DoExplore(); 
                }
            }

            // Build a scout if needed
            if (numScouts < desiredScouts  && !AI.HasGoal(GoalType.BuildScout))
                AI.AddGoal(new BuildScout(this));
        }

        private void ApplyFertilityChange(float amount)
        {
            if (amount.AlmostEqual(0)) return;

            data.EmpireFertilityBonus += amount;
            IReadOnlyList<Planet> list = GetPlanets();
            for (int i = 0; i < list.Count; i++)
            {
                Planet planet = list[i];
                planet.AddMaxBaseFertility(amount);
            }
        }

        public void AddArtifact(Artifact art)
        {
            data.OwnedArtifacts.Add(art);
            ApplyArtifactEffects(art, 1f);
            RefreshArtifactBonuses();
        }

        public void RemoveArtifact(Artifact art)
        {
            data.OwnedArtifacts.Remove(art);
            ApplyArtifactEffects(art, -1f);
            RefreshArtifactBonuses();
        }

        // the owned artifacts' effects come off at the old Spiritual value and go back at the new; fertility and troop strength move once, by the difference
        public void SetSpiritual(float spiritual)
        {
            if (spiritual.AlmostEqual(data.Traits.Spiritual))
                return;

            Artifact[] owned = data.OwnedArtifacts.ToArray();
            float fertilityBefore = ArtifactFertility(owned);
            float groundCombatBefore = ArtifactGroundCombat(owned);
            foreach (Artifact art in owned)
                ApplyArtifactEffects(art, -1f, netByCaller: true);
            data.Traits.Spiritual = spiritual;
            foreach (Artifact art in owned)
                ApplyArtifactEffects(art, 1f, netByCaller: true);
            ApplyFertilityChange(ArtifactFertility(owned) - fertilityBefore);
            AddGroundCombatModifier(ArtifactGroundCombat(owned) - groundCombatBefore);

            if (owned.Length > 0)
                RefreshArtifactBonuses();
        }

        float ArtifactFertility(Artifact[] artifacts)
        {
            float fertility = 0f;
            foreach (Artifact art in artifacts)
                fertility += art.GetFertilityBonus(data);
            return fertility;
        }

        float ArtifactGroundCombat(Artifact[] artifacts)
        {
            float groundCombat = 0f;
            foreach (Artifact art in artifacts)
                groundCombat += art.GetGroundCombatBonus(data);
            return groundCombat;
        }

        void ApplyArtifactEffects(Artifact art, float sign, bool netByCaller = false)
        {
            if (!netByCaller)
            {
                ApplyFertilityChange(sign * art.GetFertilityBonus(data));
                AddGroundCombatModifier(sign * art.GetGroundCombatBonus(data));
            }
            data.Traits.DiplomacyMod         += sign * art.GetDiplomacyBonus(data);
            data.Traits.ModHpModifier        += sign * art.GetModuleHpMod(data);
            data.FlatMoneyBonus              += sign * art.GetFlatMoneyBonus(data);
            data.Traits.ProductionMod        += sign * art.GetProductionBonus(data);
            data.Traits.ReproductionMod      += sign * art.GetReproductionMod(data);
            data.Traits.ResearchMod          += sign * art.GetResearchMod(data);
            data.SensorModifier              += sign * art.GetSensorMod(data);
            data.ShieldPenBonusChance        += sign * art.GetShieldPenMod(data);
        }

        // a troop strength bonus gained or lost moves our troops' strength with their max, wherever they are
        public void AddGroundCombatModifier(float change)
        {
            if (change == 0f)
                return;

            if (Universe.Screen is { IsOnSimThread: false } screen)
            {
                screen.RunOnSimThread(() => AddGroundCombatModifier(change));
                return;
            }

            float before = data.Traits.GroundCombatModifier;
            data.Traits.GroundCombatModifier += change;

            foreach (Planet planet in Universe.Planets)
            {
                foreach (Troop troop in planet.Troops.GetTroopsOf(this))
                    troop.MoveStrengthWithMax(before);
                planet.Construction.MoveRefitSquadStrengthsWithMax(this, before);
            }

            Ship[] ships = Universe.Objects.GetAllShipsSlow();
            for (int i = 0; i < ships.Length; i++)
                ships[i].MoveTroopStrengthsWithMax(this, before);

            for (int i = 0; i < AI.Goals.Count; i++)
                (AI.Goals[i] as RefitShip)?.MoveTroopStrengthsWithMax(before);
        }

        void RefreshArtifactBonuses()
        {
            EmpireHullBonuses.RefreshBonuses(this); // RedFox: This will refresh all empire module stats
            ForceUpdateSensorRadiuses = true;
        }

        void IEmpireShipLists.RemoveShipAtEndOfTurn(Ship s) => EmpireShips?.Remove(s);

        // TODO: wtf is this scanOnly, it seems like another Crunchys unmaintainable/unexplained hacks
        public bool IsEmpireAttackable(Empire targetEmpire, GameObject target = null, bool scanOnly = false)
        {
            if (targetEmpire == this || targetEmpire == null)
                return false;

            // the Remnants leave meteor showers to the empires whose planets they fall on
            if (WeAreRemnants && target is Ship { IsMeteor: true })
                return false;

            Relationship rel = GetRelations(targetEmpire);

            if ((rel.CanAttack && target == null) || (scanOnly && !rel.Known))
                return true;

            return target?.IsAttackable(this, rel) ?? false;
        }

        public bool IsEmpireHostile(Empire targetEmpire)
        {
            if (targetEmpire == this || targetEmpire == null)
                return false;

            Relationship rel = GetRelationsOrNull(targetEmpire);
            return rel?.IsHostile == true;
        }

        public IEnumerable<IncomingThreat> AlliedSystemsWithThreat(bool checkAttackable = false)
        {
            foreach (Empire e in Universe.MajorEmpires.Filter(e => e.IsAlliedWith(this)))
            {
                for (int i = e.SystemsWithThreat.Length - 1; i >= 0; i--)
                {
                    IncomingThreat threat = e.SystemsWithThreat[i];
                    if (!threat.TargetSystem.HasPlanetsOwnedBy(this)
                        && (!checkAttackable || threat.Enemies.Any(e => IsEmpireAttackable(e))))
                    {
                        yield return threat;
                    }
                }
            }
        }

        public bool IsSystemUnderThreatForUs(SolarSystem system)
            => SystemsWithThreat.Any(t => !t.ThreatTimedOut && t.TargetSystem == system);

        // a colony under threat may go only to the one empire threatening it
        public bool CanOfferColonyInTrade(Planet p, Empire them, bool dealMakesPeace = false)
            => isPlayer ? CanOfferColonyTo(p, them, dealMakesPeace) : !p.GroundFightBlocksDeal(this, them, dealMakesPeace);

        public bool CanOfferColonyTo(Planet p, Empire them, bool dealMakesPeace = false)
        {
            if (p.GroundFightBlocksDeal(this, them, dealMakesPeace))
                return false;

            foreach (IncomingThreat threat in SystemsWithThreat)
            {
                if (threat.ThreatTimedOut || threat.TargetSystem != p.System)
                    continue;
                Empire[] enemies = threat.Enemies;
                if (enemies == null || enemies.Length == 0 || enemies.Any(e => e != them))
                    return false;
            }

            foreach ((SolarSystem system, Empire[] hostiles) in ThreatDetector.HostilesInSystems)
            {
                if (system == p.System && hostiles.Any(e => e != them))
                    return false;
            }
            return true;
        }

        public bool IsSystemUnderThreatForAllies(SolarSystem system) 
            => AlliedSystemsWithThreat().Any(t => !t.ThreatTimedOut && t.TargetSystem == system);

        public bool WillInhibit(Empire e) => e != this && !e.WeAreRemnants && IsAtWarWith(e);

        public void IncrementCordrazineCapture(Planet captured)
        {
            if (!Universe.P.CordrazinePlanetCaptured)
            {
                ExplorationEvent owlwokFreedom = ResourceManager.EventsDict["OwlwokFreedom"];
                Universe.Notifications.AddNotify(owlwokFreedom, owlwokFreedom.TriggerNow(this), captured);
            }

            Universe.P.CordrazinePlanetCaptured = true;
        }

        public int EstimateCreditCost(float itemCost)   => (int)Math.Round(ProductionCreditCost(itemCost), 0);
        public void ChargeCreditsHomeDefense(Ship ship) => ChargeCredits(ship.GetCost(this), spendNow: true);

        public void ChargeCreditsOnProduction(QueueItem q, float spentProduction)
        {
            if (q.IsMilitary || q.isShip)
                ChargeCredits(spentProduction, spendNow: false);
        }

        public void RefundCreditsPostRemoval(Ship ship, float percentOfAmount = 0.5f)
        {
            if (!ship.IsDefaultAssaultShuttle && !ship.IsDefaultTroopShip)
                RefundCredits(ship.GetCost(this) * ship.HealthPercent, percentOfAmount);
        }

        public void RefundCreditsPostRemoval(Building b)
        {
            if (b.IsMilitary)
                RefundCredits(b.ActualCost(this), 0.5f);
        }

        public void ChargeRushFees(float productionCost, bool immediate)
        {
            ChargeCredits(productionCost, immediate, rush: true);
        }

        void ChargeCredits(float cost, bool spendNow, bool rush = false)
        {
            float creditsToCharge = rush ? cost  * GlobalStats.Defaults.RushCostPercentage : ProductionCreditCost(cost);
            if (spendNow)
            {
                MoneySpendOnProductionNow += creditsToCharge;
                AddMoney(-creditsToCharge);
            }
            else
            {
                MoneySpendOnProductionThisTurn += creditsToCharge;
            }

            //Log.Info($"Charging Credits from {Name}: {creditsToCharge}, Rush: {rush}"); // For testing
        }

        void RefundCredits(float cost, float percentOfAmount)
        {
            float creditsToRefund = cost * DifficultyModifiers.CreditsMultiplier * percentOfAmount;
            MoneySpendOnProductionNow -= creditsToRefund;
            AddMoney(creditsToRefund);
        }

        float ProductionCreditCost(float spentProduction)
        {
            // fixed costs for players, feedback tax loop for the AI
            float taxModifer = isPlayer ? 1 : 1 - data.TaxRate;
            return spentProduction * taxModifer * DifficultyModifiers.CreditsMultiplier;
        }

        public void SetCapital(Planet planet)
        {
            Capital = planet;
        }

        public void RefreshPlanetsBlueprints(BlueprintsTemplate template, bool delete)
        {
            foreach (Planet planet in OwnedPlanets)
            {
                if (planet.HasBlueprints && planet.Blueprints.Name == template.Name)
                {
                    if (delete)
                        planet.RemoveBlueprints();
                    else
                        planet.Blueprints.ChangeTemplate(template);
                }
            }
        }

        public void ValidateAndReloadPlanetsBlueprints()
        {
            foreach (Planet planet in OwnedPlanets)
            {
                if (!planet.HasBlueprints)
                    continue;

                if (ResourceManager.TryGetBlueprints(planet.Blueprints.Name, out BlueprintsTemplate template))
                {
                    // We are also reloading in case the template was changed (IE - linked Blueprints) and game was not saved
                    planet.Blueprints.ChangeTemplate(template);
                }
                else
                {
                    Log.Warning($"Blueprints template name {planet.Blueprints.Name} not valid, removing blueprints from planet {planet}");
                    planet.RemoveBlueprints();
                }
            }
        }

        public void ResetTargetsForShipsTargetingAfterBoarding(Ship thisShip)
        {
            var targetingShips = FindShipsAt(thisShip.Position, 100_000, s => s.InCombat);
            for (int i = 0; i < targetingShips.Length; i++)
            {
                Ship ship = targetingShips[i];
                ship.AI.ExitCombatState();
            }
        }

        public void ResetAllTechsAndBonuses()
        // FB - There is a bug here. Some tech bonuses are not reset after they are unlocked
        // For instance - pop growth is not reset
        {
            Research.Reset(); // clear research progress bar and queue
            Research.SetNoResearchLeft(false);
            foreach (TechEntry techEntry in TechEntries)
            {
                techEntry.ResetUnlockedTech();
            }

            data.ResetAllBonusModifiers(this);
            GroundWeaponBonusesChanged();

            ResetUnlocks();
            InitEmpireUnlocks();
        }

        public void RemoveMoles(int planetId, Empire planetOwner)
        {
            for (int i = data.MoleList.Count - 1; i >= 0; i--)
            {
                Mole mole = data.MoleList[i];
                if (mole.PlanetId == planetId)
                {
                    RemoveMole(mole, planetOwner);
                    if (LegacyEspionageEnabled)
                    {
                        Agent agent = data.AgentList.Find(a => a.TargetPlanetId == planetId);
                        agent?.AssignMission(AgentMission.Defending, this, "");
                    }
                }
            }
        }

        public void RemoveMole(Mole m, Empire victim)
        {
            data.MoleList.Remove(m);
            if (NewEspionageEnabled && victim != null && !victim.IsFaction && victim != this)
                GetEspionage(victim).DecreasePlantedMoleCount();
        }

        public bool CanBuildDysonSwarmIn(SolarSystem system)
        {
            return system.DysonSwarmType > 0 && data.Traits.DysonSwarmType >= system.DysonSwarmType;
        }

        // For Testing only!
        public void TestSetCanBuildCarriersFalse()
        {
            CanBuildCarriers = false;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~Empire() { Dispose(false); }

        public bool IsDisposed => AI == null;

        void Dispose(bool disposing)
        {
            if (IsDisposed)
                return; // Already disposed

            Mem.Dispose(ref AI);
            OwnedPlanets.Clear();
            OwnedSolarSystems.Clear();
            ActiveRelations = Empty<Relationship>.Array;
            RelationsMap = Empty<Relationship>.Array;
            ThreatDetector.Clear();
            ThreatDetector.HostilesInSystems = Empty<(SolarSystem, Empire[])>.Array;
            ClearInfluenceList();
            TechnologyDict.Clear();
            ResetFleets(returnShipsToEmpireAI: false);

            ResetUnlocks();

            Inhibitors.Clear();
            ClearShipsWeCanBuild();
            Research.Reset();

            // TODO: These should not be in EmpireData !!!
            data.OwnedArtifacts.Clear();
            data.AgentList.Clear();
            data.MoleList.Clear();

            if (data != null)
            {
                data.AgentList = new();
                data.MoleList = new();
            }

            EmpireShips = null;
        }

        public override string ToString() => $"{(isPlayer?"Player":"AI")}({Id}) '{Name}'";
    }
}
