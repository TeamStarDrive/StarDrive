using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using UnitTests.Troops;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.UI;

/// <summary>
/// The colony screen's grid panel has a Troops tab beside Colony and Battle: a scroll list of the squads on the planet,
/// the defenders, the owner's and then its allies', under their title first, the others under theirs, Attackers in a
/// fight (3663, 3669). Each row is in its squad's empire color (3671); a row of the player's squad among the defenders
/// has a Launch button, grayed out while the squad cannot launch, and the others have none. The tab is grayed out while
/// the planet has no squad. Pointing at a row shows the squad in the panel below.
/// </summary>
[TestClass]
public class TroopsTabTests : StarDriveTest
{
    readonly Planet Homeworld;

    public TroopsTabTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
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

    ColonyScreen OpenTroopsTab()
    {
        var screen = new ColonyScreen(Universe, Homeworld, Universe.EmpireUI);
        screen.GridTabsForTesting.SelectedIndex = ColonyScreen.TroopsTab;
        screen.Update(1 / 60f);
        screen.Update(1 / 60f);
        return screen;
    }

    static Array<ColonySquadListItem> Rows(ColonyScreen screen)
    {
        var rows = new Array<ColonySquadListItem>();
        foreach (ColonySquadListItem e in screen.TroopListForTesting.AllEntries)
            rows.Add(e);
        return rows;
    }

    void Input() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    [TestMethod]
    public void TheTroopsTabIsGrayedOutWhileThePlanetHasNoSquad()
    {
        var screen = new ColonyScreen(Universe, Homeworld, Universe.EmpireUI);
        Submenu.Tab troops = screen.GridTabsForTesting.Tabs[ColonyScreen.TroopsTab];
        Assert.IsFalse(troops.Enabled, "no squad: the tab is grayed out");
        AssertEqual(Localizer.Token(GameText.NoSquadsTip), troops.Tooltip.Text, "its tooltip says why");

        Place(Player, 230f);
        screen.Update(1 / 60f);
        Assert.IsTrue(troops.Enabled, "a squad on the planet opens it");
        AssertEqual(Localizer.Token(GameText.TroopsTabTip), troops.Tooltip.Text, "with its own tooltip");
    }

    [TestMethod]
    public void TheDefendersComeFirstTheOwnersBeforeItsAlliesThenTheOthers()
    {
        FieldSetup.Ally(Player, ThirdMajor);
        Troop ally = Place(ThirdMajor, 225f);
        Troop ours = Place(Player, 230f);
        FieldSetup.DisarmBuildings(Homeworld);
        ColonyScreen screen = OpenTroopsTab();
        Array<ColonySquadListItem> rows = Rows(screen);

        AssertEqual(3, rows.Count, "a title and the two defenders");
        AssertEqual(string.Format(Localizer.Token(GameText.SquadsDefending), 2), rows[0].Title, "the defenders' title first");
        AssertEqual(ours, rows[1].Troop, "the owner's squad first");
        AssertEqual(ally, rows[2].Troop, "then its ally's");
        Assert.IsNotNull(rows[1].Launch, "the player's squad can be launched from its row");
        Assert.IsNull(rows[2].Launch, "an ally's squad cannot");

        Troop enemy = Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the enemy attacks");
        screen.Update(1 / 60f);
        AssertEqual(ColonyScreen.BattleTab, screen.GridTabsForTesting.SelectedIndex, "a fight starting switches the screen from the Troops tab to the battle");
        screen.GridTabsForTesting.SelectedIndex = ColonyScreen.TroopsTab;
        screen.Update(1 / 60f);
        screen.Update(1 / 60f);
        rows = Rows(screen);
        AssertEqual(5, rows.Count, "the attackers' title and squad follow");
        AssertEqual(string.Format(Localizer.Token(GameText.SquadsAttacking), 1), rows[3].Title, "under Attackers in a fight");
        AssertEqual(enemy, rows[4].Troop, "the attacker");
        Assert.IsNull(rows[4].Launch, "with no Launch button");
    }

    [TestMethod]
    public void ASquadThatChangesSidesLosesItsLaunchButtonAndMovesToTheOthers()
    {
        Troop ours = Place(Player, 230f);
        ColonyScreen screen = OpenTroopsTab();
        ColonySquadListItem row = Rows(screen)[1];
        Assert.IsTrue(row.Launch.Enabled, "setup: the player's squad can launch");

        ours.ChangeLoyalty(ThirdMajor);
        row.Update(1 / 60f);
        Assert.IsFalse(row.Launch.Enabled, "a squad no longer the player's cannot be launched from its old row");
        screen.Update(1 / 60f);
        screen.Update(1 / 60f);
        Array<ColonySquadListItem> rows = Rows(screen);
        ColonySquadListItem moved = rows.Find(r => r.Troop == ours);
        Assert.IsNotNull(moved, "the squad is still listed");
        Assert.IsNull(moved.Launch, "its new row has no Launch button");
        AssertEqual(rows[0].Title, string.Format(Localizer.Token(GameText.SquadsOthers), 1), "and it is under the others");
    }

    [TestMethod]
    public void ThePlayersSquadOnAnAllysColonyCanBeLaunchedFromItsRow()
    {
        FieldSetup.Ally(Player, Enemy);
        Planet theirs = AddHomeWorldToEmpire(new Vector2(-200_000f), Enemy);
        Troop ours = ResourceManager.CreateTroop("Space Marine", Player);
        theirs.AddTroop(ours);
        Assert.IsTrue(theirs.Troops.Contains(ours), "setup: the player's squad is on the ally's colony");
        var screen = new ColonyScreen(Universe, theirs, Universe.EmpireUI);
        screen.GridTabsForTesting.SelectedIndex = ColonyScreen.TroopsTab;
        screen.Update(1 / 60f);
        screen.Update(1 / 60f);

        ColonySquadListItem row = Rows(screen).Find(r => r.Troop == ours);
        Assert.IsNotNull(row, "the squad is listed with the defenders");
        Assert.IsNotNull(row.Launch, "the player's own squad has a Launch button there too");
    }

    [TestMethod]
    public void SquadsAtPeaceWithTheOwnerAreListedAsOtherSquads()
    {
        FieldSetup.SetWar(Player, ThirdMajor, false);
        Place(Player, 230f);
        Troop guest = Place(ThirdMajor, 60f);
        ColonyScreen screen = OpenTroopsTab();
        Array<ColonySquadListItem> rows = Rows(screen);

        AssertEqual(string.Format(Localizer.Token(GameText.SquadsOthers), 1), rows[2].Title, "no fight: the others' title");
        AssertEqual(guest, rows[3].Troop, "and the guest under it");
    }

    [TestMethod]
    public void LaunchIsGrayedOutDuringAFightAndLaunchesTheSquadAfterIt()
    {
        Troop ours = Place(Player, 230f);
        Troop enemy = Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight on the planet");
        ColonyScreen screen = OpenTroopsTab();
        ColonySquadListItem row = Rows(screen)[1];
        AssertEqual(ours, row.Troop, "setup: the player's row");
        Assert.IsFalse(row.Launch.Enabled, "Launch is grayed out while the squad fights");

        enemy.KillTroop(Homeworld);
        GroundFight.Update(Homeworld, 0.1f);
        for (int i = 0; i < 3; ++i)
            screen.Update(1 / 60f);
        row = Rows(screen)[1];
        Assert.IsTrue(row.Launch.Enabled, "after the fight it is lit");
        row.Launch.OnClick(row.Launch);
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(ours), "a click launches the squad");
        screen.Update(1 / 60f);
        Assert.IsFalse(screen.GridTabsForTesting.Tabs[ColonyScreen.TroopsTab].Enabled, "and with no squad left the tab is grayed out");
        Assert.IsTrue(screen.ShowsGrid, "and the screen goes back to the grid");
    }

    [TestMethod]
    public void PointingAtARowShowsItsSquad()
    {
        Troop ours = Place(Player, 230f);
        ColonyScreen screen = OpenTroopsTab();
        ColonySquadListItem row = Rows(screen)[1];
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = new Vector2(row.X + 60, row.CenterY);
            Input();
            screen.HandleInput(Universe.Input);
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Input();
        }
        FieldInfo detail = typeof(ColonyScreen).GetField("DetailInfo", BindingFlags.NonPublic | BindingFlags.Instance);
        AssertEqual(ours, detail.GetValue(screen), "the squad under the cursor is shown in the panel");
    }

    [TestMethod]
    public void TheSquadUnderTheCursorStaysShownWhenTheListIsRebuilt()
    {
        Troop ours = Place(Player, 230f);
        ColonyScreen screen = OpenTroopsTab();
        ColonySquadListItem row = Rows(screen)[1];
        FieldInfo detail = typeof(ColonyScreen).GetField("DetailInfo", BindingFlags.NonPublic | BindingFlags.Instance);
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = new Vector2(row.X + 60, row.CenterY);
            Input();
            screen.HandleInput(Universe.Input);
            screen.HandleInput(Universe.Input);
            AssertEqual(ours, detail.GetValue(screen), "setup: the squad is shown");

            Place(Player, 225f);
            screen.Update(1 / 60f);
            Input();
            screen.HandleInput(Universe.Input);
            AssertEqual(ours, detail.GetValue(screen), "a squad arriving rebuilds the list without losing the one shown");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    [TestMethod]
    public void OnAnAIColonySeenThroughASpyTheTabsAndTheListStillWork()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(-200_000f), Enemy);
        Troop guard = ResourceManager.CreateTroop("Space Marine", Enemy);
        theirs.AddTroop(guard);
        var screen = new ColonyScreen(Universe, theirs, Universe.EmpireUI);
        Assert.IsTrue(screen.ShowsGrid, "setup: no fight there");

        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = screen.GridTabsForTesting.Tabs[ColonyScreen.TroopsTab].Rect.Center;
            Input();
            MockInput.LeftMouse = ButtonState.Pressed;
            Input();
            screen.HandleInput(Universe.Input);
            MockInput.LeftMouse = ButtonState.Released;
            Input();
            Assert.IsFalse(screen.ShowsGrid, "a click on the Troops tab opens it on another empire's colony too");

            screen.Update(1 / 60f);
            screen.Update(1 / 60f);
            ColonySquadListItem row = Rows(screen)[1];
            AssertEqual(guard, row.Troop, "setup: the guard's row");
            Assert.IsNull(row.Launch, "another empire's squad has no Launch button");
            MockInput.MousePos = new Vector2(row.X + 60, row.CenterY);
            Input();
            screen.HandleInput(Universe.Input);
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Input();
        }
        FieldInfo detail = typeof(ColonyScreen).GetField("DetailInfo", BindingFlags.NonPublic | BindingFlags.Instance);
        AssertEqual(guard, detail.GetValue(screen), "pointing at its row shows the squad");
    }

    [TestMethod]
    public void EachRowIsInItsSquadsEmpireColor()
    {
        Place(Player, 230f);
        Place(Enemy, 55f);
        GroundFight.Update(Homeworld, 0.1f);
        ColonyScreen screen = OpenTroopsTab();
        XnaColor[] pixels = RenderSprites(GameBase.ScreenWidth, GameBase.ScreenHeight, batch =>
        {
            Microsoft.Xna.Framework.Graphics.SpriteBatch was = Universe.ScreenManager.SpriteBatch;
            Universe.ScreenManager.SpriteBatch = batch;
            screen.Draw(batch, new DrawTimes());
            Universe.ScreenManager.SpriteBatch = was;
        });
        Assert.AreEqual(0f, screen.BattleViewForTesting.StrengthArea.W, "the battle is not drawn under the list");
        Array<ColonySquadListItem> rows = Rows(screen);
        foreach (ColonySquadListItem row in rows)
        {
            if (row.Troop == null)
                continue;
            XnaColor stripe = pixels[(int)row.CenterY * GameBase.ScreenWidth + (int)row.X + 1];
            XnaColor empire = row.Troop.Loyalty.EmpireColor;
            AssertEqual(new XnaColor(empire.R, empire.G, empire.B, (byte)255), stripe, $"{row.Troop.Loyalty.Name}'s row is in its color");
        }
    }
}
