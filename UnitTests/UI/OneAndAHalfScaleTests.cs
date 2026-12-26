using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Graphics;
using Ship_Game.UI;

namespace UnitTests.UI;

[TestClass]
public class OneAndAHalfScaleTests : StarDriveTest
{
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
        AssertEqual(1.25f, UIScale.Fit(1.5f, 1600, 900), "1067x600 does not, 1.25x's 1280x720 does");
        AssertEqual(1707, UIScale.LayoutSize(2560, 1.5f), "rounded up, so a full-screen layout covers every pixel");
        AssertEqual(960, UIScale.LayoutSize(1440, 1.5f));
    }
}
