using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// The zoomed tile view on the combat screen. A left click on a tile with a fight opens it, and still selects the
/// squad under the cursor; the view fills the room right of the side panels at the field's shape, on the tile's own
/// piece of the planet picture, cropped at the top and bottom and seen in perspective: the field's far edge
/// is 80% of its near edge and everything on it is drawn smaller toward the back. Escape, a right click or its close
/// button closes it without closing the combat screen; W, A, S and D (or the arrow keys) move it to the next tile, and
/// any tile clicked on its small grid opens in its place; pointing at the small grid shows a tooltip that links the
/// Ground Battle Codex entry. Clicks on the view stay on it, but a cursor merely resting on it leaves the keys to the
/// rest of the game, and while a squad is dragged from orbit the view hides.
/// </summary>
[TestClass]
public class ZoomedTileViewTests : StarDriveTest
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;

    public ZoomedTileViewTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void ClickAt(Vector2 at, bool right = false)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Update();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            Screen.HandleInput(Universe.Input);
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            Update();
            Screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Update();
        }
    }

    void PressKey(Keys key)
    {
        try
        {
            MockInput.KeysDown.Add(key);
            Update();
            Screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.KeysDown.Clear();
            Update();
        }
    }

    PlanetGridSquare Tile(int x, int y) => Homeworld.GetTileByCoordinates(x, y);

    Troop Place(string troopType, Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: {troopType} of {owner.Name} is on the tile");
        return troop;
    }

    PlanetGridSquare FightOn(PlanetGridSquare tile)
    {
        Place("Space Marine", Enemy, tile);
        Place("Space Marine", Player, tile);
        Assert.IsTrue(TileFight.HasFight(tile, Homeworld), "setup: the tile has a fight");
        return tile;
    }

    PlanetGridSquare QuietTile(System.Func<PlanetGridSquare, bool> where = null)
    {
        return Homeworld.TilesList.First(t => t.NothingOnTile && (where == null || where(t)));
    }

    Rectangle GridRect => (Rectangle)typeof(CombatScreen).GetField("GridRect", Private).GetValue(Screen);

    [TestMethod]
    public void TheViewFillsTheRoomRightOfThePanelsAtTheFieldsShape()
    {
        var wide = new RectF(470, 130, 1200, 867);
        RectF view = ZoomedTileView.Fit(wide, out float scale);
        Assert.AreEqual(1200f, view.W, 0.01f, "at 1680 x 1050 the view takes the room's whole width");
        Assert.AreEqual(wide.X, view.X, 0.01f, "from the panels");
        Assert.AreEqual(wide.Bottom, view.Bottom, 0.01f, "its bottom on the grid's");
        Assert.AreEqual(1200f / 212f, scale, 0.001f, "about 5.7 px for each unit of the field");
        Assert.IsTrue(view.Y >= wide.Y, "and it stays below the title");

        var tall = new RectF(480, 130, 1600, 897);
        view = ZoomedTileView.Fit(tall, out scale);
        Assert.AreEqual(tall.H, view.H, 0.01f, "where the room is wide and low, the view takes its whole height");
        Assert.IsTrue(view.W < tall.W, "and less than its width");
        Assert.AreEqual(view.X - tall.X, tall.Right - view.Right, 0.01f, "in the middle of the room");
        Assert.AreEqual(view.W / view.H, ZoomedTileView.Width / ZoomedTileView.Depth, 0.0001f, "at the field's shape");
    }

    [TestMethod]
    public void TheFieldIs200By120AndUnitsKeepTheSizeOnScreenTheyHadOnAFieldHalfAsBig()
    {
        Assert.AreEqual(200f, TileFight.FieldWidth, "the field is 200 units across");
        Assert.AreEqual(120f, TileFight.FieldDepth, "and 120 deep");

        var room = new RectF(480, 130, 1200, 2000);
        ZoomedTileView.Fit(room, out float scale);
        float oldScale = 1200f / 106f;
        Assert.AreEqual(3.375f * oldScale, ZoomedTileView.FrameSize * scale, 0.01f,
                        "a unit's frame takes as many pixels as its 3.375 units did on the 100 by 60 field");
        Assert.AreEqual(0.79f * oldScale, ZoomedTileShots.ShotHeight * scale, 0.02f, "and so does its chest height");
        Assert.AreEqual(1.125f * oldScale, ZoomedTileView.BarWidth * scale, 0.01f, "and its health bar");
        Assert.AreEqual(3f * oldScale, ZoomedTileShots.MissOffset * scale, 0.01f, "and a miss lands as far beside it");
        Assert.AreEqual(62.5f * oldScale, ZoomedTileView.Depth * scale, 0.01f,
                        "the view keeps its margins, while the field in perspective shows 0.875 of its depth");
        Assert.AreEqual(4f * oldScale / 2f, ZoomedTileShots.TracerLength * scale, 0.01f,
                        "while a projectile, still 4 units long, draws at half the size it had");
    }

    [TestMethod]
    public void TheFieldShowsItsTilesPieceOfThePlanetPictureUnsquashedAndCroppedTopAndBottom()
    {
        const float width = 960f, height = 540f;
        const float tileWidth = width / 7f, tileHeight = height / 5f;
        PlanetGridSquare tile = Tile(3, 2);
        Vector2 PictureAt(float x, float y) => ZoomedTileView.PictureOf(tile, width, height, x, y);

        Vector2 left = PictureAt(0f, TileFight.MiddleY);
        Vector2 right = PictureAt(TileFight.FieldWidth, TileFight.MiddleY);
        Assert.AreEqual(3 * tileWidth, left.X, 0.01f, "the field's left edge is the tile's left edge in the picture");
        Assert.AreEqual(4 * tileWidth, right.X, 0.01f, "its right edge the tile's right edge");
        Assert.AreEqual(2.5f * tileHeight, left.Y, 0.01f, "and its middle the tile's middle");

        Vector2 back = PictureAt(TileFight.MiddleX, 0f);
        Vector2 front = PictureAt(TileFight.MiddleX, TileFight.FieldDepth);
        Assert.AreEqual((right.X - left.X) / TileFight.FieldWidth, (front.Y - back.Y) / TileFight.FieldDepth, 0.0001f,
            "a unit of depth is as long in the picture as a unit across");
        Assert.IsTrue(back.Y > 2 * tileHeight && front.Y < 3 * tileHeight,
            "so the field shows the middle of the tile's piece, cropped at its top and bottom");
    }

    [TestMethod]
    public void TheFieldIsSeenInPerspectiveWithItsFarEdge80PercentOfItsNearEdge()
    {
        Vector2 backLeft = View.FieldToScreen(0f, 0f);
        Vector2 backRight = View.FieldToScreen(TileFight.FieldWidth, 0f);
        Vector2 frontLeft = View.FieldToScreen(0f, TileFight.FieldDepth);
        Vector2 frontRight = View.FieldToScreen(TileFight.FieldWidth, TileFight.FieldDepth);
        Assert.AreEqual(View.Field.W, frontRight.X - frontLeft.X, 0.01f, "the near edge spans the field's whole width");
        Assert.AreEqual(View.Field.X, frontLeft.X, 0.01f, "from its left");
        Assert.AreEqual(0.8f * View.Field.W, backRight.X - backLeft.X, 0.01f, "the far edge is 80% of the near edge");
        Assert.AreEqual(View.Field.CenterX, (backLeft.X + backRight.X) / 2f, 0.01f, "and centered over it");
        Assert.AreEqual(View.Field.Y, backLeft.Y, 0.01f, "the far edge is the field's top");
        Assert.AreEqual(View.Field.Bottom, frontLeft.Y, 0.01f, "the near edge its bottom");
        Assert.AreEqual(TileFight.FieldDepth * 0.875f * View.Scale, View.Field.H, 0.01f, "the field shows 0.875 of its depth");

        Vector2 middle = View.FieldToScreen(TileFight.MiddleX, TileFight.MiddleY);
        Assert.AreEqual(View.Field.CenterX, middle.X, 0.01f, "the field's middle is the outline's middle across");
        Assert.AreEqual(View.Field.CenterY, middle.Y, 0.01f, "and halfway down, depth running evenly");
        Assert.AreEqual(0.9f * View.Scale, View.ScaleAt(TileFight.MiddleY), 0.0001f, "where things are drawn at 90%");

        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.AreEqual(0.8f * View.UnitSizeAt(marine, TileFight.FieldDepth), View.UnitSizeAt(marine, 0f), 0.0001f,
                        "a unit at the far edge is drawn at 80% of its size at the near edge");
        Assert.AreEqual(ZoomedTileView.DrawSizeOf(marine) * View.Scale, View.UnitSizeAt(marine, TileFight.FieldDepth), 0.0001f,
                        "and at the near edge at its full size");
    }

    [TestMethod]
    public void AClickAnywhereInATilesCellFindsThatTileAndOneOnALineFindsNone()
    {
        for (int i = 0; i < Homeworld.TilesList.Count; ++i)
        {
            PlanetGridSquare tile = Homeworld.TilesList[i];
            Assert.AreSame(tile, Screen.TileAt(tile.ClickRect.CenterF), $"the middle of tile {tile.X}, {tile.Y}");
        }

        Rectangle grid = GridRect;
        float rowTwo = grid.Y + 167.5f;
        Assert.AreSame(Tile(3, 2), Screen.TileAt(new Vector2(grid.X + 639.5f, rowTwo)), "setup: the middle of tile 3, 2");
        int lineX = -1;
        for (int x = 639; x > 500; --x)
        {
            if (Screen.TileAt(new Vector2(grid.X + x + 0.5f, rowTwo)) == null)
            {
                lineX = x;
                break;
            }
        }
        Assert.IsTrue(lineX > 0, "there is a line left of tile 3, 2");
        Assert.AreSame(Tile(2, 2), Screen.TileAt(new Vector2(grid.X + lineX - 10.5f, rowTwo)), "past the line is tile 2, 2");
        Assert.IsNull(Screen.TileAt(new Vector2(grid.X + 639.5f, grid.Y + 0.5f)), "the grid's top line is no tile");
        Assert.IsNull(Screen.TileAt(new Vector2(grid.X - 5f, rowTwo)), "nor is anything off the grid");
    }

    [TestMethod]
    public void AClickOnAFightingTileOpensItsViewAndStillSelectsTheSquadUnderTheCursor()
    {
        PlanetGridSquare tile = FightOn(QuietTile());
        Troop squad = tile.TroopsHere[1];
        squad.SetCombatScreenRect(tile, 64);
        Assert.AreSame(tile, Screen.TileAt(squad.ClickRect.CenterF), "setup: the squad stands in the tile's cell");

        ClickAt(squad.ClickRect.CenterF);
        Assert.AreSame(tile, View.Tile, "the fight opens");
        Assert.AreSame(tile, Screen.ActiveTile, "and the tile is selected for the left panel");
    }

    [TestMethod]
    public void AClickOnATileWithoutAFightOpensNothing()
    {
        PlanetGridSquare tile = QuietTile();
        Place("Space Marine", Player, tile);
        ClickAt(tile.ClickRect.CenterF);
        Assert.IsFalse(View.IsOpen, "a tile with only the player's squad opens nothing");

        PlanetGridSquare empty = QuietTile();
        ClickAt(empty.ClickRect.CenterF);
        Assert.IsFalse(View.IsOpen, "nor does an empty one");
    }

    [TestMethod]
    public void EscapeARightClickOrTheCloseButtonClosesTheViewAndNotTheCombatScreen()
    {
        PlanetGridSquare tile = FightOn(QuietTile());
        View.Open(tile);
        PressKey(Keys.Escape);
        Assert.IsFalse(View.IsOpen, "Escape closes the view");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open(tile);
        ClickAt(new Vector2(View.Rect.X + View.Rect.W / 2f, View.Rect.Bottom - 5f), right: true);
        Assert.IsFalse(View.IsOpen, "a right click closes it");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open(tile);
        ClickAt(new Vector2(View.Rect.Right - 14f, View.Rect.Y + 14f));
        Assert.IsFalse(View.IsOpen, "its close button closes it");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        PressKey(Keys.Escape);
        Assert.IsTrue(Screen.IsExiting, "with the view closed, Escape closes the combat screen as before");
    }

    [TestMethod]
    public void WASDAndTheArrowKeysMoveTheViewToTheNextTileAndStopAtTheEdge()
    {
        View.Open(FightOn(Tile(3, 2)));
        PressKey(Keys.D);
        Assert.AreSame(Tile(4, 2), View.Tile, "D moves right, to a tile without a fight too");
        PressKey(Keys.S);
        Assert.AreSame(Tile(4, 3), View.Tile, "S moves down");
        PressKey(Keys.A);
        Assert.AreSame(Tile(3, 3), View.Tile, "A moves left");
        PressKey(Keys.W);
        Assert.AreSame(Tile(3, 2), View.Tile, "W moves up");
        PressKey(Keys.Up);
        PressKey(Keys.Up);
        Assert.AreSame(Tile(3, 0), View.Tile, "the arrow keys move it too");
        PressKey(Keys.W);
        Assert.AreSame(Tile(3, 0), View.Tile, "and at the grid's edge it stays");
        Assert.IsFalse(Screen.IsExiting, "the keys leave the combat screen open");
    }

    [TestMethod]
    public void AnyTileClickedOnTheSmallGridOpensInPlaceOfTheOpenOne()
    {
        PlanetGridSquare first = FightOn(QuietTile());
        PlanetGridSquare second = FightOn(QuietTile());
        PlanetGridSquare quiet = QuietTile();
        View.Open(first);

        ClickAt(View.MiniCell(second.X, second.Y).Center);
        Assert.AreSame(second, View.Tile, "the other fight opens");
        ClickAt(View.MiniCell(quiet.X, quiet.Y).Center);
        Assert.AreSame(quiet, View.Tile, "and so does a tile without a fight");
        ClickAt(View.Field.Center);
        Assert.AreSame(quiet, View.Tile, "a click off the small grid keeps the open tile");
    }

    [TestMethod]
    public void PointingAtTheSmallGridExplainsItAndLinksTheGroundBattleEntry()
    {
        View.Open(FightOn(QuietTile()));
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            ToolTip.Clear();
            MockInput.MousePos = View.Field.Center;
            Update();
            Screen.HandleInput(Universe.Input);
            Assert.IsNull(ToolTip.GetActiveCodexUid(), "setup: no tooltip over the field");

            MockInput.MousePos = View.MiniCell(0, 0).Center;
            Update();
            Screen.HandleInput(Universe.Input);
            AssertEqual("ground_combat_battle", ToolTip.GetActiveCodexUid(),
                        "the small grid's tooltip opens the Ground Battle entry with F1");
        }
        finally
        {
            ToolTip.Clear();
            MockInput.MousePos = mouseBefore;
            Update();
        }
    }

    [TestMethod]
    public void OnTheCombatScreenTheViewSitsRightOfTheInOrbitListOnTheGridsBottom()
    {
        var orbit = (UIElementV2)typeof(CombatScreen).GetField("OrbitSL", Private).GetValue(Screen);
        Assert.IsTrue(View.Rect.X > orbit.Rect.Right, "right of the In Orbit list");
        Assert.IsTrue(View.Rect.Right <= Screen.ScreenWidth, "within the screen");
        Assert.AreEqual(GridRect.Bottom, View.Rect.Bottom, 0.01f, "with its bottom on the grid's");
    }

    [TestMethod]
    public void ClicksOnTheViewStayOnItButHoveringItLeavesTheKeysToTheRestOfTheGame()
    {
        PlanetGridSquare open = FightOn(QuietTile(t => !View.Rect.HitTest(t.ClickRect.CenterF)));
        PlanetGridSquare under = FightOn(QuietTile(t => View.Rect.HitTest(t.ClickRect.CenterF)
                                                     && !View.MiniGrid.HitTest(t.ClickRect.CenterF)));
        View.Open(open);

        ClickAt(under.ClickRect.CenterF);
        Assert.AreSame(open, View.Tile, "a click on the view does not reach the fight under it");

        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = under.ClickRect.CenterF;
            Update();
            Update();
            Assert.IsFalse(Screen.HandleInput(Universe.Input),
                "the cursor resting on the view takes no input, so the empire's hotkeys still work");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Update();
        }
    }

    [TestMethod]
    public void OpeningAFightByAClickOffItsSquadsClearsTheSelectionAsAnyEmptyClickDoes()
    {
        PlanetGridSquare first = FightOn(QuietTile(t => !View.Rect.HitTest(t.ClickRect.CenterF)));
        PlanetGridSquare second = FightOn(QuietTile(t => !View.Rect.HitTest(t.ClickRect.CenterF)));
        Troop squad = first.TroopsHere[1];
        squad.SetCombatScreenRect(first, 64);
        ClickAt(squad.ClickRect.CenterF);
        Assert.AreSame(first, Screen.ActiveTile, "setup: the first tile's squad is selected");

        ClickAt(second.ClickRect.CenterF);
        Assert.AreSame(second, View.Tile, "the second fight opens");
        Assert.IsNull(Screen.ActiveTile, "and the first tile's squad is no longer selected, as on any click off a squad");
    }

    [TestMethod]
    public void WhileASquadIsDraggedFromOrbitTheViewHidesAndItComesBackWhenTheButtonIsUp()
    {
        PlanetGridSquare open = FightOn(QuietTile(t => !View.Rect.HitTest(t.ClickRect.CenterF)));
        PlanetGridSquare under = FightOn(QuietTile(t => View.Rect.HitTest(t.ClickRect.CenterF)
                                                     && !View.MiniGrid.HitTest(t.ClickRect.CenterF)));
        View.Open(open);
        FieldInfo dragging = typeof(CombatScreen).GetField("IsDraggingTroop", Private);
        FieldInfo hovered = typeof(CombatScreen).GetField("HoveredSquare", Private);
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = under.ClickRect.CenterF;
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            Update();
            dragging.SetValue(Screen, true);
            Screen.HandleInput(Universe.Input);
            Assert.AreSame(under, hovered.GetValue(Screen), "while the squad is dragged, the tile under the view is the one pointed at");

            MockInput.LeftMouse = ButtonState.Released;
            Update();
            Screen.HandleInput(Universe.Input);
            Assert.IsFalse((bool)dragging.GetValue(Screen), "with the button up the drag is over, even if the list never ended it");
            Assert.IsNull(hovered.GetValue(Screen), "and the view is back over the tile");
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Update();
        }

        PressKey(Keys.Escape);
        Assert.IsFalse(View.IsOpen, "Escape closes the view again");
        Assert.IsFalse(Screen.IsExiting, "not the combat screen");
    }
}
