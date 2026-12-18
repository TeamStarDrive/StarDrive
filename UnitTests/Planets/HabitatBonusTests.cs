using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Planets;

/// <summary>
/// Orbital habitats can also give the planet they orbit food, credits and research per turn,
/// from module fields named like the building ones: PlusFlatFoodAmount, Income, PlusFlatResearchAmount.
/// They are counted like MaxPopIncrease: the biggest module's, only for the planet owner's habitats.
/// The tests use their own TEST_HabitatFarmModule (+5 food, +4 credits, +3 research) and TEST_HabitatFarm design.
/// </summary>
[TestClass]
public class HabitatBonusTests : StarDriveTest
{
    const float Food = 5, Credits = 4, Research = 3; // TEST_HabitatFarmModule
    readonly Planet Homeworld;
    readonly IShipDesign Farm;

    public HabitatBonusTests()
    {
        LoadStarterShips("TEST_HabitatFarm");
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Farm = ResourceManager.Ships.GetDesign("TEST_HabitatFarm");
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
}
