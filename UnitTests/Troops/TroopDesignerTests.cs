using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Color = Microsoft.Xna.Framework.Color;

namespace UnitTests.Troops;

/// <summary>
/// Ground weapons come in classes: an infantry body carries Infantry weapons, a vehicle's first mount Vehicle weapons
/// and its other mounts any, and a weapon of neither class, as mods have, fits every body and mount. A weapon a body
/// comes with can be used in designs once the empire has that body. A creature's natural weapons fit its body but are
/// never offered, and creature bodies are not listed. Saving a design as its body's default takes the default from the
/// body's other designs, and of two defaults found at load only one stays. The designer starts a body's design from its
/// standard gear under a free name, puts only weapons that are available and fit into a unit's slot, copies a unit's
/// gear to the squad, clears a unit or a mount, and saves the design; the squad it shows prices and rates the design as
/// built. With no body to design the screen shows only a note, and leaving it for another screen hands that screen its
/// pause.
/// </summary>
[TestClass]
public class TroopDesignerTests : StarDriveTest
{
    const string Rifle = "TEST_TDRifle";
    const string Cannon = "TEST_TDCannon";
    const string Locked = "TEST_TDLocked";
    const string AnyMount = "TEST_TDAny";
    readonly string Folder;
    readonly Troop Tank;
    readonly int TankMounts;
    TroopDesignEditor Editor;

    public TroopDesignerTests()
    {
        CreateUniverseAndPlayerEmpire();
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopDesigner_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, GroundMount.Infantry, cost: 5f);
        AddWeapon(Cannon, GroundMount.Vehicle, cost: 9f);
        AddWeapon(Locked, GroundMount.Infantry, cost: 6f);
        AddWeapon(AnyMount, GroundMount.Both, cost: 4f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Player.UnlockEmpireGroundWeapon(AnyMount);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireTroop("Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Tank), "setup: the Spider Tank");
        TankMounts = Tank.WeaponMounts;
        Editor = new TroopDesignEditor(Player);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Tank.WeaponMounts = TankMounts;
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.IsPlayerDesign).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        foreach (string uid in new[] { Rifle, Cannon, Locked, AnyMount })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, GroundMount mount, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, BaseRange = 40f,
            GroundMount = mount, GroundCost = cost,
        });
    }

    static TroopDesign Design(string body, string weapons)
        => TroopDesign.Parse("x", $"Version=2\nName=TEST_Design\nTroop={body}\nWeapons={weapons}\n");

    static bool Valid(string body, string weapons) => ResourceManager.IsValidTroopDesign(Design(body, weapons), "x");

    TroopDesignEditor EditMarines()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        Assert.IsTrue(Editor.NewDesign(marine), "setup: a marine design");
        return Editor;
    }

    [TestMethod]
    public void EveryVanillaGroundWeaponHasItsClassAndEveryPremadeDesignFitsIt()
    {
        string[] vehicle = { "Autocannon", "Heavy Laser", "Spider Tank Cannon", "Mass Driver", "Plasma Cannon",
                             "Remnant Pulse Cannon", "Photon Cannon", "Hypervelocity Cannon", "Polaron Cannon" };
        string[] natural = { "Skeleton Claws", "Antlion Mandibles", "Wyvern Talons" };
        foreach (IWeaponTemplate w in ResourceManager.GroundWeapons.Where(w => !w.UID.StartsWith("TEST_")))
        {
            GroundMount expected = vehicle.Contains(w.UID) ? GroundMount.Vehicle
                                 : natural.Contains(w.UID) ? GroundMount.Creature : GroundMount.Infantry;
            Assert.AreEqual(expected, w.GroundMount, $"{w.UID}: rifles, throwers and launchers are infantry's, cannons vehicles' (3062 A)");
        }

        AssertEqual(15, ResourceManager.TroopTypes.Count, "every vanilla troop keeps its premade design, so none is left out");
        foreach (string body in ResourceManager.TroopTypes)
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(ResourceManager.PremadeTroopDesign(body), body), $"{body}'s premade gear fits its body");
    }

    [TestMethod]
    public void AnInfantryBodyCarriesInfantryWeaponsAndAVehiclesFirstMountVehicleWeapons()
    {
        Assert.IsTrue(Valid("Space Marine", Rifle), "a rifle on a soldier");
        Assert.IsFalse(Valid("Space Marine", Cannon), "not a cannon");
        Assert.IsTrue(Valid("Spider Tank", Cannon), "a cannon on a tank");
        Assert.IsFalse(Valid("Spider Tank", Rifle), "but not a rifle on its first mount");

        Tank.WeaponMounts = 2;
        Assert.IsTrue(Valid("Spider Tank", $"{Cannon},{Rifle}"), "a rifle on its second mount");
        Assert.IsTrue(Valid("Spider Tank", $"{Cannon},{Cannon}"), "or a second cannon");
        Assert.IsFalse(Valid("Spider Tank", $"{Rifle},{Cannon}"), "the first mount stays a vehicle weapon's");

        Assert.IsTrue(Valid("Space Marine", AnyMount) && Valid("Spider Tank", AnyMount), "a weapon of neither class, as mods have, fits both");
    }

    [TestMethod]
    public void AWeaponABodyComesWithCanBeUsedInDesignsOnceTheEmpireHasThatBody()
    {
        Assert.IsFalse(Player.WeCanBuildTroop("Kulrathi Grenadier"), "setup: the player has no Kulrathi Grenadiers");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked("Kulrathi Grenade Launcher"), "setup: no research unlocks their launcher");
        TroopDesign launchers = Design("Space Marine", "Kulrathi Grenade Launcher");
        launchers.Name = "TEST_Launchers";
        Assert.IsFalse(Player.CanBuildTroopDesign(launchers), "so a marine design carrying it cannot be built");

        Player.UnlockEmpireTroop("Kulrathi Grenadier");

        Assert.IsTrue(Player.IsGroundWeaponAvailableForDesigns("Kulrathi Grenade Launcher"), "the Grenadier brings its launcher");
        Assert.IsTrue(Player.CanBuildTroopDesign(launchers), "for any design that can carry it");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked("Kulrathi Grenade Launcher"), "while buildings still fire only what research unlocked");
    }

    [TestMethod]
    public void SavingADefaultDesignTakesTheDefaultFromItsBodysOtherDesigns()
    {
        TroopDesign first = Design("Space Marine", Rifle);
        first.Name = "TEST_First";
        first.IsDefault = true;
        TroopDesign tanks = Design("Spider Tank", Cannon);
        tanks.Name = "TEST_Tanks";
        tanks.IsDefault = true;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(first) && ResourceManager.SaveTroopDesign(tanks), "setup: two defaults");

        TroopDesign second = Design("Space Marine", AnyMount);
        second.Name = "TEST_Second";
        second.IsDefault = true;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(second));

        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_First", out TroopDesign firstNow) && !firstNow.IsDefault, "the marines' old default is not one now");
        Assert.IsFalse(TroopDesign.Parse(firstNow.Source).IsDefault, "in its file too");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Second", out TroopDesign secondNow) && secondNow.IsDefault, "the new one is");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Tanks", out TroopDesign tanksNow) && tanksNow.IsDefault, "another body's default stays");
    }

    [TestMethod]
    public void TheDesignerStartsABodysDesignFromItsStandardGearUnderAFreeName()
    {
        TroopDesignEditor editor = EditMarines();

        Assert.AreEqual("Space Marine 2", editor.Design.Name, "a premade design's name is reserved, so the next free one");
        AssertEqual(10, editor.Design.Weapons.Length, "each unit its own entry");
        Assert.IsTrue(editor.Design.Weapons.All(u => u.Length == 1 && u[0] == "Terran Rifle"), "the body's standard rifles");
        Assert.IsFalse(editor.Changed, "nothing to save yet");
        Assert.IsFalse(editor.Design.IsPremade || editor.Design.IsPlayerDesign, "a design being made is neither premade nor saved");
        AssertEqual(0.001f, ResourceManager.CreateTroop("Space Marine", Player).ActualCost(Player), editor.Cost, "it costs what the troop does");
        AssertEqual(0.001f, editor.Cost, editor.BodyCost + editor.LoadoutCost, "its body and its gear");
    }

    [TestMethod]
    public void TheDesignerListsOnlyAvailableWeaponsThatFitTheMount()
    {
        Player.UnlockEmpireTroop("Wyvern");
        Assert.IsTrue(Player.IsGroundWeaponAvailableForDesigns("Wyvern Talons"), "setup: the Wyvern brings its talons");
        TroopDesignEditor editor = EditMarines();
        string[] listed = editor.WeaponsFor(0).Select(w => w.UID).ToArray();

        CollectionAssert.Contains(listed, Rifle, "an unlocked infantry weapon");
        CollectionAssert.Contains(listed, AnyMount, "a weapon for any body");
        CollectionAssert.DoesNotContain(listed, Cannon, "not a vehicle's");
        CollectionAssert.DoesNotContain(listed, Locked, "not one still locked");
        CollectionAssert.DoesNotContain(listed, "Wyvern Talons", "never a creature's");
        Assert.IsFalse(editor.Bodies().Any(b => b.Name == "Wyvern"), "nor is a creature a body to design");
        Assert.IsTrue(Valid("Wyvern", "Wyvern Talons"), "though its own design still fits it");
    }

    [TestMethod]
    public void OfTwoDefaultsForOneBodyFoundAtLoadOnlyOneStays()
    {
        Directory.CreateDirectory(Folder);
        foreach (string name in new[] { "TEST_DefaultA", "TEST_DefaultB" })
        {
            TroopDesign design = Design("Space Marine", Rifle);
            design.Name = name;
            design.IsDefault = true;
            File.WriteAllText(Path.Combine(Folder, name + ".troop"), design.ToText());
        }

        ResourceManager.LoadPlayerTroopDesigns();

        AssertEqual(1, ResourceManager.TroopDesigns.Count(d => d.IsPlayerDesign && d.IsDefault && d.Troop == "Space Marine"), "one default for the marines");
    }

    [TestMethod]
    public void TheDesignerDoesNothingWithoutADesign()
    {
        var editor = new TroopDesignEditor(Player);
        editor.SetName("TEST_None");
        editor.SelectUnit(0);
        editor.SelectMount(0);
        editor.CopyToAllUnits();
        editor.ClearUnit();
        editor.SetColor(Color.Red);
        editor.SetDefault(true);
        Assert.IsFalse(editor.Put(ResourceManager.GetGroundWeaponOrNull(Rifle)) || editor.ClearMount(1) || editor.Save() || editor.IsValid,
                       "nothing to change or save");
        AssertEqual(0, editor.WeaponsFor(0).Count, "and no gear to offer");
        Assert.IsFalse(editor.Changed);
    }

    [TestMethod]
    public void WithNoBodyToDesignTheScreenShowsOnlyANote()
    {
        bool paused = UState.Paused;
        var hidden = new Array<TroopDesign>();
        foreach (Troop body in Player.GetUnlockedTroops())
            if (ResourceManager.PremadeTroopDesign(body.Name) is TroopDesign premade)
                hidden.Add(premade);
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            foreach (TroopDesign premade in hidden)
                ResourceManager.RemoveTroopDesignForTesting(premade.Name);
            screen.LoadContent();
            Assert.IsNull(screen.Editor.Design, "nothing to design");
            Assert.IsNull(screen.BodyListForTesting, "so none of the designer's controls are there to click");
        }
        finally
        {
            foreach (TroopDesign premade in hidden)
                ResourceManager.AddTroopDesignForTesting(premade);
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void LeavingTheDesignerForAnotherScreenHandsThatScreenItsPause()
    {
        bool paused = UState.Paused;
        UState.Paused = false;
        var designer = new ArmoryScreen(Universe, null);
        var shipyard = new ShipDesignScreen(Universe, null);
        try
        {
            Assert.IsTrue(UState.Paused, "setup: the designer paused the universe");
            designer.HandPauseTo(shipyard);
            designer.ExitScreen();
            Assert.IsTrue(UState.Paused, "the shipyard it opened keeps the universe paused");
        }
        finally
        {
            designer.Dispose();
            shipyard.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void PuttingAWeaponInASlotChangesOnlyThatUnitsMountAndItsPrice()
    {
        TroopDesignEditor editor = EditMarines();
        float before = editor.Cost;
        editor.SelectUnit(3);

        Assert.IsTrue(editor.Put(ResourceManager.GetGroundWeaponOrNull(Rifle)));

        Assert.AreEqual(Rifle, editor.Design.Weapons[3][0], "the picked unit carries it");
        Assert.IsTrue(editor.Design.Weapons.Where((u, i) => i != 3).All(u => u[0] == "Terran Rifle"), "the others keep theirs");
        Assert.IsTrue(editor.Changed);
        Assert.AreEqual(Rifle, editor.Squad.Units[3].Weapon, "the squad shown carries it");
        float terran = ResourceManager.GetGroundWeaponOrNull("Terran Rifle").GroundCost;
        AssertEqual(0.001f, before + (5f - terran) * editor.Cost / editor.Squad.BaseCost, editor.Cost, "and costs its gear");
        Assert.IsFalse(editor.Put(ResourceManager.GetGroundWeaponOrNull(Cannon)), "a weapon that does not fit is refused");
        Assert.AreEqual(Rifle, editor.Design.Weapons[3][0]);
    }

    [TestMethod]
    public void CopyToAllUnitsGivesTheSquadThePickedUnitsGearAndClearUnitItsStandardGear()
    {
        TroopDesignEditor editor = EditMarines();
        editor.SelectUnit(2);
        editor.Put(ResourceManager.GetGroundWeaponOrNull(Rifle));

        editor.CopyToAllUnits();
        Assert.IsTrue(editor.Design.Weapons.All(u => u.Length == 1 && u[0] == Rifle), "every unit");

        editor.SelectUnit(7);
        editor.ClearUnit();
        Assert.AreEqual("Terran Rifle", editor.Design.Weapons[7][0], "the cleared unit has its standard rifle again");
        AssertEqual(9, editor.Design.Weapons.Count(u => u[0] == Rifle), "and only it");
    }

    [TestMethod]
    public void AnotherMountIsFilledInTurnAndCanBeEmptiedButTheFirstCannot()
    {
        Tank.WeaponMounts = 3;
        Assert.IsTrue(Editor.NewDesign(Tank), "setup: a tank design");

        Editor.SelectMount(2);
        AssertEqual(1, Editor.SelectedMount, "a mount after an empty one cannot be picked");
        Assert.IsTrue(Editor.Put(ResourceManager.GetGroundWeaponOrNull(Rifle)), "the second mount takes a rifle");
        CollectionAssert.AreEqual(new[] { "Spider Tank Cannon", Rifle }, Editor.WeaponsOfSelectedUnit);

        Assert.IsFalse(Editor.ClearMount(0), "the first mount always carries a weapon");
        Assert.IsTrue(Editor.ClearMount(1));
        CollectionAssert.AreEqual(new[] { "Spider Tank Cannon" }, Editor.WeaponsOfSelectedUnit, "the second is empty again");
    }

    [TestMethod]
    public void TheArmoryOpensOnADesignOfThePlayersFirstBody()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsNotNull(screen.Editor.Design, "it lays itself out on a design of the player's first body");
            Assert.AreEqual(Player.GetUnlockedTroops().First(t => ResourceManager.PremadeTroopDesign(t.Name) != null).Name,
                            screen.Editor.Body.Name);
            var groups = screen.BodyListForTesting.AllEntries;
            CollectionAssert.AreEqual(new[] { "Infantry", "Vehicles" }, groups.Select(g => g.HeaderText).ToArray(), "the bodies in their groups");
            Assert.IsTrue(groups.All(g => g.NumSubItems > 0), "each group lists its bodies");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ADesignerOpenedFromAnotherTakesItsPauseSoTheUniverseStaysPaused()
    {
        UState.Paused = false;
        var first = new ArmoryScreen(Universe, null);
        Assert.IsTrue(UState.Paused, "setup: opening a designer pauses the universe");
        var second = new ArmoryScreen(Universe, null);
        second.TakePauseFrom(first);

        first.ExitScreen();
        Assert.IsTrue(UState.Paused, "the first one leaving keeps it paused");
        second.ExitScreen();
        Assert.IsFalse(UState.Paused, "the one that took the pause gives it back");
        first.Dispose();
        second.Dispose();
    }

    [TestMethod]
    public void EditingTheirOwnDesignKeepsItsNameAndSavingItStoresIt()
    {
        TroopDesignEditor editor = EditMarines();
        editor.Put(ResourceManager.GetGroundWeaponOrNull(Rifle));
        editor.SetName("TEST_Mine");
        editor.SetColor(new Color(60, 100, 220));
        editor.SetDefault(true);

        Assert.IsTrue(editor.Save(), "the design saves");
        Assert.IsFalse(editor.Changed, "and has nothing left to save");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out TroopDesign saved) && saved.IsPlayerDesign);
        Assert.IsTrue(saved.IsDefault && saved.Color == new Color(60, 100, 220), "with its color and its default box");

        var again = new TroopDesignEditor(Player);
        Assert.IsTrue(again.Edit(saved));
        Assert.AreEqual("TEST_Mine", again.Design.Name, "the player's own design keeps its name, so saving replaces it");
        Assert.AreEqual(Rifle, again.Design.Weapons[0][0]);
    }
}
