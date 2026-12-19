using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// The vanilla ground content: every troop type has a premade design whose weapons exist, so none is left out; every
/// combat building has its ground weapon slots and names the Autocannon as its default; Colonization gives every empire
/// the Autocannon and the Basic Rifle, which every race's premade infantry design carries, there being no race rifles
/// (3190), so a new empire's buildings fire the Autocannon, unless it is militaristic
/// and starts with Energy Cannons, whose Heavy Laser is stronger. Every body costs something, and so does every ground
/// weapon a technology unlocks; only the creatures' natural weapons are free. The Spider Tank is the Opteris' ground
/// vehicle, which Armor unlocks for them only, with 2 gear slots, and the Ancient Assault Drone has 2 weapon slots (3322,
/// 3325, 3328).
/// </summary>
[TestClass]
public class VanillaGroundContentTests : StarDriveTest
{
    const string Autocannon = "Autocannon";

    static readonly string[] VanillaTroops =
    {
        "Ancient Assault Drone", "Antlion", "Draylok Infiltrator", "Kulrathi Swordsbear", "Opteris Warrior",
        "Owlwok Infantry", "Pollop Skroderiders", "Ralyeh Cleric", "Skeleton", "Space Marine", "Spider Tank",
        "Vulfar Grunt", "Wyvern",
    };

    static readonly Map<string, int> BuildingSlots = new()
    {
        { "Outpost", 1 }, { "Military Outpost", 2 }, { "Bunker", 1 }, { "Gun Emplacement", 3 },
        { "Heavy Autocannon", 3 }, { "Planet Fortification", 3 }, { "Capital City", 3 }, { "MegaCity", 2 },
        { "Cloud Peak", 3 }, { "System Defence Torpedo", 3 }, { "Ion Cannon", 1 }, { "CorvetteLaunchPad", 1 },
        { "FrigateLaunchPad", 1 }, { "The Underhive", 2 }, { "The Underhive Assassins", 3 },
        { "The Underhive Smugglers", 1 }, { "Colony Shield", 0 }, { "Planetary Shield", 0 },
    };

    const string BasicRifle = "Basic Rifle";

    static readonly string[] RaceSoldiers =
    {
        "Space Marine", "Draylok Infiltrator", "Kulrathi Swordsbear", "Opteris Warrior", "Owlwok Infantry",
        "Pollop Skroderiders", "Ralyeh Cleric", "Vulfar Grunt",
    };

    static readonly string[] RaceRiflesRemoved =
    {
        "Terran Rifle", "Draylok Rifle", "Kulrathi Rifle", "Opteris Rifle", "Owlwok Rifle", "Pollop Rifle", "Ralyeh Rifle",
        "Vulfar Rifle",
    };

    [TestMethod]
    public void EveryBodyAndEveryUnlockableGroundWeaponHasACost()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (string troopType in VanillaTroops)
            Assert.IsTrue(ResourceManager.TroopBodyCost(troopType) > 0f, $"{troopType}: its body costs something");

        int weapons = 0;
        foreach (Technology tech in ResourceManager.TechsList)
        {
            foreach (Technology.UnlockedGroundWeapon unlock in tech.GroundWeaponsUnlocked)
            {
                Assert.IsTrue(ResourceManager.GetGroundWeapon(unlock.Name, out IWeaponTemplate w), $"{tech.UID}: {unlock.Name} exists");
                Assert.IsTrue(w.GroundCost > 0f, $"{unlock.Name}, unlocked by {tech.UID}, has a cost");
                ++weapons;
            }
        }
        Assert.IsTrue(weapons >= 15, $"setup: the technologies unlock the ground weapons ({weapons})");
        foreach (string natural in new[] { "Antlion Mandibles", "Skeleton Claws", "Wyvern Talons" })
            AssertEqual(0f, ResourceManager.GetGroundWeaponOrNull(natural).GroundCost, $"{natural}: a creature's own weapon is free");
    }

    [TestMethod]
    public void EveryVanillaTroopTypeHasAPremadeDesignWithExistingGroundWeapons()
    {
        CreateUniverseAndPlayerEmpire();
        AssertEqual(VanillaTroops.Length, ResourceManager.TroopTypes.Count, "no troop type is left out");
        foreach (string troopType in VanillaTroops)
        {
            TroopDesign design = ResourceManager.PremadeTroopDesign(troopType);
            Assert.IsNotNull(design, $"{troopType}: its premade design");
            foreach (string weapon in design.Weapons)
            {
                Assert.IsTrue(ResourceManager.GetGroundWeapon(weapon, out IWeaponTemplate w), $"{troopType}: {weapon} exists");
                Assert.IsTrue(w.Tag_Ground && w.HitChance > 0f, $"{troopType}: {weapon} can hit");
            }

            Troop troop = ResourceManager.CreateTroop(troopType, Player);
            for (int i = 0; i < troop.Units.Count; ++i)
                Assert.IsNotNull(troop.UnitWeapon(troop.Units[i]), $"{troopType}: unit {i} is armed");
        }
    }

    [TestMethod]
    public void InfantrySquadsHaveTwelveSoldiersTanksAndDronesThreeAndTheLargerCreaturesEight()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (string troopType in VanillaTroops)
        {
            Troop troop = ResourceManager.CreateTroop(troopType, Player);
            int soldiers = troopType switch
            {
                "Spider Tank" or "Ancient Assault Drone" => 3,
                "Antlion" or "Wyvern" => 8,
                _ => 12,
            };
            AssertEqual(soldiers, troop.Units.Count, $"{troopType}: soldiers");
            AssertEqual(soldiers == 12 ? 10 : 3, troop.FireUnits, $"{troopType}: the units its numbers were made for");
        }
        Troop wyvern = ResourceManager.GetTroopTemplate("Wyvern");
        AssertEqual(2, wyvern.Figures, "eight Wyverns are two teams");
        AssertEqual(wyvern.SquadSize, wyvern.Figures * wyvern.TeamSize, "both full");

        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank), "setup: the Spider Tank");
        int xmlSoldiers = tank.Soldiers, xmlUnits = tank.UnitCount;
        try
        {
            tank.Soldiers = 0;
            tank.UnitCount = 0;
            AssertEqual(3, tank.SquadSize, "a vehicle whose XML gives no soldier count has three");
            AssertEqual(3, tank.FireUnits, "and its numbers are for three units");
        }
        finally
        {
            tank.Soldiers = xmlSoldiers;
            tank.UnitCount = xmlUnits;
        }
    }

    [TestMethod]
    public void TheSpiderTankIsTheOpterisVehicleWithTwoGearSlotsAndTheDroneHasTwoWeaponSlots()
    {
        CreateUniverseAndPlayerEmpire("Opteris");
        Assert.AreEqual("Opteris", Player.data.Traits.ShipType, "setup: an Opteris empire");
        Assert.AreNotEqual("Opteris", Enemy.data.Traits.ShipType, "setup: and one of another race");
        Player.UnlockTech("Armor", TechUnlockType.Normal);
        Enemy.UnlockTech("Armor", TechUnlockType.Normal);
        Assert.IsTrue(Player.WeCanBuildTroop("Spider Tank"), "Armor unlocks the Spider Tank for the Opteris (3322)");
        Assert.IsFalse(Enemy.WeCanBuildTroop("Spider Tank"), "and for no other race");

        Troop tank = ResourceManager.GetTroopTemplate("Spider Tank");
        AssertEqual(1, tank.WeaponSlotCount, "the Spider Tank has one weapon slot");
        AssertEqual(2, tank.GearSlotCount, "and two gear slots (3325)");
        Troop drone = ResourceManager.GetTroopTemplate("Ancient Assault Drone");
        AssertEqual(2, drone.WeaponSlotCount, "the Ancient Assault Drone has two weapon slots (3328)");
        AssertEqual(1, drone.GearSlotCount, "and one gear slot");
    }

    [TestMethod]
    public void EveryCombatBuildingHasItsSlotsAndTheAutocannonAsItsDefault()
    {
        foreach ((string name, int slots) in BuildingSlots)
        {
            Building b = ResourceManager.GetBuildingTemplate(name);
            Assert.IsNotNull(b, $"setup: {name} exists");
            AssertEqual(slots, b.GroundSlots, $"{name}: ground weapon slots");
            if (slots > 0)
                Assert.AreEqual(Autocannon, b.DefaultGroundWeapon, $"{name}: its default ground weapon");
        }

        foreach (Building b in ResourceManager.BuildingsDict.Values)
        {
            if (b.GroundSlots > 0)
                Assert.IsTrue(BuildingSlots.ContainsKey(b.Name), $"{b.Name} has ground weapon slots the sheet does not list");
        }
    }

    void AssertStartingGroundWeapons(string archetype, string strongest)
    {
        CreateUniverseAndPlayerEmpire(archetype);
        Planet homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        string race = Player.data.Traits.ShipType;

        Assert.IsTrue(Player.IsGroundWeaponUnlocked(Autocannon), $"{race}: every race gets the Autocannon");
        Assert.IsTrue(Player.IsGroundWeaponUnlocked(BasicRifle), $"{race}: and the Basic Rifle (3190)");

        Assert.AreEqual(strongest, Player.StrongestGroundWeapon().UID, $"{race}: the strongest at the start");
        Building bunker = ResourceManager.CreateBuilding(homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        Assert.AreEqual(strongest, bunker.GroundWeapon(0, Player).UID, $"{race}: so the empire's buildings fire it");
    }

    [TestMethod]
    public void AtTheStartAnEmpireHasTheAutocannonAndTheBasicRifle()
    {
        AssertStartingGroundWeapons("Draylok", Autocannon);
    }

    [TestMethod]
    public void EveryRacesSoldiersCarryTheBasicRifleAndThereAreNoRaceRifles()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (string body in RaceSoldiers)
        {
            TroopDesign premade = ResourceManager.PremadeTroopDesign(body);
            Assert.IsTrue(premade != null && premade.WeaponOf(0) == BasicRifle && premade.Weapons.Length == 1,
                          $"{body}'s premade design: every team with the Basic Rifle (3190)");
        }
        foreach (string rifle in RaceRiflesRemoved)
            Assert.IsNull(ResourceManager.GetGroundWeaponOrNull(rifle), $"{rifle} is gone");
        Technology colonization = ResourceManager.TechsList.First(t => t.UID == "Colonization");
        Assert.IsTrue(colonization.GroundWeaponsUnlocked.Any(u => u.Name == BasicRifle && u.Type == "ALL"), "Colonization unlocks it for every race");
    }

    [TestMethod]
    public void AMilitaristicRaceStartsWithEnergyCannonsSoItsBuildingsFireTheHeavyLaser()
    {
        AssertStartingGroundWeapons("Human", "Heavy Laser");
        Assert.IsTrue(Player.data.Traits.Militaristic > 0, "setup: the Terrans are militaristic");
    }
}
