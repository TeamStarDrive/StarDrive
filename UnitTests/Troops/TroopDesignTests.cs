using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;

namespace UnitTests.Troops;

/// <summary>
/// A troop design is a plain-text file like a ship design: Version, Name, Troop (the troop type) and Weapons, one weapon
/// for every figure (a fireteam of 4 soldiers, or one vehicle) or a ';' list that fills the figures in order, the last
/// repeating. A design naming an unknown troop
/// type or weapon is skipped, and so is a file that cannot be read. A troop type's premade design is the design its
/// BasicDesign names (4105); a new troop's units get its weapons, and a troop type whose BasicDesign names no design for it
/// is left out at load.
/// </summary>
[TestClass]
public class TroopDesignTests : StarDriveTest
{
    const string Rifle = "TEST_DesignRifle";
    const string Launcher = "TEST_DesignLauncher";
    const string MarineBasic = "Space Marine Basic";
    readonly TroopDesign MarineDesign;

    public TroopDesignTests()
    {
        CreateUniverseAndPlayerEmpire();
        ResourceManager.GetTroopDesign(MarineBasic, out MarineDesign);
        ResourceManager.RemoveTroopDesignForTesting(MarineBasic);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        ResourceManager.RemoveTroopDesignForTesting(MarineBasic);
        if (MarineDesign != null)
            ResourceManager.AddTroopDesignForTesting(MarineDesign);
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        ResourceManager.RemoveGroundWeaponForTesting(Launcher);
    }

    static void AddWeapon(string uid)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 50f, FireDelay = 5f, GroundMount = GroundMount.Infantry,
        });
    }

    static string[] UnitWeapons(Troop troop) => troop.Units.Select(u => u.Weapon).ToArray();

    [TestMethod]
    public void AWeaponListFillsTheFiguresInOrderWithTheLastRepeating()
    {
        TroopDesign design = TroopDesign.Parse("test", "Version=4\nName=Marines\nTroop=Space Marine\nWeapons = Rifle ; Launcher\n");
        Assert.IsNotNull(design, "the design parses");
        Assert.AreEqual("Marines", design.Name);
        Assert.AreEqual("Space Marine", design.Troop);
        CollectionAssert.AreEqual(new[] { "Rifle", "Launcher" }, design.Weapons, "names trimmed");
        CollectionAssert.AreEqual(new[] { "Rifle", "Launcher", "Launcher", "Launcher", "Launcher" },
                                  Enumerable.Range(0, 5).Select(design.WeaponOf).ToArray(), "the figures are filled in order, the last repeating");

        TroopDesign one = TroopDesign.Parse("one", "Version=4\nName=One\nTroop=Space Marine\nWeapons=Rifle\n");
        CollectionAssert.AreEqual(new[] { "Rifle", "Rifle", "Rifle" }, Enumerable.Range(0, 3).Select(one.WeaponOf).ToArray(), "one weapon arms every figure");
    }

    [TestMethod]
    public void ADesignWithoutTheRightVersionIsRejectedAndOneWithoutANameTakesItsFileName()
    {
        Assert.IsNull(TroopDesign.Parse("noversion", "Name=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "no version");
        Assert.IsNull(TroopDesign.Parse("future", "Version=6\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "a newer version");
        Assert.IsNull(TroopDesign.Parse("shares", "Version=3\nName=Marines\nTroop=Space Marine\nWeapons=Rifle:100\n"), "versions 2 and 3, which never shipped");
        Assert.IsNull(TroopDesign.Parse("units", "Version=2\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"));
        Assert.IsNull(TroopDesign.Parse("old", "Version=1\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "version 1, a weapon for each unit before fireteams");
        Assert.IsNotNull(TroopDesign.Parse("now", "Version=5\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "this version");
        Assert.IsNotNull(TroopDesign.Parse("slotless", "Version=4\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"),
                         "and version 4, from before weapon and gear slots, with one of each (3217)");
        Assert.AreEqual("Unnamed", TroopDesign.Parse("Unnamed", "Version=4\nTroop=Space Marine\nWeapons=Rifle\n").Name);
    }

    [TestMethod]
    public void ADesignFileWithAByteOrderMarkParses()
    {
        string path = Path.Combine(Path.GetTempPath(), "TEST_Bom Marines.troop");
        File.WriteAllText(path, "Version=4\r\nTroop=Space Marine\r\n# a comment\r\nWeapons=Rifle\r\n", new UTF8Encoding(true));
        try
        {
            TroopDesign design = TroopDesign.Parse(new FileInfo(path));
            Assert.IsNotNull(design, "the version on the first line is read past the byte order mark");
            Assert.AreEqual("TEST_Bom Marines", design.Name, "the file name is its name");
            CollectionAssert.AreEqual(new[] { "Rifle" }, design.Weapons);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ADesignWhoseWeaponsAllDoNoDamageIsSkippedSoItsTroopIsLeftOut()
    {
        const string dud = "TEST_Dud";
        AddWeapon(Rifle);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = dud, Name = dud, GroundDamageSoft = 0f, GroundDamageHard = 0f, HitChance = 50f, FireDelay = 5f, GroundMount = GroundMount.Infantry,
        });
        try
        {
            Assert.IsFalse(ResourceManager.IsValidTroopDesign(
                TroopDesign.Parse("bad", $"Version=4\nName=bad\nTroop=Space Marine\nWeapons={dud}\n"), "bad"),
                "a squad whose weapons all do no damage could never win, and two of them would hold a planet forever");
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(
                TroopDesign.Parse("ok", $"Version=4\nName=ok\nTroop=Space Marine\nWeapons={Rifle};{dud}\n"), "ok"),
                "one weapon that does damage is enough");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting(dud);
        }
    }

    [TestMethod]
    public void ADesignNamingAnUnknownTroopTypeOrWeaponIsSkipped()
    {
        AddWeapon(Rifle);
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("ok", $"Version=4\nName=ok\nTroop=Space Marine\nWeapons={Rifle}\n"), "ok"), "a valid design");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", $"Version=4\nName=bad\nTroop=No Such Troop\nWeapons={Rifle}\n"), "bad"), "unknown troop type");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", "Version=4\nName=bad\nWeapons=" + Rifle + "\n"), "bad"), "no troop type");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", $"Version=4\nName=bad\nTroop=Space Marine\nWeapons={Rifle};No Such Gun\n"), "bad"), "unknown weapon");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", "Version=4\nName=bad\nTroop=Space Marine\n"), "bad"), "no weapons");
    }

    [TestMethod]
    public void ANewTroopsUnitsGetItsPremadeDesignsWeapons()
    {
        AddWeapon(Rifle);
        AddWeapon(Launcher);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse(MarineBasic, $"Version=4\nName={MarineBasic}\nTroop=Space Marine\nWeapons={Rifle};{Launcher}\n"));

        Troop marine = ResourceManager.CreateTroop("Space Marine", null);

        CollectionAssert.AreEqual(Enumerable.Repeat(Rifle, 4).Concat(Enumerable.Repeat(Launcher, 8)).ToArray(),
                                UnitWeapons(marine), "a troop made for no empire gets its premade design: the first fireteam of four the first weapon, the others the last");
        Assert.AreEqual(Launcher, marine.UnitWeapon(marine.Units[11]).UID, "a soldier's weapon resolves to its template");
    }

    [TestMethod]
    public void EachSoldierGetsHisTeamsWeaponEquipmentAndRange()
    {
        var design = new TroopDesign
        {
            Name = "Teams", Troop = "Space Marine", Weapons = new[] { Rifle, Launcher }, Gear = new[] { "Kit" },
            MoreGear = new[] { new[] { "" }, new[] { "Plate" }, new[] { "" } }, Ranges = new[] { "", TroopDesign.MaxRange, "" },
        };
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: a squad of the design");

        for (int i = 0; i < squad.Units.Count; ++i)
        {
            TroopUnit unit = squad.Units[i];
            bool second = i / 4 == 1;
            Assert.AreEqual(i < 4 ? Rifle : Launcher, unit.Weapon, $"soldier {i}'s weapon");
            Assert.AreEqual(second ? "Plate" : null, unit.MoreGear[0], $"soldier {i}'s second equipment slot");
            Assert.AreEqual("Kit", unit.Equipment, $"soldier {i}'s first, the one entry repeating");
            Assert.AreEqual(second, unit.KeepsRange, $"soldier {i} keeps his range only in the second team");
        }
    }

    [TestMethod]
    public void ATeamClosesInUnlessItsDesignKeepsItAtMaxRangeAndOnlyThatIsWritten()
    {
        AddWeapon(Rifle);
        TroopDesign design = TroopDesign.Parse("ranges", $"Version=4\nName=Ranges\nTroop=Space Marine\nWeapons={Rifle};\nRanges=Close; Max; -\n");
        Assert.IsNotNull(design, "the design parses");
        CollectionAssert.AreEqual(new[] { Rifle }, design.Weapons, "an empty entry at the end of a list is dropped");
        CollectionAssert.AreEqual(new[] { true, false, true, true, true }, Enumerable.Range(0, 5).Select(design.ClosesIn).ToArray(),
                                  "the second team keeps its range; Close and '-' close in, and the last entry repeats");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(design, "ranges"), "a valid design");

        string text = design.ToText();
        StringAssert.Contains(text, "Ranges=Close; Max; Close\n", "written in words");
        Assert.IsFalse(text.Contains("Gear="), "a list with nothing in it is left out");
        Assert.IsTrue(design.SurvivesSave(), "and read back the same");
        string[] ranges = design.Ranges;
        design.Ranges = new[] { "Far; Max" };
        Assert.IsFalse(design.SurvivesSave(), "a range that would not read back the same is caught before it is saved");
        design.Ranges = ranges;

        design.Ranges = new[] { "", "" };
        Assert.IsFalse(design.ToText().Contains("Ranges="), "a design whose teams all close in writes no Ranges");

        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("far", $"Version=4\nName=far\nTroop=Space Marine\nWeapons={Rifle}\nRanges=Far\n"), "far"), "an unknown range");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("six", $"Version=4\nName=six\nTroop=Space Marine\nWeapons={Rifle}\nRanges=Max;Max;Max;Max;Max;Max\n"), "six"),
            "more ranges than teams");
    }

    [TestMethod]
    public void ATroopTypeRatesItsSquadByThePremadeDesignsTeams()
    {
        AddWeapon(Rifle);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Launcher, Name = Launcher, GroundDamageSoft = 6f, GroundDamageHard = 6f, HitChance = 50f, FireDelay = 5f, GroundMount = GroundMount.Infantry,
        });
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse(MarineBasic, $"Version=4\nName={MarineBasic}\nTroop=Space Marine\nWeapons={Rifle}; {Rifle}; {Launcher}; {Launcher}; {Rifle}\n"));
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop template), "setup: the Space Marine loaded");
        Assert.IsNull(template.Units, "setup: the troop type has no units of its own");

        Troop marine = ResourceManager.CreateTroop("Space Marine", null);
        Assert.AreEqual(marine.GroundDamagePerSecond(null, hard: false), template.GroundDamagePerSecond(null, hard: false), 0.0001f,
                        "the troop type rates its squad as a built one, team by team");
    }

    [TestMethod]
    public void ADesignForAnotherTroopTypeIsNotItsPremadeDesign()
    {
        AddWeapon(Rifle);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse(MarineBasic, $"Version=4\nName={MarineBasic}\nTroop=Spider Tank\nWeapons={Rifle}\n"));
        Assert.IsNull(ResourceManager.PremadeTroopDesign("Space Marine"), "the design its BasicDesign names is another body's");
    }

    [TestMethod]
    public void ATroopTypesPremadeDesignIsTheOneItsBasicDesignNamesNotTheOneWithItsName()
    {
        AddWeapon(Rifle);
        AddWeapon(Launcher);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse(MarineBasic, $"Version=4\nName={MarineBasic}\nTroop=Space Marine\nWeapons={Rifle}\n"));
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse("Space Marine", $"Version=4\nName=Space Marine\nTroop=Space Marine\nWeapons={Launcher}\n"));
        try
        {
            AssertEqual(MarineBasic, ResourceManager.GetTroopTemplate("Space Marine").BasicDesign, "setup: the body names its basic design");
            AssertEqual(MarineBasic, ResourceManager.PremadeTroopDesign("Space Marine")?.Name, "the design it names (4105)");
        }
        finally
        {
            ResourceManager.RemoveTroopDesignForTesting("Space Marine");
        }
    }

    [TestMethod]
    public void ATroopTypeWithNoPremadeDesignIsLeftOut()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine loaded");
        Troop noDesign = new() { Name = "TEST_NoDesign" };
        Troop missing = new() { Name = "TEST_MissingDesign", BasicDesign = "TEST_NoSuchDesign" };
        Troop others = new() { Name = "TEST_OthersDesign", BasicDesign = MarineBasic };
        Array<Troop> troops = new() { marine, noDesign, missing, others };
        Map<string, Troop> byName = new() { { marine.Name, marine }, { noDesign.Name, noDesign }, { missing.Name, missing }, { others.Name, others } };
        AddWeapon(Rifle);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse(MarineBasic, $"Version=4\nName={MarineBasic}\nTroop=Space Marine\nWeapons={Rifle}\n"));

        ResourceManager.LeaveOutTroopsWithoutADesign(troops, byName);

        CollectionAssert.AreEqual(new[] { marine }, troops.ToArray(),
            "only the troop whose BasicDesign names a design for it stays: not one naming none, a missing one or another body's (4105)");
        Assert.IsTrue(byName.ContainsKey(marine.Name) && byName.Count == 1, "and only it can be found by name");
    }

    [TestMethod]
    public void UnlockingATroopTypeThatWasLeftOutUnlocksNothing()
    {
        int unlocked = Player.GetUnlockedTroops().Count;
        Player.UnlockEmpireTroop("TEST_LeftOutTroop");
        Assert.IsFalse(Player.WeCanBuildTroop("TEST_LeftOutTroop"), "it cannot be built");
        AssertEqual(unlocked, Player.GetUnlockedTroops().Count, "no other troop takes its place");
    }

    [TestMethod]
    public void AUnitWithNoWeaponOrAnUnknownOneFiresNothing()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        marine.Units[0].Weapon = null;
        marine.Units[1].Weapon = "No Such Gun";
        Assert.IsNull(marine.UnitWeapon(marine.Units[0]), "no weapon");
        Assert.IsNull(marine.UnitWeapon(marine.Units[1]), "a weapon that no longer exists");
    }

    [TestMethod]
    public void ADesignFileThatCannotBeReadIsSkipped()
    {
        FileInfo missing = new(Path.Combine(Path.GetTempPath(), "TEST_No Such Design.troop"));
        Assert.IsFalse(missing.Exists, "setup: the file does not exist");
        Assert.IsNull(ResourceManager.ReadTroopDesign(missing, "TEST_No Such Design.troop"));
    }
}
