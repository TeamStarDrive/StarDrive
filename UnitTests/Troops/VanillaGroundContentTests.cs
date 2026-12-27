using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.GameScreens.Armory;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using Color = Microsoft.Xna.Framework.Color;

namespace UnitTests.Troops;

/// <summary>
/// The vanilla ground content: every troop type has a premade design whose weapons exist, so none is left out; every
/// combat building has its ground weapon slots and names the Basic Cannon, which no technology unlocks, as its default
/// (3516); Colonization gives every empire the Basic Rifle, which every race's premade infantry design carries, there
/// being no race rifles (3190), and Armor the Autocannon (3507), so a new empire's buildings fire the Basic Cannon, unless it is militaristic
/// and starts with Energy Cannons, whose Heavy Laser is stronger; the
/// Building weapons screen shows the Basic Cannon in every slot until then (3519). Every body costs something, and so does every ground
/// weapon a technology unlocks but the Basic Rifle, which may be free (3504); the creatures' natural weapons are free. The
/// Spider Tank is the Opteris' ground vehicle, which Armor unlocks for them only, with 3 equipment slots, and the Ancient
/// Assault Drone has 3 weapon slots, each with a Remnant Pulse Cannon (3322, 3325, 3328, 3502, 3515). The Terrans have
/// their own vehicles: the Federation Gunship, airborne, which Fighter Theory unlocks for them only, and the Federation
/// Battle Tank, which Armor unlocks for them only, with the Spider Tank's numbers, each with its own frames, wrecks and
/// icon (3323, 3325, 3331); every race's airborne vehicle has the same numbers (3501), and so have the
/// Cordrazine, the Draylok, the Kulrathi, the Pollops, the Ralyeh and the Vulfen, each an airborne vehicle at Fighter
/// Theory and a ground one at Armor: the Cordrazine War Orb and the Owlwok Stomper, the Draylok Crescent Skimmer and
/// the Draylok Skitter, the Kulrathi Kite Gunship and the Kulrathi Battle Sledge, the Pollop Sky Skrode and the Pollop
/// Root Crawler, the Ralyeh Jellyship and the Ralyeh Shrine Crawler, and the Vulfar Howler and the Vulfar War Wagon;
/// the Opteris add the Opteris Beetle Gunship to their Spider Tank. Rebels rise as their race's soldier, not its
/// vehicles (3337). Every ground weapon and piece names the description the research screen gives for it (3873). Every
/// body's UnitHP, which its file names (3901), every piece's shield, recharge and healing, and every combat building's
/// GroundHP, is its file's times the HP scale (3905).
/// </summary>
[TestClass]
public class VanillaGroundContentTests : StarDriveTest
{
    const string Autocannon = "Autocannon";
    const string BasicCannon = "Basic Cannon";

    static readonly string[] VanillaTroops =
    {
        "Ancient Assault Drone", "Antlion", "Cordrazine War Orb", "Draylok Crescent Skimmer", "Draylok Infiltrator",
        "Draylok Skitter", "Federation Battle Tank", "Federation Gunship", "Kulrathi Battle Sledge", "Kulrathi Kite Gunship",
        "Kulrathi Swordsbear", "Opteris Beetle Gunship", "Opteris Warrior", "Owlwok Infantry", "Owlwok Stomper",
        "Pollop Root Crawler", "Pollop Skroderiders", "Pollop Sky Skrode", "Ralyeh Cleric", "Ralyeh Jellyship",
        "Ralyeh Shrine Crawler", "Skeleton", "Space Marine", "Spider Tank", "Vulfar Grunt", "Vulfar Howler",
        "Vulfar War Wagon", "Wyvern",
    };

    static readonly Map<string, int> BuildingSlots = new()
    {
        { "Outpost", 1 }, { "Military Outpost", 2 }, { "Bunker", 2 }, { "Gun Emplacement", 3 },
        { "Heavy Autocannon", 3 }, { "Planet Fortification", 4 }, { "Capital City", 4 }, { "MegaCity", 2 },
        { "Cloud Peak", 3 }, { "System Defence Torpedo", 1 }, { "Ion Cannon", 1 }, { "CorvetteLaunchPad", 1 },
        { "FrigateLaunchPad", 1 }, { "The Underhive", 1 }, { "The Underhive Assassins", 2 },
        { "The Underhive Smugglers", 1 }, { "Colony Shield", 1 }, { "Planetary Shield", 1 },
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
                if (unlock.Name != BasicRifle)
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
    public void SquadsAreTeamsOfFourSoldiersOrCreaturesOrOneVehicle()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (string troopType in VanillaTroops)
        {
            Troop troop = ResourceManager.CreateTroop(troopType, Player);
            int soldiers = troopType switch
            {
                "Spider Tank" or "Ancient Assault Drone" or "Federation Gunship" or "Federation Battle Tank"
                    or "Cordrazine War Orb" or "Owlwok Stomper" or "Draylok Crescent Skimmer" or "Draylok Skitter"
                    or "Kulrathi Kite Gunship" or "Kulrathi Battle Sledge" or "Opteris Beetle Gunship" or "Pollop Sky Skrode"
                    or "Pollop Root Crawler" or "Ralyeh Jellyship" or "Ralyeh Shrine Crawler" or "Vulfar Howler"
                    or "Vulfar War Wagon" => 3,
                "Skeleton" => 20,
                "Antlion" => 16,
                "Wyvern" => 12,
                _ => 12,
            };
            AssertEqual(soldiers, troop.Units.Count, $"{troopType}: soldiers");
        }
        Troop wyvern = ResourceManager.GetTroopTemplate("Wyvern");
        AssertEqual(3, wyvern.Figures, "twelve Wyverns are three teams of four (3472)");
        AssertEqual(wyvern.SquadSize, wyvern.Figures * wyvern.TeamSize, "both full");

        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank), "setup: the Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        int tankTeams = tank.TeamCount, marineTeams = marine.TeamCount;
        try
        {
            tank.TeamCount = 0;
            marine.TeamCount = 0;
            AssertEqual(3, tank.SquadSize, "a vehicle whose XML gives no TeamCount has three teams of one (3471)");
            AssertEqual(12, marine.SquadSize, "and infantry three teams of four");
        }
        finally
        {
            tank.TeamCount = tankTeams;
            marine.TeamCount = marineTeams;
        }
    }

    [TestMethod]
    public void TheSpiderTankIsTheOpterisVehicleWithThreeEquipmentSlotsAndTheDroneHasThreeWeaponSlots()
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
        AssertEqual(3, tank.GearSlotCount, "and three equipment slots, its armor in one of them (3325)");
        Troop drone = ResourceManager.GetTroopTemplate("Ancient Assault Drone");
        AssertEqual(3, drone.WeaponSlotCount, "the Ancient Assault Drone has three weapon slots (3328, 3502)");
        TroopDesign premade = ResourceManager.PremadeTroopDesign("Ancient Assault Drone");
        for (int s = 0; s < 3; ++s)
            Assert.AreEqual("Remnant Pulse Cannon", premade.WeaponAt(0, s), $"its premade design fills slot {s + 1} with a Remnant Pulse Cannon (3515)");
        AssertEqual(2, drone.GearSlotCount, "and the default two equipment slots");
    }

    void ARaceVehicle(string name, string race, string tech, string copied, string weapon, string frames, bool airborne)
    {
        Assert.AreEqual(race, Player.data.Traits.ShipType, $"setup: a {race} empire");
        Assert.AreNotEqual(race, Enemy.data.Traits.ShipType, "setup: and one of another race");
        Assert.IsFalse(Player.WeCanBuildTroop(name), $"setup: no {name} before its technology");
        Player.UnlockTech(tech, TechUnlockType.Normal);
        Enemy.UnlockTech(tech, TechUnlockType.Normal);
        Assert.IsTrue(Player.WeCanBuildTroop(name), $"{tech} unlocks the {name} for its race (3323)");
        Assert.IsFalse(Enemy.WeCanBuildTroop(name), $"and the {name} for no other race");

        Troop body = ResourceManager.GetTroopTemplate(name);
        Troop model = ResourceManager.GetTroopTemplate(copied);
        Assert.IsTrue(body.IsVehicle, $"{name}: a vehicle");
        Assert.AreEqual(airborne, body.IsAirborne, $"{name}: airborne or not");
        AssertEqual(model.WeaponSlotCount, body.WeaponSlotCount, $"{name}: the {copied}'s weapon slots (3325, 3328)");
        AssertEqual(model.GearSlotCount, body.GearSlotCount, $"{name}: and gear slots");
        AssertEqual(0.001f, model.UnitHP, body.UnitHP, $"{name}: the {copied}'s HP (3325, 3501)");
        AssertEqual(model.UnitArmor, body.UnitArmor, $"{name}: its armor");
        AssertEqual(model.UnitSpeed, body.UnitSpeed, $"{name}: its speed");
        AssertEqual(0.01f, ResourceManager.TroopBodyCost(copied), ResourceManager.TroopBodyCost(name), $"{name}: and its body's price");
        Assert.IsTrue(ResourceManager.PremadeTroopDesign(name).Carries(weapon), $"{name}: its premade design carries the {weapon}");

        Troop squad = ResourceManager.CreateTroop(name, Player);
        for (int i = 0; i < 4; ++i)
            Assert.AreEqual($"{frames}{i + 1:00}", squad.UnitFrame(UState, (i + 0.5f) / 4f).Name, $"{name}: its four idle frames");
        SDGraphics.SubTexture first = squad.UnitFrame(UState, 0.125f);
        for (int i = 0; i < 4; ++i)
        {
            SDGraphics.SubTexture large = ResourceManager.TextureOrNull(body.LargeFramePath((i + 0.5f) / 4f));
            Assert.IsTrue(large != null && large.Width == 2 * first.Width && large.Height == 2 * first.Height,
                          $"{name}: its four large frames for the Armory, twice its frames' size (3351)");
        }
        Assert.IsNotNull(ResourceManager.TextureOrNull("TroopIcons/" + body.Icon + "_icon"), $"{name}: its icon");
        AssertEqual(2, body.UnitBodyPictures.Count(p => ResourceManager.TextureOrNull(p) != null), $"{name}: its two wrecks");
    }

    [TestMethod]
    public void TheFederationGunshipIsTheTerransAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Human");
        ARaceVehicle("Federation Gunship", "Terran", "FighterTheory", "Vulfar Howler", "Multibarrel Cannon", "gunship_idle", airborne: true);
        Vector2[] jets = ResourceManager.GetTroopTemplate("Federation Gunship").JetPoints;
        Assert.IsTrue(jets.Length == 2 && jets[0] == new Vector2(50f, 87f) && jets[1] == new Vector2(70f, 89f),
                      "its jets start under its two thrust pods");
    }

    [TestMethod]
    public void TheFederationBattleTankIsTheTerransGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Human");
        ARaceVehicle("Federation Battle Tank", "Terran", "Armor", "Spider Tank", "Autocannon", "battletank_idle", airborne: false);
    }

    [TestMethod]
    public void TheCordrazineWarOrbIsTheCordrazinesAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Cordrazine", "Human");
        ARaceVehicle("Cordrazine War Orb", "Cordrazine", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "warorb_idle", airborne: true);
        Troop orb = ResourceManager.GetTroopTemplate("Cordrazine War Orb");
        Assert.IsTrue(orb.JetPoints.Length == 1 && orb.JetPoints[0] == new Vector2(63f, 89f), "its one jet starts under the middle of the orb");
        Assert.AreEqual(new Color(110, 240, 255), orb.JetTint, "in the cyan of its eye");
    }

    [TestMethod]
    public void TheOwlwokStomperIsTheCordrazinesGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Cordrazine", "Human");
        ARaceVehicle("Owlwok Stomper", "Cordrazine", "Armor", "Spider Tank", "Autocannon", "stomper_idle", airborne: false);
    }

    [TestMethod]
    public void TheDraylokCrescentSkimmerIsTheDrayloksAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Draylok", "Human");
        ARaceVehicle("Draylok Crescent Skimmer", "Draylok", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "skimmer_idle", airborne: true);
        Vector2[] jets = ResourceManager.GetTroopTemplate("Draylok Crescent Skimmer").JetPoints;
        Assert.IsTrue(jets.Length == 2 && jets[0] == new Vector2(42f, 84f) && jets[1] == new Vector2(62f, 89f),
                      "its jets start under the lower curve of its crescent");
    }

    [TestMethod]
    public void TheDraylokSkitterIsTheDrayloksGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Draylok", "Human");
        ARaceVehicle("Draylok Skitter", "Draylok", "Armor", "Spider Tank", "Autocannon", "skitter_idle", airborne: false);
    }

    [TestMethod]
    public void TheKulrathiKiteGunshipIsTheKulrathisAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Kulrathi", "Human");
        ARaceVehicle("Kulrathi Kite Gunship", "Kulrathi", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "kitegunship_idle", airborne: true);
        Vector2[] jets = ResourceManager.GetTroopTemplate("Kulrathi Kite Gunship").JetPoints;
        Assert.IsTrue(jets.Length == 2 && jets[0] == new Vector2(50f, 78f) && jets[1] == new Vector2(72f, 77f),
                      "its jets start under its body");
    }

    [TestMethod]
    public void TheKulrathiBattleSledgeIsTheKulrathisGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Kulrathi", "Human");
        ARaceVehicle("Kulrathi Battle Sledge", "Kulrathi", "Armor", "Spider Tank", "Autocannon", "sledge_idle", airborne: false);
    }

    [TestMethod]
    public void TheOpterisBeetleGunshipIsTheOpterisAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Opteris", "Human");
        ARaceVehicle("Opteris Beetle Gunship", "Opteris", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "beetle_idle", airborne: true);
        Vector2[] jets = ResourceManager.GetTroopTemplate("Opteris Beetle Gunship").JetPoints;
        Assert.IsTrue(jets.Length == 2 && jets[0] == new Vector2(50f, 78f) && jets[1] == new Vector2(64f, 78f),
                      "its jets start under its belly");
    }

    [TestMethod]
    public void ThePollopSkySkrodeIsThePollopsAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Pollops", "Human");
        ARaceVehicle("Pollop Sky Skrode", "Pollops", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "skyskrode_idle", airborne: true);
        Troop skrode = ResourceManager.GetTroopTemplate("Pollop Sky Skrode");
        Assert.IsTrue(skrode.JetPoints.Length == 2 && skrode.JetPoints[0] == new Vector2(40f, 89f) && skrode.JetPoints[1] == new Vector2(62f, 89f),
                      "its jets start under its hull");
        Assert.AreEqual(new Color(190, 255, 100), skrode.JetTint, "in the lime of its seed bulb");
    }

    [TestMethod]
    public void ThePollopRootCrawlerIsThePollopsGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Pollops", "Human");
        ARaceVehicle("Pollop Root Crawler", "Pollops", "Armor", "Spider Tank", "Autocannon", "rootcrawler_idle", airborne: false);
    }

    [TestMethod]
    public void TheRalyehJellyshipIsTheRalyehsAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Ralyeh", "Human");
        ARaceVehicle("Ralyeh Jellyship", "Ralyeh", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "jellyship_idle", airborne: true);
        Troop jellyship = ResourceManager.GetTroopTemplate("Ralyeh Jellyship");
        Assert.IsTrue(jellyship.JetPoints.Length == 1 && jellyship.JetPoints[0] == new Vector2(80f, 57f), "its one jet starts under its bell");
        Assert.AreEqual(new Color(110, 240, 255), jellyship.JetTint, "in the cyan of its core");
    }

    [TestMethod]
    public void TheRalyehShrineCrawlerIsTheRalyehsGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Ralyeh", "Human");
        ARaceVehicle("Ralyeh Shrine Crawler", "Ralyeh", "Armor", "Spider Tank", "Autocannon", "shrinecrawler_idle", airborne: false);
    }

    [TestMethod]
    public void TheVulfarHowlerIsTheVulfensAirborneVehicleAtFighterTheory()
    {
        CreateUniverseAndPlayerEmpire("Vulfen", "Human");
        ARaceVehicle("Vulfar Howler", "Vulfen", "FighterTheory", "Federation Gunship", "Multibarrel Cannon", "howler_idle", airborne: true);
        Vector2[] jets = ResourceManager.GetTroopTemplate("Vulfar Howler").JetPoints;
        Assert.IsTrue(jets.Length == 2 && jets[0] == new Vector2(38f, 82f) && jets[1] == new Vector2(66f, 84f),
                      "its jets start under its jet pods");
    }

    [TestMethod]
    public void TheVulfarWarWagonIsTheVulfensGroundVehicleAtArmor()
    {
        CreateUniverseAndPlayerEmpire("Vulfen", "Human");
        ARaceVehicle("Vulfar War Wagon", "Vulfen", "Armor", "Spider Tank", "Autocannon", "warwagon_idle", airborne: false);
    }

    [TestMethod]
    public void RebelsRiseAsTheirRacesSoldierAndNotItsVehicles()
    {
        CreateUniverseAndPlayerEmpire("Cordrazine", "Human");
        foreach (string tech in new[] { "Armor", "FighterTheory" })
        {
            Player.UnlockTech(tech, TechUnlockType.Normal);
            Enemy.UnlockTech(tech, TechUnlockType.Normal);
        }
        Assert.IsTrue(Player.WeCanBuildTroop("Cordrazine War Orb") && Enemy.WeCanBuildTroop("Federation Battle Tank"),
                      "setup: both races have vehicles whose names come before their soldiers'");
        Assert.AreEqual("Owlwok Infantry", Player.RebelTroopType(), "the Cordrazine's rebels are Owlwoks (3337)");
        Assert.AreEqual("Space Marine", Enemy.RebelTroopType(), "and the Terrans' Space Marines");

        Planet colony = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        Enemy.AddRebellion(colony, 2);
        Empire rebels = UState.GetEmpireByName(Enemy.data.RebelName);
        Troop[] risen = colony.Troops.GetTroopsOf(rebels).ToArray();
        Assert.IsTrue(risen.Length == 2 && risen.All(t => !t.IsVehicle), $"a rebellion lands soldiers ({risen.Length})");
        Troop deserter = UState.CreateRebelTroop(rebels);
        Assert.IsTrue(deserter != null && !deserter.IsVehicle, "and so does an empire that cannot pay its troops");
    }

    [TestMethod]
    public void EveryCombatBuildingHasItsSlotsAndTheBasicCannonAsItsDefault()
    {
        foreach ((string name, int slots) in BuildingSlots)
        {
            Building b = ResourceManager.GetBuildingTemplate(name);
            Assert.IsNotNull(b, $"setup: {name} exists");
            AssertEqual(slots, b.GroundSlots, $"{name}: ground weapon slots");
            if (slots > 0)
                Assert.AreEqual(BasicCannon, b.DefaultGroundWeapon, $"{name}: its default ground weapon (3516)");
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

        Assert.IsTrue(Player.IsGroundWeaponUnlocked(BasicRifle), $"{race}: every race gets the Basic Rifle (3190)");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Autocannon), $"{race}: but not the Autocannon, which Armor brings (3507)");
        Assert.IsTrue(ResourceManager.Tech("Armor").GroundWeaponsUnlocked.Any(u => u.Name == Autocannon && u.Type == "ALL"),
                      "for every race");

        Assert.AreEqual(strongest, Player.AutomaticBuildingWeapon(0)?.UID, $"{race}: the weapon Balanced automatic gives a building at the start");
        Building bunker = ResourceManager.CreateBuilding(homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(BasicCannon), $"{race}: nor the Basic Cannon, which no technology unlocks (3516)");
        Assert.AreEqual(strongest ?? BasicCannon, bunker.GroundWeapon(0, Player).UID,
                        $"{race}: so the empire's buildings fire it, or with none their default Basic Cannon");
    }

    [TestMethod]
    public void AtTheStartAnEmpireHasTheBasicRifleAndItsBuildingsFireTheirDefaultBasicCannon()
    {
        AssertStartingGroundWeapons("Draylok", null);
    }

    [TestMethod]
    public void TheBuildingWeaponsScreenShowsTheBasicCannonUntilTheEmpireHasAWeaponItsBuildingsCanTake()
    {
        CreateUniverseAndPlayerEmpire("Draylok");
        Assert.IsNull(Player.AutomaticBuildingWeapon(0), "setup: no weapon a building can take at the start");
        bool paused = UState.Paused;
        var armory = new ArmoryScreen(Universe, null);
        BuildingWeaponsScreen screen = null;
        try
        {
            armory.LoadContent();
            armory.ShowPage(ArmoryPage.BuildingWeapons);
            screen = (BuildingWeaponsScreen)armory.PageScreenForTesting;
            for (int slot = 0; slot < screen.SlotCountForTesting; ++slot)
                Assert.AreEqual(BasicCannon, screen.SlotWeaponForTesting(slot)?.UID, $"slot {slot + 1} shows the Basic Cannon the buildings fire (3519)");
            foreach (BuildingWeaponItem item in screen.ListedForTesting)
                Assert.AreEqual(BasicCannon, item.ShownWeapon?.UID, $"and so does {item.Setting} in the list");

            Player.UnlockEmpireGroundWeapon(Autocannon);
            for (int slot = 0; slot < screen.SlotCountForTesting; ++slot)
                Assert.AreEqual(Autocannon, screen.SlotWeaponForTesting(slot)?.UID, $"slot {slot + 1}: the Autocannon once the empire has it");
        }
        finally
        {
            if (screen != null)
            {
                Universe.ScreenManager.RemoveScreen(screen);
                screen.Dispose();
            }
            armory.Dispose();
            UState.Paused = paused;
        }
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

    [TestMethod]
    public void EveryGroundWeaponAndPieceHasADescriptionForTheResearchScreen()
    {
        foreach (IWeaponTemplate weapon in ResourceManager.GroundWeapons.Where(w => !w.UID.StartsWith("TEST_")))
            Assert.IsTrue(WeaponTemplate.GroundDescription(weapon).NotEmpty(), $"{weapon.UID} names a description that exists (3873)");
        foreach (GroundGear piece in ResourceManager.AllGroundGear.Where(g => !g.UID.StartsWith("TEST_")))
            Assert.IsTrue(piece.Description.NotEmpty(), $"{piece.UID} names a description that exists");
    }

    static float FileNumber(string text, string field)
    {
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(text, $"<{field}>([^<]*)</{field}>");
        return m.Success ? float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0f;
    }

    [TestMethod]
    public void EveryBodysHPEveryPiecesShieldsAndHealingAndEveryCombatBuildingsHPAreItsFilesTimesTheHPScale()
    {
        string bodies = System.IO.Path.Combine(FileSystemExtensions.AppRoot, "Content", "Troops");
        foreach (string name in VanillaTroops)
        {
            float bodyHP = FileNumber(System.IO.File.ReadAllText(System.IO.Path.Combine(bodies, name + ".xml")), "UnitHP");
            Assert.IsTrue(bodyHP > 0f, $"{name}'s file names its UnitHP (3901)");
            AssertEqual(0.001f, bodyHP * Troop.HPScale, ResourceManager.GetTroopTemplate(name).UnitHP, $"{name}'s UnitHP");
        }

        int shields = 0, kits = 0;
        foreach (GroundGear piece in ResourceManager.AllGroundGear.Where(g => g.DebugSourceFile != null))
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(FileSystemExtensions.AppRoot, piece.DebugSourceFile));
            AssertEqual(0.001f, FileNumber(text, "ShieldPowerMax") * Troop.HPScale, piece.ShieldPowerMax, $"{piece.UID}'s shield (3902)");
            AssertEqual(0.001f, FileNumber(text, "ShieldRechargeRate") * Troop.HPScale, piece.ShieldRechargeRate, $"{piece.UID}'s recharge");
            AssertEqual(0.001f, FileNumber(text, "ShieldRechargeCombatRate") * Troop.HPScale, piece.ShieldRechargeCombatRate,
                        $"{piece.UID}'s recharge in a fight");
            AssertEqual(0.001f, FileNumber(text, "HealPerSecond") * Troop.HPScale, piece.HealPerSecond, $"{piece.UID}'s healing (3903)");
            shields += piece.ShieldPowerMax > 0f ? 1 : 0;
            kits += piece.HealPerSecond > 0f ? 1 : 0;
        }
        Assert.IsTrue(shields > 0 && kits > 0, "setup: pieces with shields and pieces that heal");

        string buildings = System.IO.Path.Combine(FileSystemExtensions.AppRoot, "Content", "Buildings");
        foreach (string name in BuildingSlots.Keys)
        {
            Assert.IsTrue(ResourceManager.GetBuilding(name, out Building b), $"setup: {name}");
            string[] files = System.IO.Directory.GetFiles(buildings, name + ".xml", System.IO.SearchOption.AllDirectories);
            AssertEqual(1, files.Length, $"setup: {name}'s file");
            float fileHP = FileNumber(System.IO.File.ReadAllText(files[0]), "GroundHP");
            AssertEqual(0.001f, (fileHP > 0f ? fileHP : new Building().GroundHP) * Troop.HPScale, b.GroundHP, $"{name}'s GroundHP (3901)");
        }
    }
}
