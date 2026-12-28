using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using Ship_Game;
using UnitTests.Troops;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.UI;

/// <summary>
/// The colony screen's grid panel has a Battle tab beside Colony, grayed out with a tooltip while the planet has no fight
/// to show (3656). The screen opens on it during a fight and switches to it once when a fight starts while it is open,
/// then stays on the tab the player picks (3657); after the fight the last fight stays readable until the next one starts
/// (3658). The tab draws each empire's strength as its own band in its color, the defenders above the line and the
/// attackers below, the combat buildings stacked on the defenders in the owner's color at half brightness (3668, 3672,
/// 3673). While it is shown the planet's tiles take no clicks.
/// </summary>
[TestClass]
public class BattleTabTests : StarDriveTest
{
    readonly Planet Homeworld;

    public BattleTabTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
    }

    Troop Place(Empire owner, float x)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: a squad of {owner.Name} is on the planet");
        FieldSetup.Deploy(troop, x);
        return troop;
    }

    void StartFight()
    {
        Place(Player, 230f);
        Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight on the planet");
    }

    ColonyScreen Open() => new(Universe, Homeworld, Universe.EmpireUI);

    void Input() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void ClickTab(ColonyScreen screen, int tab)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = screen.GridTabsForTesting.Tabs[tab].Rect.Center;
            Input();
            MockInput.LeftMouse = ButtonState.Pressed;
            Input();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    [TestMethod]
    public void TheBattleTabIsGrayedOutWithItsTooltipWhileThereIsNoFightToShow()
    {
        ColonyScreen screen = Open();
        Submenu.Tab battle = screen.GridTabsForTesting.Tabs[ColonyScreen.BattleTab];
        Assert.IsFalse(battle.Enabled, "no fight: the tab is grayed out");
        AssertEqual(Localizer.Token(GameText.NoGroundFightTip), battle.Tooltip.Text, "its tooltip says why");

        ClickTab(screen, ColonyScreen.BattleTab);
        Assert.IsTrue(screen.ShowsGrid, "a click on the grayed tab does not open it");
    }

    [TestMethod]
    public void TheScreenOpensOnTheBattleTabDuringAFight()
    {
        StartFight();
        ColonyScreen screen = Open();
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "opened during a fight, the screen shows the battle");
        Submenu.Tab battle = screen.GridTabsForTesting.Tabs[ColonyScreen.BattleTab];
        Assert.IsTrue(battle.Enabled, "and the tab is open");
        AssertEqual(Localizer.Token(GameText.BattleTabTip), battle.Tooltip.Text, "with its own tooltip");
    }

    [TestMethod]
    public void AFightStartingWhileTheScreenIsOpenSwitchesToItOnce()
    {
        ColonyScreen screen = Open();
        Assert.IsTrue(screen.ShowsGrid, "setup: no fight, the grid is shown");

        StartFight();
        screen.Update(1 / 60f);
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "a fight starting switches the screen to the battle");

        ClickTab(screen, ColonyScreen.ColonyTab);
        Assert.IsTrue(screen.ShowsGrid, "the player goes back to the grid");
        GroundFight.Update(Homeworld, 0.1f);
        screen.Update(1 / 60f);
        Assert.IsTrue(screen.ShowsGrid, "and the screen stays there while the same fight goes on");
        ClickTab(screen, ColonyScreen.BattleTab);
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "a click opens the battle again");
    }

    [TestMethod]
    public void TheLastFightStaysReadableUntilTheRecordIsGone()
    {
        Place(Player, 230f);
        Troop attacker = Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        attacker.KillTroop(Homeworld);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");

        ColonyScreen screen = Open();
        Assert.IsTrue(screen.ShowsGrid, "opened after the fight, the screen shows the grid");
        Assert.IsTrue(screen.GridTabsForTesting.Tabs[ColonyScreen.BattleTab].Enabled, "the last fight can still be read");
        ClickTab(screen, ColonyScreen.BattleTab);
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "a click opens it");
        DrawScreen(screen);
        AssertEqual(Localizer.Token(GameText.FightDefended), screen.BattleViewForTesting.Banner, "the attackers are gone: defended");

        Homeworld.Troops.Field.Record = null;
        screen.Update(1 / 60f);
        Assert.IsTrue(screen.ShowsGrid, "with the record gone the screen goes back to the grid");
        Assert.IsFalse(screen.GridTabsForTesting.Tabs[ColonyScreen.BattleTab].Enabled, "and the tab is grayed out");
    }

    [TestMethod]
    public void AFightThatEndsWithAttackersLeftIsOverNotDefended()
    {
        Place(Player, 230f);
        Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        FieldSetup.SetWar(Player, Enemy, false);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: peace ends the fight with the other squad still there");

        ColonyScreen screen = Open();
        ClickTab(screen, ColonyScreen.BattleTab);
        DrawScreen(screen);
        AssertEqual(Localizer.Token(GameText.FightOver), screen.BattleViewForTesting.Banner, "the fight is over, but not defended");
    }

    [TestMethod]
    public void TheHPAndUnitsGraphsDrawALineForEachEmpireInItsColor()
    {
        StartFight();
        for (int i = 0; i < 30; ++i)
            GroundFight.Update(Homeworld, 0.1f);
        ColonyScreen screen = Open();
        XnaColor[] pixels = DrawScreen(screen);
        RectF hp = screen.BattleViewForTesting.HPArea;
        XnaColor ours = GroundBattleView.EmpireColor(Player), theirs = GroundBattleView.EmpireColor(Enemy);
        bool oursFound = false, theirsFound = false;
        for (int y = (int)hp.Y + 18; y < (int)hp.Bottom - 1; ++y)
        {
            for (int x = (int)hp.X + 1; x < (int)hp.Right - 1; ++x)
            {
                XnaColor c = pixels[y * GameBase.ScreenWidth + x];
                oursFound |= c == ours;
                theirsFound |= c == theirs;
            }
        }
        Assert.IsTrue(oursFound, "the owner's HP line in its color");
        Assert.IsTrue(theirsFound, "the attacker's HP line in its color");
    }

    [TestMethod]
    public void WhileTheBattleIsShownTheTilesTakeNoHover()
    {
        StartFight();
        ColonyScreen screen = Open();
        PlanetGridSquare tile = Homeworld.TilesList[0];
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = new Vector2(tile.ClickRect.X + 5, tile.ClickRect.Y + 5);
            Input();
            screen.HandleInput(Universe.Input);
            Assert.IsFalse(tile.Highlighted, "the hidden grid's tile is not highlighted");

            ClickTab(screen, ColonyScreen.ColonyTab);
            MockInput.MousePos = new Vector2(tile.ClickRect.X + 5, tile.ClickRect.Y + 5);
            Input();
            screen.HandleInput(Universe.Input);
            Assert.IsTrue(tile.Highlighted, "on the Colony tab it is");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    [TestMethod]
    public void WhileTheBattleIsShownASquadOnItsHiddenTileNeitherShowsNorLaunches()
    {
        Troop marine = Place(Player, 230f);
        Troop attacker = Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        attacker.KillTroop(Homeworld);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over and the squads stand on their tiles");

        ColonyScreen screen = Open();
        ClickTab(screen, ColonyScreen.BattleTab);
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "setup: the last fight is shown");
        screen.Update(1 / 60f);
        var squads = (TileSquads)typeof(ColonyScreen).GetField("Squads", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(screen);
        PlanetGridSquare tile = squads.TileOf(marine);
        Assert.IsNotNull(tile, "setup: the squad stands on a tile");
        var at = new Vector2(tile.ClickRect.Right - 24, tile.ClickRect.Y + 24);
        FieldInfo detail = typeof(ColonyScreen).GetField("DetailInfo", BindingFlags.NonPublic | BindingFlags.Instance);

        Hover(screen, at);
        Assert.IsNull(detail.GetValue(screen), "pointing where the hidden squad stands shows neither it nor its tile");
        ClickAt(screen, at, right: true);
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(Homeworld.Troops.Contains(marine), "nor does a right click there launch it");

        ClickTab(screen, ColonyScreen.ColonyTab);
        Hover(screen, at);
        AssertEqual(marine, detail.GetValue(screen), "on the Colony tab it shows");
        ClickAt(screen, at, right: true);
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(marine), "and launches");
    }

    void Hover(ColonyScreen screen, Vector2 at)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Input();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    void ClickAt(ColonyScreen screen, Vector2 at, bool right)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Input();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Input();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    [TestMethod]
    public void EachEmpireIsABandInItsColorDefendersAboveTheLineAndBuildingsOnTop()
    {
        Assert.IsTrue(GroundFight.AnyCombatBuilding(Homeworld), "setup: the homeworld has a combat building");
        StartFight();
        for (int i = 0; i < 30; ++i)
            GroundFight.Update(Homeworld, 0.1f);
        ColonyScreen screen = Open();
        XnaColor[] pixels = DrawScreen(screen);
        RectF r = screen.BattleViewForTesting.StrengthArea;
        float mid = r.Y + r.H / 2f;

        XnaColor ours = GroundBattleView.EmpireColor(Player), theirs = GroundBattleView.EmpireColor(Enemy);
        XnaColor buildings = GroundBattleView.BuildingColor(Player);
        AssertEqual(new XnaColor(ours.R / 2, ours.G / 2, ours.B / 2, 255), buildings, "the buildings' band is the owner's color at half brightness");
        int x = (int)r.X + 2;
        int oursAt = -1, buildingsAt = -1;
        bool theirsAbove = false, theirsBelow = false, oursBelow = false;
        for (int y = (int)r.Y + 1; y < (int)r.Bottom - 1; ++y)
        {
            XnaColor c = pixels[y * GameBase.ScreenWidth + x];
            bool above = y < mid;
            if (c == ours) { if (above) oursAt = y; else oursBelow = true; }
            if (c == buildings && above && buildingsAt < 0) buildingsAt = y;
            if (c == theirs) { if (above) theirsAbove = true; else theirsBelow = true; }
        }
        Assert.IsTrue(oursAt >= 0 && !oursBelow, "the owner's band is above the line");
        Assert.IsTrue(theirsBelow && !theirsAbove, "the attacker's band is below it");
        Assert.IsTrue(buildingsAt >= 0 && buildingsAt < oursAt, "the combat buildings' band is stacked on the defenders");
    }

    XnaColor[] DrawScreen(ColonyScreen screen)
    {
        screen.Update(1 / 60f);
        return RenderSprites(GameBase.ScreenWidth, GameBase.ScreenHeight, batch =>
        {
            Microsoft.Xna.Framework.Graphics.SpriteBatch was = Universe.ScreenManager.SpriteBatch;
            Universe.ScreenManager.SpriteBatch = batch;
            screen.Draw(batch, new DrawTimes());
            Universe.ScreenManager.SpriteBatch = was;
        });
    }
}
