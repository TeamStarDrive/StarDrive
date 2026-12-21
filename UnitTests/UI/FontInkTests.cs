using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.UI;
using Font = Ship_Game.Graphics.Font;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.UI;

/// <summary>
/// Text is laid out with a font's measurements (LineSpacing, CapCenter), but at 2x and 3x it is drawn from
/// bigger atlases baked separately, which place their glyphs a little higher or lower. These draw every font
/// and check, on the pixels, that its letters land where the layout expects at each scale.
/// </summary>
[TestClass]
public class FontInkTests : UIScaleTestBase
{
    class ScaledScreen : GameScreen
    {
        public ScaledScreen() : base(null, new Rectangle(0, 0, GameBase.ScreenWidth, GameBase.ScreenHeight), null) { }
    }

    [TestMethod]
    public void EveryFontsLettersLandWhereTheLayoutPutsThemAtEachScale()
    {
        LoadAllGameData();
        Font[] fonts = FontScaleTests.AllFonts;
        Assert.IsTrue(fonts.Length >= 20, $"only {fonts.Length} fonts found");
        var problems = new StringBuilder();
        var at = new Vector2(100, 100); // in the layout

        foreach (float scale in UIScale.Scales)
        {
            float s = scale;
            OnScreen((int)(1920 * s), (int)(1080 * s), s, () =>
            {
                var screen = new ScaledScreen();
                AssertEqual(s, screen.LayoutScale);
                GraphicsDevice device = Game.GraphicsDevice;
                using var frame = new RenderTarget2D(device, (int)(400 * s), (int)(200 * s));
                var pixels = new XnaColor[frame.Width * frame.Height];
                SpriteBatch batch = Game.Manager.SpriteBatch;

                foreach (Font font in fonts)
                {
                    device.SetRenderTarget(frame);
                    device.Clear(XnaColor.Black);
                    using (UIScale.Enter(screen))
                    {
                        batch.SafeBegin();
                        batch.DrawString(font, "HHHH", at, XnaColor.White);
                        batch.SafeEnd();
                    }
                    device.SetRenderTarget(null);
                    frame.GetData(pixels);

                    int top = -1, bottom = -1;
                    for (int y = 0; y < frame.Height; ++y)
                    {
                        for (int x = 0; x < frame.Width; ++x)
                        {
                            if (pixels[y * frame.Width + x].R > 128)
                            {
                                if (top < 0) top = y;
                                bottom = y;
                                break;
                            }
                        }
                    }
                    if (top < 0)
                    {
                        problems.AppendLine($"{font.Name} at {s}x: drew nothing");
                        continue;
                    }
                    float inkCenter = (top + bottom + 1) / 2f;
                    float expected = (at.Y + font.CapCenter) * s;
                    // the ink's own anti-aliased edges and whole-pixel placement: at most a pixel and a half
                    if (System.Math.Abs(inkCenter - expected) > 1.5f)
                        problems.AppendLine($"{font.Name} at {s}x: letters centered on row {inkCenter}, the layout expects {expected} ({inkCenter - expected:+0.#;-0.#} px)");
                }
            });
        }
        if (problems.Length > 0)
            Assert.Fail($"letters off where the layout puts them:\n{problems}");
    }

    [TestMethod]
    public void TheLastOfSeveralLinesLandsWhereTheLayoutPutsIt()
    {
        const int lines = 5;
        LoadAllGameData();
        var problems = new StringBuilder();
        foreach (float s in UIScale.Scales)
        {
            OnScreen((int)(1920 * s), (int)(1080 * s), s, () =>
            {
                var screen = new ScaledScreen();
                using var frame = new RenderTarget2D(Game.GraphicsDevice, (int)(200 * s), (int)(300 * s));
                foreach (Font font in FontScaleTests.AllFonts)
                {
                    int below = LowestRow(font, string.Join("\n", Enumerable.Repeat("H", lines))) - LowestRow(font, "H");
                    float expected = (lines - 1) * font.LineSpacing * s;
                    float rounding = s == 1.5f ? (lines - 1) * 0.5f : 0f;
                    if (System.Math.Abs(below - expected) > rounding)
                        problems.AppendLine($"{font.Name} at {s}x: line {lines} is {below} pixels under the first, the layout expects {expected}");
                }

                int LowestRow(Font font, string text)
                {
                    SpriteBatch batch = Game.Manager.SpriteBatch;
                    Game.GraphicsDevice.SetRenderTarget(frame);
                    Game.GraphicsDevice.Clear(XnaColor.Black);
                    using (UIScale.Enter(screen))
                    {
                        batch.SafeBegin();
                        batch.DrawString(font, text, new Vector2(20, 10), XnaColor.White);
                        batch.SafeEnd();
                    }
                    Game.GraphicsDevice.SetRenderTarget(null);
                    var pixels = new XnaColor[frame.Width * frame.Height];
                    frame.GetData(pixels);
                    return System.Array.FindLastIndex(pixels, p => p.R > 128) / frame.Width;
                }
            });
        }
        if (problems.Length > 0)
            Assert.Fail($"lines off where the layout puts them:\n{problems}");
    }
}
