using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A troop design of version 4 gives each figure of its squad, a fireteam of 4 soldiers or one vehicle, a weapon, an
/// armor piece and a gear piece, with the squad's color and its Obsolete and Default flags; a list shorter than the
/// figures repeats its last entry, and every figure needs a weapon. It writes out and reads back the same. Every mount
/// of a vehicle carries its weapon. The player's designs load from their own folder, where a premade design's name is
/// reserved; saving writes the file, never over a file already there, and only a design whose file reads back the same;
/// deleting removes it, never a premade one. A squad costs its body (its troop's cost less its premade design's gear)
/// plus each soldier's gear at his share of the units the squad weighs, so a premade design costs what its troop costs.
/// An empire builds a premade design whenever it has the body, and any other design once every weapon is unlocked too.
/// A squad remembers the design it was built from, in a save as well. A saved design records the mod it was saved in and
/// loads only where it fits, as a ship design does (3187).
/// </summary>
[TestClass]
public class PlayerTroopDesignTests : StarDriveTest
{
    const string Rifle = "TEST_PDRifle";
    const string Launcher = "TEST_PDLauncher";
    const string TankGun = "TEST_PDTankGun";
    readonly string Folder;
    readonly Planet Homeworld;
    readonly float BasicRifleCost;

    public PlayerTroopDesignTests()
    {
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopDesigns_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, cost: 0f);
        AddWeapon(Launcher, cost: 10f);
        AddWeapon(TankGun, cost: 10f, GroundMount.Vehicle);
        BasicRifleCost = ResourceManager.GetGroundWeaponOrNull("Basic Rifle").GroundCost;
    }

    [TestCleanup]
    public void RestoreContent()
    {
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        ResourceManager.RemoveGroundWeaponForTesting(Launcher);
        ResourceManager.RemoveGroundWeaponForTesting(TankGun);
        if (ResourceManager.GetGroundWeapon("Basic Rifle", out IWeaponTemplate basic))
            ((WeaponTemplate)basic).GroundCost = BasicRifleCost;
        ResourceManager.SetTroopBodyCosts();
    }

    static void AddWeapon(string uid, float cost, GroundMount mount = GroundMount.Infantry)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundCost = cost, GroundMount = mount,
        });
    }

    static TroopDesign Marines(string name, string weapons)
        => TroopDesign.Parse(name, $"Version=4\nName={name}\nTroop=Space Marine\nWeapons={weapons}\n");

    static TroopDesign Named(string name)
    {
        TroopDesign design = Marines("TEST_Named", Rifle);
        design.Name = name;
        return design;
    }

    [TestMethod]
    public void AVersion4DesignGivesEachFigureItsWeaponArmorAndGearWithColorAndFlags()
    {
        TroopDesign design = TroopDesign.Parse("Lancers", "Version=4\nName=TEST_Lancers\nTroop=Space Marine\n"
            + "Weapons=Cannon; Rifle ; -\nArmor=Plate; -\nGear=-; -; Medkit\nColors=60,120,235; Empire; -\nObsolete=true\nDefault=true\n");

        CollectionAssert.AreEqual(new[] { "Cannon", "Rifle", "" }, design.Weapons, "a weapon for each figure, spaces trimmed, - for none");
        Assert.AreEqual("Rifle", design.WeaponOf(1));
        Assert.IsNull(design.WeaponOf(2), "a figure with none");
        Assert.IsNull(design.WeaponOf(4), "and the figures after the list repeat its last entry");
        Assert.AreEqual("Plate", design.ArmorOf(0));
        Assert.IsNull(design.ArmorOf(3));
        Assert.AreEqual("Medkit", design.GearOf(2));
        Assert.AreEqual("Medkit", design.GearOf(4), "the last entry repeats");
        Assert.AreEqual(new Color(60, 120, 235), design.ColorOf(0), "the first team's color");
        Assert.AreEqual(TroopDesign.OwnersColor, design.ColorOf(1), "Empire for the second: its empire's color");
        Assert.IsNull(design.ColorOf(2), "- for the third: Original");
        Assert.IsNull(design.ColorOf(4), "and the teams after the list repeat its last entry");
        Assert.IsTrue(design.Obsolete && design.IsDefault, "both flags");

        TroopDesign plain = Marines("TEST_Plain", "Rifle");
        Assert.AreEqual("Rifle", plain.WeaponOf(4), "one weapon arms every figure");
        Assert.IsNull(plain.ColorOf(0), "no colors: Original, the art's own colors");
        Assert.IsFalse(plain.Obsolete || plain.IsDefault, "no flags");
        AssertEqual(0, plain.Armor.Length + plain.Gear.Length, "no armor or gear");
    }

    [TestMethod]
    public void EveryFigureNeedsAWeaponAndADesignListsNoMoreFiguresThanItsBodyHas()
    {
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}; {Launcher}"), "x"), "setup: two teams' weapons, the last repeating");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}; -"), "x"), "a team with no weapon");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}; {Rifle}; {Launcher}"), "x"), "three teams for a squad of three");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}; {Rifle}; {Rifle}; {Rifle}"), "x"),
                       "four teams for a squad of three, as a design saved when squads had five is left out (3321)");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(TroopDesign.Parse("x", $"Version=4\nName=x\nTroop=Spider Tank\nWeapons={TankGun}; {TankGun}; {TankGun}; {TankGun}\n"), "x"),
                       "and four vehicles' weapons for a squad of three");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(TroopDesign.Parse("x", "Version=4\nName=x\nTroop=Space Marine\n"), "x"), "no weapon");
        TroopDesign plated = Marines("x", Rifle);
        plated.Armor = new[] { "Plate" };
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(plated, "x"), "armor that does not exist yet");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("TEST_Gap", $"{Rifle}; -")), "so it cannot be saved either");
    }

    [TestMethod]
    public void ADesignWrittenOutReadsBackTheSame()
    {
        TroopDesign design = TroopDesign.Parse("x", "Version=4\nName=TEST_Lancers\nTroop=Spider Tank\n"
            + "Weapons=Cannon; Rifle; Cannon; Cannon\nArmor=Plate; -; Mesh; -\nGear=Sensor\nColors=1,2,3; -; Empire; -\nObsolete=true\nDefault=true\n");
        TroopDesign back = TroopDesign.Parse("y", design.ToText());

        StringAssert.Contains(design.ToText(), "Version=5");
        Assert.AreEqual(design.Name, back.Name);
        Assert.AreEqual(design.Troop, back.Troop);
        CollectionAssert.AreEqual(design.Weapons, back.Weapons, "each figure's weapon");
        CollectionAssert.AreEqual(design.Armor, back.Armor, "armor, empty figures included");
        CollectionAssert.AreEqual(design.Gear, back.Gear);
        CollectionAssert.AreEqual(design.Colors, back.Colors, "each team's color, Original and Empire included");
        StringAssert.Contains(design.ToText(), "Colors=1,2,3; -; Empire; -");
        Assert.IsTrue(design.SurvivesSave(), "and the read-back check agrees");
        Assert.IsTrue(back.Obsolete && back.IsDefault);

        TroopDesign plain = TroopDesign.Parse("z", Marines("TEST_Plain", "Rifle").ToText());
        Assert.IsTrue(plain.Colors.Length == 0 && !plain.Obsolete && !plain.IsDefault, "a design without them reads back without them");
        TroopDesign empire = TroopDesign.Parse("e", "Version=4\nName=TEST_Empire\nTroop=Space Marine\nWeapons=Rifle\nColors=Empire;\n");
        Assert.AreEqual(TroopDesign.OwnersColor, empire.ColorOf(3), "one color gives every team the same, a trailing ; ignored");
        TroopDesign allOriginal = Marines("TEST_Original", "Rifle");
        allOriginal.Colors = new Color?[] { null, null };
        StringAssert.DoesNotMatch(allOriginal.ToText(), new System.Text.RegularExpressions.Regex("Colors"), "every team on Original writes no line");
        TroopDesign faded = Marines("TEST_Faded", "Rifle");
        faded.Colors = new Color?[] { new Color(10, 20, 30, 128) };
        Assert.IsFalse(faded.SurvivesSave(), "a color the file cannot hold fails the read-back check");
        TroopDesign three = TroopDesign.Parse("t", $"Version=4\nName=TEST_Three\nTroop=Space Marine\nWeapons={Rifle}\nColors=Empire; Empire; Empire\n");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(three, "t"), "setup: a color for each of the three teams");
        TroopDesign tooMany = TroopDesign.Parse("t", $"Version=4\nName=TEST_Four\nTroop=Space Marine\nWeapons={Rifle}\nColors=Empire; Empire; Empire; Empire\n");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(tooMany, "t"), "four colors for a squad of three teams");
        StringAssert.DoesNotMatch(plain.ToText(), new System.Text.RegularExpressions.Regex("Colors"), "and writes no Colors line");
        AssertEqual(0, plain.Armor.Length + plain.Gear.Length, "and without armor or gear lines");
    }

    [TestMethod]
    public void EveryWeaponSlotOfAVehicleAddsItsWeaponToThePrice()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank), "setup: the Spider Tank");
        AssertEqual(1, tank.WeaponSlotCount, "a body whose XML sets no weapon slots has one");
        TroopDesign cannons = TroopDesign.Parse("x", $"Version=5\nName=TEST_Cannons\nTroop=Spider Tank\nWeapons={TankGun} + {TankGun}\n");
        int before = tank.WeaponSlots;
        try
        {
            tank.WeaponSlots = 1;
            float one = ResourceManager.TroopDesignCost(TroopDesign.Parse("x", $"Version=5\nName=TEST_Cannons\nTroop=Spider Tank\nWeapons={TankGun}\n"));
            tank.WeaponSlots = 2;
            Assert.IsTrue(ResourceManager.TryCreateTroop(cannons, Player, out Troop squad), "setup: a squad");
            Assert.IsTrue(squad.Units.All(u => u.Weapon == TankGun && u.WeaponIn(1) == TankGun), "every tank carries the cannon in both slots");
            AssertEqual(0.001f, one + tank.FireUnits * 10f, ResourceManager.TroopDesignCost(cannons),
                        "and the second is paid for, for the 3 tanks' worth the squad weighs (3219)");
        }
        finally
        {
            tank.WeaponSlots = before;
        }
    }

    [TestMethod]
    public void ThePlayersDesignsLoadFromTheirFolderWhereAPremadeDesignsNameIsReserved()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "TEST_Mine.troop"), Marines("TEST_Mine", Rifle).ToText());
        File.WriteAllText(Path.Combine(Folder, "Space Marine.troop"), Marines("Space Marine", Rifle).ToText());
        File.WriteAllText(Path.Combine(Folder, "TEST_Broken.troop"), Marines("TEST_Broken", "No Such Gun").ToText());

        ResourceManager.LoadPlayerTroopDesigns();

        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out TroopDesign mine) && mine.IsPlayerDesign, "the player's design loads as theirs");
        Assert.IsTrue(ResourceManager.GetTroopDesign("Space Marine", out TroopDesign premade) && !premade.IsPlayerDesign
                      && premade.WeaponOf(0) == "Basic Rifle", "a file with a premade design's name does not replace it");
        Assert.IsFalse(ResourceManager.GetTroopDesign("TEST_Broken", out _), "a design naming a weapon that does not exist is left out");
    }

    [TestMethod]
    public void SavingWritesTheDesignsFileAndDeletingRemovesItButNeverAPremadeDesign()
    {
        string file = Path.Combine(Folder, "TEST_Saved.troop");
        var before = ResourceManager.TroopDesigns;
        int count = before.Count;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Saved", Rifle)), "a new design saves");
        AssertEqual(count, before.Count, "into a new set of designs, so one being read on another thread does not change");
        Assert.IsTrue(File.Exists(file), "into the player's folder");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Saved", out TroopDesign saved) && saved.IsPlayerDesign, "and can be found as the player's");
        Assert.AreEqual(Rifle, TroopDesign.Parse(new FileInfo(file)).WeaponOf(0), "the file holds the design");

        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("Space Marine", Rifle)), "not over a premade design");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("TEST_Bad:Name", Rifle)), "not with a name no file can have");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("TEST_Broken", "No Such Gun")), "not a design that cannot load");

        Assert.IsFalse(ResourceManager.DeleteTroopDesign("Space Marine"), "a premade design cannot be deleted");
        Assert.IsTrue(ResourceManager.GetTroopDesign("Space Marine", out _), "and stays");
        Assert.IsTrue(ResourceManager.DeleteTroopDesign("TEST_Saved"), "the player's own can");
        Assert.IsFalse(File.Exists(file), "its file is gone");
        Assert.IsFalse(ResourceManager.GetTroopDesign("TEST_Saved", out _), "and so is the design");
    }

    [TestMethod]
    public void ADesignNameMustBePlainTextUnlikeAnyOtherDesignsWhateverItsCase()
    {
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Rifles", Rifle)), "setup: a design");
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Rifles", Launcher)), "saving it again replaces it");
        Assert.AreEqual(Launcher, TroopDesign.Parse(new FileInfo(Path.Combine(Folder, "TEST_Rifles.troop"))).WeaponOf(0), "in its own file");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("test_rifles", Rifle)), "not another design differing only in case");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("space marine", Rifle)), "nor a premade design's name in another case");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("TEST_Trailing ")), "nor a name ending in a space");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named(" TEST_Leading")), "or starting with one");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("TEST_Caf\u00e9")), "nor one with letters outside plain text");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("NUL")), "nor a name Windows keeps for a device");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("com1.old")), "in any case, with anything after a dot");
        Assert.AreEqual(1, Directory.GetFiles(Folder).Length, "only the one file was written");
    }

    static void PlayMod(string name, bool useVanillaShips)
    {
        var settings = new GamePlayGlobals { Mod = new ModInformation { Name = name, UseVanillaShips = useVanillaShips } };
        GlobalStats.ActiveMod = new ModEntry(settings);
        GlobalStats.ModName = name;
        GlobalStats.Defaults = settings;
    }

    static (bool modA, bool vanilla) LoadedDesigns()
    {
        ResourceManager.RemoveTroopDesignForTesting("TEST_FromModA");
        ResourceManager.RemoveTroopDesignForTesting("TEST_FromVanilla");
        ResourceManager.LoadPlayerTroopDesigns();
        return (ResourceManager.GetTroopDesign("TEST_FromModA", out _), ResourceManager.GetTroopDesign("TEST_FromVanilla", out _));
    }

    [TestMethod]
    public void ASavedDesignRecordsItsModAndLoadsOnlyWhereItFitsAsAShipDesignDoes()
    {
        try
        {
            PlayMod("TEST_ModA", useVanillaShips: true);
            Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_FromModA", Rifle)), "setup: a design saved in mod A");
            AssertEqual("TEST_ModA", TroopDesign.Parse(new FileInfo(Path.Combine(Folder, "TEST_FromModA.troop"))).ModName,
                        "its file records the mod (3187)");
        }
        finally
        {
            GlobalStats.SetActiveModNoSave(null);
        }
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_FromVanilla", Rifle)), "setup: one saved in vanilla");
        Assert.IsFalse(File.ReadAllText(Path.Combine(Folder, "TEST_FromVanilla.troop")).Contains("ModName"), "which names no mod");

        Assert.AreEqual((false, true), LoadedDesigns(), "vanilla loads its own, never a mod's");
        try
        {
            PlayMod("TEST_ModA", useVanillaShips: true);
            Assert.AreEqual((true, true), LoadedDesigns(), "a mod that keeps vanilla ships loads its own and vanilla's");
            PlayMod("TEST_ModA", useVanillaShips: false);
            Assert.AreEqual((true, false), LoadedDesigns(), "one that turns vanilla ships off only its own");
            PlayMod("TEST_ModB", useVanillaShips: true);
            Assert.AreEqual((false, true), LoadedDesigns(), "and another mod never loads mod A's");
        }
        finally
        {
            GlobalStats.SetActiveModNoSave(null);
        }

        TroopDesign modA = Marines("TEST_X", Rifle);
        modA.ModName = "TEST_ModA";
        Assert.AreEqual("TEST_ModA", TroopDesign.Parse("TEST_X", modA.ToText()).ModName, "a design reads back its mod");
        Assert.IsTrue(modA.SurvivesSave());
        TroopDesign copy = modA.Clone();
        copy.ModName = "";
        Assert.IsTrue(copy.SurvivesSave() && TroopDesign.Parse("TEST_X", copy.ToText()).ModName == "", "and vanilla's none");
        copy.ModName = "TEST_\u041c\u043e\u0434";
        Assert.IsFalse(copy.SurvivesSave(), "a design whose mod name its file cannot hold is not written");
        try
        {
            PlayMod("TEST_\u041c\u043e\u0434", useVanillaShips: false);
            Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_FromCyrillic", Rifle)), "but in a mod named outside Latin-1 a design saves");
            ResourceManager.RemoveTroopDesignForTesting("TEST_FromCyrillic");
            ResourceManager.LoadPlayerTroopDesigns();
            Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_FromCyrillic", out _), "and loads back in that mod");
            PlayMod("TEST_ModA", useVanillaShips: true);
            ResourceManager.RemoveTroopDesignForTesting("TEST_FromCyrillic");
            ResourceManager.LoadPlayerTroopDesigns();
            Assert.IsFalse(ResourceManager.GetTroopDesign("TEST_FromCyrillic", out _), "not in another");
        }
        finally
        {
            GlobalStats.SetActiveModNoSave(null);
        }
    }

    [TestMethod]
    public void ADesignIsDeletedByTheFileItCameFromWhateverThatFileIsCalled()
    {
        Directory.CreateDirectory(Folder);
        string renamed = Path.Combine(Folder, "TEST_renamed by hand.troop");
        File.WriteAllText(renamed, Marines("TEST_Mine", Rifle).ToText());
        ResourceManager.LoadPlayerTroopDesigns();
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out _), "setup: the design loads by its own name");

        Assert.IsTrue(ResourceManager.DeleteTroopDesign("TEST_Mine"));
        Assert.IsFalse(File.Exists(renamed), "the file it came from is deleted, so it does not come back");
    }

    [TestMethod]
    public void ANewDesignNeverWritesOverAFileAlreadyThere()
    {
        Directory.CreateDirectory(Folder);
        string renamed = Path.Combine(Folder, "TEST_renamed by hand.troop");
        string mine = Marines("TEST_Mine", Rifle).ToText();
        File.WriteAllText(renamed, mine);
        string other = Path.Combine(Folder, "TEST_Other.troop");
        string otherMod = Marines("TEST_Other", "A Gun From Another Mod").ToText();
        File.WriteAllText(other, otherMod);
        ResourceManager.LoadPlayerTroopDesigns();
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out _) && !ResourceManager.GetTroopDesign("TEST_Other", out _),
                      "setup: one design loads from a renamed file, another is left out");

        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_renamed by hand", Launcher)), "a design named like the renamed file saves");
        Assert.AreEqual(mine, File.ReadAllText(renamed), "but not over the file of the design it came from");
        Assert.AreEqual(Launcher, TroopDesign.Parse(new FileInfo(Path.Combine(Folder, "TEST_renamed by hand (2).troop"))).WeaponOf(0), "it takes the next free name");

        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Other", Launcher)), "a design named like the left-out one saves");
        Assert.AreEqual(otherMod, File.ReadAllText(other), "and leaves its file, which another mod may read, as it was");

        Assert.IsTrue(ResourceManager.DeleteTroopDesign("TEST_Mine"));
        Assert.IsTrue(File.Exists(Path.Combine(Folder, "TEST_renamed by hand (2).troop")), "deleting the first design leaves the new one's file");

        File.Delete(Path.Combine(Folder, "TEST_renamed by hand (2).troop"));
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_renamed by hand (2)", Rifle)), "a design named like a file deleted outside the game saves");
        string third = Path.Combine(Folder, "TEST_renamed by hand (2) (2).troop");
        Assert.IsTrue(File.Exists(third), "but not into that file, which a loaded design still came from");
        Assert.IsTrue(ResourceManager.DeleteTroopDesign("TEST_renamed by hand"));
        Assert.IsTrue(File.Exists(third), "so deleting that design leaves the new one's file");
    }

    [TestMethod]
    public void ADesignWhoseFileWouldNotReadBackTheSameIsNotSaved()
    {
        AddWeapon("TEST_PD;Semicolon", cost: 0f);
        AddWeapon("TEST_PD\u0100", cost: 0f);
        try
        {
            TroopDesign comma = Marines("TEST_Comma", Rifle);
            comma.Weapons = new[] { "TEST_PD;Semicolon" };
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(comma, "x"), "setup: a valid design");
            Assert.IsFalse(ResourceManager.SaveTroopDesign(comma), "a weapon with a ';' in its name would read back as two");

            TroopDesign wide = Marines("TEST_Wide", Rifle);
            wide.Weapons = new[] { "TEST_PD\u0100" };
            Assert.IsFalse(ResourceManager.SaveTroopDesign(wide), "a letter the file cannot hold would read back as another");
            Assert.IsFalse(Directory.Exists(Folder) && Directory.GetFiles(Folder).Length > 0, "no file is written");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting("TEST_PD;Semicolon");
            ResourceManager.RemoveGroundWeaponForTesting("TEST_PD\u0100");
        }
    }

    [TestMethod]
    public void ADesignThatCannotBeWrittenIsNotSavedAndNothingIsThrown()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Folder));
        File.WriteAllText(Folder, "a file where the folder should be");
        try
        {
            Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("TEST_Unwritable", Rifle)), "the save fails");
            Assert.IsFalse(ResourceManager.GetTroopDesign("TEST_Unwritable", out _), "and no design is kept");
        }
        finally
        {
            File.Delete(Folder);
        }
    }

    [TestMethod]
    public void ASquadCostsItsBodyPlusItsUnitsGearSoAPremadeDesignCostsWhatItsTroopDoes()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        Assert.IsTrue(ResourceManager.GetGroundWeapon("Basic Rifle", out IWeaponTemplate basic), "setup: the Basic Rifle");
        ((WeaponTemplate)basic).GroundCost = 4.5f;
        ResourceManager.SetTroopBodyCosts();

        const float share = 10f / 12f;
        AssertEqual(0.001f, marine.Cost - 12 * 4.5f * share, ResourceManager.TroopBodyCost("Space Marine"),
                    "the body is its troop's cost less twelve rifles at a soldier's share, 10 units over 12 soldiers");
        AssertEqual(0.001f, marine.Cost, ResourceManager.TroopDesignCost(ResourceManager.PremadeTroopDesign("Space Marine")),
                    "the premade design costs what the troop does");
        TroopDesign rocketeers = Marines("TEST_Rocketeers", $"Basic Rifle; Basic Rifle; {Launcher}");
        float expected = marine.Cost - 12 * 4.5f * share + (8 * 4.5f + 4 * 10f) * share;
        AssertEqual(0.001f, expected, ResourceManager.TroopDesignCost(rocketeers), "two teams of rifles and one of launchers of 10");

        Assert.IsTrue(ResourceManager.TryCreateTroop(rocketeers, Player, out Troop built), "setup: a squad of the design");
        AssertEqual(0.001f, expected, built.BaseCost, "the squad costs its design");
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign("Space Marine"), Player, out Troop standard),
                      "setup: a squad of the premade design");
        AssertEqual(0.001f, standard.ActualCost(Player) * expected / marine.Cost,
                    built.ActualCost(Player), "and the empire's cost modifiers apply to all of it");
    }

    [TestMethod]
    public void AnEmpireBuildsAPremadeDesignWithItsBodyAndItsOwnDesignsOnlyOnceEveryWeaponIsUnlocked()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked("Spider Tank Cannon"), "setup: the tank's cannon is locked");
        Assert.IsTrue(Player.CanBuildTroopDesign(ResourceManager.PremadeTroopDesign("Spider Tank")),
                      "a premade design needs only its body, as troops did before designs");

        TroopDesign myTank = ResourceManager.PremadeTroopDesign("Spider Tank").Clone();
        myTank.Name = "TEST_MyTank";
        myTank.Weapons = new[] { "Mass Driver" };
        Assert.IsFalse(Player.IsGroundWeaponAvailableForDesigns("Mass Driver"), "setup: the mass driver is locked");
        Assert.IsTrue(ResourceManager.SaveTroopDesign(myTank), "setup: a copy of the premade tank saved as the player's");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_MyTank", out TroopDesign savedTank), "setup: and found");
        Assert.IsFalse(Player.CanBuildTroopDesign(savedTank), "a saved copy needs its weapons unlocked like any other");

        TroopDesign mine = Marines("TEST_Mine", Launcher);
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Launcher), "setup: the launcher is locked");
        Assert.IsFalse(Player.CanBuildTroopDesign(mine), "not a design being made while its weapon is locked");
        Player.UnlockEmpireGroundWeapon(Launcher);
        Assert.IsTrue(Player.CanBuildTroopDesign(mine), "once it is unlocked");

        TroopDesign lockedBody = TroopDesign.Parse("x", $"Version=4\nName=TEST_Tank\nTroop=TEST_NoSuchBody\nWeapons={Launcher}\n");
        Assert.IsFalse(Player.CanBuildTroopDesign(lockedBody), "never without the body");
        Assert.IsFalse(Player.CanBuildTroopDesign(new TroopDesign { Name = "TEST_NoBody" }), "nor with none");
    }

    [TestMethod]
    public void ASquadRemembersTheDesignItWasBuiltFromInASaveToo()
    {
        Player.UnlockEmpireGroundWeapon(Launcher);
        TroopDesign rocketeers = Marines("TEST_Rocketeers", $"{Rifle}; {Rifle}; {Launcher}");
        ResourceManager.AddTroopDesignForTesting(rocketeers);
        Assert.IsTrue(ResourceManager.TryCreateTroop(rocketeers, Player, out Troop squad), "setup: a squad of the design");
        Assert.AreEqual("TEST_Rocketeers", squad.Design, "the squad knows its design");
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign("Space Marine"), Player, out Troop standard),
                      "setup: a squad of the premade design");
        Assert.AreEqual("Space Marine", standard.Design, "a squad of a premade design knows it too");
        squad.WeaponSlots = 2;
        squad.Units[10].Weapon = Rifle;
        Homeworld.AddTroop(squad);
        UState.StarDate = 1001f;

        var save = Universe.Save("UnitTest.PlayerTroopDesign", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Troop loadedSquad = loaded.UState.GetPlanet(Homeworld.Id).Troops.FieldTroops.First();
        Assert.AreEqual("TEST_Rocketeers", loadedSquad.Design, "a loaded squad still knows its design");
        Assert.AreEqual(Rifle, loadedSquad.Units[10].Weapon, "and its soldiers the weapons they had, not those a new squad of it gets");
        AssertEqual(2, loadedSquad.WeaponSlots, "and its body's weapon slots");
    }

    [TestMethod]
    public void ABadGearCostIsReplacedAtLoadByNone()
    {
        var bad = new WeaponTemplate { UID = "TEST_BadCost", FireDelay = 1f, GroundCost = float.NaN };
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 0f, bad.GroundCost, "not a number costs nothing");
        bad.GroundCost = -3f;
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 0f, bad.GroundCost, "nor does a negative cost");
        bad.GroundCost = 4.5f;
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 4.5f, bad.GroundCost, "a good cost stays");
    }
}
