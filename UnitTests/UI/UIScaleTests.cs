using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Graphics;
using Ship_Game.UI;

namespace UnitTests.UI;

[TestClass]
public class UIScaleTests : ScreenTest
{
    [TestMethod]
    public void TheGamePicksTwoTimesFrom1440TallAndThreeTimesFrom5K()
    {
        AssertEqual(3, UIScale.DefaultFor(7680, 4320), "8K");
        AssertEqual(3, UIScale.DefaultFor(5120, 2880), "5K");
        AssertEqual(2, UIScale.DefaultFor(3840, 2160));
        AssertEqual(2, UIScale.DefaultFor(5120, 2160), "ultrawide 4K");
        AssertEqual(2, UIScale.DefaultFor(3440, 1440), "ultrawide 1440p");
        AssertEqual(2, UIScale.DefaultFor(2560, 1440));
        AssertEqual(1, UIScale.DefaultFor(2752, 1152), "3440x1440 under 125% Windows scaling is too short for 2x");
        AssertEqual(1, UIScale.DefaultFor(1920, 1080));
    }

    [TestMethod]
    public void TheScaleFallsBackToTheBiggestThatLeavesAPlayableLayout()
    {
        AssertEqual(2, UIScale.Fit(2, 3840, 2160), "4K at 2x is laid out in 1920x1080");
        AssertEqual(3, UIScale.Fit(3, 3840, 2160), "4K at 3x is laid out in 1280x720, the smallest the game supports");
        AssertEqual(2, UIScale.Fit(3, 2560, 1440), "1440p cannot fit 3x");
        AssertEqual(1.5f, UIScale.Fit(2, 1920, 1080), "1080p at 2x gets 1.5x, laid out in 1280x720");
        AssertEqual(UIScale.Max, UIScale.Fit(9, 7680, 4320), "never above the biggest option");
        AssertEqual(1, UIScale.Fit(0, 3840, 2160), "never below 1x");
    }

    [TestMethod]
    public void ThePlayersChoiceWinsOverTheDefault()
    {
        float saved = GlobalStats.UIScale;
        try
        {
            GlobalStats.UIScale = 3;
            AssertEqual(3, UIScale.Setting);
            GlobalStats.UIScale = 0;
            AssertEqual(UIScale.DefaultFor(GameBase.ScreenWidth, GameBase.ScreenHeight), UIScale.Setting, "not chosen yet");
        }
        finally
        {
            GlobalStats.UIScale = saved;
        }
    }

    [TestMethod]
    public void TheCursorIsReportedInTheLayoutOfAScaledScreen()
    {
        var mouse = new MockInputProvider { MousePos = new Vector2(1000, 600) };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.LeftMouse = SDGraphics.Input.ButtonState.Pressed;
        input.Update(new UpdateTimes(1 / 60f, 0f));
        input.Update(new UpdateTimes(1 / 60f, 0f)); // a hold starts on the second frame the button is down

        OnScreen(3840, 2160, 2, () =>
        {
            var screen = new MockGameScreen();
            AssertEqual(2, screen.LayoutScale);
            using (UIScale.Enter(screen))
            {
                AssertEqual(new Vector2(500, 300), input.CursorPosition);
                AssertEqual(new Vector2(500, 300), input.StartLeftHold, "holds follow the cursor's scale");

                mouse.SetMouse(1200, 800);
                input.Update(new UpdateTimes(1 / 60f, 0f));
                AssertEqual(new Vector2(600, 400), input.CursorPosition);
                AssertEqual(new Vector2(500, 300), input.PrevCursorPos);
                AssertEqual(new Vector2(600, 400), input.EndLeftHold);
                Assert.AreEqual(new RectF(500, 300, 100, 100), input.LeftHold.GetSelectionBox(), "a drag selects what is under the cursor");
            }
            AssertEqual(new Vector2(1200, 800), input.CursorPosition, "screen pixels outside the screen");
        });
    }

    // tips wrap as wide as on a screen the size of the layout: 4K at 2x wraps them as 1080p does
    [TestMethod]
    public void TooltipsWrapAtTheLayoutsWidth()
    {
        OnScreen(1920, 1080, 1, () => AssertEqual(200f, ToolTip.DefaultWidth));
        OnScreen(3840, 2160, 2, () => AssertEqual(200f, ToolTip.DefaultWidth, "4K at 2x lays out as 1080p"));
        OnScreen(2560, 1440, 1, () => AssertEqual(300f, ToolTip.DefaultWidth));
    }

    [TestMethod]
    public void OutsideAnyScaledScreenNothingIsScaled()
    {
        AssertEqual(1, UIScale.Current);
        Assert.AreEqual(Microsoft.Xna.Framework.Matrix.Identity, UIScale.Transform);
        var r = new Rectangle(10, 20, 30, 40);
        AssertEqual(r, UIScale.ToScreen(r));
        using (UIScale.Enter(null))
            AssertEqual(1, UIScale.Current);
    }

    [TestMethod]
    public void AScaledContextDrawsTextFromTheSharpAtlas()
    {
        Font font = Fonts.Arial12Bold;
        Assert.AreSame(font.XnaFont, font.AtlasFor(1, out float one, out float noOffset));
        AssertEqual(1f, one);
        AssertEqual(0f, noOffset, "a base font draws where it measures");

        var atlas = font.AtlasFor(2, out float drawScale, out _);
        Font twice = font.Scaled(2);
        Assert.AreSame(twice.XnaFont, atlas);
        AssertEqual(twice.DrawScale / 2f, drawScale, "the batch doubles it, so the atlas is drawn at half its own final scale");
    }

    [TestMethod]
    public void TheGapOverlayIsSilentUntilTurnedOn()
    {
        bool saved = GlobalStats.UIScaleDebug;
        try
        {
            GlobalStats.UIScaleDebug = false;
            Assert.IsFalse(UIScale.IsGap(Fonts.Arial12Bold, "New Game"));
        }
        finally
        {
            GlobalStats.UIScaleDebug = saved;
        }
    }

    [TestMethod]
    public void TheFirstLaunchFillsScreensBiggerThan1440p()
    {
        Assert.AreEqual((3840, 2160), GlobalStats.FirstLaunchResolution(3840, 2160));
        Assert.AreEqual((3440, 1440), GlobalStats.FirstLaunchResolution(3440, 1440));
        Assert.AreEqual((1920, 1080), GlobalStats.FirstLaunchResolution(1920, 1080));
        Assert.AreEqual((800, 600), GlobalStats.FirstLaunchResolution(640, 480));
        // and a 4K screen gets the 2x UI Scale by default, so it is readable
        Assert.AreEqual(2, UIScale.DefaultFor(3840, 2160));
    }
}