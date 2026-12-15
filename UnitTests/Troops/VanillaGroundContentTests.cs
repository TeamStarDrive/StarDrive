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
/// the Autocannon and its own race's rifle, so a new empire's buildings fire the Autocannon, unless it is militaristic
/// and starts with Energy Cannons, whose Heavy Laser is stronger. Every body costs something, and so does every ground
/// weapon a technology unlocks; only the creatures' natural weapons are free.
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

    static readonly Map<string, string> RaceRifles = new()
    {
        { "Terran", "Terran Rifle" }, { "Draylok", "Draylok Rifle" }, { "Kulrathi", "Kulrathi Rifle" },
        { "Opteris", "Opteris Rifle" }, { "Pollops", "Pollop Rifle" }, { "Ralyeh", "Ralyeh Rifle" },
        { "Cordrazine", "Owlwok Rifle" }, { "Vulfen", "Vulfar Rifle" },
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
        Assert.IsTrue(weapons >= 20, $"setup: the technologies unlock the ground weapons ({weapons})");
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
    public void InfantrySquadsHaveTwentySoldiersTanksAndDronesFourAndTheLargerCreaturesEight()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (string troopType in VanillaTroops)
        {
            Troop troop = ResourceManager.CreateTroop(troopType, Player);
            int soldiers = troopType switch
            {
                "Spider Tank" or "Ancient Assault Drone" => 4,
                "Antlion" or "Wyvern" => 8,
                _ => 20,
            };
            AssertEqual(soldiers, troop.Units.Count, $"{troopType}: soldiers");
            AssertEqual(soldiers == 20 ? 10 : 3, troop.FireUnits, $"{troopType}: the units its numbers were made for");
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
            AssertEqual(4, tank.SquadSize, "a vehicle whose XML gives no soldier count has four");
            AssertEqual(3, tank.FireUnits, "and its numbers are for three units");
        }
        finally
        {
            tank.Soldiers = xmlSoldiers;
            tank.UnitCount = xmlUnits;
        }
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
        RaceRifles.TryGetValue(race, out string ownRifle);
        Assert.IsNotNull(ownRifle, $"setup: {race} has a race rifle");
        foreach ((string rifleRace, string rifle) in RaceRifles)
            Assert.AreEqual(rifle == ownRifle, Player.IsGroundWeaponUnlocked(rifle), $"{rifle} (for {rifleRace}) with a {race} empire");

        Assert.AreEqual(strongest, Player.StrongestGroundWeapon().UID, $"{race}: the strongest at the start");
        Building bunker = ResourceManager.CreateBuilding(homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        Assert.AreEqual(strongest, bunker.GroundWeapon(0, Player).UID, $"{race}: so the empire's buildings fire it");
    }

    [TestMethod]
    public void AtTheStartAnEmpireHasTheAutocannonAndOnlyItsOwnRacesRifle()
    {
        AssertStartingGroundWeapons("Draylok", Autocannon);
    }

    [TestMethod]
    public void AMilitaristicRaceStartsWithEnergyCannonsSoItsBuildingsFireTheHeavyLaser()
    {
        AssertStartingGroundWeapons("Human", "Heavy Laser");
        Assert.IsTrue(Player.data.Traits.Militaristic > 0, "setup: the Terrans are militaristic");
    }
}
