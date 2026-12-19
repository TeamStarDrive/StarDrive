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
/// The planet's field view on the combat screen. A left click on the grid of a planet with squads or a fight opens it,
/// and it opens by itself when the combat screen opens during a fight; the view fills the room right of the side panels
/// at the field's shape, seen in perspective: the field's far edge is 80% of its near edge and everything on it is
/// drawn smaller toward the back. Escape, a right click or its close button closes it without closing the combat
/// screen. Clicks on the view stay on it, but a cursor merely resting on it leaves the keys to the rest of the game,
/// and while a squad is dragged from orbit the view hides.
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

    Troop Place(string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    void Fight()
    {
        Place("Space Marine", Enemy);
        Place("Space Marine", Player);
        Assert.IsTrue(GroundFight.HasFight(Homeworld), "setup: the planet has a fight");
    }

    PlanetGridSquare BuildingTile(bool underView)
    {
        PlanetGridSquare built = Homeworld.TilesList.FirstOrDefault(t => t.BuildingOnTile && View.Rect.HitTest(t.ClickRect.CenterF) == underView);
        return built ?? Troops.FieldSetup.PlaceBuilding(Homeworld,
            Homeworld.TilesList.First(t => t.NoBuildingOnTile && View.Rect.HitTest(t.ClickRect.CenterF) == underView));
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
        Assert.AreEqual(1200f / ZoomedTileView.Width, scale, 0.001f, "the field and its side room across the room's width");
        Assert.IsTrue(view.Y >= wide.Y, "and it stays below the title");

        var tall = new RectF(480, 130, 2400, 897);
        view = ZoomedTileView.Fit(tall, out scale);
        Assert.AreEqual(tall.H, view.H, 0.01f, "where the room is wide and low, the view takes its whole height");
        Assert.IsTrue(view.W < tall.W, "and less than its width");
        Assert.AreEqual(view.X - tall.X, tall.Right - view.Right, 0.01f, "in the middle of the room");
        Assert.AreEqual(view.W / view.H, ZoomedTileView.Width / ZoomedTileView.Depth, 0.0001f, "at the field's shape");
    }

    [TestMethod]
    public void TheFieldIs250By120WithAStagingArea50WideAtItsLeft()
    {
        Assert.AreEqual(250f, GroundFight.FieldWidth, "the field is 250 units across");
        Assert.AreEqual(50f, GroundFight.StagingWidth, "the staging area the left 50 of it");
        Assert.AreEqual(200f, GroundFight.BattleWidth, "the battlefield the other 200");
        Assert.AreEqual(120f, GroundFight.FieldDepth, "and 120 deep");
        Assert.AreEqual(GroundFight.FieldWidth / 2f, ZoomedTileView.CenterX, "the view is centered on the whole field");
    }

    [TestMethod]
    public void TheFieldIsSeenInPerspectiveWithItsFarEdge80PercentOfItsNearEdge()
    {
        Vector2 backLeft = View.FieldToScreen(0f, 0f);
        Vector2 backRight = View.FieldToScreen(GroundFight.FieldWidth, 0f);
        Vector2 frontLeft = View.FieldToScreen(0f, GroundFight.FieldDepth);
        Vector2 frontRight = View.FieldToScreen(GroundFight.FieldWidth, GroundFight.FieldDepth);
        Assert.AreEqual(View.Field.W, frontRight.X - frontLeft.X, 0.01f, "the near edge spans the field's whole width");
        Assert.AreEqual(View.Field.X, frontLeft.X, 0.01f, "from its left");
        Assert.AreEqual(0.8f * View.Field.W, backRight.X - backLeft.X, 0.01f, "the far edge is 80% of the near edge");
        Assert.AreEqual(View.Field.CenterX, (backLeft.X + backRight.X) / 2f, 0.01f, "and centered over it");
        Assert.AreEqual(View.Field.Y, backLeft.Y, 0.01f, "the far edge is the field's top");
        Assert.AreEqual(View.Field.Bottom, frontLeft.Y, 0.01f, "the near edge its bottom");
        Assert.AreEqual(GroundFight.FieldDepth * 0.875f * View.Scale, View.Field.H, 0.01f, "the field shows 0.875 of its depth");

        Vector2 middle = View.FieldToScreen(ZoomedTileView.CenterX, GroundFight.MiddleY);
        Assert.AreEqual(View.Field.CenterX, middle.X, 0.01f, "the field's middle is the outline's middle across");
        Assert.AreEqual(View.Field.CenterY, middle.Y, 0.01f, "and halfway down, depth running evenly");
        Assert.AreEqual(0.9f * View.Scale, View.ScaleAt(GroundFight.MiddleY), 0.0001f, "where things are drawn at 90%");

        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.AreEqual(0.8f * View.UnitSizeAt(marine, GroundFight.FieldDepth), View.UnitSizeAt(marine, 0f), 0.0001f,
                        "a unit at the far edge is drawn at 80% of its size at the near edge");
        Assert.AreEqual(ZoomedTileView.DrawSizeOf(marine) * View.Scale, View.UnitSizeAt(marine, GroundFight.FieldDepth), 0.0001f,
                        "and at the near edge at its full size");
    }

    [TestMethod]
    public void AClickOnTheGridOpensTheFieldOfAPlanetWithSquadsAndStillSelectsTheBuildingClicked()
    {
        PlanetGridSquare tile = BuildingTile(underView: false);
        ClickAt(tile.ClickRect.CenterF);
        Assert.IsFalse(View.IsOpen, "a planet with no squad and no fight opens nothing");
        Assert.AreSame(tile, Screen.ActiveTile, "setup: the building is selected for the left panel");

        Place("Space Marine", Player);
        ClickAt(tile.ClickRect.CenterF);
        Assert.IsTrue(View.IsOpen, "with a squad on the planet the field opens, though it has no fight");
        Assert.AreSame(tile, Screen.ActiveTile, "and the building stays selected");
    }

    [TestMethod]
    public void TheFieldOpensByItselfWhenTheCombatScreenOpensDuringAFight()
    {
        Assert.IsFalse(View.IsOpen, "setup: a quiet planet's screen opens on the grid");
        Fight();
        var screen = new CombatScreen(Universe, Homeworld);
        Assert.IsTrue(screen.ZoomedTile.IsOpen, "during a fight the screen opens on the field");
    }

    [TestMethod]
    public void EscapeARightClickOrTheCloseButtonClosesTheViewAndNotTheCombatScreen()
    {
        Fight();
        View.Open();
        PressKey(Keys.Escape);
        Assert.IsFalse(View.IsOpen, "Escape closes the view");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open();
        ClickAt(new Vector2(View.Rect.X + View.Rect.W / 2f, View.Rect.Bottom - 5f), right: true);
        Assert.IsFalse(View.IsOpen, "a right click closes it");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open();
        ClickAt(new Vector2(View.Rect.Right - 14f, View.Rect.Y + 14f));
        Assert.IsFalse(View.IsOpen, "its close button closes it");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        PressKey(Keys.Escape);
        Assert.IsTrue(Screen.IsExiting, "with the view closed, Escape closes the combat screen as before");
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
        Fight();
        PlanetGridSquare under = BuildingTile(underView: true);
        View.Open();

        ClickAt(under.ClickRect.CenterF);
        Assert.IsTrue(View.IsOpen, "a click on the view keeps it open");
        Assert.IsNull(Screen.ActiveTile, "and does not reach the building under it");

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
    public void WhileASquadIsDraggedFromOrbitTheViewHidesAndItComesBackWhenTheButtonIsUp()
    {
        Fight();
        PlanetGridSquare under = BuildingTile(underView: true);
        View.Open();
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
            Assert.IsNull(hovered.GetValue(Screen), "and the view is back over the grid");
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
