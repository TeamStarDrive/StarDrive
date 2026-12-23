using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Planets;

[TestClass]
public class HabitatStationTests : StarDriveTest
{
    const float Bonus = 1000; // TEST_HabitatModule MaxPopIncrease: +1 billion, same unit as Building.MaxPopIncrease
    readonly Planet Homeworld;
    readonly IShipDesign Habitat;
    readonly IShipDesign Platform;
    readonly int DefaultLimit = GlobalStats.Defaults.MaxHabitatsPerPlanet;

    public HabitatStationTests()
    {
        LoadStarterShips("TEST_Habitat", "Platform Base mk1-a", "Shipyard", "Basic Research Station", "Basic Mining Station", "Terran Constructor");
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        UState.P.OrbitalHabitats = true;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Habitat   = ResourceManager.Ships.GetDesign("TEST_Habitat");
        Platform  = ResourceManager.Ships.GetDesign("Platform Base mk1-a");
        Assert.IsTrue(Habitat.IsHabitat, "setup: a platform with a MaxPopIncrease module is a habitat");
        AssertEqual(Bonus, Habitat.HabitatMaxPopIncrease, "setup: habitat bonus");
        Assert.IsFalse(Platform.IsHabitat, "setup: a normal platform is not a habitat");
    }

    [TestCleanup]
    public override void Cleanup()
    {
        GlobalStats.Defaults.MaxHabitatsPerPlanet = DefaultLimit;
        base.Cleanup();
    }

    Ship AddHabitat(Empire owner = null)
    {
        Ship habitat = SpawnShip("TEST_Habitat", owner ?? Player, Homeworld.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(Homeworld);
        return habitat;
    }

    [TestMethod]
    public void EachHabitatAddsItsBonusToMaxPopulation()
    {
        float before = Homeworld.MaxPopulation;
        AddHabitat();
        AssertEqual(0.01f, before + Bonus, Homeworld.MaxPopulation, "one habitat adds its bonus");
        AddHabitat();
        AssertEqual(0.01f, before + 2*Bonus, Homeworld.MaxPopulation, "two habitats add twice the bonus");
    }

    [TestMethod]
    public void TheDefaultLimitIsTwo()
    {
        GlobalStats.Defaults.MaxHabitatsPerPlanet = new GamePlayGlobals().MaxHabitatsPerPlanet;
        AssertEqual(2, Planet.HabitatsLimit, "a mod that does not set MaxHabitatsPerPlanet gets 2");
        AddHabitat();
        Assert.IsFalse(Homeworld.IsOutOfOrbitalsLimit(Habitat), "one habitat, a second can be queued");
        AddHabitat();
        Assert.IsTrue(Homeworld.IsOutOfHabitatsLimit(Habitat), "two habitats, a third is blocked");
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat), "two habitats, a third can't be queued");
    }

    [TestMethod]
    public void TheLimitComesFromTheSetting()
    {
        GlobalStats.Defaults.MaxHabitatsPerPlanet = 3;
        AddHabitat();
        AddHabitat();
        Assert.IsFalse(Homeworld.IsOutOfOrbitalsLimit(Habitat), "a limit of 3 allows a third habitat");
        AddHabitat();
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat), "a limit of 3 blocks a fourth");

        GlobalStats.Defaults.MaxHabitatsPerPlanet = 0;
        AssertEqual(2, Planet.HabitatsLimit, "0 reads as the default 2, never as no limit");
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat), "so three habitats block a fourth");

        GlobalStats.Defaults.MaxHabitatsPerPlanet = 25;
        AssertEqual(10, Planet.HabitatsLimit, "a mod can set at most 10");
    }

    [TestMethod]
    public void QueuedHabitatsCountTowardsTheLimit()
    {
        AddHabitat();
        Homeworld.AddOrbital(Habitat);
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat), "one built + one queued, a third can't be queued");
    }

    [TestMethod]
    public void OnlyHabitatsCountTowardsTheLimit()
    {
        AddHabitat();
        Homeworld.AddOrbital(Platform);
        SpawnShip("Platform Base mk1-a", Player, Homeworld.Position + new Vector2(2500, 0)).TetherToPlanet(Homeworld);
        SpawnShip("Shipyard", Player, Homeworld.Position + new Vector2(-2500, 0)).TetherToPlanet(Homeworld);
        Assert.IsFalse(Homeworld.IsOutOfHabitatsLimit(Habitat), "a normal platform, queued or built, and a shipyard are not habitats");
        Assert.IsFalse(Homeworld.IsOutOfOrbitalsLimit(Habitat), "a second habitat can still be queued");
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat, extraPending: 1), "a habitat queued earlier in the same colony screen batch counts");
    }

    [TestMethod]
    public void HabitatsOfAnotherEmpireDoNotCount()
    {
        float before = Homeworld.MaxPopulation;
        AddHabitat(Enemy);
        AddHabitat(Enemy);
        AssertEqual(0.01f, before, Homeworld.MaxPopulation, "another empire's habitats add nothing");
        Assert.IsFalse(Homeworld.IsOutOfHabitatsLimit(Habitat), "another empire's habitats don't use up the owner's limit");
    }

    [TestMethod]
    public void TheBonusIsGoneWhenTheHabitatIsDestroyed()
    {
        float before = Homeworld.MaxPopulation;
        Ship habitat = AddHabitat();
        AssertEqual(0.01f, before + Bonus, Homeworld.MaxPopulation, "setup: habitat adds its bonus");
        habitat.QueueTotalRemoval();
        AssertEqual(0.01f, before, Homeworld.MaxPopulation, "a destroyed habitat no longer adds its bonus");
    }

    [TestMethod]
    public void AnInvadedPlanetRecountsItsHabitats()
    {
        Ship habitat = AddHabitat();
        AssertEqual(Bonus, Homeworld.HabitatsPopBonus, "setup: habitat adds its bonus");

        Homeworld.ChangeOwnerByInvasion(Enemy, planetLevel: 2);
        AssertEqual(Enemy, Homeworld.Owner, "setup: the planet changes hands");
        AssertEqual(0f, Homeworld.HabitatsPopBonus, "while the habitat is still the old owner's, it gives the planet nothing");
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, habitat.Loyalty, "setup: the habitat goes over with the planet");
        AssertEqual(Bonus, Homeworld.HabitatsPopBonus, "the new owner's habitat counts for the planet");
    }

    [TestMethod]
    public void AHabitatDeployedAtAPlanetItsEmpireDoesNotOwnIsRefunded()
    {
        Ship habitat = AddHabitat(Enemy);
        float money = Enemy.Money;
        Assert.IsTrue(Homeworld.IsMisplacedHabitat(habitat), "setup: an enemy habitat at the player's planet");
        Homeworld.TryRemoveExcessOrbital(habitat);
        Assert.IsFalse(habitat.Active, "it doesn't stay where it would give nothing");
        Assert.IsTrue(Enemy.Money > money, "and its cost is refunded, as for an orbital over the limit");

        Ship ours = AddHabitat();
        Homeworld.TryRemoveExcessOrbital(ours);
        Assert.IsTrue(ours.Active, "a habitat at its own empire's planet stays");
    }

    // a player constructor whose habitat build at Homeworld finished this frame, about to deploy
    void HabitatAboutToDeploy(bool listed = false)
    {
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        var goal = new Ship_Game.Commands.Goals.BuildOrbital(Homeworld, "TEST_Habitat", Player);
        if (listed)
        {
            Player.AI.AddGoal(goal);
            Assert.IsTrue(Player.AI.HasGoal(g => g == goal), "setup: the build is in the empire's goals");
        }
        Ship constructor = SpawnShip("Terran Constructor", Player, goal.BuildPosition);
        goal.FinishedShip = constructor;
        constructor.AI.OrderDeepSpaceBuild(goal, 1f, 500f);
        constructor.Construction.TryConstruct(goal.BuildPosition);
        Assert.IsTrue(constructor.Construction.ConsturctionCompleted, "setup: the constructor is about to deploy the habitat");
    }

    [TestMethod]
    public void TheLastHabitatUnderTheLimitStaysAtItsOwnPlanet()
    {
        AddHabitat();
        HabitatAboutToDeploy(listed: true); // the second of 2, its goal still counted as on the way
        float money = Player.Money;
        RunObjectsSim(1f);
        AssertEqual(2, Player.OwnedShips.Count(s => s.Active && s.Name == "TEST_Habitat"), "both habitats stay at their own planet");
        AssertEqual(money, Player.Money, "nothing is refunded");
        AssertEqual(0, Universe.NotificationManager.NumberOfNotifications, "and no notice says it could not be placed");
    }

    void AssertRefundedWithItsOwnNotice(float money)
    {
        RunObjectsSim(1f);
        Assert.IsFalse(Player.OwnedShips.Any(s => s.Active && s.Name == "TEST_Habitat"), "the habitat is not left at a planet the player doesn't own");
        Assert.IsTrue(Player.Money > money, "its cost is refunded");
        string notice = Localizer.Token(GameText.CouldNotPlaceThisHabitat);
        Assert.IsTrue(Universe.NotificationManager.GetNotificationsAtomic().Any(n => n.Message.Contains(notice)),
                      "the notice gives the real reason, not the orbital limit");
    }

    [TestMethod]
    public void AHabitatFinishedAfterItsPlanetIsLeftToNoOneIsRefundedWithItsOwnNotice()
    {
        HabitatAboutToDeploy();
        Homeworld.WipeOutColony(Enemy);
        Assert.IsNull(Homeworld.Owner, "setup: the planet is left to no one before the habitat is placed");
        AssertRefundedWithItsOwnNotice(Player.Money);
    }

    [TestMethod]
    public void AHabitatFinishedTheFrameItsPlanetIsInvadedIsRefunded()
    {
        HabitatAboutToDeploy();
        Homeworld.ChangeOwnerByInvasion(Enemy, planetLevel: 2); // before the build goal runs again to scuttle the constructor
        AssertEqual(Enemy, Homeworld.Owner, "setup: the planet changed hands");
        AssertRefundedWithItsOwnNotice(Player.Money);
    }

    [TestMethod]
    public void RebelsTakeAHabitatLikeAnyStation()
    {
        Ship habitat = AddHabitat();
        if (!Player.TryGetRebels(out _))
            CreateRebelFaction();
        Assert.IsTrue(Player.TryGetRebels(out Empire rebels), "setup: the player has rebels");

        new InfiltrationOpsRebellion(Enemy, Player, levelCost: 10).TakeOverOrbitals(Homeworld, 100f);
        RunObjectsSim(TestSimStep);
        AssertEqual(rebels, habitat.Loyalty, "the Rebellion operation takes the habitat with the other stations");
        AssertEqual(0f, Homeworld.HabitatsPopBonus, "and it stops counting for the planet");
    }

    [TestMethod]
    public void ABoardedHabitatStopsCountingUntilItIsRetaken()
    {
        Ship habitat = AddHabitat();
        Assert.IsTrue(habitat.CanBeBoardedBy(Enemy), "a habitat is boarded like any station");

        habitat.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, habitat.Loyalty, "setup: the boarders take it");
        AssertEqual(0f, Homeworld.HabitatsPopBonus, "only the planet owner's habitats count");

        habitat.LoyaltyChangeFromBoarding(Player, addNotification: false);
        RunObjectsSim(TestSimStep);
        AssertEqual(Player, habitat.Loyalty, "setup: the planet's owner boards it back");
        AssertEqual(Bonus, Homeworld.HabitatsPopBonus, "and its bonus returns");
    }

    [TestMethod]
    public void APlanetLeftToNoOneLosesItsHabitats()
    {
        Ship habitat = AddHabitat();
        Homeworld.WipeOutColony(Enemy);
        Assert.IsNull(Homeworld.Owner, "setup: the colony is gone");
        Assert.IsFalse(habitat.Active, "its habitat is destroyed with it");
        AssertEqual(0, Homeworld.HabitatsPopBonus, "no bonus is left");
        Assert.IsTrue(Homeworld.IsOutOfOrbitalsLimit(Habitat), "no habitat may be built at a planet nobody owns");
        Assert.IsFalse(Homeworld.IsOutOfOrbitalsLimit(Platform), "other platforms still may");
    }

    [TestMethod]
    public void AShipyardNeverCountsAsAHabitat()
    {
        ShipDesign shipyard = ResourceManager.Ships.GetDesign("Shipyard").GetClone("TEST Shipyard Habitat");
        DesignSlot[] slots = shipyard.GetOrLoadDesignSlots().ToArray();
        slots[0] = new DesignSlot(slots[0].Pos, "TEST_HabitatModule", slots[0].Size, 0, ModuleOrientation.Normal, null);
        shipyard.SetDesignSlots(slots, updateRole: false);

        Assert.IsTrue(shipyard.IsShipyard, "setup: shipyard");
        Assert.IsFalse(shipyard.IsHabitat, "a shipyard with a MaxPopIncrease module is still not a habitat");
        AssertEqual(0f, shipyard.HabitatMaxPopIncrease, "a shipyard adds no population");
        AddHabitat();
        AddHabitat();
        Assert.IsFalse(Homeworld.IsOutOfHabitatsLimit(shipyard), "the habitat limit never blocks a shipyard");
    }

    static ShipDesign WithHabitatModule(string designName)
    {
        ShipDesign copy = ResourceManager.Ships.GetDesign(designName).GetClone(designName + " Habitat");
        DesignSlot[] slots = copy.GetOrLoadDesignSlots().ToArray();
        int i = Array.FindIndex(slots, s => s.Size.X == 1 && s.Size.Y == 1 && ResourceManager.GetModuleTemplate(s.ModuleUID) is
                                            { ResearchPerTurn: 0f, Refining: 0f, IsCommandModule: false });
        Assert.IsTrue(i >= 0, $"setup: {designName} has an ordinary 1x1 module");
        slots[i] = new DesignSlot(slots[i].Pos, "TEST_HabitatModule", slots[i].Size, 0, ModuleOrientation.Normal, null);
        copy.SetDesignSlots(slots, updateRole: false);
        return copy;
    }

    [TestMethod]
    public void AResearchOrMiningStationNeverCountsAsAHabitat()
    {
        ShipDesign research = WithHabitatModule("Basic Research Station");
        Assert.IsTrue(research.IsResearchStation, "setup: still a research station");
        Assert.IsFalse(research.IsHabitat, "a research station with a habitat module is not a habitat");

        ShipDesign mining = WithHabitatModule("Basic Mining Station");
        Assert.IsTrue(mining.IsMiningStation, "setup: still a mining station");
        Assert.IsFalse(mining.IsHabitat, "nor is a mining station");
        AssertEqual(0f, mining.HabitatMaxPopIncrease, "it adds no population");
    }

    [TestMethod]
    public void TwoDifferentModulesAddUp()
    {
        ShipDesign mixed = ResourceManager.Ships.GetDesign("TEST_Habitat").GetClone("TEST Habitat Mixed");
        DesignSlot[] slots = mixed.GetOrLoadDesignSlots().ToArray();
        int i = Array.FindIndex(slots, s => s.ModuleUID == "PowerSolar");
        slots[i] = new DesignSlot(slots[i].Pos, "TEST_HabitatModuleSmall", slots[i].Size, 0, ModuleOrientation.Normal, null);
        mixed.SetDesignSlots(slots, updateRole: false);
        Assert.IsTrue(mixed.GetOrLoadDesignSlots().Any(s => s.ModuleUID == "TEST_HabitatModule"), "setup: the +1 billion module stays");
        AssertEqual(Bonus + 400f, mixed.HabitatMaxPopIncrease, "a +1 billion and a +0.4 billion module give +1.4 billion, as cargo or research modules add up");
    }

    [TestMethod]
    public void AModuleWithANegativeHabitatValueTakesNothingAway()
    {
        const string negative = "TEST_HabitatModuleNegative";
        var modules = (SDUtils.Map<string, ShipModule>)typeof(ResourceManager)
            .GetField("ModuleTemplates", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null);
        string xml = $"<ShipModule><UID>{negative}</UID><XSize>1</XSize><YSize>1</YSize><HealthMax>10</HealthMax>" +
                     "<MaxPopIncrease>-400</MaxPopIncrease><PlusFlatFoodAmount>-2</PlusFlatFoodAmount><Income>-2</Income>" +
                     "<PlusFlatResearchAmount>-2</PlusFlatResearchAmount></ShipModule>";
        var template = (ShipModule_XMLTemplate)new System.Xml.Serialization.XmlSerializer(typeof(ShipModule_XMLTemplate))
            .Deserialize(new System.IO.StringReader(xml));
        modules[negative] = ShipModule.CreateTemplate(null, template);
        AssertEqual(-400f, ResourceManager.GetModuleTemplate(negative).MaxPopIncrease, "setup: the negative module loads");
        try
        {
            ShipDesign mixed = ResourceManager.Ships.GetDesign("TEST_Habitat").GetClone("TEST Habitat Negative");
            DesignSlot[] slots = mixed.GetOrLoadDesignSlots().ToArray();
            int i = Array.FindIndex(slots, s => s.ModuleUID == "PowerSolar");
            slots[i] = new DesignSlot(slots[i].Pos, negative, slots[i].Size, 0, ModuleOrientation.Normal, null);
            mixed.SetDesignSlots(slots, updateRole: false);
            Assert.IsTrue(mixed.IsHabitat, "setup: still a habitat, with its +1 billion module");
            AssertEqual(Bonus, mixed.HabitatMaxPopIncrease, "a -0.4 billion module beside it takes nothing away");
            AssertEqual(0f, mixed.HabitatFood + mixed.HabitatCredits + mixed.HabitatResearch, "nor makes negative food, credits or research");
        }
        finally
        {
            modules.Remove(negative);
        }
    }

    [TestMethod]
    public void ATradedPlanetTakesItsHabitatsWithIt()
    {
        Ship habitat = AddHabitat();
        var offer = new Offer();
        offer.ColoniesOffered.Add(Homeworld.Name);
        Player.AI.AcceptOffer(offer, new Offer(), Player, Enemy, Offer.Attitude.Respectful, 1f);
        RunObjectsSim(TestSimStep);
        AssertEqual(Enemy, Homeworld.Owner, "setup: the planet is traded");
        AssertEqual(Enemy, habitat.Loyalty, "the habitat goes with it");
        AssertEqual(Bonus, Homeworld.HabitatsPopBonus, "and counts for its new owner");
    }

    [TestMethod]
    public void APlanetTakenByRebelsTakesItsHabitats()
    {
        Ship habitat = AddHabitat();
        if (!Player.TryGetRebels(out _))
            CreateRebelFaction();
        Assert.IsTrue(Player.TryGetRebels(out Empire rebels), "setup: the player has rebels");
        Homeworld.ChangeOwnerByInvasion(rebels, planetLevel: 2);
        RunObjectsSim(TestSimStep);
        AssertEqual(rebels, habitat.Loyalty, "the rebels who take the planet take its habitat");
        AssertEqual(Bonus, Homeworld.HabitatsPopBonus, "and it counts for them");
    }

    [TestMethod]
    public void AnAbsorbedEmpiresHabitatsCountForTheAbsorber()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(800_000), Enemy);
        Ship habitat = SpawnShip("TEST_Habitat", Enemy, theirs.Position + new Vector2(0, 2500));
        habitat.TetherToPlanet(theirs);
        RunObjectsSim(TestSimStep);
        Player.AbsorbEmpire(Enemy);
        RunObjectsSim(TestSimStep);
        AssertEqual(Player, theirs.Owner, "setup: their planet is ours");
        AssertEqual(Player, habitat.Loyalty, "its habitat too");
        AssertEqual(Bonus, theirs.HabitatsPopBonus, "and it counts for us");
    }

    [TestMethod]
    public void WithTheRuleOffAHabitatIsAnOrdinaryStation()
    {
        Ship habitat = AddHabitat();
        Ship enemyHabitat = AddHabitat(Enemy);
        UState.P.OrbitalHabitats = false;
        Assert.IsFalse(Homeworld.CountsAsHabitat(Habitat), "with the rule off a habitat design is an ordinary station");
        Assert.IsFalse(Homeworld.IsMisplacedHabitat(enemyHabitat), "so one at another empire's planet is never refunded as misplaced");
        Homeworld.WipeOutColony(Enemy);
        Assert.IsTrue(habitat.Active, "nor destroyed when its planet is left to no one");

        UState.P.OrbitalHabitats = true;
        Assert.IsTrue(Homeworld.CountsAsHabitat(Habitat), "with the rule on it is a habitat");
    }
}
