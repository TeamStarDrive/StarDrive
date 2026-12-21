using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens.MainMenu;
using Ship_Game.GameScreens.NewGame;
using Ship_Game.Graphics;
using Ship_Game.UI;

namespace UnitTests.UI;

/// <summary>
/// What only 1.5x has: its own font bakes, the option on a 1440p screen, and a layout that is not a whole number
/// of pixels (2560 / 1.5 = 1706.7). Every screen's scale test checks 1.5x too (CaptureAtEachScale).
/// </summary>
[TestClass]
public class OneAndAHalfScaleTests : ScreenTest
{
    static T Open<T>(T screen) where T : GameScreen
    {
        Game.Manager.AddScreenAndLoadContent(screen);
        return screen;
    }
    static MainMenuScreen MainMenu() => Open(new MainMenuScreen());
    static RaceDesignScreen RaceDesign() => Open(new RaceDesignScreen(MainMenu()));

    [TestMethod]
    public void OneAndAHalfDrawsFromItsOwnAtlas()
    {
        Font font = Fonts.Arial12Bold;
        Font half = font.Scaled(1.5f);
        AssertEqual(1.5f, half.PixelScale);
        Assert.AreNotSame(font.XnaFont, half.XnaFont, "not the 1x atlas stretched");
        Assert.AreNotSame(font.Scaled(2).XnaFont, half.XnaFont, "not the 2x atlas shrunk");
        AssertEqual(1f, half.DrawScale, "drawn at the atlas's own size");
        AssertEqual((int)Math.Round(font.LineSpacing * 1.5f), half.LineSpacing);
    }

    [TestMethod]
    public void A1440pScreenOffersOneAndAHalf()
    {
        AssertEqual(1.5f, UIScale.Fit(1.5f, 2560, 1440), "a 1707x960 layout fits");
        AssertEqual(1.5f, UIScale.Fit(1.5f, 1920, 1080), "1280x720 just fits");
        AssertEqual(1f, UIScale.Fit(1.5f, 1600, 900), "1067x600 does not");
        AssertEqual(1707, UIScale.LayoutSize(2560, 1.5f), "rounded up, so a full-screen layout covers every pixel");
        AssertEqual(960, UIScale.LayoutSize(1440, 1.5f));
    }

    // 2560x1440 at 1.5x: a 1707x960 layout, between the 1x and 2x ones, and not a whole number of pixels wide
    [TestMethod]
    public void RaceDesignFitsA1440pScreen()
    {
        LoadAllGameData();
        ScreenShot shot = Capture("RaceDesign_2560x1440_1p5x", 2560, 1440, 1.5f, RaceDesign);
        AssertEqual(1.5f, shot.UIScale);
        UIScale.TextDraw[] texts = Merged(shot.Of(typeof(RaceDesignScreen)));
        UIScale.TextDraw[] off = OffScreen(shot, texts);
        UIScale.TextDraw[] overlapping = Overlapping(texts);
        if (off.Length + overlapping.Length > 0)
            Assert.Fail($"{shot.Name} (see {shot.PngPath}):\noff screen:\n{Describe(off)}overlapping:\n{Describe(overlapping)}");
    }

    [TestMethod]
    public void OptionsListsOneAndAHalfOnA1440pScreen()
    {
        LoadAllGameData();
        ScreenShot shot = Capture("Options_2560x1440_1p5x", 2560, 1440, 1.5f, () => new OptionsScreen(MainMenu()));
        Assert.IsTrue(shot.Texts.Any(t => t.Text == "1.5x"), $"the UI Scale drop-down shows 1.5x (see {shot.PngPath})");
    }
}
