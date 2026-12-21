using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Data.Texture;
using Ship_Game.UI;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.UI;

/// <summary>
/// A screen test runs the engine on one real screen: it sets a screen size and UI Scale, opens the screen,
/// lets it run until its transitions are done, then draws one frame and keeps what came out:
///  - every piece of text drawn (screen, text, font, size and place in screen pixels), to check with asserts
///  - the frame as a PNG in <see cref="ShotsFolder"/>, to look at
/// The screen is virtual: the game sees the asked size and draws into an offscreen image of it, so any size
/// works whatever the monitor. The game's screen and UI Scale are put back afterwards, and the screens
/// removed without ExitScreen, so nothing is saved to the player's settings.
/// </summary>
public class ScreenTest : StarDriveTest
{
    /// <summary>Where the frames are saved: UnitTests/bin/ScreenShots (git ignores UnitTests/bin)</summary>
    public static string ShotsFolder => Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../UnitTests/bin/ScreenShots"));

    /// <summary>One drawn frame of a screen test</summary>
    public sealed class ScreenShot
    {
        public string Name;
        public int Width, Height;
        public float UIScale; // the scale the screen was drawn at (the option, at most what fits)
        public readonly Array<UIScale.TextDraw> Texts = new();
        public string PngPath;

        /// <summary>The text one kind of screen drew, e.g. Of&lt;GameSetupScreen&gt;()</summary>
        public UIScale.TextDraw[] Of<TScreen>() where TScreen : GameScreen => Of(typeof(TScreen));
        public UIScale.TextDraw[] Of(Type screen) => Texts.Filter(t => t.Screen == screen.Name);

        public override string ToString() => $"{Name} {Width}x{Height} at {UIScale}x: {Texts.Count} texts, {PngPath}";
    }

    /// <summary>
    /// Opens the screen `open` makes (and any parents it opens on the way) on a `width` x `height` screen
    /// at UI Scale `uiScale`, runs it for `seconds`, then draws and captures a frame.
    /// </summary>
    protected ScreenShot Capture(string name, int width, int height, float uiScale, Func<GameScreen> open, float seconds = 1.5f,
                                 Func<GameScreen, bool> ready = null)
    {
        var oldScale = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        GraphicsDevice device = Game.GraphicsDevice;
        using var frame = new RenderTarget2D(device, width, height, mipMap: false, SurfaceFormat.Color,
                                             DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.PreserveContents);
        try
        {
            SetUIScale(uiScale);
            Game.SetVirtualScreen(width, height);
            // the same untouched screen at every scale: no real mouse, and the cursor hovering nothing
            EnableMockInput(true);
            MockInput.SetMouse(-1000, -1000);

            GameScreen screen = open();
            if (!Game.Manager.Screens.Contains(screen))
                Game.Manager.AddScreenAndLoadContent(screen);

            // frames run as usual, drawing to the (smaller) window, which can only present its own back buffer;
            // the frame kept is drawn into `frame` after
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed.TotalSeconds < seconds)
                Game.Tick();
            while (ready != null && !ready(screen) && timer.Elapsed.TotalSeconds < seconds + 120)
                Game.Tick();
            if (ready != null && !ready(screen))
                Assert.Fail($"{name}: {screen.GetType().Name} was not ready in {seconds + 120} seconds");
            // a slow frame can leave a screen still sliding in, and its parts a few pixels from where they settle
            while (screen.IsTransitioning && timer.Elapsed.TotalSeconds < seconds + 10)
                Game.Tick();

            var shot = new ScreenShot { Name = name, Width = width, Height = height, UIScale = screen.LayoutScale };
            GameBase.ScreenTarget = frame; // screens that draw through render targets of their own come back to it
            device.SetRenderTarget(frame);
            UIScale.OnTextDrawn = t => shot.Texts.Add(t);
            try
            {
                Game.Manager.UpdateGraphicsDevice();
                Game.Manager.ClearScreen(new XnaColor(40, 40, 40));
                Game.Manager.Draw();
            }
            finally
            {
                UIScale.OnTextDrawn = null;
            }
            device.SetRenderTarget(null);

            var pixels = new XnaColor[width * height];
            frame.GetData(pixels);
            for (int i = 0; i < pixels.Length; ++i)
                pixels[i].A = 255; // the frame as seen, not its alpha
            Directory.CreateDirectory(ShotsFolder);
            shot.PngPath = Path.Combine(ShotsFolder, name + ".png");
            ImageUtils.SaveAsPng(shot.PngPath, width, height, pixels);

            Log.Write($"ScreenTest: {shot}");
            return shot;
        }
        finally
        {
            GameBase.ScreenTarget = null;
            device.SetRenderTarget(null);
            CloseScreensAndRestore(oldScale);
        }
    }

    /// <summary>
    /// Runs `test` on a `width` x `height` virtual screen with the UI Scale option at `uiScale`
    /// (1: turned off), then closes every screen it opened and puts the screen and option back.
    /// For tests that change the screen or the option while screens are open, e.g. as Options' Apply does.
    /// </summary>
    protected static void OnScreen(int width, int height, float uiScale, Action test)
    {
        var oldScale = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        try
        {
            SetUIScale(uiScale);
            Game.SetVirtualScreen(width, height);
            test();
        }
        finally
        {
            CloseScreensAndRestore(oldScale);
        }
    }

    protected static void SetUIScale(float uiScale)
    {
        GlobalStats.EnableUIScale = uiScale > 1f;
        GlobalStats.UIScale = uiScale;
    }

    static void CloseScreensAndRestore((bool Enabled, float Scale) old)
    {
        foreach (GameScreen screen in Game.Manager.Screens.Reverse().ToArray())
            Game.Manager.RemoveScreen(screen); // not ExitScreen: some screens save settings when they exit
        // as the game does before a universe loads: the main menu's ships are in the 3D scene still, unloaded
        Game.Manager.ClearScene();
        (GlobalStats.EnableUIScale, GlobalStats.UIScale) = old;
        Game.RestoreScreen();
    }

    /// <summary>Every element inside `container`, at any depth</summary>
    protected static System.Collections.Generic.IEnumerable<UIElementV2> AllElements(UIElementContainer container)
    {
        foreach (UIElementV2 e in container.GetElements())
        {
            yield return e;
            if (e is SplitElement split) // a label and its control in one row
            {
                yield return split.First;
                yield return split.Second;
            }
            if (e is UIElementContainer inner)
                foreach (UIElementV2 nested in AllElements(inner))
                    yield return nested;
        }
    }

    /// <summary>Fails unless each of `texts` drawn by `screen` is centered across the screen, to a layout pixel</summary>
    protected static void AssertCenteredAcross(ScreenShot[] shots, Type screen, params string[] texts)
    {
        foreach (ScreenShot shot in shots)
            foreach (string text in texts)
            {
                UIScale.TextDraw[] drawn = shot.Of(screen).Filter(t => t.Text == text);
                Assert.IsTrue(drawn.Length > 0, $"{shot.Name}: no \"{text}\" drawn");
                // a drop shadow is drawn a few pixels right of the text: the leftmost draw is the text
                float center = drawn.Min(t => t.Rect.X) + drawn[0].Rect.W / 2;
                float off = center - shot.Width / 2f;
                Assert.IsTrue(Math.Abs(off) <= shot.UIScale + 0.5f,
                              $"{shot.Name}: \"{text}\" is {off:0.#} pixels off the middle of the screen (see {shot.PngPath})");
            }
    }

    // `ready`: frames run until the screen says it is (a loading screen done loading), not just for a set time
    protected ScreenShot[] CaptureAtEachScale(string name, Func<GameScreen> open, Func<GameScreen, bool> ready = null)
    {
        var shots = new ScreenShot[UIScale.Scales.Length];
        for (int i = 0; i < shots.Length; ++i)
        {
            float scale = UIScale.Scales[i];
            shots[i] = Capture($"{name}_{ScaleTag(scale)}", (int)(1920 * scale), (int)(1080 * scale), scale, open, ready: ready);
        }
        return shots;
    }

    /// <summary>A scale in a file name: 1x, 1p5x, 2x, 3x</summary>
    protected static string ScaleTag(float scale) => scale == 1.5f ? "1p5x" : $"{scale}x";

    /// <summary>The texts not drawn at every scale, such as a random tip on a loading screen</summary>
    protected static string[] TextsNotAtEveryScale(ScreenShot[] shots)
        => shots.SelectMany(s => s.Texts).Select(t => t.Text).Distinct()
                .Where(text => !shots.All(s => s.Texts.Any(t => t.Text == text))).ToArray();

    /// <summary>
    /// Checks `screen` in shots from CaptureAtEachScale: each scale drew it at that scale, all its text is at least
    /// that many times its font, the same size and place as at 1x times the scale, on the screen, and not overlapping.
    /// Fails once with every problem found, at every scale.
    /// `textChangesWithScale`: texts that name the scale itself (the Options UI Scale dropdown), not compared to 1x.
    /// `textIsInPicture`: the screen draws no text of its own (a tutorial slide), only its scale is checked.
    /// </summary>
    // `sameTextAtEachScale`: false when each capture shows other content (a new random galaxy's planets), so texts
    // are checked at each scale but not against their 1x place
    protected static void AssertScalesWell(ScreenShot[] shots, Type screen,
                                           string[] textChangesWithScale = null, bool textIsInPicture = false,
                                           bool sameTextAtEachScale = true)
    {
        var problems = new StringBuilder();
        UIScale.TextDraw[] oneX = Merged(shots[0].Of(screen));
        if (textChangesWithScale != null)
            oneX = oneX.Filter(t => !textChangesWithScale.Contains(t.Text));
        if (oneX.Length == 0 && !textIsInPicture)
            Assert.Fail($"{shots[0].Name}: {screen.Name} drew no text at all (see {shots[0].PngPath})");

        foreach (ScreenShot shot in shots)
        {
            float scale = shot.Width / 1920f;
            if (shot.UIScale != scale)
            {
                problems.AppendLine($"{shot.Name}: drawn at {shot.UIScale}x, not {scale}x");
                continue;
            }
            UIScale.TextDraw[] texts = Merged(shot.Of(screen));
            Check(problems, shot, "under its scale", texts.Filter(t => t.PixelScale < scale - 0.01f));
            Check(problems, shot, "off the screen", OffScreen(shot, texts));
            Check(problems, shot, "overlapping other text", Overlapping(texts));
            if (scale > 1 && sameTextAtEachScale)
                Check(problems, shot, $"not {scale}x their 1x size and place", NotScaledFrom(oneX, texts, scale));
        }
        if (problems.Length > 0)
            Assert.Fail($"{screen.Name}:\n{problems}");
    }

    static void Check(StringBuilder problems, ScreenShot shot, string what, UIScale.TextDraw[] bad)
    {
        if (bad.Length > 0)
            problems.Append($"{shot.Name}: {bad.Length} texts {what} (see {shot.PngPath}):\n{Describe(bad)}");
    }

    // a text drawn twice a few pixels apart, a drop shadow or outline, counts once
    protected static UIScale.TextDraw[] Merged(UIScale.TextDraw[] texts)
    {
        var kept = new Array<UIScale.TextDraw>();
        foreach (UIScale.TextDraw t in texts)
        {
            float near = 3f * t.PixelScale;
            if (!kept.Any(k => k.Text == t.Text && Math.Abs(k.Rect.X - t.Rect.X) <= near && Math.Abs(k.Rect.Y - t.Rect.Y) <= near))
                kept.Add(t);
        }
        return kept.ToArray();
    }

    protected static UIScale.TextDraw[] OffScreen(ScreenShot shot, UIScale.TextDraw[] texts)
        => texts.Filter(t => t.Rect.X < -1 || t.Rect.Y < -1 || t.Rect.Right > shot.Width + 1 || t.Rect.Bottom > shot.Height + 1);

    // A text's box is its line height, with room above and below the letters, so boxes are trimmed to the
    // letters before testing: lines spaced as the fonts mean them to be touch, but do not overlap.
    static RectF Ink(UIScale.TextDraw t)
    {
        float trimY = t.Rect.H * 0.2f, trimX = Math.Min(2f * t.PixelScale, t.Rect.W * 0.25f);
        return new RectF(t.Rect.X + trimX, t.Rect.Y + trimY, t.Rect.W - 2 * trimX, t.Rect.H - 2 * trimY);
    }

    protected static UIScale.TextDraw[] Overlapping(UIScale.TextDraw[] texts)
    {
        var bad = new Array<UIScale.TextDraw>();
        for (int i = 0; i < texts.Length; ++i)
        {
            RectF a = Ink(texts[i]);
            for (int j = i + 1; j < texts.Length; ++j)
            {
                RectF b = Ink(texts[j]);
                if (a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom)
                {
                    if (!bad.Contains(texts[i])) bad.Add(texts[i]);
                    if (!bad.Contains(texts[j])) bad.Add(texts[j]);
                }
            }
        }
        return bad.ToArray();
    }

    // each 1x text found again `scale` times bigger and as many times further from the top left
    static UIScale.TextDraw[] NotScaledFrom(UIScale.TextDraw[] oneX, UIScale.TextDraw[] texts, float scale)
    {
        var bad = new Array<UIScale.TextDraw>();
        foreach (UIScale.TextDraw t in oneX)
        {
            if (t.InWorld) continue; // where the camera puts it, and the camera may still be moving
            float tolerance = scale + 1f; // whole-pixel layout and rounding at each scale
            bool found = texts.Any(s => s.Text == t.Text
                && Math.Abs(s.Rect.X - t.Rect.X * scale) <= tolerance && Math.Abs(s.Rect.Y - t.Rect.Y * scale) <= tolerance
                && Math.Abs(s.Rect.W - t.Rect.W * scale) <= tolerance + t.Rect.W * scale * 0.04f
                && Math.Abs(s.Rect.H - t.Rect.H * scale) <= tolerance + t.Rect.H * scale * 0.04f);
            if (!found)
            {
                bad.Add(t);
                foreach (UIScale.TextDraw s in texts.Filter(s => s.Text == t.Text))
                    Console.WriteLine($"NotScaledFrom: \"{t.Text}\" at {scale}x was drawn x{s.PixelScale:0.##} at {s.Rect.X:0},{s.Rect.Y:0} {s.Rect.W:0}x{s.Rect.H:0}");
            }
        }
        if (bad.Count > 0) // what was drawn instead, to tell a moved text from a changed one
        {
            foreach (UIScale.TextDraw t in bad.Take(6))
            {
                var expect = new RectF(t.Rect.X * scale, t.Rect.Y * scale, t.Rect.W * scale, t.Rect.H * scale);
                UIScale.TextDraw[] same = texts.Filter(s => s.Text == t.Text);
                string near = same.Length == 0 ? "no text with these words"
                    : string.Join(" | ", same.Take(2).Select(s => $"at {s.Rect.X:0},{s.Rect.Y:0} {s.Rect.W:0}x{s.Rect.H:0}"));
                Log.Write($"ScreenTest: \"{t.Text.Substring(0, Math.Min(30, t.Text.Length))}\" expected at {expect.X:0},{expect.Y:0} {expect.W:0}x{expect.H:0}, drawn {near}");
            }
        }
        return bad.ToArray();
    }

    protected static string Describe(UIScale.TextDraw[] texts)
    {
        var sb = new StringBuilder();
        foreach (UIScale.TextDraw t in texts.Take(20))
        {
            string text = t.Text.Length > 40 ? t.Text.Substring(0, 40) + "..." : t.Text;
            sb.AppendLine($"  \"{text.Replace('\n', ' ')}\" {t.Font} x{t.PixelScale:0.##} at {t.Rect.X:0},{t.Rect.Y:0} {t.Rect.W:0}x{t.Rect.H:0}");
        }
        if (texts.Length > 20)
            sb.AppendLine($"  ... and {texts.Length - 20} more");
        return sb.ToString();
    }
}
