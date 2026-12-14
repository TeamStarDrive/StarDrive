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
/// for every unit or a ';' list that fills the units in order, the last repeating. A design naming an unknown troop
/// type or weapon is skipped, and so is a file that cannot be read. A troop type's premade design is the design with its
/// name; a new troop's units get its weapons, and a troop type with no premade design is left out at load.
/// </summary>
[TestClass]
public class TroopDesignTests : StarDriveTest
{
    const string Rifle = "TEST_DesignRifle";
    const string Launcher = "TEST_DesignLauncher";
    readonly TroopDesign MarineDesign;

    public TroopDesignTests()
    {
        CreateUniverseAndPlayerEmpire();
        ResourceManager.GetTroopDesign("Space Marine", out MarineDesign);
        ResourceManager.RemoveTroopDesignForTesting("Space Marine");
    }

    [TestCleanup]
    public void RestoreContent()
    {
        ResourceManager.RemoveTroopDesignForTesting("Space Marine");
        if (MarineDesign != null)
            ResourceManager.AddTroopDesignForTesting(MarineDesign);
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        ResourceManager.RemoveGroundWeaponForTesting(Launcher);
    }

    static void AddWeapon(string uid)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate { UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 5f });
    }

    static string[] UnitWeapons(Troop troop) => troop.Units.Select(u => u.Weapon).ToArray();

    [TestMethod]
    public void AVersion1WeaponListBecomesSharesOfTheSquadFilledInOrder()
    {
        TroopDesign design = TroopDesign.Parse("test", "Version=1\nName=Marines\nTroop=Space Marine\nWeapons = Rifle ; Launcher\n");
        Assert.IsNotNull(design, "the design parses");
        Assert.AreEqual("Marines", design.Name);
        Assert.AreEqual("Space Marine", design.Troop);
        CollectionAssert.AreEqual(new[] { "Rifle:50", "Launcher:50" }, design.Weapons.Select(p => p.ToString()).ToArray(),
                                  "each listed unit's weapon gets its share, names trimmed");
        CollectionAssert.AreEqual(new[] { "Rifle", "Rifle", "Launcher", "Launcher" },
                                  Enumerable.Range(0, 4).Select(u => design.WeaponOfUnit(u, 4)).ToArray(), "units are filled share by share");

        TroopDesign one = TroopDesign.Parse("one", "Version=1\nName=One\nTroop=Space Marine\nWeapons=Rifle\n");
        CollectionAssert.AreEqual(new[] { "Rifle", "Rifle", "Rifle" },
                                  Enumerable.Range(0, 3).Select(u => one.WeaponOfUnit(u, 3)).ToArray(), "one weapon arms every unit");
    }

    [TestMethod]
    public void ADesignWithoutTheRightVersionIsRejectedAndOneWithoutANameTakesItsFileName()
    {
        Assert.IsNull(TroopDesign.Parse("noversion", "Name=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "no version");
        Assert.IsNull(TroopDesign.Parse("future", "Version=4\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "a newer version");
        Assert.IsNotNull(TroopDesign.Parse("now", "Version=3\nName=Marines\nTroop=Space Marine\nWeapons=Rifle\n"), "this version");
        Assert.AreEqual("Unnamed", TroopDesign.Parse("Unnamed", "Version=1\nTroop=Space Marine\nWeapons=Rifle\n").Name);
    }

    [TestMethod]
    public void ADesignFileWithAByteOrderMarkParses()
    {
        string path = Path.Combine(Path.GetTempPath(), "TEST_Bom Marines.troop");
        File.WriteAllText(path, "Version=1\r\nTroop=Space Marine\r\n# a comment\r\nWeapons=Rifle\r\n", new UTF8Encoding(true));
        try
        {
            TroopDesign design = TroopDesign.Parse(new FileInfo(path));
            Assert.IsNotNull(design, "the version on the first line is read past the byte order mark");
            Assert.AreEqual("TEST_Bom Marines", design.Name, "the file name is its name");
            CollectionAssert.AreEqual(new[] { "Rifle" }, design.Weapons.Select(p => p.Item).ToArray());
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
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate { UID = dud, Name = dud, DamageAmount = 0f, HitChance = 50f, FireDelay = 5f });
        try
        {
            Assert.IsFalse(ResourceManager.IsValidTroopDesign(
                TroopDesign.Parse("bad", $"Version=1\nName=bad\nTroop=Space Marine\nWeapons={dud}\n"), "bad"),
                "a squad whose weapons all do no damage could never win, and two of them would hold a tile forever");
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(
                TroopDesign.Parse("ok", $"Version=1\nName=ok\nTroop=Space Marine\nWeapons={Rifle};{dud}\n"), "ok"),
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
            TroopDesign.Parse("ok", $"Version=1\nName=ok\nTroop=Space Marine\nWeapons={Rifle}\n"), "ok"), "a valid design");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", $"Version=1\nName=bad\nTroop=No Such Troop\nWeapons={Rifle}\n"), "bad"), "unknown troop type");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", "Version=1\nName=bad\nWeapons=" + Rifle + "\n"), "bad"), "no troop type");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", $"Version=1\nName=bad\nTroop=Space Marine\nWeapons={Rifle};No Such Gun\n"), "bad"), "unknown weapon");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("bad", "Version=1\nName=bad\nTroop=Space Marine\n"), "bad"), "no weapons");
    }

    [TestMethod]
    public void ANewTroopsUnitsGetItsPremadeDesignsWeapons()
    {
        AddWeapon(Rifle);
        AddWeapon(Launcher);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse("Space Marine", $"Version=1\nName=Space Marine\nTroop=Space Marine\nWeapons={Rifle};{Launcher}\n"));

        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);

        CollectionAssert.AreEqual(new[] { Rifle, Rifle, Rifle, Rifle, Rifle, Launcher, Launcher, Launcher, Launcher, Launcher },
                                UnitWeapons(marine), "the listed units become even shares of the squad");
        Assert.AreEqual(Launcher, marine.UnitWeapon(marine.Units[9]).UID, "a unit's weapon resolves to its template");
    }

    [TestMethod]
    public void ATroopTypeRatesItsSquadByThePremadeDesignsShares()
    {
        AddWeapon(Rifle);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate { UID = Launcher, Name = Launcher, DamageAmount = 6f, HitChance = 50f, FireDelay = 5f });
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse("Space Marine", $"Version=3\nName=Space Marine\nTroop=Space Marine\nWeapons={Rifle}:50, {Launcher}:50\n"));
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop template), "setup: the Space Marine loaded");
        Assert.IsNull(template.Units, "setup: the troop type has no units of its own");

        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.AreEqual(marine.GroundDamagePerSecond(null), template.GroundDamagePerSecond(null), 0.0001f,
                        "the troop type rates its squad as a built one, half rifles and half launchers");
    }

    [TestMethod]
    public void ADesignForAnotherTroopTypeIsNotItsPremadeDesign()
    {
        AddWeapon(Rifle);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse("Space Marine", $"Version=1\nName=Space Marine\nTroop=Spider Tank\nWeapons={Rifle}\n"));
        Assert.IsNull(ResourceManager.PremadeTroopDesign("Space Marine"));
    }

    [TestMethod]
    public void ATroopTypeWithNoPremadeDesignIsLeftOut()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine loaded");
        Troop noDesign = new() { Name = "TEST_NoDesign" };
        Array<Troop> troops = new() { marine, noDesign };
        Map<string, Troop> byName = new() { { marine.Name, marine }, { noDesign.Name, noDesign } };
        AddWeapon(Rifle);
        ResourceManager.AddTroopDesignForTesting(
            TroopDesign.Parse("Space Marine", $"Version=1\nName=Space Marine\nTroop=Space Marine\nWeapons={Rifle}\n"));

        ResourceManager.LeaveOutTroopsWithoutADesign(troops, byName);

        CollectionAssert.AreEqual(new[] { marine }, troops.ToArray(), "only the troop with a premade design stays");
        Assert.IsTrue(byName.ContainsKey(marine.Name) && !byName.ContainsKey(noDesign.Name), "and only it can be found by name");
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
