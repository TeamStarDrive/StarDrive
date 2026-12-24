using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.GameScreens.ShipDesign;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Planets;

[TestClass]
public class HabitatBonusTests : StarDriveTest
{
    const float Food = 5, Credits = 4, Research = 3; // TEST_HabitatFarmModule
    readonly Planet Homeworld;
    readonly IShipDesign Farm;
    readonly (float, float, float, float) FoundCaps;

    public HabitatBonusTests()
    {
        LoadStarterShips("TEST_HabitatFarm", "TEST_Habitat", "Platform Base mk1-a");
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        UState.P.OrbitalHabitats = true;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Farm = ResourceManager.Ships.GetDesign("TEST_HabitatFarm");
        GamePlayGlobals g = GlobalStats.Defaults;
        FoundCaps = (g.MaxHabitatPopPerPlanet, g.MaxHabitatFoodPerPlanet, g.MaxHabitatCreditsPerPlanet, g.MaxHabitatResearchPerPlanet);
    }

    Ship AddFarm(Empire owner = null)
    {
        Ship farm = SpawnShip("TEST_HabitatFarm", owner ?? Player, Homeworld.Position + new Vector2(0, 2500));
        farm.TetherToPlanet(Homeworld);
        Homeworld.UpdateIncomes();
        return farm;
    }

    [TestMethod]
    public void AModuleWithOnlyFoodCreditsOrResearchMakesAHabitat()
    {
        Assert.IsTrue(Farm.IsHabitat, "a platform with a food/credits/research module is a habitat");
        AssertEqual(Food, Farm.HabitatFood, "food per turn");
        AssertEqual(Credits, Farm.HabitatCredits, "credits per turn");
        AssertEqual(Research, Farm.HabitatResearch, "research per turn");
        AssertEqual(0f, Farm.HabitatMaxPopIncrease, "no population");
        Assert.IsFalse(Farm.IsResearchStation, "habitat research never makes it a research station");
        AssertEqual(0f, Farm.BaseResearchPerTurn, "nor gives it research station research");
    }

    [TestMethod]
    public void EachHabitatAddsItsBonusesToThePlanet()
    {
        Homeworld.UpdateIncomes();
        float food = Homeworld.Food.FlatBonus, credits = Homeworld.Money.IncomeFromBuildings, research = Homeworld.Res.FlatBonus;
        float researchMod = 1 + Player.data.Traits.ResearchMod; // flat research gets the race's bonus, as from a building

        AddFarm();
        AssertEqual(0.01f, food + Food, Homeworld.Food.FlatBonus, "food per turn, like a building's flat food");
        AssertEqual(0.01f, credits + Credits, Homeworld.Money.IncomeFromBuildings, "credits per turn, like a building's Income");
        AssertEqual(0.01f, research + Research * researchMod, Homeworld.Res.FlatBonus, "research per turn, like a building's flat research");

        AddFarm();
        AssertEqual(0.01f, food + 2*Food, Homeworld.Food.FlatBonus, "two habitats, twice the food");
        AssertEqual(0.01f, credits + 2*Credits, Homeworld.Money.IncomeFromBuildings, "twice the credits");
        AssertEqual(0.01f, research + 2*Research * researchMod, Homeworld.Res.FlatBonus, "twice the research");
    }

    [TestMethod]
    public void HabitatCreditsAreTaxedLikeABuildingsIncome()
    {
        Player.data.TaxRate = 0.5f;
        Homeworld.UpdateIncomes();
        float before = Homeworld.Money.GrossRevenue;
        AddFarm();
        float taxRate = Player.data.TaxRate * Homeworld.Money.TaxRateMultiplier;
        AssertEqual(0.01f, before + Credits * taxRate * Player.ExoticCreditsBonus, Homeworld.Money.GrossRevenue,
                    "at a 50% tax the habitat's credits add half their value to the colony's revenue");
    }

    [TestMethod]
    public void HabitatsOfAnotherEmpireGiveNothing()
    {
        AddFarm(Enemy);
        AssertEqual(0f, Homeworld.HabitatsFoodBonus, "no food from another empire's habitat");
        AssertEqual(0f, Homeworld.HabitatsCreditsBonus, "no credits");
        AssertEqual(0f, Homeworld.HabitatsResearchBonus, "no research");
    }

    [TestMethod]
    public void TheBonusesAreGoneWhenTheHabitatIsDestroyed()
    {
        Ship farm = AddFarm();
        AssertEqual(Food, Homeworld.HabitatsFoodBonus, "setup: the habitat gives food");
        farm.QueueTotalRemoval();
        Homeworld.UpdateIncomes();
        AssertEqual(0f, Homeworld.HabitatsFoodBonus, "no food once destroyed");
        AssertEqual(0f, Homeworld.HabitatsCreditsBonus, "no credits");
        AssertEqual(0f, Homeworld.HabitatsResearchBonus, "no research");
    }

    [TestMethod]
    public void TheRuleShowsOnlyForContentHabitatModules()
    {
        static ShipModule Module(string uid, string bonus)
        {
            string xml = $"<ShipModule><UID>{uid}</UID><XSize>1</XSize><YSize>1</YSize>{bonus}</ShipModule>";
            var template = (ShipModule_XMLTemplate)new XmlSerializer(typeof(ShipModule_XMLTemplate)).Deserialize(new StringReader(xml));
            return ShipModule.CreateTemplate(null, template);
        }

        Assert.IsTrue(Ship_Game.Universe.UniverseParams.IsContentHabitatModule(Module("Mod Habitat Module", "<MaxPopIncrease>500</MaxPopIncrease>")),
                      "a mod's habitat module shows the rule's box");
        Assert.IsFalse(Ship_Game.Universe.UniverseParams.IsContentHabitatModule(ResourceManager.GetModuleTemplate("TEST_HabitatModule")),
                       "a test-only one doesn't, so the box never shows for the unit tests' modules alone");
        Assert.IsFalse(Ship_Game.Universe.UniverseParams.IsContentHabitatModule(Module("Mod Armor Module", "")),
                       "nor does a module with no habitat bonus");
    }

    [TestMethod]
    public void HabitatTooltipsOpenTheirCodexEntries()
    {
        Ship_Game.Codex.CodexHooks.Reload();
        AssertEqual("overview_rule_options", Ship_Game.Codex.CodexHooks.Find(GameText.OrbitalHabitatsExtensionTip), "the rule, like the other rules");
        foreach (GameText tip in new[] { GameText.HabitatPopulationTip, GameText.HabitatFoodTip, GameText.HabitatCreditsTip,
                                         GameText.HabitatResearchTip })
            AssertEqual("expansion_orbital_habitats", Ship_Game.Codex.CodexHooks.Find(tip), $"{tip} opens the Orbital Habitats entry");
    }

    [TestMethod]
    public void TheBonusesAreGoneWhenTheHabitatIsScrapped()
    {
        Ship farm = AddFarm();
        AssertEqual(Food, Homeworld.HabitatsFoodBonus, "setup: the habitat gives food");
        farm.StartDismantling(3);
        AssertEqual(0f, Homeworld.HabitatsFoodBonus, "no food from the moment its scrap starts");
        AssertEqual(0f, Homeworld.HabitatsResearchBonus, "no research");
    }

    [TestMethod]
    public void TheBonusesComeBackWhenAScrapIsCalledOff()
    {
        Ship farm = AddFarm();
        farm.StartDismantling(3);
        AssertEqual(0f, Homeworld.HabitatsFoodBonus, "setup: being scrapped, it gives nothing");
        farm.StopDismantling();
        AssertEqual(Food, Homeworld.HabitatsFoodBonus, "the scrap called off, it gives food again");
        AssertEqual(Research, Homeworld.HabitatsResearchBonus, "and research");
    }

    [TestMethod]
    public void TheBonusesAreNotRecountedEveryTurn()
    {
        AddFarm();
        GlobalStats.Defaults.MaxHabitatFoodPerPlanet = 1;
        Homeworld.UpdateIncomes();
        AssertEqual(Food, Homeworld.HabitatsFoodBonus, "the turn update reads the stored bonus, it does not recount it");
        AddFarm();
        AssertEqual(1f, Homeworld.HabitatsFoodBonus, "recounted when an orbital is added");
    }

    [TestMethod]
    public void TheBonusesAreRecountedWhenAGameLoads()
    {
        AddFarm();
        SpawnShip("TEST_Habitat", Player, Homeworld.Position + new Vector2(2500, 0)).TetherToPlanet(Homeworld);
        UState.StarDate = 1001f;
        SavedGame save = Universe.Save("UnitTest.HabitatBonuses", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Assert.IsNotNull(loaded, "setup: the save loads");

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        Assert.IsTrue(loaded.UState.P.OrbitalHabitats, "the rule option is saved with the game");
        AssertEqual(1000f, planet.HabitatsPopBonus, "population counted again after the load");
        AssertEqual(Food, planet.HabitatsFoodBonus, "food counted again");
        AssertEqual(Credits, planet.HabitatsCreditsBonus, "credits counted again");
        AssertEqual(Research, planet.HabitatsResearchBonus, "research counted again");
    }

    [TestCleanup]
    public override void Cleanup()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        (g.MaxHabitatPopPerPlanet, g.MaxHabitatFoodPerPlanet, g.MaxHabitatCreditsPerPlanet, g.MaxHabitatResearchPerPlanet) = FoundCaps;
        base.Cleanup();
    }

    [TestMethod]
    public void TheCapsAreOffByDefault()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        AssertEqual(0f, g.MaxHabitatPopPerPlanet, "no population cap");
        AssertEqual(0f, g.MaxHabitatFoodPerPlanet, "no food cap");
        AssertEqual(0f, g.MaxHabitatCreditsPerPlanet, "no credits cap");
        AssertEqual(0f, g.MaxHabitatResearchPerPlanet, "no research cap");
    }

    [TestMethod]
    public void EachBonusStopsAtItsCap()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        g.MaxHabitatPopPerPlanet      = 1500; // two TEST_Habitats would add 2000
        g.MaxHabitatFoodPerPlanet     = 7;    // two farms would add 10
        g.MaxHabitatCreditsPerPlanet  = 6;    // 8
        g.MaxHabitatResearchPerPlanet = 4;    // 6
        AddFarm();
        AssertEqual(Food, Homeworld.HabitatsFoodBonus, "under the cap the full bonus counts");
        AddFarm();
        AssertEqual(7f, Homeworld.HabitatsFoodBonus, "food stops at its cap");
        AssertEqual(6f, Homeworld.HabitatsCreditsBonus, "credits stop at their cap");
        AssertEqual(4f, Homeworld.HabitatsResearchBonus, "research stops at its cap");

        float maxPop = Homeworld.MaxPopulation;
        SpawnShip("TEST_Habitat", Player, Homeworld.Position + new Vector2(2500, 0)).TetherToPlanet(Homeworld);
        SpawnShip("TEST_Habitat", Player, Homeworld.Position + new Vector2(-2500, 0)).TetherToPlanet(Homeworld);
        AssertEqual(1500f, Homeworld.HabitatsPopBonus, "population stops at its cap");
        AssertEqual(0.01f, maxPop + 1500, Homeworld.MaxPopulation, "the max population rises by the cap only");
    }

    [TestMethod]
    public void WithTheRuleOffHabitatsGiveNothing()
    {
        UState.P.OrbitalHabitats = false;
        float maxPop = Homeworld.MaxPopulation;
        AddFarm();
        SpawnShip("TEST_Habitat", Player, Homeworld.Position + new Vector2(2500, 0)).TetherToPlanet(Homeworld);
        Homeworld.UpdateIncomes();
        AssertEqual(0f, Homeworld.HabitatsPopBonus, "no population");
        AssertEqual(0.01f, maxPop, Homeworld.MaxPopulation, "the max population is unchanged");
        AssertEqual(0f, Homeworld.HabitatsFoodBonus, "no food");
        AssertEqual(0f, Homeworld.HabitatsCreditsBonus, "no credits");
        AssertEqual(0f, Homeworld.HabitatsResearchBonus, "no research");
    }

    [TestMethod]
    public void WithTheRuleOffHabitatsCanNotBeBuilt()
    {
        Assert.IsTrue(Farm.CanBeAddedToBuildableShips(Player), "setup: with the rule on a habitat can be built");
        Assert.IsFalse(Homeworld.IsOutOfOrbitalsLimit(Farm), "setup: and queued at the planet");

        UState.P.OrbitalHabitats = false;
        Assert.IsFalse(Farm.CanBeAddedToBuildableShips(Player), "with the rule off no habitat design is buildable");
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Farm), "nor can one be queued");
        Assert.IsTrue(ModuleSelectScrollList.IsTurnedOff(ResourceManager.GetModuleTemplate("TEST_HabitatFarmModule"), UState.P),
                      "the ship designer hides habitat modules");
        Assert.IsTrue(ModuleSelectScrollList.IsTurnedOff(ResourceManager.GetModuleTemplate("TEST_HabitatModule"), UState.P),
                      "population ones too");
        Assert.IsTrue(ShipDesignLoadScreen.IsTurnedOff(Farm, UState.P), "and Load Design doesn't list habitat designs");
        Assert.IsFalse(ShipDesignLoadScreen.IsTurnedOff(ResourceManager.Ships.GetDesign("Platform Base mk1-a"), UState.P),
                       "while a platform with no habitat module is still listed");

        UState.P.OrbitalHabitats = true;
        Assert.IsFalse(ShipDesignLoadScreen.IsTurnedOff(Farm, UState.P), "with the rule on Load Design lists habitat designs");
        Assert.IsFalse(ModuleSelectScrollList.IsTurnedOff(ResourceManager.GetModuleTemplate("TEST_HabitatModule"), UState.P),
                       "and the ship designer lists habitat modules");
    }

    [TestMethod]
    public void TheDesignerShowsHabitatModulesWithTheRuleOn()
    {
        Assert.IsFalse(ModuleSelectScrollList.IsTurnedOff(ResourceManager.GetModuleTemplate("TEST_HabitatFarmModule"), UState.P),
                       "with the rule on habitat modules are listed");
    }
}
