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
/// A troop design of version 3 gives its squad up to 3 weapons, 3 armor pieces and 3 gear pieces, each with a share in
/// steps of 5% adding up to 100, with the squad's color and its Obsolete and Default flags; it writes out and reads back
/// the same, and version 1 and 2 files become shares of the units they listed. Every mount of a unit carries its weapon.
/// The player's designs load from their own folder, where a premade design's name is reserved; saving writes the file,
/// never over a file already there, and only a design whose file reads back the same; deleting removes it, never a
/// premade one. A squad costs its body (its troop's cost less its premade design's gear) plus each unit's gear, so a
/// premade design costs what its troop costs. An empire builds a premade design whenever it has the body, and any other
/// design once every weapon is unlocked too. A squad remembers the design it was built from, in a save as well.
/// </summary>
[TestClass]
public class PlayerTroopDesignTests : StarDriveTest
{
    const string Rifle = "TEST_PDRifle";
    const string Cannon = "TEST_PDCannon";
    readonly string Folder;
    readonly Planet Homeworld;
    readonly float TerranRifleCost;

    public PlayerTroopDesignTests()
    {
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopDesigns_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, cost: 0f);
        AddWeapon(Cannon, cost: 10f);
        TerranRifleCost = ResourceManager.GetGroundWeaponOrNull("Terran Rifle").GroundCost;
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
        ResourceManager.RemoveGroundWeaponForTesting(Cannon);
        if (ResourceManager.GetGroundWeapon("Terran Rifle", out IWeaponTemplate terran))
            ((WeaponTemplate)terran).GroundCost = TerranRifleCost;
        ResourceManager.SetTroopBodyCosts();
    }

    static void AddWeapon(string uid, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundCost = cost
        });
    }

    static TroopDesign Marines(string name, string weapons)
        => TroopDesign.Parse(name, $"Version=3\nName={name}\nTroop=Space Marine\nWeapons={weapons}\n");

    static string[] Shares(LoadoutShare[] pieces) => pieces.Select(p => p.ToString()).ToArray();

    static TroopDesign Named(string name)
    {
        TroopDesign design = Marines("TEST_Named", Rifle);
        design.Name = name;
        return design;
    }

    [TestMethod]
    public void AVersion3DesignGivesItsSquadUpToThreeWeaponsArmorAndGearWithSharesColorAndFlags()
    {
        TroopDesign design = TroopDesign.Parse("Lancers", "Version=3\nName=TEST_Lancers\nTroop=Spider Tank\n"
            + "Weapons=Cannon:60, Rifle : 40\nArmor=Plate\nGear=Sensor:30,Medkit:70\nColor=60,120,235\nObsolete=true\nDefault=true\n");

        CollectionAssert.AreEqual(new[] { "Cannon:60", "Rifle:40" }, Shares(design.Weapons), "each weapon with its share, spaces trimmed");
        CollectionAssert.AreEqual(new[] { "Plate:100" }, Shares(design.Armor), "a piece without a share takes the whole squad");
        CollectionAssert.AreEqual(new[] { "Sensor:30", "Medkit:70" }, Shares(design.Gear));
        Assert.AreEqual(new Color(60, 120, 235), design.Color);
        Assert.IsTrue(design.Obsolete && design.IsDefault, "both flags");

        TroopDesign even = Marines("TEST_Even", "A, B, C");
        CollectionAssert.AreEqual(new[] { "A:35", "B:35", "C:30" }, Shares(even.Weapons), "pieces without shares split the squad in 5% steps");

        TroopDesign plain = Marines("TEST_Plain", "Rifle");
        Assert.IsNull(plain.Color, "no color: the empire's own");
        Assert.IsFalse(plain.Obsolete || plain.IsDefault, "no flags");
        AssertEqual(0, plain.Armor.Length + plain.Gear.Length, "no armor or gear");
    }

    [TestMethod]
    public void AShareRowHoldsUpToThreeDifferentItemsInStepsOf5AddingUpTo100()
    {
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:60, {Cannon}:40"), "x"), "setup: a good split");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:60, {Cannon}:30"), "x"), "shares adding up to 90");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:63, {Cannon}:37"), "x"), "shares off the 5% steps");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:100, {Cannon}:0"), "x"), "an item with no share");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:50, {Rifle}:50"), "x"), "one item twice");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("x", $"{Rifle}:25, {Cannon}:25, Terran Rifle:25, Laser Rifle:25"), "x"),
                       "four items");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(TroopDesign.Parse("x", "Version=3\nName=x\nTroop=Space Marine\n"), "x"), "no weapon");
        TroopDesign plated = Marines("x", Rifle);
        plated.Armor = new[] { new LoadoutShare("Plate", 100) };
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(plated, "x"), "armor that does not exist yet");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("TEST_Ninety", $"{Rifle}:60, {Cannon}:30")), "so it cannot be saved either");
    }

    [TestMethod]
    public void ADesignWrittenOutReadsBackTheSame()
    {
        TroopDesign design = TroopDesign.Parse("x", "Version=3\nName=TEST_Lancers\nTroop=Spider Tank\n"
            + "Weapons=Cannon:60,Rifle:40\nArmor=Plate:50,Mesh:50\nGear=Sensor\nColor=1,2,3\nObsolete=true\nDefault=true\n");
        TroopDesign back = TroopDesign.Parse("y", design.ToText());

        StringAssert.Contains(design.ToText(), "Version=3");
        Assert.AreEqual(design.Name, back.Name);
        Assert.AreEqual(design.Troop, back.Troop);
        CollectionAssert.AreEqual(Shares(design.Weapons), Shares(back.Weapons), "the weapons with their shares");
        CollectionAssert.AreEqual(Shares(design.Armor), Shares(back.Armor));
        CollectionAssert.AreEqual(Shares(design.Gear), Shares(back.Gear));
        Assert.AreEqual(design.Color, back.Color);
        Assert.IsTrue(back.Obsolete && back.IsDefault);

        TroopDesign plain = TroopDesign.Parse("z", Marines("TEST_Plain", "Rifle").ToText());
        Assert.IsTrue(plain.Color == null && !plain.Obsolete && !plain.IsDefault, "a design without them reads back without them");
    }

    [TestMethod]
    public void AVersion1Or2DesignBecomesSharesOfTheUnitsItListed()
    {
        TroopDesign old = TroopDesign.Parse("x", $"Version=1\nName=TEST_Old\nTroop=Space Marine\nWeapons=;{Rifle};;{Rifle}\n");
        CollectionAssert.AreEqual(new[] { $"{Rifle}:100" }, Shares(old.Weapons), "empty entries are left out, as version 1 did");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(old, "x"), "so the design is as valid as it was");

        TroopDesign mounts = TroopDesign.Parse("x", $"Version=2\nName=TEST_V2\nTroop=Space Marine\nWeapons={Rifle},{Cannon};{Rifle};{Cannon}\n");
        CollectionAssert.AreEqual(new[] { $"{Rifle}:65", $"{Cannon}:35" }, Shares(mounts.Weapons),
                                  "each listed unit counts by its first weapon, rounded to 5%");
    }

    [TestMethod]
    public void EveryMountOfAUnitCarriesItsWeaponSoAnotherMountAddsToThePrice()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank), "setup: the Spider Tank");
        AssertEqual(1, tank.MountsPerUnit, "a body whose XML sets no mounts has one");
        TroopDesign cannons = TroopDesign.Parse("x", $"Version=3\nName=TEST_Cannons\nTroop=Spider Tank\nWeapons={Cannon}\n");
        float one = ResourceManager.TroopDesignCost(cannons);
        int before = tank.WeaponMounts;
        try
        {
            tank.WeaponMounts = 2;
            Assert.IsTrue(ResourceManager.TryCreateTroop(cannons, Player, out Troop squad), "setup: a squad");
            Assert.IsTrue(squad.Units.All(u => u.Mounts == 2 && u.WeaponOn(1) == Cannon), "both mounts carry the cannon");
            AssertEqual(0.001f, one + tank.SquadSize * 10f, ResourceManager.TroopDesignCost(cannons), "and the second is paid for");
        }
        finally
        {
            tank.WeaponMounts = before;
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
                      && premade.Weapons[0].Item == "Terran Rifle", "a file with a premade design's name does not replace it");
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
        Assert.AreEqual(Rifle, TroopDesign.Parse(new FileInfo(file)).Weapons[0].Item, "the file holds the design");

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
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Rifles", Cannon)), "saving it again replaces it");
        Assert.AreEqual(Cannon, TroopDesign.Parse(new FileInfo(Path.Combine(Folder, "TEST_Rifles.troop"))).Weapons[0].Item, "in its own file");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("test_rifles", Rifle)), "not another design differing only in case");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Marines("space marine", Rifle)), "nor a premade design's name in another case");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("TEST_Trailing ")), "nor a name ending in a space");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named(" TEST_Leading")), "or starting with one");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("TEST_Caf\u00e9")), "nor one with letters outside plain text");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("NUL")), "nor a name Windows keeps for a device");
        Assert.IsFalse(ResourceManager.SaveTroopDesign(Named("com1.old")), "in any case, with anything after a dot");
        Assert.AreEqual(1, Directory.GetFiles(Folder).Length, "only the one file was written");
    }

    [TestMethod]
    public void ADesignIsDeletedByTheFileItCameFromWhateverThatFileIsCalled()
    {
        Directory.CreateDirectory(Folder);
        string renamed = Path.Combine(Folder, "renamed by hand.troop");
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
        string renamed = Path.Combine(Folder, "renamed by hand.troop");
        string mine = Marines("TEST_Mine", Rifle).ToText();
        File.WriteAllText(renamed, mine);
        string other = Path.Combine(Folder, "TEST_Other.troop");
        string otherMod = Marines("TEST_Other", "A Gun From Another Mod").ToText();
        File.WriteAllText(other, otherMod);
        ResourceManager.LoadPlayerTroopDesigns();
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out _) && !ResourceManager.GetTroopDesign("TEST_Other", out _),
                      "setup: one design loads from a renamed file, another is left out");

        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("renamed by hand", Cannon)), "a design named like the renamed file saves");
        Assert.AreEqual(mine, File.ReadAllText(renamed), "but not over the file of the design it came from");
        Assert.AreEqual(Cannon, TroopDesign.Parse(new FileInfo(Path.Combine(Folder, "renamed by hand (2).troop"))).Weapons[0].Item, "it takes the next free name");

        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("TEST_Other", Cannon)), "a design named like the left-out one saves");
        Assert.AreEqual(otherMod, File.ReadAllText(other), "and leaves its file, which another mod may read, as it was");

        Assert.IsTrue(ResourceManager.DeleteTroopDesign("TEST_Mine"));
        Assert.IsTrue(File.Exists(Path.Combine(Folder, "renamed by hand (2).troop")), "deleting the first design leaves the new one's file");

        File.Delete(Path.Combine(Folder, "renamed by hand (2).troop"));
        Assert.IsTrue(ResourceManager.SaveTroopDesign(Marines("renamed by hand (2)", Rifle)), "a design named like a file deleted outside the game saves");
        string third = Path.Combine(Folder, "renamed by hand (2) (2).troop");
        Assert.IsTrue(File.Exists(third), "but not into that file, which a loaded design still came from");
        Assert.IsTrue(ResourceManager.DeleteTroopDesign("renamed by hand"));
        Assert.IsTrue(File.Exists(third), "so deleting that design leaves the new one's file");
    }

    [TestMethod]
    public void ADesignWhoseFileWouldNotReadBackTheSameIsNotSaved()
    {
        AddWeapon("TEST_PD,Comma", cost: 0f);
        AddWeapon("TEST_PD\u0100", cost: 0f);
        try
        {
            TroopDesign comma = Marines("TEST_Comma", Rifle);
            comma.Weapons = new[] { new LoadoutShare("TEST_PD,Comma", 100) };
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(comma, "x"), "setup: a valid design");
            Assert.IsFalse(ResourceManager.SaveTroopDesign(comma), "a weapon with a ',' in its name would read back as two");

            TroopDesign wide = Marines("TEST_Wide", Rifle);
            wide.Weapons = new[] { new LoadoutShare("TEST_PD\u0100", 100) };
            Assert.IsFalse(ResourceManager.SaveTroopDesign(wide), "a letter the file cannot hold would read back as another");
            Assert.IsFalse(Directory.Exists(Folder) && Directory.GetFiles(Folder).Length > 0, "no file is written");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting("TEST_PD,Comma");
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
        Assert.IsTrue(ResourceManager.GetGroundWeapon("Terran Rifle", out IWeaponTemplate terran), "setup: the Terran Rifle");
        ((WeaponTemplate)terran).GroundCost = 4.5f;
        ResourceManager.SetTroopBodyCosts();

        AssertEqual(0.001f, marine.Cost - 10 * 4.5f, ResourceManager.TroopBodyCost("Space Marine"), "the body is its troop's cost less ten rifles");
        AssertEqual(0.001f, marine.Cost, ResourceManager.TroopDesignCost(ResourceManager.PremadeTroopDesign("Space Marine")),
                    "the premade design costs what the troop does");
        TroopDesign rocketeers = Marines("TEST_Rocketeers", $"Terran Rifle:90, {Cannon}:10");
        float expected = marine.Cost - 10 * 4.5f + 9 * 4.5f + 10f;
        AssertEqual(0.001f, expected, ResourceManager.TroopDesignCost(rocketeers), "nine rifles and a cannon of 10");

        Assert.IsTrue(ResourceManager.TryCreateTroop(rocketeers, Player, out Troop built), "setup: a squad of the design");
        AssertEqual(0.001f, expected, built.BaseCost, "the squad costs its design");
        AssertEqual(0.001f, ResourceManager.CreateTroop("Space Marine", Player).ActualCost(Player) * expected / marine.Cost,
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
        myTank.Weapons = new[] { new LoadoutShare("Mass Driver", 100) };
        Assert.IsFalse(Player.IsGroundWeaponAvailableForDesigns("Mass Driver"), "setup: the mass driver is locked");
        Assert.IsTrue(ResourceManager.SaveTroopDesign(myTank), "setup: a copy of the premade tank saved as the player's");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_MyTank", out TroopDesign savedTank), "setup: and found");
        Assert.IsFalse(Player.CanBuildTroopDesign(savedTank), "a saved copy needs its weapons unlocked like any other");

        TroopDesign mine = Marines("TEST_Mine", Cannon);
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Cannon), "setup: the cannon is locked");
        Assert.IsFalse(Player.CanBuildTroopDesign(mine), "not a design being made while its weapon is locked");
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.IsTrue(Player.CanBuildTroopDesign(mine), "once it is unlocked");

        TroopDesign lockedBody = TroopDesign.Parse("x", $"Version=2\nName=TEST_Tank\nTroop=TEST_NoSuchBody\nWeapons={Cannon}\n");
        Assert.IsFalse(Player.CanBuildTroopDesign(lockedBody), "never without the body");
        Assert.IsFalse(Player.CanBuildTroopDesign(new TroopDesign { Name = "TEST_NoBody" }), "nor with none");
    }

    [TestMethod]
    public void ASquadRemembersTheDesignItWasBuiltFromInASaveToo()
    {
        Player.UnlockEmpireGroundWeapon(Cannon);
        TroopDesign rocketeers = Marines("TEST_Rocketeers", $"{Rifle}:50, {Cannon}:50");
        ResourceManager.AddTroopDesignForTesting(rocketeers);
        Assert.IsTrue(ResourceManager.TryCreateTroop(rocketeers, Player, out Troop squad), "setup: a squad of the design");
        Assert.AreEqual("TEST_Rocketeers", squad.Design, "the squad knows its design");
        Assert.AreEqual("Space Marine", ResourceManager.CreateTroop("Space Marine", Player).Design, "a squad of a premade design knows it too");
        squad.WeaponMounts = 2;
        squad.Units[5].Weapon = Rifle;
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Homeworld.AddTroop(squad, tile);
        UState.StarDate = 1001f;

        var save = Universe.Save("UnitTest.PlayerTroopDesign", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Troop loadedSquad = loaded.UState.GetPlanet(Homeworld.Id).TilesList.First(t => t.X == tile.X && t.Y == tile.Y).TroopsHere.First();
        Assert.AreEqual("TEST_Rocketeers", loadedSquad.Design, "a loaded squad still knows its design");
        Assert.AreEqual(Rifle, loadedSquad.Units[5].Weapon, "and its units the weapons they had, not those a new squad of it gets");
        AssertEqual(2, loadedSquad.MountsPerUnit, "and its body's weapon mounts");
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
