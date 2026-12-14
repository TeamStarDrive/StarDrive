using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using SDGraphics;
using SDGraphics.Input;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Ground weapons come in classes: an infantry squad carries Infantry weapons, a vehicle squad Vehicle weapons whatever
/// its mounts, and a weapon of neither class, as mods have, fits every body. A weapon a body comes with can be used in
/// designs once the empire has that body. A creature's natural weapons fit its body but are never offered, and creature
/// bodies are not listed. Saving a design as its body's default takes the default from the body's other designs, and of
/// two defaults found at load only one stays. The designer starts a body's design from its standard loadout under a free
/// name; up to 3 items fill a row, splitting the squad evenly in 5% steps; a slot takes another item, a right-click
/// empties it (never the last weapon), and the bar or triangle handle divides the shares, which the squad it shows is
/// built and priced by. With no body to design the screen shows only a note, and leaving it for another screen hands
/// that screen its pause.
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
        => TroopDesign.Parse("x", $"Version=3\nName=TEST_Design\nTroop={body}\nWeapons={weapons}\n");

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
    public void AnInfantrySquadCarriesInfantryWeaponsAndAVehicleSquadVehicleWeapons()
    {
        Assert.IsTrue(Valid("Space Marine", Rifle), "a rifle on a soldier");
        Assert.IsFalse(Valid("Space Marine", Cannon), "not a cannon");
        Assert.IsTrue(Valid("Spider Tank", Cannon), "a cannon on a tank");
        Assert.IsFalse(Valid("Spider Tank", Rifle), "but not a rifle");

        Tank.WeaponMounts = 2;
        Assert.IsFalse(Valid("Spider Tank", $"{Cannon}:50, {Rifle}:50"), "not even with a second mount, which only adds fire (3082)");
        var tanks = new TroopDesignEditor(Player);
        Assert.IsTrue(tanks.NewDesign(Tank), "setup: a tank design");
        IWeaponTemplate cannon = ResourceManager.GetGroundWeaponOrNull(Cannon);
        var marines = new TroopDesignEditor(Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine) && marines.NewDesign(marine), "setup: a marine design");
        AssertEqual(0.001f, 2f * marines.ActualItemCost(cannon), tanks.ActualItemCost(cannon),
                    "a weapon costs a two-mount unit twice what it costs a soldier, each mount carrying it");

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
        CollectionAssert.AreEqual(new[] { "Terran Rifle:100" }, editor.Design.Weapons.Select(p => p.ToString()).ToArray(),
                                  "the body's standard rifles for the whole squad");
        Assert.IsFalse(editor.Changed, "nothing to save yet");
        Assert.IsFalse(editor.Design.IsPremade || editor.Design.IsPlayerDesign, "a design being made is neither premade nor saved");
        AssertEqual(0.001f, ResourceManager.CreateTroop("Space Marine", Player).ActualCost(Player), editor.Cost, "it costs what the troop does");
        AssertEqual(0.001f, editor.Cost, editor.BodyCost + editor.LoadoutCost, "its body and its gear");
    }

    [TestMethod]
    public void TheDesignerListsOnlyAvailableWeaponsThatFitTheBody()
    {
        Player.UnlockEmpireTroop("Wyvern");
        Assert.IsTrue(Player.IsGroundWeaponAvailableForDesigns("Wyvern Talons"), "setup: the Wyvern brings its talons");
        TroopDesignEditor editor = EditMarines();
        string[] listed = editor.WeaponsFor().Select(w => w.UID).ToArray();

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
        editor.SetColor(Color.Red);
        editor.SetDefault(true);
        Assert.IsFalse(editor.Add(LoadoutKind.Weapons, Rifle) || editor.Remove(LoadoutKind.Weapons, 0)
                       || editor.SetShares(LoadoutKind.Weapons, new[] { 100 }) || editor.Save() || editor.IsValid,
                       "nothing to change or save");
        AssertEqual(0, editor.WeaponsFor().Count, "and no gear to offer");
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

    string[] Weapons(TroopDesignEditor editor) => editor.Design.Weapons.Select(p => p.ToString()).ToArray();

    [TestMethod]
    public void AddingAnItemSplitsTheSquadEvenlyAndTheSquadIsBuiltAndPricedByTheShares()
    {
        TroopDesignEditor editor = EditMarines();
        float before = editor.Cost;

        Assert.IsTrue(editor.Add(LoadoutKind.Weapons, Rifle));

        CollectionAssert.AreEqual(new[] { "Terran Rifle:50", $"{Rifle}:50" }, Weapons(editor), "two items share the squad");
        Assert.IsTrue(editor.Changed);
        Assert.IsTrue(editor.Squad.Units.Take(5).All(u => u.Weapon == "Terran Rifle") && editor.Squad.Units.Skip(5).All(u => u.Weapon == Rifle),
                      "half the squad shown carries each");
        float terran = ResourceManager.GetGroundWeaponOrNull("Terran Rifle").GroundCost;
        AssertEqual(0.001f, before + 5 * (5f - terran) * editor.Cost / editor.Squad.BaseCost, editor.Cost, "and pays for its five rifles");

        Assert.IsTrue(editor.Add(LoadoutKind.Weapons, AnyMount));
        CollectionAssert.AreEqual(new[] { "Terran Rifle:35", $"{Rifle}:35", $"{AnyMount}:30" }, Weapons(editor), "three items, in 5% steps");
        Assert.IsFalse(editor.Add(LoadoutKind.Weapons, Locked), "a fourth does not fit");
        Assert.IsFalse(editor.Add(LoadoutKind.Weapons, Rifle), "nor one already there");
        Assert.IsFalse(EditMarines().Add(LoadoutKind.Weapons, Cannon), "nor a weapon the body cannot carry");
    }

    [TestMethod]
    public void ASlotTakesAnotherItemARightClickEmptiesItAndTheHandleDividesTheShares()
    {
        TroopDesignEditor editor = EditMarines();
        editor.Add(LoadoutKind.Weapons, Rifle);

        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 0, AnyMount), "the first slot takes another weapon");
        CollectionAssert.AreEqual(new[] { $"{AnyMount}:50", $"{Rifle}:50" }, Weapons(editor), "keeping its share");
        Assert.IsFalse(editor.Put(LoadoutKind.Weapons, 0, Rifle), "a weapon already in the row is not put in another slot");
        Assert.IsFalse(editor.Add(LoadoutKind.Weapons, Rifle), "nor added again");
        Assert.IsFalse(editor.Add(LoadoutKind.Armor, Rifle), "the Armor column takes no weapon");
        Assert.AreEqual(0, editor.Design.Armor.Length);
        CollectionAssert.AreEqual(new[] { $"{AnyMount}:50", $"{Rifle}:50" }, Weapons(editor), "and the weapons stay as they were");

        Assert.IsTrue(editor.SetShares(LoadoutKind.Weapons, new[] { 70, 30 }));
        CollectionAssert.AreEqual(new[] { $"{AnyMount}:70", $"{Rifle}:30" }, Weapons(editor));
        Assert.IsFalse(editor.SetShares(LoadoutKind.Weapons, new[] { 65, 30 }), "shares must add up to 100");
        Assert.IsFalse(editor.SetShares(LoadoutKind.Weapons, new[] { 72, 28 }), "in 5% steps");
        Assert.IsFalse(editor.SetShares(LoadoutKind.Weapons, new[] { 100, 0 }), "with every item in the squad");
        Assert.IsFalse(editor.SetShares(LoadoutKind.Weapons, new[] { 100 }), "one share for each item");

        Assert.IsTrue(editor.Remove(LoadoutKind.Weapons, 0));
        CollectionAssert.AreEqual(new[] { $"{Rifle}:100" }, Weapons(editor), "the rest takes the whole squad");
        Assert.IsFalse(editor.Remove(LoadoutKind.Weapons, 0), "but the last weapon stays");
    }

    [TestMethod]
    public void SharesSnapTo5PercentAndTheTriangleHandleSplitsBetweenItsCorners()
    {
        CollectionAssert.AreEqual(new[] { 35, 35, 30 }, TroopDesign.SnapShares(new[] { 1f, 1f, 1f }));
        CollectionAssert.AreEqual(new[] { 95, 5 }, TroopDesign.SnapShares(new[] { 0.999f, 0.001f }), "every item keeps at least 5%");
        CollectionAssert.AreEqual(new[] { 60, 40 }, TroopDesign.SnapShares(new[] { 0.61f, 0.39f }));
        CollectionAssert.AreEqual(new[] { 5, 95 }, TroopDesign.SnapShares(new[] { float.PositiveInfinity, 1f }), "a weight that is no number counts as none");
        CollectionAssert.AreEqual(new[] { 50, 50 }, TroopDesign.SnapShares(new[] { float.NaN, float.NaN }), "and with none at all the items split evenly");
        CollectionAssert.AreEqual(new[] { 1, 1, 2 }, TroopDesign.UnitsPerPiece(new[] { new LoadoutShare("a", 15), new LoadoutShare("b", 35),
                                                                                       new LoadoutShare("c", 50) }, 4),
                                  "of 4 vehicles split 0.6, 1.4 and 2, the one left over goes to the largest remainder");

        var a = new Vector2(0, 0);
        var b = new Vector2(-10, 17);
        var c = new Vector2(10, 17);
        CollectionAssert.AreEqual(new[] { 90, 5, 5 }, TroopDesign.SnapShares(ArmoryShareControl.Barycentric(a, a, b, c)), "a corner takes nearly all");
        var middle = new Vector2(0, 34f / 3f);
        int[] even = TroopDesign.SnapShares(ArmoryShareControl.Barycentric(middle, a, b, c));
        Assert.IsTrue(even.All(p => p == 30 || p == 35) && even.Sum() == 100, "the middle splits evenly");
        CollectionAssert.AreEqual(new[] { 5, 45, 50 }, TroopDesign.SnapShares(ArmoryShareControl.Barycentric(new Vector2(0, 30), a, b, c)),
                                  "a point beyond an edge counts as on it, the far corner keeping its least share");
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Press(Vector2 at, bool right, System.Func<InputState, bool> handle)
    {
        try
        {
            MockInput.MousePos = at;
            Update();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    [TestMethod]
    public void AClickOnAnItemAddsNothingADoubleClickAddsItADropPutsItInTheSlotAndARightClickEmptiesTheSlot()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            ScrollList<ArmoryItem> list = screen.GearListForTesting;
            ArmoryItem rifle = list.AllEntries.First(e => e.Weapon?.UID == Rifle);
            ArmoryItem any = list.AllEntries.First(e => e.Weapon?.UID == AnyMount);
            string[] standard = Weapons(screen.Editor);
            Assert.AreEqual(1, standard.Length, "setup: the marines' standard loadout is one weapon");

            list.OnItemClicked(rifle);
            CollectionAssert.AreEqual(standard, Weapons(screen.Editor), "a click, which also starts every drag, adds nothing");
            list.OnItemDoubleClicked(rifle);
            CollectionAssert.AreEqual(new[] { $"{standard[0].Split(':')[0]}:50", $"{Rifle}:50" }, Weapons(screen.Editor), "a double-click adds it");

            MockInput.MousePos = screen.SlotRectForTesting(0, 0).Center;
            Update();
            list.OnItemDragged(any, DragEvent.End, true);
            CollectionAssert.AreEqual(new[] { $"{AnyMount}:50", $"{Rifle}:50" }, Weapons(screen.Editor),
                                      "an item dropped on a slot takes that slot and its share");

            Press(screen.SlotRectForTesting(0, 1).Center, right: true, screen.HandleInput);
            CollectionAssert.AreEqual(new[] { $"{AnyMount}:100" }, Weapons(screen.Editor), "a right-click on a slot empties it");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheBarsHandleSetsTheFirstItemsShareAndTheTrianglesHandleTheShareOfTheCornerItIsNear()
    {
        TroopDesignEditor editor = EditMarines();
        editor.Add(LoadoutKind.Weapons, Rifle);
        var control = new ArmoryShareControl(editor, LoadoutKind.Weapons, new RectF(100, 100, 326, 280));
        string first = editor.Design.Weapons[0].Item;

        RectF bar = control.Bar;
        Press(new Vector2(bar.X + 0.7f * bar.W, bar.CenterY), right: false, control.HandleInput);
        CollectionAssert.AreEqual(new[] { $"{first}:70", $"{Rifle}:30" }, Weapons(editor), "70% along the bar gives the first item 70%");

        editor.Add(LoadoutKind.Weapons, AnyMount);
        Press(control.Corner(1), right: false, control.HandleInput);
        CollectionAssert.AreEqual(new[] { $"{first}:5", $"{Rifle}:90", $"{AnyMount}:5" }, Weapons(editor),
                                  "the lower left corner is the second item's");
        Press(control.Corner(2), right: false, control.HandleInput);
        CollectionAssert.AreEqual(new[] { $"{first}:5", $"{Rifle}:5", $"{AnyMount}:90" }, Weapons(editor), "the lower right the third's");
        Press(new Vector2(control.X + 2, control.Y + 2), right: false, control.HandleInput);
        CollectionAssert.AreEqual(new[] { $"{first}:5", $"{Rifle}:5", $"{AnyMount}:90" }, Weapons(editor),
                                  "a press beside the triangle, on a label, leaves the handle where it is");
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
        editor.Add(LoadoutKind.Weapons, Rifle);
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
        Assert.AreEqual(Rifle, again.Design.Weapons[1].Item);
    }
}
