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
        var at = new Vector2(100, 100);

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
                    if (System.Math.Abs(inkCenter - expected) > 1.5f)
                        problems.AppendLine($"{font.Name} at {s}x: letters centered on row {inkCenter}, the layout expects {expected} ({inkCenter - expected:+0.#;-0.#} px)");
                }
            });
        }
        if (problems.Length > 0)
            Assert.Fail($"letters off where the layout puts them:\n{problems}");
    }

    [TestMethod]
    public void TextBetweenTwoPixelsIsDrawnOnTheNearestWholePixel()
    {
        LoadAllGameData();
        foreach (float s in UIScale.Scales.Where(s => s % 1f != 0f))
        {
            OnScreen((int)(1920 * s), (int)(1080 * s), s, () =>
            {
                var screen = new ScaledScreen();
                using var frame = new RenderTarget2D(Game.GraphicsDevice, (int)(200 * s), (int)(60 * s));
                float onPixel = 20f / s;
                int width = frame.Width;
                XnaColor[] crisp = Draw(onPixel);
                Assert.IsTrue(crisp.Any(p => p.R > 128), $"setup: {s}x drew the text");
                AssertOneRowLower(crisp, Draw(onPixel + 0.6f / s), "text 0.6 pixel lower");
                AssertOneRowLower(crisp, Draw(onPixel + 0.6f / s + 0.3f, origin: 0.3f), "text whose origin puts its top 0.6 pixel lower");
                AssertOneRowLower(Draw(20f, inScreen: false), Draw(20.6f, inScreen: false), "scaled text outside a scaled screen 0.6 pixel lower");
                (float a, float b) = s == 1.25f ? (18f, 22f) : (15f, 17f);
                AssertEqual((int)((b - a) * s), Top(Draw(b)) - Top(Draw(a)),
                            $"at {s}x two texts on half pixels a whole number of pixels apart land that many rows apart");

                void AssertOneRowLower(XnaColor[] upper, XnaColor[] lower, string what)
                {
                    for (int i = 0; i < upper.Length - width; ++i)
                    {
                        if (System.Math.Abs(upper[i].R - lower[i + width].R) > 2)
                            Assert.Fail($"at {s}x {what} is not the same text one whole pixel lower: row {i / width}, column {i % width}");
                    }
                }

                int Top(XnaColor[] pixels) => System.Array.FindIndex(pixels, p => p.R > 128) / width;

                XnaColor[] Draw(float y, float origin = 0f, bool inScreen = true)
                {
                    SpriteBatch batch = Game.Manager.SpriteBatch;
                    Game.GraphicsDevice.SetRenderTarget(frame);
                    Game.GraphicsDevice.Clear(XnaColor.Black);
                    if (inScreen)
                    {
                        using (UIScale.Enter(screen))
                        {
                            batch.SafeBegin();
                            batch.DrawString(Fonts.Orbitron12, "TABS", new Vector2(20, y), XnaColor.White, 0f, new Vector2(0, origin));
                            batch.SafeEnd();
                        }
                    }
                    else
                    {
                        batch.SafeBegin();
                        batch.DrawString(Fonts.Orbitron12.Scaled(s), "TABS", new Vector2(20 * s, y), XnaColor.White, 0f, Vector2.Zero);
                        batch.SafeEnd();
                    }
                    Game.GraphicsDevice.SetRenderTarget(null);
                    var pixels = new XnaColor[frame.Width * frame.Height];
                    frame.GetData(pixels);
                    return pixels;
                }
            });
        }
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
                    float rounding = s % 1f != 0f ? (lines - 1) * 0.5f : 0f;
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
