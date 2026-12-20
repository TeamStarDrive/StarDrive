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
/// The planet's field on the combat screen. At peace the screen shows the tile grid beside its side panels; it switches
/// to the field by itself when a fight starts on the planet or when it opens during one, and only then: a click on the
/// grid selects the building under it (3310, 3314). The field is drawn over the whole screen under a bar, fitted to the
/// screen (3299, 3311); the mouse wheel zooms it toward the pointer, a little a notch, up to twice and back to the
/// whole field, and a zoomed field moves by dragging it, also off the field, or with WASD or the arrow keys while the
/// combat screen has the input, never past its edges (3334). It is seen in perspective: its far edge is 80% of its near edge and everything
/// on it is drawn smaller toward the back. Over the field the side panels fold into the bar: Land All, Launch All,
/// Bombard and an In Orbit button that drops the In Orbit list under it. A right click or the field's close button
/// brings back the grid and its panels without closing the combat screen, and the field stays closed until the
/// next fight starts; once the fight is over it stays 2 s, then goes back to the grid by itself. Each switch takes
/// 0.9 s: the planet's map and its grid fade out as the field fades in, at the same time, rising into place, and back
/// the other way, the field fading as it sinks, the panels and the bar changing places halfway (3385, 3390, 3391). Escape leaves the combat screen for the universe,
/// on the field as from the grid (3319). Clicks on the field stay on it, but a cursor merely
/// resting on it leaves the keys to the rest of the game. A squad in orbit lands by a double click on it in the In Orbit
/// list; it is not dragged out of the list, since where it is dropped does not matter on the field (3315).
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

    void CloseWithRightClick()
        => ClickAt(new Vector2(View.Rect.X + View.Rect.W / 2f, View.Rect.Bottom - 5f), right: true);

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

    void Scroll(Vector2 at, int notches)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Update();
            for (int i = 0; i < System.Math.Abs(notches); ++i)
            {
                MockInput.ScrollWheel += notches > 0 ? 120 : -120;
                Update();
                Screen.HandleInput(Universe.Input);
            }
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            MockInput.ScrollWheel = 0;
            Update();
        }
    }

    void Drag(Vector2 from, Vector2 by)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = from;
            Update();
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            Screen.HandleInput(Universe.Input);
            MockInput.MousePos = new Vector2(from.X + by.X, from.Y + by.Y);
            Update();
            Screen.DidHandleInput = true;
            Screen.Update(1 / 60f);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Update();
            Screen.Update(1 / 60f);
        }
    }

    void Hold(Keys key, int frames, bool focused = true)
    {
        try
        {
            MockInput.KeysDown.Add(key);
            for (int i = 0; i < frames; ++i)
            {
                Update();
                Screen.DidHandleInput = focused;
                Screen.Update(1 / 60f);
            }
        }
        finally
        {
            MockInput.KeysDown.Clear();
            Update();
        }
    }

    void OpenField()
    {
        Fight();
        Switch();
        Assert.IsTrue(View.IsOpen, "setup: the fight shows the field");
    }

    [TestMethod]
    public void TheWheelZoomsTheFieldTowardThePointerALittleANotchUpToTwiceAndBack()
    {
        OpenField();
        var pointer = new Vector2(View.Rect.X + View.Rect.W * 0.3f, View.Rect.Y + View.Rect.H * 0.6f);
        Scroll(pointer, 1);
        AssertEqual(0.001f, ZoomedTileView.ZoomStep, View.Zoom, "a notch zooms in a little (3334)");
        Assert.IsTrue(View.Zoomed(pointer).Distance(pointer) < 0.5f, "what was under the pointer stays under it");

        Scroll(pointer, 10);
        AssertEqual(0.001f, ZoomedTileView.MostZoom, View.Zoom, "up to twice, however far it is turned");
        Assert.IsTrue(View.Zoomed(pointer).Distance(pointer) < 0.5f, "still toward the pointer");

        Scroll(pointer, -10);
        AssertEqual(1f, View.Zoom, "turned back, it shows the whole field");
        Assert.AreEqual(Vector2.Zero, View.Pan, "as before");

        Scroll(new Vector2(View.Rect.X + 20f, View.Rect.Y - 10f), 3);
        AssertEqual(1f, View.Zoom, "the wheel off the field does not zoom it");
    }

    [TestMethod]
    public void AZoomedFieldMovesByDraggingOrWithWasdButNeverPastItsEdges()
    {
        OpenField();
        Vector2 middle = View.Rect.Center;
        Drag(middle, new Vector2(80f, 40f));
        Hold(Keys.D, 10);
        Assert.AreEqual(Vector2.Zero, View.Pan, "the whole field does not move");

        Scroll(middle, 4);
        Vector2 pan = View.Pan;
        Drag(middle, new Vector2(80f, 40f));
        AssertEqual(0.5f, pan.X + 80f, View.Pan.X, "dragging moves the zoomed field with the pointer (3334)");
        AssertEqual(0.5f, pan.Y + 40f, View.Pan.Y, "both ways");

        pan = View.Pan;
        Hold(Keys.D, 10);
        Assert.IsTrue(View.Pan.X < pan.X - 1f, "D shows more of the right");
        pan = View.Pan;
        Hold(Keys.W, 10);
        Assert.IsTrue(View.Pan.Y > pan.Y + 1f, "W more of the top");
        pan = View.Pan;
        Hold(Keys.Left, 10);
        Assert.IsTrue(View.Pan.X > pan.X + 1f, "and the arrow keys as WASD");
        pan = View.Pan;
        Hold(Keys.D, 10, focused: false);
        Assert.AreEqual(pan, View.Pan, "not while a window over the screen has the keys");

        pan = View.Pan;
        Drag(middle, new Vector2(-View.Rect.W, 0f));
        Assert.IsTrue(View.Pan.X < pan.X - 100f, "a drag goes on when the pointer leaves the field");
        View.Open();
        AssertEqual(0.001f, ZoomedTileView.MostZoom, View.Zoom, "a fight starting while the field is open keeps its zoom");

        for (int i = 0; i < 20; ++i)
            Drag(middle, new Vector2(300f, 300f));
        Assert.IsTrue(View.Zoomed(new Vector2(View.Rect.X, View.Rect.Y)).Distance(new Vector2(View.Rect.X, View.Rect.Y)) < 0.5f,
                      "dragged far, it stops at the field's top left corner");
        Hold(Keys.S, 600);
        Hold(Keys.D, 600);
        Assert.IsTrue(View.Zoomed(new Vector2(View.Rect.Right, View.Rect.Bottom)).Distance(new Vector2(View.Rect.Right, View.Rect.Bottom)) < 0.5f,
                      "and with keys at its bottom right corner");

        View.Close();
        AssertEqual(1f, View.Zoom, "closed, the field forgets its zoom");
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

    PlanetGridSquare BuildingTile()
    {
        PlanetGridSquare built = Homeworld.TilesList.FirstOrDefault(t => t.BuildingOnTile);
        return built ?? Troops.FieldSetup.PlaceBuilding(Homeworld, Homeworld.TilesList.First(t => t.NoBuildingOnTile));
    }

    T Member<T>(string name) => (T)typeof(CombatScreen).GetField(name, Private).GetValue(Screen);

    void Step() => Screen.Update(1 / 60f);

    void StepFor(float seconds)
    {
        for (float t = 0f; t < seconds; t += 1 / 60f)
            Step();
    }

    void Switch() => StepFor(CombatScreen.SwitchTime + 0.05f);

    static bool Inside(UIElementV2 inner, UIElementV2 outer)
        => inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    [TestMethod]
    public void TheViewFitsItsRoomAtTheFieldsShape()
    {
        var wide = new RectF(470, 130, 1200, 867);
        RectF view = ZoomedTileView.Fit(wide, out float scale);
        Assert.AreEqual(1200f, view.W, 0.01f, "where the room is narrow for the field, the view takes its whole width");
        Assert.AreEqual(wide.X, view.X, 0.01f, "from its left");
        Assert.AreEqual(wide.Bottom, view.Bottom, 0.01f, "its bottom on the room's");
        Assert.AreEqual(1200f / ZoomedTileView.Width, scale, 0.001f, "the field and its side room across the room's width");
        Assert.IsTrue(view.Y >= wide.Y, "and it stays inside the room");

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
    public void TheFieldFillsTheScreenUnderTheBarFittedToItWithNoScrolling()
    {
        var room = new RectF(CombatScreen.BarLeft, CombatScreen.FieldTop, Screen.ScreenWidth - 2f * CombatScreen.BarLeft,
                             Screen.ScreenHeight - CombatScreen.FieldTop - CombatScreen.BarLeft);
        RectF fitted = ZoomedTileView.Fit(room, out float scale);
        Assert.AreEqual(fitted, View.Rect, "the field takes the screen under the bar, at the field's shape");
        Assert.AreEqual(scale, View.Scale, 0.0001f, "at the scale that fits it");
        Assert.IsTrue(CombatScreen.FieldTop >= Screen.BarRect.Bottom, "its room starts under the bar, so on any screen the field is under it");
        Assert.IsTrue(View.Rect.Bottom <= Screen.ScreenHeight, "and its near edge is on the screen");
        Assert.IsTrue(View.FieldToScreen(0f, GroundFight.FieldDepth).X >= 0f, "the staging area's near corner is on the screen");
        Assert.IsTrue(View.FieldToScreen(GroundFight.FieldWidth, GroundFight.FieldDepth).X <= Screen.ScreenWidth,
                      "and the battlefield's, so the whole field shows with no scrolling");

        ZoomedTileView.Fit(new RectF(CombatScreen.BarLeft, CombatScreen.FieldTop, 1920f - 2f * CombatScreen.BarLeft,
                                     1080f - CombatScreen.FieldTop - CombatScreen.BarLeft), out float hd);
        Assert.AreEqual(7.25f, hd, 0.01f, "on a 1920 x 1080 screen 7.25 px a field unit, fitted to its width");
        Assert.AreEqual(49f, ZoomedTileView.FrameSize * hd, 0.5f, "a soldier's frame 49 px");
    }

    [TestMethod]
    public void AClickOnTheGridSelectsTheBuildingAndNeverOpensTheField()
    {
        PlanetGridSquare tile = BuildingTile();
        Place("Space Marine", Player);
        ClickAt(tile.ClickRect.CenterF);
        Assert.AreSame(tile, Screen.ActiveTile, "a click on a building selects it for the left panel");
        Assert.IsFalse(View.IsOpen, "and opens no field, though the planet has a squad: the field opens only by itself");

        Fight();
        Switch();
        CloseWithRightClick();
        Step();
        Assert.IsFalse(View.IsOpen, "setup: the field is closed during a fight");
        ClickAt(tile.ClickRect.CenterF);
        Assert.IsFalse(View.IsOpen, "a click on the grid does not open it during a fight either");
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
    public void TheScreenSwitchesToTheFieldWhenAFightStartsAndBackToTheGridWhenTheFieldIsClosed()
    {
        Place("Space Marine", Player);
        Step();
        Assert.IsFalse(View.IsOpen, "a planet with a squad and no fight stays on the grid");
        Assert.IsFalse(Screen.ShowsField, "with its side panels");

        Troop raiders = Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight starts");
        Switch();
        Assert.IsTrue(View.IsOpen, "a fight starting while the screen is open switches it to the field");
        Assert.IsTrue(Screen.ShowsField, "over the whole screen");

        CloseWithRightClick();
        Step();
        Assert.IsFalse(View.IsOpen, "a right click closes it during the fight");
        Assert.IsFalse(Screen.ShowsField, "and brings back the grid");
        Step();
        Assert.IsFalse(View.IsOpen, "and it stays closed while that fight goes on");

        raiders.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        Step();
        StepFor(CombatScreen.FieldCloseDelay + 0.1f);
        Assert.IsFalse(Screen.Switching, "a field closed during the fight has nothing to go back from when it ends");
        Troop more = Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: another fight starts");
        Switch();
        Assert.IsTrue(View.IsOpen, "the next fight switches the screen to the field again");

        more.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        Step();
        Assert.IsTrue(View.IsOpen, "once the fight is over the field stays a moment");
        StepFor(CombatScreen.FieldCloseDelay + CombatScreen.SwitchTime + 0.1f);
        Assert.IsFalse(View.IsOpen, "then goes back to the grid by itself (3385)");
        Assert.IsFalse(Screen.ShowsField, "with its side panels");
    }

    [TestMethod]
    public void TheGridFadesAwayAndTheFieldFadesInRisingIntoPlaceAndBackWhenTheFightIsOver()
    {
        Place("Space Marine", Player);
        Step();
        Troop raiders = Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight starts");
        Step();
        Assert.IsTrue(Screen.Switching, "a fight starting starts the switch to the field (3390)");
        Assert.IsTrue(View.IsOpen, "the field opens at once, to take the fight's shots");
        StepFor(CombatScreen.SwitchTime * 0.3f);
        Assert.IsFalse(Screen.ShowsField, "for the switch's first half the side panels stay");
        Assert.IsTrue(Screen.GridSwitchAlpha < 1f && Screen.FieldSwitchAlpha > 0f,
                      $"the map and its grid fading away as the field fades in: {Screen.GridSwitchAlpha}, {Screen.FieldSwitchAlpha}");
        AssertEqual(0.0001f, 1f, Screen.GridSwitchAlpha + Screen.FieldSwitchAlpha, "at the same time, one as much as the other (3391)");
        StepFor(CombatScreen.SwitchTime * 0.4f);
        Assert.IsTrue(Screen.ShowsField, "past its middle the bar takes the panels' place");
        Assert.IsTrue(Screen.FieldSwitchAlpha > Screen.GridSwitchAlpha && Screen.FieldSwitchAlpha < 1f,
                      $"the field more there than the map, still fading in: {Screen.FieldSwitchAlpha}");
        AssertEqual(0.0001f, 1f, Screen.GridSwitchAlpha + Screen.FieldSwitchAlpha, "the map fading out as much as the field fades in");
        Assert.IsTrue(Screen.FieldSwitchDrop > 0f, $"from below, rising into place: {Screen.FieldSwitchDrop} px");
        StepFor(CombatScreen.SwitchTime * 0.4f);
        Assert.IsFalse(Screen.Switching, "the switch takes 0.9 s");
        AssertEqual(1f, Screen.FieldSwitchAlpha, "and leaves the field whole");
        AssertEqual(0f, Screen.FieldSwitchDrop, "in its place");

        raiders.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        Step();
        StepFor(CombatScreen.FieldCloseDelay - 0.2f);
        Assert.IsTrue(View.IsOpen, "the field stays 2 s after the fight");
        Assert.IsFalse(Screen.Switching, "before it switches back");
        StepFor(0.2f + CombatScreen.SwitchTime * 0.3f);
        Assert.IsTrue(Screen.Switching, "then the switch plays back");
        Assert.IsTrue(Screen.ShowsField, "the bar staying for its first half");
        Assert.IsTrue(Screen.FieldSwitchAlpha < 1f && Screen.FieldSwitchDrop > 0f,
                      $"the field fading as it sinks: {Screen.FieldSwitchAlpha}, {Screen.FieldSwitchDrop} px");
        StepFor(CombatScreen.SwitchTime * 0.4f);
        Assert.IsFalse(Screen.ShowsField, "past its middle the side panels come back");
        Assert.IsTrue(Screen.GridSwitchAlpha > 0f, $"and the map and its grid fade back in: {Screen.GridSwitchAlpha}");
        StepFor(CombatScreen.SwitchTime * 0.4f);
        Assert.IsFalse(Screen.Switching, "the switch back takes 0.9 s too");
        Assert.IsFalse(View.IsOpen, "and closes the field at its end");
        AssertEqual(1f, Screen.GridSwitchAlpha, "leaving the map whole");
    }

    [TestMethod]
    public void AFightStartingAgainBeforeTheFieldHasGoneTurnsTheSwitchAroundAndKeepsIt()
    {
        Troop raiders = Place("Space Marine", Enemy);
        Place("Space Marine", Player);
        Switch();
        Assert.IsTrue(View.IsOpen, "setup: the fight shows the field");
        raiders.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Step();
        StepFor(CombatScreen.FieldCloseDelay + CombatScreen.SwitchTime * 0.25f);
        Assert.IsTrue(Screen.Switching && View.IsOpen, "setup: the field is switching back");

        float before = Screen.FieldSwitchAlpha;
        Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: another fight starts");
        Step();
        Assert.IsTrue(Screen.Switching, "a fight starting again turns the switch back around (3394)");
        AssertEqual(0.05f, before, Screen.FieldSwitchAlpha, "from where it was, with no jump");
        StepFor(CombatScreen.SwitchTime / 2f);
        Assert.IsTrue(Screen.FieldSwitchAlpha > before, $"the field coming back: {Screen.FieldSwitchAlpha}");
        StepFor(CombatScreen.SwitchTime * 2f);
        Assert.IsFalse(Screen.Switching, "setup: the switch is over");
        Assert.IsTrue(View.IsOpen, "and the field stays for the new fight");
        AssertEqual(1f, Screen.FieldSwitchAlpha, "whole");
    }

    [TestMethod]
    public void EachFrameOfTheSwitchBackTheLayoutMatchesItSoDrawingNeverShowsTheInOrbitListBeforeItsUpdate()
    {
        Troop raiders = Place("Space Marine", Enemy);
        Place("Space Marine", Player);
        Switch();
        raiders.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        StepFor(CombatScreen.FieldCloseDelay + 0.05f);
        Assert.IsTrue(Screen.Switching && Screen.ShowsField, "setup: the field switches back to the grid");

        bool flipped = false;
        for (int frame = 0; frame < 70; ++frame)
        {
            Step();
            AssertEqual(Screen.FieldShown, Screen.ShowsField,
                        $"frame {frame}: the update arranges the panels for the switch as it is drawn, so drawing never changes them");
            flipped |= !Screen.ShowsField;
        }
        Assert.IsTrue(flipped, "setup: the switch back brought the side panels and the In Orbit list back");
    }

    [TestMethod]
    public void ClosingTheFieldDuringTheSwitchEndsIt()
    {
        Fight();
        Step();
        StepFor(CombatScreen.SwitchTime * 0.6f);
        Assert.IsTrue(Screen.Switching && View.IsOpen, "setup: the field is switching in");
        CloseWithRightClick();
        Step();
        Assert.IsFalse(Screen.Switching, "a right click on the field ends the switch");
        Assert.IsFalse(Screen.ShowsField, "and brings back the grid");
    }

    [TestMethod]
    public void TheScreenSoundsDistantBlastsOnlyWhileItsFightGoesOnUnpaused()
    {
        UState.Paused = false;
        Place("Space Marine", Player);
        for (int i = 0; i < 160; ++i)
            Screen.Update(0.25f);
        AssertEqual(0, Screen.RumblesPlayed, "none at peace");

        Troop raiders = Place("Space Marine", Enemy);
        for (int i = 0; i < 160; ++i)
            Screen.Update(0.25f);
        int during = Screen.RumblesPlayed;
        Assert.IsTrue(during > 2, $"a fight sounds them now and then (3384): {during} in 40 s");

        UState.Paused = true;
        for (int i = 0; i < 160; ++i)
            Screen.Update(0.25f);
        AssertEqual(during, Screen.RumblesPlayed, "none while the game is paused");

        UState.Paused = false;
        raiders.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        for (int i = 0; i < 160; ++i)
            Screen.Update(0.25f);
        AssertEqual(during, Screen.RumblesPlayed, "nor once the fight is over");
    }

    [TestMethod]
    public void OverTheFieldThePanelsFoldIntoABarAndComeBackWhenItCloses()
    {
        var landAll = Member<UIButton>("LandAll");
        var launchAll = Member<UIButton>("LaunchAll");
        var bombard = Member<UIButton>("Bombard");
        var inOrbit = Member<UIButton>("InOrbit");
        var assets = Member<UIElementV2>("AssetsPanel");
        var orbit = Member<UIElementV2>("OrbitPanel");
        var orbitList = Member<UIElementV2>("OrbitSL");
        Vector2[] homes = { landAll.Pos, launchAll.Pos, bombard.Pos, orbit.Pos };
        Assert.IsFalse(inOrbit.Visible, "setup: on the grid the In Orbit list shows beside the panels, with no button for it");

        View.Open();
        Step();
        Assert.IsTrue(Screen.ShowsField, "setup: the field is open");
        Assert.AreEqual(new Vector2(CombatScreen.BarLeft, CombatScreen.BarTop), landAll.Pos, "Land All starts the bar");
        Assert.AreEqual(new Vector2(landAll.Right + CombatScreen.BarGap, CombatScreen.BarTop), launchAll.Pos, "Launch All beside it");
        Assert.AreEqual(new Vector2(launchAll.Right + CombatScreen.BarGap, CombatScreen.BarTop), bombard.Pos, "then Bombard");
        Assert.AreEqual(new Vector2(bombard.Right + CombatScreen.BarGap, CombatScreen.BarTop), inOrbit.Pos, "then the In Orbit button");
        Assert.IsTrue(inOrbit.Visible, "which shows on the bar");
        Assert.IsFalse(assets.Visible, "the Orbital Assets panel folds away");
        Assert.IsFalse(orbit.Visible, "and the In Orbit list until its button is clicked");
        Assert.IsTrue(View.Rect.Y >= CombatScreen.FieldTop, "the field lies under the bar");
        Assert.IsTrue(Screen.FieldTitlePos.Y >= Screen.BarRect.Bottom, "and the planet's name too, clear of the bar on any screen");

        ClickAt(inOrbit.Center);
        Assert.IsTrue(orbit.Visible, "the In Orbit button drops the list");
        Assert.AreEqual(new Vector2(inOrbit.X, inOrbit.Bottom + CombatScreen.BarGap), orbit.Pos, "under the button");
        Assert.IsTrue(Inside(orbitList, orbit), "its squads with it");
        ClickAt(inOrbit.Center);
        Assert.IsFalse(orbit.Visible, "and a second click folds it again");

        CloseWithRightClick();
        Step();
        Assert.IsFalse(Screen.ShowsField, "a right click closes the field");
        Assert.AreEqual(homes[0], landAll.Pos, "Land All goes back on its panel");
        Assert.AreEqual(homes[1], launchAll.Pos, "Launch All too");
        Assert.AreEqual(homes[2], bombard.Pos, "and Bombard");
        Assert.AreEqual(homes[3], orbit.Pos, "the In Orbit list beside them");
        Assert.IsTrue(orbit.Visible && assets.Visible, "both panels show again");
        Assert.IsTrue(Inside(orbitList, orbit), "the list with its squads");
        Assert.IsFalse(inOrbit.Visible, "and the In Orbit button goes");
    }

    [TestMethod]
    public void ARightClickOrTheCloseButtonClosesTheViewAndEscapeLeavesTheCombatScreen()
    {
        Fight();
        View.Open();
        CloseWithRightClick();
        Assert.IsFalse(View.IsOpen, "a right click closes the view");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open();
        ClickAt(new Vector2(View.Rect.Right - 14f, View.Rect.Y + 14f));
        Assert.IsFalse(View.IsOpen, "its close button closes it");
        Assert.IsFalse(Screen.IsExiting, "and leaves the combat screen open");

        View.Open();
        PressKey(Keys.Escape);
        Assert.IsTrue(Screen.IsExiting, "Escape in the middle of a fight leaves the combat screen, back to the universe");
    }

    [TestMethod]
    public void EscapeFromTheGridLeavesTheCombatScreenAsBefore()
    {
        Assert.IsFalse(View.IsOpen, "setup: the grid");
        PressKey(Keys.Escape);
        Assert.IsTrue(Screen.IsExiting, "Escape from the grid leaves the combat screen");
    }

    [TestMethod]
    public void ClicksOnTheViewStayOnItButHoveringItLeavesTheKeysToTheRestOfTheGame()
    {
        Fight();
        PlanetGridSquare under = BuildingTile();
        View.Open();
        Assert.IsTrue(View.Rect.HitTest(under.ClickRect.CenterF), "setup: the building's tile lies under the field");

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
    public void ASquadInOrbitLandsByADoubleClickAndIsNotDraggedOutOfTheList()
    {
        var orbitList = Member<ScrollList<CombatScreenOrbitListItem>>("OrbitSL");
        Assert.IsTrue(orbitList.EnableItemEvents, "a double click on a squad in the In Orbit list lands it");
        Assert.IsFalse(orbitList.EnableDragOutEvents, "where it lands on the field does not matter, so it is not dragged out of the list");
    }
}
