using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.Ships;
using UnitTests.Troops;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// While boarders are aboard, the ship info panel shows the Intruders view in place of the ship's module picture, and
/// its grid button switches between the two, leaving the module grid's own setting alone; a ship newly selected, and a
/// new boarding, show the view again (3568). Its tug of war weighs the boarders' strength, from the left, against the
/// ship's internal defenses, shaded next to the middle, and its crew, its infantry alone, at the right end; the
/// defenses' own bar under it shows how much of them stands (3572). The player's side and its allies are green and
/// their foes red; between two others the boarders are red and the defenders gray (3585); the troop count beside the
/// view gives the boarders' squads, then the crew's, in the same colors (3586).
/// </summary>
[TestClass]
public class IntrudersViewTests : StarDriveTest
{
    readonly Ship Ship;
    readonly ShipInfoUIElement Panel;

    public IntrudersViewTests()
    {
        LoadStarterShips("TEST_Heavy Carrier mk1");
        CreateUniverseAndPlayerEmpire();
        Player.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Space Marine");
        Ship = SpawnShip("TEST_Heavy Carrier mk1", Player, Vector2.Zero);
        Ship.KillAllTroops();
        Panel = new ShipInfoUIElement(new Rectangle(0, GameBase.ScreenHeight - 247, 407, 242), Universe.ScreenManager, Universe);
        Universe.ShipInfoUIElement = Panel;
        Select(Ship);
    }

    void Select(Ship ship)
    {
        Universe.SelectedShip = ship;
        Panel.SetShip(ship);
    }

    static Troop Squad(string body, Empire owner, Ship aboard)
    {
        Troop squad = ResourceManager.CreateTroop(body, owner);
        squad.LandOnShip(aboard);
        return squad;
    }

    Troop Squad(string body, Empire owner) => Squad(body, owner, Ship);

    static void SetDefenses(Ship ship, float points)
        => typeof(Ship).GetProperty(nameof(Ship.CurrentMechanicalBoardingDefense))!.SetValue(ship, points);

    void InputUpdate() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void ClickGridButton()
    {
        Rectangle button = Panel.GridButton.Rect;
        MockInput.MousePos = new Vector2(button.X + button.Width / 2, button.Y + button.Height / 2);
        InputUpdate();
        MockInput.LeftMouse = ButtonState.Pressed;
        InputUpdate();
        Panel.HandleInput(Universe.Input);
        MockInput.LeftMouse = ButtonState.Released;
        InputUpdate();
        Panel.HandleInput(Universe.Input);
    }

    // the whole panel, as the universe screen draws it; its drawer draws with the screen manager's batch, and tests load no flags
    Color[] RenderPanel()
    {
        if (ResourceManager.NumFlags == 0)
            typeof(ResourceManager).GetMethod("LoadFlagTextures", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        return RenderSprites(GameBase.ScreenWidth, GameBase.ScreenHeight, b =>
        {
            SpriteBatch before = Universe.ScreenManager.SpriteBatch;
            Universe.ScreenManager.SpriteBatch = b;
            try
            {
                Panel.Draw(b, new DrawTimes());
            }
            finally
            {
                Universe.ScreenManager.SpriteBatch = before;
            }
        });
    }

    static Color At(Color[] px, int x, int y) => px[y * GameBase.ScreenWidth + x];

    // the troop count's first number: the boarders' squads while boarders are aboard
    static int CountOf(Color[] px, Rectangle housing, Color color)
    {
        int n = 0;
        for (int y = housing.Y + 137; y < housing.Y + 159; ++y)
            for (int x = housing.X + 37; x < housing.X + 45; ++x)
                if (At(px, x, y) == color)
                    ++n;
        return n;
    }

    [TestMethod]
    public void WhileBoardersAreAboardThePanelShowsTheIntrudersAndTheGridButtonSwitchesToTheModules()
    {
        Squad("Space Marine", Player);
        Assert.IsFalse(Panel.ShowsIntruders, "no boarders aboard: the module picture");

        Troop boarders = Squad("Space Marine", Enemy);
        Assert.IsTrue(Panel.ShowsIntruders, "boarders aboard: the Intruders view");

        ClickGridButton();
        Assert.IsFalse(Panel.ShowsIntruders, "the grid button switches to the modules");
        ClickGridButton();
        Assert.IsTrue(Panel.ShowsIntruders, "and back");
        ClickGridButton();

        Ship.RemoveAnyTroop(boarders);
        RenderPanel();
        Assert.IsTrue(Panel.GridButton.IsToggled, "the clicks while boarded left the module grid on");
        Squad("Space Marine", Enemy);
        Assert.IsTrue(Panel.ShowsIntruders, "a new boarding opens on the Intruders view");

        ClickGridButton();
        Select(SpawnShip("TEST_Heavy Carrier mk1", Player, new Vector2(5000f)));
        Select(Ship);
        Assert.IsTrue(Panel.ShowsIntruders, "a ship selected again shows the Intruders view");
    }

    [TestMethod]
    public void ThePanelDrawsTheIntrudersViewInPlaceOfTheModulePicture()
    {
        Squad("Space Marine", Player);
        Squad("Space Marine", Enemy);
        Squad("Space Marine", Enemy);
        SetDefenses(Ship, 1f);
        Ship.CountBoardingSides();
        Rectangle sq = Panel.ShipInfoRect;
        int x = sq.X + 23, y = sq.Y + ShipInfoUIElement.IntrudersBarY + 8;

        Assert.AreEqual(ShipInfoUIElement.IntrudersRed, At(RenderPanel(), x, y), "the boarders' end of the tug of war, where the module picture was");
        ClickGridButton();
        Assert.AreNotEqual(ShipInfoUIElement.IntrudersRed, At(RenderPanel(), x, y), "the module picture again");
    }

    [TestMethod]
    public void TheBoardersStrengthIsWeighedAgainstTheCrewsInfantryAloneEvenPaused()
    {
        Troop crew = Squad("Space Marine", Player);
        Squad("Spider Tank", Player);
        Troop boarders = Squad("Space Marine", Enemy);

        UState.Objects.Update(FixedSimTime.Zero);

        AssertEqual(0.001f, boarders.Strength, Ship.BoardersStrength, "the boarders' strength");
        AssertEqual(Enemy, Ship.BoardersEmpire, "and their empire");
        AssertEqual(0.001f, crew.Strength, Ship.CrewStrength, "against the crew's infantry, the vehicle aboard left out");
    }

    [TestMethod]
    public void TheBoardingSidesAreWeighedAgainOnlyOnceASecond()
    {
        Squad("Space Marine", Player);
        Troop boarders = Squad("Space Marine", Enemy);
        Ship.UpdateBoardingCount(0f);
        float first = Ship.BoardersStrength;
        AssertGreaterThan(first, 0f, "setup: boarding starts with a count at once");
        foreach (TroopUnit unit in boarders.Units)
            unit.HP *= 0.5f;

        Ship.UpdateBoardingCount(0.5f);
        AssertEqual(first, Ship.BoardersStrength, "half a second on it shows the last count (3943)");
        Ship.UpdateBoardingCount(0.6f);
        Assert.IsTrue(Ship.BoardersStrength < first, "a second on it weighs the wounded boarders again");
    }

    [TestMethod]
    public void TheTugOfWarPullsTheBoardersFromTheLeftAgainstTheShadedDefensesAndTheCrew()
    {
        Squad("Space Marine", Player);
        Squad("Space Marine", Enemy);
        Squad("Space Marine", Enemy);
        SetDefenses(Ship, Ship.BoardingDefenseMax * 0.5f);
        Ship.CountBoardingSides();
        float boarders = Ship.BoardersStrength, crew = Ship.CrewStrength, defenses = Ship.CurrentMechanicalBoardingDefense;

        Color[] px = RenderSprites(GameBase.ScreenWidth, GameBase.ScreenHeight, b => Panel.DrawIntruders(b, Ship));

        Rectangle sq = Panel.ShipInfoRect;
        int left = sq.X + 21, width = sq.Width - 15, y = sq.Y + ShipInfoUIElement.IntrudersBarY + 8;
        float total = boarders + defenses + crew;
        int boardersEnd = left + (int)(width * boarders / total);
        int defensesEnd = boardersEnd + (int)(width * defenses / total);
        Assert.AreEqual(ShipInfoUIElement.IntrudersRed, At(px, left + 2, y), "the boarders from the left, in red");
        Assert.AreEqual(ShipInfoUIElement.IntrudersGreen, At(px, left + width - 2, y), "the crew at the right end, in green");
        Color shaded = At(px, (boardersEnd + defensesEnd) / 2, y);
        Assert.IsTrue(shaded.G < ShipInfoUIElement.IntrudersGreen.G && shaded.G > shaded.R,
                      "the defenses between them, next to the middle, in a darker green");

        int barY = sq.Y + ShipInfoUIElement.IntrudersDefensesY + 18, barWidth = sq.Width - 24;
        int filled = left + (int)(barWidth * 0.5f);
        Assert.AreNotEqual(At(px, filled - 3, barY), At(px, filled + 3, barY), "the defenses' bar is filled to the half of them that stands");
        Assert.AreEqual(At(px, filled + 3, barY), At(px, left + barWidth - 2, barY), "and empty beyond it");
    }

    [TestMethod]
    public void TheSidesAreColoredByWhoseSideThePlayerIsOn()
    {
        CreateThirdMajorEmpire();
        Color red = ShipInfoUIElement.IntrudersRed, green = ShipInfoUIElement.IntrudersGreen;

        Panel.IntrudersColors(Enemy, Player, out Color boarders, out Color defenders);
        Assert.IsTrue(boarders == red && defenders == green, "the player's ship boarded: boarders red, defenders green");
        Panel.IntrudersColors(Player, Enemy, out boarders, out defenders);
        Assert.IsTrue(boarders == green && defenders == red, "the player boarding: boarders green, defenders red");
        Panel.IntrudersColors(Enemy, ThirdMajor, out boarders, out defenders);
        Assert.IsTrue(boarders == red && defenders == ShipInfoUIElement.IntrudersNeutral, "two others: boarders red, defenders gray");

        FieldSetup.Ally(Player, ThirdMajor);
        Panel.IntrudersColors(Enemy, ThirdMajor, out boarders, out defenders);
        Assert.IsTrue(boarders == red && defenders == green, "the player's ally boarded: its defenders green");
        Panel.IntrudersColors(ThirdMajor, Enemy, out boarders, out defenders);
        Assert.IsTrue(boarders == green && defenders == red, "the player's ally boarding: its boarders green");
    }

    [TestMethod]
    public void TheTroopCountGivesTheBoardersSquadsFirstInTheViewsColors()
    {
        Squad("Space Marine", Player);
        Squad("Space Marine", Enemy);
        Ship.CountBoardingSides();
        Rectangle housing = Panel.Housing;
        Color[] px = RenderPanel();
        Assert.IsTrue(CountOf(px, housing, ShipInfoUIElement.IntrudersRed) > 0, "the player's ship boarded: the boarders' count first, in red");

        Ship theirs = SpawnShip("TEST_Heavy Carrier mk1", Enemy, new Vector2(8000f));
        theirs.KillAllTroops();
        Squad("Space Marine", Enemy, theirs);
        Squad("Space Marine", Player, theirs);
        theirs.CountBoardingSides();
        Select(theirs);
        px = RenderPanel();
        Assert.IsTrue(CountOf(px, housing, ShipInfoUIElement.IntrudersGreen) > 0, "the player boarding: the boarders' count first, in green");
        Assert.AreEqual(0, CountOf(px, housing, ShipInfoUIElement.IntrudersRed), "not the crew's in red");
    }
}
