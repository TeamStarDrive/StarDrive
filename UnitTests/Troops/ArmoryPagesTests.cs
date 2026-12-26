using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.GameScreens.Armory;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// The Armory is one screen of three pages, Troop designs, Building weapons and Troop Doctrine, under a title bar that
/// runs from the left edge to the top bar's Main Menu button, ARMORY on its left and a button for each page on its
/// right, the open page's red and not clickable (3418). Changes not executed on a page are kept while another page is open, and
/// leaving the Armory from any page asks once whether to execute them, after asking about an unsaved troop design
/// (3419).
/// </summary>
[TestClass]
public class ArmoryPagesTests : StarDriveTest
{
    const string Vehicle = Empire.VehicleAutomatic;
    static readonly ArmoryPage[] Pages = { ArmoryPage.TroopDesigns, ArmoryPage.BuildingWeapons, ArmoryPage.TroopDoctrine };
    ArmoryScreen Armory;

    public ArmoryPagesTests()
    {
        CreateUniverseAndPlayerEmpire();
        AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop("Space Marine");
    }

    [TestCleanup]
    public void CloseScreens()
    {
        foreach (GameScreen screen in Universe.ScreenManager.Screens.ToArray())
            if (screen != Universe)
                Universe.ScreenManager.RemoveScreen(screen);
        Armory?.Dispose();
    }

    ArmoryScreen OpenArmory(EmpireUIOverlay topBar = null)
    {
        Armory = new ArmoryScreen(Universe, topBar);
        Armory.LoadContent();
        return Armory;
    }

    static void Click(UIButton button) => button.OnClick(button);

    void Press(Vector2 at, System.Func<InputState, bool> handle)
    {
        void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
        try
        {
            MockInput.MousePos = at;
            Update();
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    static string MessageOf(MessageBoxScreen box)
        => (string)typeof(MessageBoxScreen).GetField("Original", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(box);

    MessageBoxScreen Asked()
    {
        Game.Tick();
        return Universe.ScreenManager.FindScreen<MessageBoxScreen>();
    }

    void Answer(MessageBoxScreen box, bool accept)
    {
        if (accept)
            box.Accepted();
        else
            box.Cancelled();
        Universe.ScreenManager.RemoveScreen(box);
    }

    static bool Inside(UIButton tab, in Rectangle bar)
        => tab.X >= bar.X && tab.Right <= bar.Right && tab.Y >= bar.Y && tab.Bottom <= bar.Bottom;

    void AssertTabs(ArmoryPage open, System.Func<ArmoryPage, UIButton> tabOf, string page)
    {
        for (int i = 0; i < Pages.Length; ++i)
        {
            UIButton tab = tabOf(Pages[i]);
            bool isOpen = Pages[i] == open;
            Assert.AreSame(UIButton.StyleTexture(isOpen ? ButtonStyle.Military : ButtonStyle.Default), tab.Normal,
                            $"{page}: the open page's tab red as the top bar's red buttons, the others gold, here {Pages[i]}");
            Assert.AreEqual(isOpen, tab.OnClick == null, $"{page}: only the open page's tab does nothing when clicked, here {Pages[i]}");
            Assert.IsTrue(tab.Enabled, $"{page}: no tab grayed out, here {Pages[i]}");
        }
    }

    [TestMethod]
    public void TheTitleBarRunsToTheTopBarsMainMenuWithATabForEachPageTheOpenOneRed()
    {
        ArmoryScreen armory = OpenArmory();
        Rectangle bar = ArmoryFrame.TitleRect(armory);
        float mainMenu = EmpireUIOverlay.MainMenuButtonX(armory.ScreenWidth);
        Assert.IsTrue(bar.X <= 2 && bar.Right < mainMenu && bar.Right >= mainMenu - 20,
                      "the title bar runs from the left edge up to the top bar's Main Menu button (3418)");
        Assert.IsTrue(bar.Width > armory.ScreenWidth * 2 / 3, "further than the two thirds the Ship List's bar takes");

        GameText[] titles = { GameText.TroopDesigns, GameText.BuildingWeapons, GameText.TroopDoctrine };
        for (int i = 0; i < Pages.Length; ++i)
        {
            UIButton tab = armory.PageTabForTesting(Pages[i]);
            Assert.AreEqual(Localizer.Token(titles[i]), tab.Text.Text, "a tab for each page, in order");
            Assert.IsTrue(Inside(tab, bar), $"{Pages[i]}'s tab sits in the title bar");
        }
        Assert.IsTrue(bar.Right - armory.PageTabForTesting(ArmoryPage.TroopDoctrine).Right <= 40f, "at its right end, ARMORY on its left");
        AssertTabs(ArmoryPage.TroopDesigns, armory.PageTabForTesting, "Troop designs");
        Assert.IsTrue(armory.CardsAreaForTesting.Y > bar.Bottom && armory.StatsRectForTesting.Y > bar.Bottom, "the page sits under the bar");

        Click(armory.PageTabForTesting(ArmoryPage.BuildingWeapons));
        var buildings = armory.PageScreenForTesting as BuildingWeaponsScreen;
        Assert.IsTrue(buildings != null && Universe.ScreenManager.FindScreen<BuildingWeaponsScreen>() == buildings, "a tab opens its page");
        AssertTabs(ArmoryPage.BuildingWeapons, buildings.PageTabForTesting, "Building weapons");
        Assert.IsTrue(Inside(buildings.PageTabForTesting(ArmoryPage.TroopDoctrine), bar), "under the same title bar");
        Assert.IsTrue(buildings.SlotRow(0).Y > bar.Bottom, "the page under it");

        Click(buildings.PageTabForTesting(ArmoryPage.TroopDoctrine));
        var doctrine = armory.PageScreenForTesting as TroopDoctrineScreen;
        Assert.IsTrue(doctrine != null && Universe.ScreenManager.FindScreen<TroopDoctrineScreen>() == doctrine, "another tab opens its page");
        Assert.IsTrue(!buildings.IsExiting && Universe.ScreenManager.Screens.Contains(buildings),
                      "the page open stays until the new one has had its first frame, so the Troop designs page never shows between them");
        Game.Tick();
        Assert.IsTrue(buildings.IsExiting && Universe.ScreenManager.FindScreen<BuildingWeaponsScreen>() == null, "then the new page takes its place");
        AssertTabs(ArmoryPage.TroopDoctrine, doctrine.PageTabForTesting, "Troop Doctrine");

        Click(doctrine.PageTabForTesting(ArmoryPage.TroopDesigns));
        Assert.IsTrue(armory.PageScreenForTesting == null && Universe.ScreenManager.FindScreen<TroopDoctrineScreen>() == null,
                      "Troop designs closes the page open, showing the Armory's own");
        Assert.IsFalse(armory.IsExiting, "while the Armory stays open");
    }

    [TestMethod]
    public void ChangesNotExecutedAreKeptAcrossPagesAndLeavingFromAnyPageAsksOnceToExecuteThem()
    {
        ArmoryScreen armory = OpenArmory();
        Click(armory.PageTabForTesting(ArmoryPage.BuildingWeapons));
        var buildings = (BuildingWeaponsScreen)armory.PageScreenForTesting;
        Assert.IsTrue(buildings.SetSlot(0, Vehicle), "setup: a building weapon slot changed");
        Click(buildings.PageTabForTesting(ArmoryPage.TroopDoctrine));
        Assert.IsNull(Asked(), "switching pages asks nothing (3419)");
        var doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        Assert.IsTrue(doctrine.SetSlot(new DoctrineSlot(false, false, 0), Vehicle), "setup: a Doctrine slot changed");

        Click(doctrine.PageTabForTesting(ArmoryPage.BuildingWeapons));
        buildings = (BuildingWeaponsScreen)armory.PageScreenForTesting;
        Assert.AreEqual(Vehicle, buildings.EditedSettingForTesting(0), "the building weapons' change is there when its page opens again");
        Assert.IsTrue(buildings.HasUnexecutedChanges && buildings.ExecuteButtonForTesting.Enabled, "still to execute");
        Click(buildings.PageTabForTesting(ArmoryPage.TroopDoctrine));
        doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        Assert.AreEqual(Vehicle, doctrine.EditedForTesting.Infantry[0], "and so is the Doctrine's");
        Assert.IsTrue(doctrine.HasUnexecutedChanges, "still to execute");
        Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "nothing is executed by switching pages");

        doctrine.ExitScreen();
        MessageBoxScreen ask = Asked();
        Assert.IsNotNull(ask, "leaving the Armory from a page asks first");
        AssertEqual(1, Universe.ScreenManager.Screens.Count(s => s is MessageBoxScreen), "once");
        Assert.AreEqual(Localizer.Token(GameText.ArmoryChangesNotExecuted), MessageOf(ask), "about both pages' changes");
        Assert.IsFalse(armory.IsExiting || doctrine.IsExiting, "and waits for the answer");
        Answer(ask, accept: true);
        Universe.InvokePendingSimThreadActions();
        Assert.AreEqual(Vehicle, Player.PendingBuildingSlotSettingsCopy()?[0], "Execute orders the building weapons' switch");
        Assert.AreEqual(Vehicle, Player.CurrentDoctrine().Infantry[0], "and makes the draft the Doctrine");
        Assert.IsTrue(armory.IsExiting && doctrine.IsExiting, "and the Armory closes with its page");
    }

    [TestMethod]
    public void TheCloseButtonOnAPageLeavesTheArmoryAskingAboutTheChangeMadeThere()
    {
        ArmoryScreen armory = OpenArmory();
        Click(armory.PageTabForTesting(ArmoryPage.TroopDoctrine));
        var doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        Assert.IsTrue(doctrine.SetSlot(new DoctrineSlot(false, false, 0), Vehicle), "setup: a Doctrine slot changed");
        CloseButton close = doctrine.GetElements().OfType<CloseButton>().FirstOrDefault();
        Assert.IsNotNull(close, "setup: the page has the Armory's close button");
        Game.Tick();
        Press(close.Center, doctrine.HandleInput);
        MessageBoxScreen ask = Asked();
        Assert.AreEqual(Localizer.Token(GameText.DoctrineNotExecuted), MessageOf(ask), "it asks about the change on the page open (3419)");
        Answer(ask, accept: false);
        Assert.IsTrue(armory.IsExiting && doctrine.IsExiting, "and leaves the Armory, not just the page");
        Assert.IsFalse(armory.ExecutingDoctrine, "Discard executes nothing");
        Universe.InvokePendingSimThreadActions();
        Assert.AreEqual(Empire.BalancedAutomatic, Player.CurrentDoctrine().Infantry[0], "the change discarded");
    }

    [TestMethod]
    public void AnUnsavedTroopDesignIsAskedAboutFirstAndDiscardExecutesNothing()
    {
        ArmoryScreen armory = OpenArmory();
        Click(armory.PageTabForTesting(ArmoryPage.BuildingWeapons));
        var buildings = (BuildingWeaponsScreen)armory.PageScreenForTesting;
        Assert.IsTrue(buildings.SetSlot(0, Vehicle), "setup: a building weapon slot changed");
        Assert.IsTrue(armory.Editor.SetColor(new Color(200, 50, 50)) && armory.Editor.Changed && armory.Editor.IsValid,
                      "setup: the troop design changed, not saved");

        buildings.ExitScreen();
        MessageBoxScreen ask = Asked();
        Assert.AreEqual(Localizer.Token(GameText.YouHaveUnsavedChangesSave), MessageOf(ask), "the unsaved troop design is asked about first (3419)");
        Answer(ask, accept: true);
        Game.Tick();
        Assert.IsTrue(armory.PageScreenForTesting == null && Universe.ScreenManager.FindScreen<ArmorySaveScreen>() != null,
                      "Save goes back to the Troop designs page and opens the save box there");
        Assert.IsFalse(armory.IsExiting, "staying in the Armory");
        Universe.ScreenManager.RemoveScreen(Universe.ScreenManager.FindScreen<ArmorySaveScreen>());

        Click(armory.PageTabForTesting(ArmoryPage.BuildingWeapons));
        buildings = (BuildingWeaponsScreen)armory.PageScreenForTesting;
        Assert.AreEqual(Vehicle, buildings.EditedSettingForTesting(0), "the change not executed is kept meanwhile");
        buildings.ExitScreen();
        Answer(Asked(), accept: false);
        ask = Asked();
        Assert.AreEqual(Localizer.Token(GameText.BuildingWeaponsNotExecuted), MessageOf(ask), "then, leaving anyway, the change not executed");
        Answer(ask, accept: false);
        Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "Discard executes nothing");
        Assert.IsTrue(armory.IsExiting && buildings.IsExiting, "and leaves");
    }

    [TestMethod]
    public void TheDoctrinePageOpenedAgainShowsTheDoctrineBeingExecutedBeforeTheSimThreadHasRunIt()
    {
        ArmoryScreen armory = OpenArmory();
        Click(armory.PageTabForTesting(ArmoryPage.TroopDoctrine));
        var doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        Assert.IsTrue(doctrine.SetSlot(new DoctrineSlot(false, false, 0), Vehicle), "setup: a Doctrine slot changed");
        doctrine.Update(1f);
        Click(doctrine.ExecuteButtonForTesting);
        Click(doctrine.PageTabForTesting(ArmoryPage.TroopDesigns));
        Click(armory.PageTabForTesting(ArmoryPage.TroopDoctrine));
        doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        Assert.AreEqual(Vehicle, doctrine.EditedForTesting.Infantry[0], "the page opened again shows the Doctrine being executed (3419)");
        Assert.IsFalse(doctrine.HasUnexecutedChanges, "with nothing left to execute");
        doctrine.Update(1f);
        Assert.IsTrue(doctrine.ExecutingForTesting && !doctrine.ExecuteButtonForTesting.Enabled, "and Execute grayed until the sim thread has run it");
        Universe.InvokePendingSimThreadActions();
        Assert.AreEqual(Vehicle, Player.CurrentDoctrine().Infantry[0], "which then makes it the Doctrine");
        Assert.IsFalse(doctrine.ExecutingForTesting, "and lights Execute's rule again");
    }

    [DataTestMethod]
    [DataRow(ArmoryPage.BuildingWeapons)]
    [DataRow(ArmoryPage.TroopDoctrine)]
    public void TheTopBarOnAPageLeavesTheArmoryForTheScreenItOpens(ArmoryPage page)
    {
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        ArmoryScreen armory = OpenArmory(Universe.EmpireUI);
        Click(armory.PageTabForTesting(page));
        GameScreen open = armory.PageScreenForTesting;
        Game.Tick();
        var mainMenu = new Vector2(EmpireUIOverlay.MainMenuButtonX(GameBase.ScreenWidth) + 20f, 45f);
        Press(mainMenu, open.HandleInput);
        Assert.IsTrue(armory.IsExiting && open.IsExiting, "the top bar's Main Menu on a page leaves the Armory and its page (3419)");
        Game.Tick();
        Assert.IsNotNull(Universe.ScreenManager.FindScreen<GamePlayMenuScreen>(), "for the screen it opens");
    }

    [TestMethod]
    public void APlanetInTheDoctrinePagesStatisticsLeavesTheArmoryForItsColony()
    {
        Planet home = Player.GetPlanets()[0];
        home.AutoBuildTroops = true;
        Universe.pInfoUI ??= new PlanetInfoUIElement(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        ArmoryScreen armory = OpenArmory();
        Click(armory.PageTabForTesting(ArmoryPage.TroopDoctrine));
        var doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
        doctrine.SlotsPanelForTesting.SelectedIndex = TroopDoctrineScreen.GarrisonTab;
        DoctrineStatsItem row = doctrine.StatsListForTesting.AllEntries.FirstOrDefault(e => e.Planet == home);
        Assert.IsNotNull(row, "setup: the Garrison tab's Statistics list the planet with auto garrison");
        doctrine.StatsListForTesting.OnItemClicked(row);
        Assert.IsTrue(armory.IsExiting && doctrine.IsExiting, "a click on it leaves the page and the Armory (3419)");
        Assert.AreEqual(home, Universe.SelectedPlanet, "for that planet's colony screen");
    }

    [TestMethod]
    public void ATroopDesignInTheDoctrinesChangesNotExecutedCannotBeDeleted()
    {
        const string name = "TEST_ArmoryDraftDesign";
        ResourceManager.AddTroopDesignForTesting(new TroopDesign
        {
            Name = name, Troop = "Space Marine", Weapons = ResourceManager.PremadeTroopDesign("Space Marine").Weapons, IsPlayerDesign = true,
        });
        try
        {
            ArmoryScreen armory = OpenArmory();
            Click(armory.PageTabForTesting(ArmoryPage.TroopDoctrine));
            var doctrine = (TroopDoctrineScreen)armory.PageScreenForTesting;
            Assert.IsTrue(doctrine.SetSlot(new DoctrineSlot(false, false, 1), name), "setup: the design put in infantry slot 2, not executed");
            Click(doctrine.PageTabForTesting(ArmoryPage.TroopDesigns));
            AssertEqual("", Player.DoctrineSlotsHolding(name), "setup: the Doctrine executed does not hold it");

            var load = new ArmoryLoadScreen(armory);
            typeof(ArmoryLoadScreen).GetMethod("PromptDelete", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(load, new object[] { ResourceManager.TroopDesigns.First(d => d.Name == name) });
            MessageBoxScreen box = Asked();
            Assert.IsTrue(box != null && box.Accepted == null,
                          "a design held only by the Doctrine's changes not executed cannot be deleted either (3404, 3419)");
            StringAssert.Contains(MessageOf(box), string.Format(Localizer.Token(GameText.DoctrineInfantrySlot), 2), "naming its slot");
            Assert.IsTrue(ResourceManager.GetTroopDesign(name, out _), "and it is kept");
        }
        finally
        {
            ResourceManager.RemoveTroopDesignForTesting(name);
        }
    }
}
