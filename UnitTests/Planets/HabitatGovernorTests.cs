using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using Ship_Game.Universe.SolarBodies;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Planets;

[TestClass]
public class HabitatGovernorTests : StarDriveTest
{
    const string Platform = "Platform Base mk1-a";
    const string HabitatName = "TEST_Habitat";
    readonly Planet Colony;
    readonly IShipDesign Habitat;
    readonly (float, float, float, float) FoundCaps;
    readonly int FoundLimit = GlobalStats.Defaults.MaxHabitatsPerPlanet;

    public HabitatGovernorTests()
    {
        LoadStarterShips(Platform, HabitatName, "TEST_HabitatFarm", "Terran Constructor");
        CreateUniverseAndPlayerEmpire();
        UState.P.OrbitalHabitats = true;
        Player.ClearShipsWeCanBuild();
        UnlockAllTechsForShip(Player, Platform);
        Habitat = ResourceManager.Ships.GetDesign(HabitatName);
        GamePlayGlobals g = GlobalStats.Defaults;
        FoundCaps = (g.MaxHabitatPopPerPlanet, g.MaxHabitatFoodPerPlanet, g.MaxHabitatCreditsPerPlanet, g.MaxHabitatResearchPerPlanet);
        Assert.IsTrue(Habitat.IsHabitat, "setup: habitat design");

        Colony = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Colony.System.Sun = SunType.FindSun("star_yellow");
        Colony.HasSpacePort = true;
        Colony.CType = Planet.ColonyType.Core;
        Colony.GovOrbitals = true;
        Colony.ManualOrbitals = true;
        Colony.SetWantedStations(0);
        Colony.SetWantedShipyards(0);
        Colony.SetManualSpaceDefBudget(1000);
        Colony.Population = Colony.MaxPopulation;
        Colony.UpdateIncomes();
        Player.UpdateRallyPoints();
    }

    Ship AddHabitat()
    {
        Ship habitat = SpawnShip(HabitatName, Player, Colony.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Colony);
        return habitat;
    }

    bool HasGoalFor(Ship orbital) => Player.AI.HasGoal(g => g is DismantleOrbital || g.Type == GoalType.RefitOrbital || g.OldShip == orbital);

    [TestMethod]
    public void TheGovernorNeverScrapsAHabitat()
    {
        Ship habitat = AddHabitat();
        Colony.SetWantedPlatforms(0);
        Colony.DoGoverning();
        Assert.IsFalse(HasGoalFor(habitat), "the governor scrapped a habitat as a surplus platform");
        Assert.IsTrue(Colony.OrbitalStations.Contains(habitat), "the habitat is still in orbit");
    }

    [TestMethod]
    public void TheGovernorNeverRefitsOrReplacesAHabitat()
    {
        ShipDesign unarmed = ((ShipDesign)Habitat).GetClone(UnarmedHabitat);
        unarmed.SetDesignSlots(unarmed.GetOrLoadDesignSlots().Filter(s => !ResourceManager.GetModuleTemplate(s.ModuleUID).IsWeapon), updateRole: false);
        ResourceManager.AddShipTemplate(unarmed, playerDesign: false);
        Assert.IsTrue(unarmed.IsHabitat, "setup: still a habitat");
        Ship habitat = SpawnShip(UnarmedHabitat, Player, Colony.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Colony);

        Colony.SetWantedPlatforms(1); // it has its one "platform" if a habitat counted, and a much better one is buildable
        Colony.DoGoverning();
        Assert.IsFalse(HasGoalFor(habitat), "the governor refit or replaced a habitat as a defense platform");
    }

    [TestMethod]
    public void TheGovernorNeverRefitsAHabitatAnotherEmpireHasTaken()
    {
        UnarmedCopy(Habitat, UnarmedHabitat);
        Ship habitat = SpawnShip(UnarmedHabitat, Player, Colony.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Colony);
        habitat.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, habitat.Loyalty, "setup: the boarders take it");

        Colony.SetWantedPlatforms(1); // it is the weakest "platform", and a much better one is buildable
        Colony.DoGoverning();
        Assert.IsFalse(Player.AI.HasGoal(g => g.Type == GoalType.RefitOrbital), "no refit of another empire's ship");
        Assert.AreNotEqual(AIState.Refit, habitat.AI.State, "its AI is left alone");
    }

    const string UnarmedHabitat = "Unarmed Habitat Test";

    const string UnarmedPlatform = "Unarmed Platform Test";

    static IShipDesign UnarmedCopy(IShipDesign from, string name)
    {
        ShipDesign unarmed = ((ShipDesign)from).GetClone(name);
        unarmed.SetDesignSlots(unarmed.GetOrLoadDesignSlots().Filter(s => !ResourceManager.GetModuleTemplate(s.ModuleUID).IsWeapon), updateRole: false);
        ResourceManager.AddShipTemplate(unarmed, playerDesign: false);
        return ResourceManager.Ships.GetDesign(name);
    }

    [TestCleanup]
    public void RemoveUnarmedHabitatAndResetCaps()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        g.MaxHabitatsPerPlanet = FoundLimit;
        (g.MaxHabitatPopPerPlanet, g.MaxHabitatFoodPerPlanet, g.MaxHabitatCreditsPerPlanet, g.MaxHabitatResearchPerPlanet) = FoundCaps;
        try
        {
            ResourceManager.Ships.Delete(UnarmedHabitat);
        }
        finally
        {
            ResourceManager.Ships.Delete(UnarmedPlatform);
        }
    }

    void CountOrbitalUpkeep()
        => typeof(Planet).GetMethod("UpdateOrbitalsMaintenance", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Colony, null);

    [TestMethod]
    public void FinishingAHabitatDoesNotScrapADefensePlatform()
    {
        Ship platform = SpawnShip(Platform, Player, Colony.Position + new Vector2(2500, 0));
        platform.TetherToPlanet(Colony);
        Colony.SetWantedPlatforms(1);
        CountOrbitalUpkeep();
        float platformUpkeep = Colony.SpaceDefMaintenance;
        Colony.SetManualSpaceDefBudget(platformUpkeep + 0.1f);

        AddHabitat();
        CountOrbitalUpkeep();
        Assert.IsTrue(Colony.HabitatMaintenance > 0f, "setup: the habitat has upkeep");
        AssertEqual(0.001f, platformUpkeep, Colony.SpaceDefMaintenance, "the habitat's upkeep is not charged to space defense");

        Colony.DoGoverning();
        Assert.IsFalse(Player.AI.HasGoal(g => g is DismantleOrbital), "no defense platform is scrapped to pay for a habitat");
    }

    [TestMethod]
    public void ABoardedHabitatIsNoLongerChargedToTheOldOwnersCivilianBudget()
    {
        Ship habitat = AddHabitat();
        CountOrbitalUpkeep();
        Assert.IsTrue(Colony.HabitatMaintenance > 0f, "setup: the habitat's upkeep is civilian");

        habitat.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, habitat.Loyalty, "setup: the boarders take it");
        CountOrbitalUpkeep();
        AssertEqual(0f, Colony.HabitatMaintenance, "a habitat another empire boarded is charged like any captured platform");
    }

    [TestMethod]
    public void TheGovernorScrapsABoardedHabitatLikeAnyCapturedPlatform()
    {
        Ship habitat = AddHabitat();
        habitat.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, habitat.Loyalty, "setup: the boarders take it");
        Assert.IsTrue(Colony.OrbitalStations.Contains(habitat), "setup: still in this planet's orbit");

        Colony.SetWantedPlatforms(0);
        Colony.DoGoverning();
        Assert.IsFalse(habitat.Active, "a foreign habitat in the orbit is removed, as a foreign platform would be");
    }

    [TestMethod]
    public void ASecondHabitatMustFitTheCivilianBudgetAfterTheFirstsUpkeep()
    {
        ReadyToBuildHabitat();
        AddHabitat();
        CountOrbitalUpkeep();
        float habitatUpkeep = Colony.HabitatMaintenance;
        float buildingsUpkeep = Colony.Money.Maintenance - Colony.GroundDefMaintenance;
        Colony.SetManualCivBudget(buildingsUpkeep + habitatUpkeep * 1.5f); // room for one habitat, not two
        Colony.Population = Colony.MaxPopulation;

        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "the first habitat's upkeep leaves no civilian budget for a second");

        Colony.SetManualCivBudget(1000f);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with the budget for it, the second is ordered");
    }

    [TestMethod]
    public void APlayerRefitKeepsAHabitatAHabitatAndAPlatformAPlatform()
    {
        IShipDesign platformDesign = ResourceManager.Ships.GetDesign(Platform);
        Assert.AreEqual(platformDesign.Hull, Habitat.Hull, "setup: the platform and the habitat share a hull");
        Ship platform = SpawnShip(Platform, Player, Colony.Position + new Vector2(2500, 0));
        Ship habitat = AddHabitat();

        Assert.IsFalse(RefitToWindow.CanRefitTo(platform, Habitat), "a defense platform can't be refit into a habitat, past its limit");
        Assert.IsFalse(RefitToWindow.CanRefitTo(habitat, platformDesign), "nor a habitat into a defense platform");
        Assert.IsTrue(RefitToWindow.CanRefitTo(habitat, UnarmedCopy(Habitat, UnarmedHabitat)), "a habitat may be refit into another habitat");
    }

    [TestMethod]
    public void TheAIsRefitPickerNeverTurnsAPlatformIntoAHabitat()
    {
        IShipDesign weak = UnarmedCopy(ResourceManager.Ships.GetDesign(Platform), UnarmedPlatform);
        Ship platform = SpawnShip(UnarmedPlatform, Player, Colony.Position + new Vector2(2500, 0));
        Player.ClearShipsWeCanBuild();
        Player.AddBuildableShip(weak);
        Player.AddBuildableShip(Habitat);
        Assert.IsNull(ShipBuilder.PickShipToRefit(platform, Player), "a habitat is never a refit for a platform");

        Player.AddBuildableShip(ResourceManager.Ships.GetDesign(Platform));
        AssertEqual(Platform, ShipBuilder.PickShipToRefit(platform, Player)?.Name, "a stronger platform is");
    }

    [TestMethod]
    public void TheAINeverRefitsAHabitat()
    {
        IShipDesign weak = UnarmedCopy(Habitat, UnarmedHabitat);
        IShipDesign weakPlatform = UnarmedCopy(ResourceManager.Ships.GetDesign(Platform), UnarmedPlatform);
        Ship habitat = SpawnShip(UnarmedHabitat, Enemy, new Vector2(-300_000f));
        Ship platform = SpawnShip(UnarmedPlatform, Enemy, new Vector2(-300_000f, -310_000f));
        Enemy.AddBuildableShip(weak);
        Enemy.AddBuildableShip(weakPlatform);
        Enemy.AddBuildableShip(Habitat);
        Enemy.AddBuildableShip(ResourceManager.Ships.GetDesign(Platform));
        RunObjectsSim(TestSimStep);
        Assert.IsNotNull(ShipBuilder.PickShipToRefit(habitat, Enemy), "setup: a stronger habitat exists to refit into");

        // the AI's rule for which of its ships it refits on a new tech (EmpireAI.TriggerRefit -> MayRefit)
        bool MayRefit(Ship ship) => (bool)typeof(EmpireAI).GetMethod("MayRefit", BindingFlags.NonPublic | BindingFlags.Static)!
                                                            .Invoke(null, new object[] { ship })!;
        Assert.IsTrue(MayRefit(platform), "setup: the AI refits a weak platform in the same place");
        Assert.IsFalse(MayRefit(habitat), "but never one of its habitats");
    }

    [TestMethod]
    public void AHabitatBeingRefitIsNotCountedTwiceAgainstTheLimit()
    {
        Ship habitat = AddHabitat();
        Player.AI.AddGoal(new RefitOrbital(habitat, UnarmedCopy(Habitat, UnarmedHabitat), Player));
        Assert.IsFalse(Colony.IsOutOfHabitatsLimit(Habitat), "one habitat, being refit, still leaves room for a second");
        AddHabitat();
        Assert.IsTrue(Colony.IsOutOfHabitatsLimit(Habitat), "two built: the limit is reached");
    }

    [TestMethod]
    public void AHabitatIsNeverPickedAsADefensePlatform()
    {
        Player.ClearShipsWeCanBuild();
        Player.AddBuildableShip(Habitat);
        Assert.IsNull(ShipBuilder.BestShipWeCanBuild(RoleName.platform, Player), "the best platform is never a habitat");
        Assert.IsNull(ShipBuilder.PickCostEffectiveShipToBuild(RoleName.platform, Player, float.MaxValue, float.MaxValue),
                      "the cheapest good platform is never a habitat");
    }

    int HabitatsQueued => Player.AI.CountGoals(g => g is DeepSpaceBuildGoal b && b.ToBuild.IsHabitat);

    void ReadyToBuildHabitat(float popShare = 1f)
    {
        Player.AddBuildableShip(Habitat);
        Colony.SetWantedPlatforms(0);
        Colony.SetManualCivBudget(1000);
        Colony.Population = Colony.MaxPopulation * popShare;
    }

    [TestMethod]
    public void AColonyNearlyFullOrdersAHabitat()
    {
        ReadyToBuildHabitat(popShare: 0.95f);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "a colony at 95% of its max population orders a habitat");
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "one at a time");
    }

    [TestMethod]
    public void AColonyBelowNinetyPercentOrdersNone()
    {
        ReadyToBuildHabitat(popShare: 0.85f);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "a colony at 85% of its max population orders no habitat");
        Colony.Population = Colony.MaxPopulation * 0.95f;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "at 95% it does");
    }

    [TestMethod]
    public void AColonyAtTheLimitOrdersNone()
    {
        ReadyToBuildHabitat();
        AddHabitat();
        AddHabitat();
        Colony.Population = Colony.MaxPopulation;
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "a colony with the max number of habitats orders no more");
        GlobalStats.Defaults.MaxHabitatsPerPlanet = 3;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "under a higher limit, it orders one");
    }

    [TestMethod]
    public void AHabitatNeverTakesTheRoomTheGovernorWantsForDefense()
    {
        ReadyToBuildHabitat();
        Colony.SetWantedPlatforms(ShipBuilder.OrbitalsLimit);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "no habitat in the room the governor wants for defense");

        Colony.SetWantedPlatforms(0);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with the room free, it is ordered");
    }

    [TestMethod]
    public void WithExactlyOneSlotToSpareAHabitatTakesIt()
    {
        ReadyToBuildHabitat();
        Colony.SetWantedPlatforms(ShipBuilder.OrbitalsLimit - 1);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "the platforms the governor wants leave one slot, and the habitat takes it");
    }

    [TestMethod]
    public void APlayerColonyNotManagingOrbitalsKeepsNoRoomForPlatforms()
    {
        ReadyToBuildHabitat();
        Colony.GovOrbitals = false;
        Colony.SetWantedPlatforms(ShipBuilder.OrbitalsLimit);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "a governor that builds no platforms keeps no room for them");
    }

    [TestMethod]
    public void AHabitatNeverTakesTheRoomTheGovernorWantsForStations()
    {
        ReadyToBuildHabitat();
        Colony.SetWantedStations(ShipBuilder.OrbitalsLimit);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "no habitat in the room the governor wants for stations");

        Colony.SetWantedStations(0);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with the room free, it is ordered");
    }

    [TestMethod]
    public void ALimitOfZeroReadsAsTheDefaultTwo()
    {
        GlobalStats.Defaults.MaxHabitatsPerPlanet = 0; // a mod that wrote 0, once "no limit"
        ReadyToBuildHabitat();
        Colony.GovOrbitals = false; // it keeps no orbital room for defense
        Ship first = AddHabitat();
        AddHabitat();
        Colony.Population = Colony.MaxPopulation;
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "at 2 it orders no more, though its population stays near its max");

        first.QueueTotalRemoval();
        Colony.Population = Colony.MaxPopulation;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with one habitat it orders a second, so the limit is 2, not 0 or 1");
    }

    [TestMethod]
    public void FightingNearTheColonyStopsIt()
    {
        ReadyToBuildHabitat();
        typeof(Planet).GetProperty(nameof(Planet.SpaceCombatNearPlanet))!.SetValue(Colony, true);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "no habitat while there is fighting in space near the colony");
        typeof(Planet).GetProperty(nameof(Planet.SpaceCombatNearPlanet))!.SetValue(Colony, false);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "once the fighting is over, it is ordered");
    }

    [TestMethod]
    public void TooSmallACivilianBudgetStopsIt()
    {
        ReadyToBuildHabitat();
        Colony.SetManualCivBudget(0.001f);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "no habitat when the civilian budget can't cover its upkeep");
        Colony.SetManualCivBudget(1000);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with the budget for it, it is ordered");
    }

    [TestMethod]
    public void NoHabitatDesignNoHabitat()
    {
        ReadyToBuildHabitat();
        Player.RemoveBuildableShip(Habitat);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "an empire with no habitat design builds none, as in a mod without habitats");
        Player.AddBuildableShip(Habitat);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with a habitat design, it builds one");
    }

    [TestMethod]
    public void AColonyWithoutAGovernorNeverGetsOne()
    {
        ReadyToBuildHabitat();
        Colony.CType = Planet.ColonyType.Colony;
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "a colony the player runs by hand never gets a habitat automatically");
        Colony.CType = Planet.ColonyType.Core;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with a governor, it gets one");
    }

    [TestMethod]
    public void WithTheRuleOffTheGovernorIgnoresHabitats()
    {
        ReadyToBuildHabitat();
        UState.P.OrbitalHabitats = false;
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "with the Orbital Habitats rule off no colony builds a habitat");
        Assert.IsNull(ShipBuilder.PickHabitat(Player), "nor picks a habitat design");
        UState.P.OrbitalHabitats = true;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "with the rule on, it builds one");
    }

    [TestMethod]
    public void AGovernorThatDoesNotManageOrbitalsStillBuildsHabitats()
    {
        ReadyToBuildHabitat();
        Colony.GovOrbitals = false;
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "any governed colony builds habitats");
    }

    [TestMethod]
    public void ASpecializedTradeHubOrdersNone()
    {
        ReadyToBuildHabitat();
        Colony.SetSpecializedTradeHub(true);
        Colony.DoGoverning();
        AssertEqual(0, HabitatsQueued, "a specialized trade hub builds no orbitals, habitats included");
        Colony.SetSpecializedTradeHub(false);
        Colony.DoGoverning();
        AssertEqual(1, HabitatsQueued, "an ordinary colony does");
    }

    [TestMethod]
    public void AnAIColonyNearlyFullOrdersAHabitat()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(800_000), Enemy);
        theirs.HasSpacePort = true;
        theirs.CType = Planet.ColonyType.Core;
        theirs.Population = theirs.MaxPopulation;
        Enemy.AddBuildableShip(ResourceManager.Ships.GetDesign("Terran Constructor"));
        Enemy.AddBuildableShip(Habitat);
        theirs.DoGoverning();
        AssertEqual(1, Enemy.AI.CountGoals(g => g is DeepSpaceBuildGoal b && b.ToBuild.IsHabitat && b.IsBuildingOrbitalFor(theirs)),
                    "an AI colony at its max population orders a habitat");
    }

    [TestMethod]
    public void TheBestHabitatIsTheMostPopulationForItsCost()
    {
        ShipDesign unarmed = ((ShipDesign)Habitat).GetClone(UnarmedHabitat);
        unarmed.SetDesignSlots(unarmed.GetOrLoadDesignSlots().Filter(s => !ResourceManager.GetModuleTemplate(s.ModuleUID).IsWeapon), updateRole: false);
        ResourceManager.AddShipTemplate(unarmed, playerDesign: false);
        Assert.IsTrue(((IShipDesign)unarmed).GetCost(Player) < Habitat.GetCost(Player), "setup: the unarmed habitat costs less");

        Player.AddBuildableShip(Habitat);
        Player.AddBuildableShip(ResourceManager.Ships.GetDesign(UnarmedHabitat));
        AssertEqual(UnarmedHabitat, ShipBuilder.PickHabitat(Player)?.Name, "the habitat with the most population per cost");
    }

    const string FarmName = "TEST_HabitatFarm"; // +5 food, +4 credits, +3 research, no population

    [TestMethod]
    public void AHabitatsValueCountsAllFourBonuses()
    {
        IShipDesign farm = ResourceManager.Ships.GetDesign(FarmName);
        AssertEqual(0.01f, 5 + 4 * Player.data.TaxRate + 3, ShipBuilder.HabitatValue(farm, Player),
                    "food and research at face value, credits at the tax rate as they are taxed");
        AssertEqual(0.01f, ShipBuilder.HabitatValuePerBillionPop, ShipBuilder.HabitatValue(Habitat, Player),
                    "+1 billion max population");
    }

    [TestMethod]
    public void ACyberneticEmpireValuesNoFood()
    {
        IShipDesign farm = ResourceManager.Ships.GetDesign(FarmName);
        int cybernetic = Player.data.Traits.Cybernetic;
        try
        {
            Player.data.Traits.Cybernetic = 1;
            AssertEqual(0.01f, 4 * Player.data.TaxRate + 3, ShipBuilder.HabitatValue(farm, Player),
                        "a cybernetic empire doesn't eat: only the credits and the research count");
        }
        finally
        {
            Player.data.Traits.Cybernetic = cybernetic;
        }
    }

    [TestMethod]
    public void TheBestHabitatIsTheBestTotalValueForItsCost()
    {
        Player.AddBuildableShip(Habitat);
        Player.AddBuildableShip(ResourceManager.Ships.GetDesign(FarmName));
        AssertEqual(FarmName, ShipBuilder.PickHabitat(Player)?.Name, "the farm is worth more than +1 billion people for about the same cost");
    }

    [TestMethod]
    public void BonusesAtThePlanetsCapsAreWorthNothingThere()
    {
        Player.AddBuildableShip(Habitat);
        Player.AddBuildableShip(ResourceManager.Ships.GetDesign(FarmName));
        GamePlayGlobals g = GlobalStats.Defaults;
        g.MaxHabitatFoodPerPlanet = 5; g.MaxHabitatCreditsPerPlanet = 4; g.MaxHabitatResearchPerPlanet = 3;
        SpawnShip(FarmName, Player, Colony.Position + new Vector2(2500, 0)).TetherToPlanet(Colony);

        AssertEqual(HabitatName, ShipBuilder.PickHabitat(Player, Colony)?.Name, "here only population still counts");
        AssertEqual(FarmName, ShipBuilder.PickHabitat(Player)?.Name, "elsewhere the farm is still the best");

        g.MaxHabitatPopPerPlanet = 1000;
        AddHabitat();
        Assert.IsNull(ShipBuilder.PickHabitat(Player, Colony), "with every cap full no habitat is worth building here");
    }

    [TestMethod]
    public void WithTheRuleOffAHabitatsUpkeepIsSpaceDefense()
    {
        Ship habitat = AddHabitat();
        float upkeep = habitat.GetMaintCost(Player);
        CountOrbitalUpkeep();
        AssertEqual(0.001f, upkeep, Colony.HabitatMaintenance, "setup: with the rule on its upkeep is civilian");

        UState.P.OrbitalHabitats = false;
        CountOrbitalUpkeep();
        AssertEqual(0f, Colony.HabitatMaintenance, "with the rule off it is not");
        AssertEqual(0.001f, upkeep, Colony.SpaceDefMaintenance, "but space defense, like any orbital");
    }
}
