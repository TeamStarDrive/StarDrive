using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.GameScreens.MainMenu;
using Ship_Game.Graphics;
using Ship_Game.UI;
using DepthFormat = Microsoft.Xna.Framework.Graphics.DepthFormat;
using PresentationParameters = Microsoft.Xna.Framework.Graphics.PresentationParameters;
using RenderTarget2D = Microsoft.Xna.Framework.Graphics.RenderTarget2D;

namespace UnitTests.UI;

[TestClass]
public class UIScaleTests : UIScaleTestBase
{
    [TestMethod]
    public void TheScaleFallsBackToTheBiggestThatLeavesAPlayableLayout()
    {
        AssertEqual(2, UIScale.Fit(2, 3840, 2160), "4K at 2x is laid out in 1920x1080");
        AssertEqual(3, UIScale.Fit(3, 3840, 2160), "4K at 3x is laid out in 1280x720, the smallest the game supports");
        AssertEqual(2, UIScale.Fit(3, 2560, 1440), "1440p cannot fit 3x");
        AssertEqual(1.5f, UIScale.Fit(2, 1920, 1080), "1080p at 2x gets 1.5x, laid out in 1280x720");
        AssertEqual(1.25f, UIScale.Fit(1.5f, 1600, 900), "1600x900 at 1.5x gets 1.25x, laid out in 1280x720");
        AssertEqual(UIScale.Max, UIScale.Fit(9, 7680, 4320), "never above the biggest option");
        AssertEqual(1, UIScale.Fit(0, 3840, 2160), "never below 1x");
    }

    static readonly (int W, int H)[] CommonScreens = { (1366, 768), (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160), (7680, 4320) };

    [TestMethod]
    public void NoScreenIsScaledUntilThePlayerEnablesIt()
    {
        foreach ((int w, int h) in CommonScreens)
        {
            OnScreen(w, h, 2, () =>
            {
                GlobalStats.EnableUIScale = false;
                AssertEqual(1, UIScale.ForScreens, $"{w}x{h}");
            });
        }
    }

    static InputState ClickAt(Vector2 pos)
    {
        var mouse = new MockInputProvider { MousePos = pos };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.LeftMouse = SDGraphics.Input.ButtonState.Pressed;
        input.Update(new UpdateTimes(1 / 60f, 0f));
        return input;
    }

    static void TickEnableUIScale(OptionsScreen options)
    {
        UICheckBox enable = AllElements(options).OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale));
        enable.HandleInput(ClickAt(enable.Center));
    }

    static (UICheckBox Enable, DropOptions<float> Scales) OpenOptions()
    {
        var options = new OptionsScreen(new MainMenuScreen());
        Game.Manager.AddScreenAndLoadContent(options);
        UIElementV2[] all = AllElements(options).ToArray();
        return (all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale)),
                all.OfType<DropOptions<float>>().Single());
    }

    [TestMethod]
    public void TheVictoryMessageIsCenteredUnderTheTitle()
    {
        LoadAllGameData();
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            using var frame = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(Game.GraphicsDevice, 1920, 1080);
            Microsoft.Xna.Framework.Color[] Drawn(LocalizedText text)
            {
                var screen = new YouWinScreen(u, text);
                Game.Manager.AddScreenAndLoadContent(screen);
                Game.GraphicsDevice.SetRenderTarget(frame);
                Game.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Black);
                screen.Draw(Game.Manager.SpriteBatch, new DrawTimes());
                Game.GraphicsDevice.SetRenderTarget(null);
                Game.Manager.RemoveScreen(screen);
                var pixels = new Microsoft.Xna.Framework.Color[1920 * 1080];
                frame.GetData(pixels);
                return pixels;
            }
            var without = Drawn(LocalizedText.None);
            var with = Drawn(new LocalizedText("Victory is yours", LocalizationMethod.RawText));
            int left = int.MaxValue, right = -1;
            for (int i = 0; i < with.Length; ++i)
                if (with[i] != without[i])
                    (left, right) = (System.Math.Min(left, i % 1920), System.Math.Max(right, i % 1920));
            Assert.IsTrue(right > left, "setup: the message is drawn");
            float middle = (left + right) / 2f;
            Assert.IsTrue(System.Math.Abs(middle - 960) <= 3, $"the message runs from {left} to {right}, centered on {middle}, not 960");
        });
    }

    [TestMethod]
    public void TheScreenHelpersLeaveTheSettingsAndWindowAsTheyFoundThem()
    {
        (int x, int y) = (GlobalStats.XRES, GlobalStats.YRES);
        GraphicsSettings found = CurrentWindow();
        try
        {
            (GlobalStats.XRES, GlobalStats.YRES) = (1234, 567);
            OnScreen(1920, 1080, 1.5f, () => { });
            Assert.AreEqual((1234, 567), (GlobalStats.XRES, GlobalStats.YRES), "OnScreen");

            GraphicsSettings windowed = GraphicsSettings.FromGlobalStats();
            (windowed.Mode, windowed.Width, windowed.Height, windowed.EnableUIScale) = (WindowMode.Windowed, 800, 600, true);
            ApplyGraphics(windowed);
            (GlobalStats.XRES, GlobalStats.YRES) = (1234, 567);
            ApplyGraphicsAndRestore(1f, WindowMode.Borderless, false, () => { });
            Assert.AreEqual(System.Windows.Forms.FormBorderStyle.Fixed3D, Game.Form.FormBorderStyle, "ApplyGraphicsAndRestore puts back a windowed window");
            Assert.AreEqual((800, 600), BackBuffer());
            Assert.AreEqual((1234, 567), (GlobalStats.XRES, GlobalStats.YRES), "ApplyGraphicsAndRestore");
        }
        finally
        {
            ApplyGraphics(found);
            (GlobalStats.XRES, GlobalStats.YRES) = (x, y);
        }
    }

    [TestMethod]
    public void AnOpenListOutsideOptionsStaysOpenWhenItIsRefilled()
    {
        var list = new DropOptions<int>(new Rectangle(0, 0, 200, 18)) { Open = true };
        list.AddOption("Frigate", 0);
        list.Clear();
        list.AddOption("Frigate", 0);
        list.AddOption("Cruiser", 1);
        AssertEqual(true, list.Open, "the Automation window refills its lists when research completes");
    }

    [TestMethod]
    public void WindowsScalingIsReadFromTheDisplaysDpi()
    {
        System.Type program = typeof(Program);
        AssertEqual(1f, Call<float>(program, "WindowsScaling", 96f));
        AssertEqual(1.25f, Call<float>(program, "WindowsScaling", 120f));
        AssertEqual(1.5f, Call<float>(program, "WindowsScaling", 144f));
        AssertEqual(2f, Call<float>(program, "WindowsScaling", 192f));
        AssertEqual(1f, Call<float>(program, "WindowsScaling", 72f), "never less than 100%");
    }

    [TestMethod]
    [DataRow(1f, 1.25f)]
    [DataRow(1.25f, 1.25f)]
    [DataRow(1.5f, 1.5f)]
    [DataRow(1.75f, 1.5f)]
    [DataRow(2f, 2f)]
    [DataRow(2.5f, 2f)]
    [DataRow(3f, 3f)]
    public void TickingEnableUIScaleNeverMakesTheUISmallerThanWindowsScalingDid(float windowsScaling, float start)
    {
        var settings = new GraphicsSettings { Width = 1920, Height = 1080, UIScale = 1f };
        settings.SetUIScaleEnabled(true, 3840, 2160, windowsScaling);
        AssertEqual(start, settings.UIScale);
    }

    [TestMethod]
    public void TickingEnableUIScaleUnlocksTheScaleListAtItsStartingScale()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 1, () =>
        {
            GlobalStats.UIScale = 1.5f;
            (UICheckBox enable, DropOptions<float> scales) = OpenOptions();
            AssertEqual(false, enable.Locked);
            AssertEqual(true, scales.Locked, "grayed out while UI Scale is off");
            AssertEqual("1x", scales.ActiveName);
            scales.HandleInput(ClickAt(scales.Center));
            AssertEqual(false, scales.Open, "a grayed out list does not open");

            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual(true, enable.Checked);
            AssertEqual(false, GlobalStats.EnableUIScale, "not before Apply");
            AssertEqual(false, scales.Locked);
            AssertEqual("1.25x", scales.ActiveName);
            AssertEqual(5, scales.Count, "1x, 1.25x, 1.5x, 2x and 3x");
            scales.HandleInput(ClickAt(scales.Center));
            AssertEqual(true, scales.Open);

            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual(true, scales.Locked);
            AssertEqual("1x", scales.ActiveName);
            AssertEqual(1, UIScale.ForScreens);
        });
    }

    [TestMethod]
    public void AScaleThatLaysTheScreensOutSmallerThanTheyAreMadeForIsMarkedInYellow()
    {
        LoadAllGameData();
        OnScreen(2560, 1440, 1, () =>
        {
            var options = new OptionsScreen(new MainMenuScreen());
            Game.Manager.AddScreenAndLoadContent(options);
            UIElementV2[] all = AllElements(options).ToArray();
            UICheckBox enable = all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale));
            DropOptions<float> scales = all.OfType<DropOptions<float>>().Single();
            UILabel warning = all.OfType<UILabel>().Single(l => l.Text.Text == "(!)");
            void Pick(float scale)
            {
                scales.ActiveValue = scale;
                scales.OnValueChange(scale);
            }
            AssertEqual(false, warning.Visible, "no mark while UI Scale is off");

            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual("1.25x", scales.ActiveName, "setup: it starts at 1.25x");
            AssertEqual(false, warning.Visible, "1.25x lays 2560x1440 out in 2048x1152");
            Pick(1.5f);
            AssertEqual(true, warning.Visible, "1.5x lays it out in 1707x960");
            AssertEqual(Microsoft.Xna.Framework.Color.Yellow, warning.Color);
            Assert.IsTrue(warning.X >= scales.Right && warning.X <= scales.Right + 10 && System.Math.Abs(warning.Y - scales.Y) <= 2,
                          $"right beside the scale list at {scales.Right},{scales.Y}, not at {warning.X},{warning.Y}");
            Assert.IsTrue(warning.Tooltip.Text.Contains($"{UIScale.LayoutSize(2560, 1.5f)}x"), warning.Tooltip.Text);
            Pick(2f);
            AssertEqual(true, warning.Visible, "2x lays it out in 1280x720");
            Pick(1.25f);
            AssertEqual(false, warning.Visible, "the mark goes when a scale that fits is picked again");

            Pick(1.5f);
            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual(false, warning.Visible, "no mark once UI Scale is off again");
        });
    }

    [TestMethod]
    public void AnOpenListInOptionsDrawsClosedWhenItIsRefilled()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 1, () =>
        {
            OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
            UIElementV2[] all = AllElements(options).ToArray();
            UICheckBox enable = all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale));
            enable.HandleInput(ClickAt(enable.Center));
            using var frame = new RenderTarget2D(Game.GraphicsDevice, 3840, 2160);
            foreach (UIElementV2 list in new UIElementV2[] { all.OfType<DropOptions<(int, int)>>().Single(), all.OfType<DropOptions<float>>().Single() })
            {
                Microsoft.Xna.Framework.Color[] closed = Draw(list, frame, layout: false);
                list.HandleInput(ClickAt(list.Center));
                Assert.IsFalse(closed.SequenceEqual(Draw(list, frame, layout: false)), "setup: the open list draws its frame");
                enable.HandleInput(ClickAt(enable.Center));
                enable.HandleInput(ClickAt(enable.Center));
                Assert.IsTrue(closed.SequenceEqual(Draw(list, frame, layout: false)), $"{list}: refilled, the list draws closed");
            }
        });
    }

    [TestMethod]
    public void UIScaleCanBeTurnedOnAndOffAtEveryResolution()
    {
        LoadAllGameData();
        foreach ((int w, int h) in new[] { (1280, 720), (1366, 768), (1440, 900), (1600, 900), (1680, 1050), (1920, 1080) })
        {
            OnScreen(w, h, 1, () =>
            {
                (UICheckBox enable, DropOptions<float> scales) = OpenOptions();
                enable.HandleInput(ClickAt(enable.Center));
                AssertEqual(true, enable.Checked, $"{w}x{h}: on");
                Assert.IsTrue(scales.Count > 1, $"{w}x{h}: a scale other than 1x to pick");
                enable.HandleInput(ClickAt(enable.Center));
                AssertEqual(false, enable.Checked, $"{w}x{h}: off again");
            });
        }
    }

    [TestMethod]
    public void EnableUIScaleFitsBesideItsListInEveryLanguage()
    {
        LoadAllGameData();
        OnScreen(1920, 1080, 1, () =>
        {
            Language before = GlobalStats.Language;
            try
            {
                foreach (Language language in System.Enum.GetValues(typeof(Language)))
                {
                    GlobalStats.Language = language;
                    ResourceManager.LoadLanguage(language);
                    Fonts.LoadFonts(ResourceManager.RootContent, language);
                    (UICheckBox enable, DropOptions<float> scales) = OpenOptions();
                    Assert.IsTrue(enable.Right <= scales.X, $"{language}: '{enable.Text.Text}' ends at {enable.Right}, its list starts at {scales.X}");
                }
            }
            finally
            {
                GlobalStats.Language = before;
                ResourceManager.LoadLanguage(before);
                Fonts.LoadFonts(ResourceManager.RootContent, before);
            }
        });
    }

    [TestMethod]
    public void TheCursorIsReportedInTheLayoutOfAScaledScreen()
    {
        var mouse = new MockInputProvider { MousePos = new Vector2(1000, 600) };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.LeftMouse = SDGraphics.Input.ButtonState.Pressed;
        input.Update(new UpdateTimes(1 / 60f, 0f));
        input.Update(new UpdateTimes(1 / 60f, 0f));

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
    public void AnOffersTipOpensOnTheSideOfTheLayoutWithRoom()
    {
        OnScreen(3840, 2160, 2, () =>
        {
            using (UIScale.Enter(new MockGameScreen()))
            {
                Vector2 TipOf(float x)
                {
                    var item = new Ship_Game.GameScreens.DiplomacyScreen.ItemToOffer(GameText.NewGame, "NAPact") { Rect = new Rectangle((int)x, 300, 300, 20) };
                    return Get<Vector2>(item, "TipPos");
                }
                AssertEqual(new Vector2(700, 300), TipOf(400), "in the left quarter of the 1920 wide layout");
                AssertEqual(new Vector2(280, 300), TipOf(600), "past it");
            }
        });
    }

    [TestMethod]
    public void TheFirstLaunchPicksTheSizeWindowsScalesTo()
    {
        Assert.AreEqual((2560, 1440), GlobalStats.FirstLaunchResolution(3840, 2160, 1f));
        Assert.AreEqual((1920, 1080), GlobalStats.FirstLaunchResolution(3840, 2160, 2f));
        Assert.AreEqual((1536, 864), GlobalStats.FirstLaunchResolution(1920, 1080, 1.25f));
        Assert.AreEqual((1920, 1080), GlobalStats.FirstLaunchResolution(1920, 1080, 1f));
    }

    [TestMethod]
    public void WithUIScaleOffAWindowIsAsBigAsWindowsMadeIt()
    {
        Assert.AreEqual((3440, 1440), GameBase.EnlargedByWindows(2752, 1152, 3440, 1440, 1.25f));
        Assert.AreEqual((2560, 1440), GameBase.EnlargedByWindows(1463, 823, 2560, 1440, 1.75f));
        Assert.AreEqual((2560, 1440), GameBase.EnlargedByWindows(1462, 822, 2560, 1440, 1.75f), "Windows rounds either way");
        Assert.AreEqual((2560, 1440), GameBase.EnlargedByWindows(1280, 720, 3840, 2160, 2f), "a smaller window");
        Assert.AreEqual((3440, 1440), GameBase.EnlargedByWindows(3440, 1440, 3440, 1440, 1.25f), "never bigger than the display");
        Assert.AreEqual((1280, 720), GameBase.EnlargedByWindows(1280, 720, 1920, 1080, 1f));
    }

    [TestMethod]
    public void EnablingUIScaleUsesTheRealPixelsAndDisablingItGoesBack()
    {
        var settings = new GraphicsSettings { Width = 2752, Height = 1152 };
        settings.SetUIScaleEnabled(true, 3440, 1440, 1.25f);
        Assert.AreEqual((3440, 1440), (settings.Width, settings.Height));
        AssertEqual(2, UIScale.Fit(3, settings.Width, settings.Height), "2x fits the real pixels");
        settings.SetUIScaleEnabled(false, 3440, 1440, 1.25f);
        Assert.AreEqual((2752, 1152), (settings.Width, settings.Height));

        settings.SetUIScaleEnabled(true, 3440, 1440, 1.25f);
        (settings.Width, settings.Height) = (2560, 1080);
        settings.SetUIScaleEnabled(false, 3440, 1440, 1.25f);
        Assert.AreEqual((2560, 1080), (settings.Width, settings.Height), "a size the player picked since stays");

        settings = new GraphicsSettings { Width = 3440, Height = 1440, EnableUIScale = true };
        settings.SetUIScaleEnabled(false, 3440, 1440, 1.25f);
        Assert.AreEqual((2752, 1152), (settings.Width, settings.Height), "no bigger than the display Windows scales");

        settings = new GraphicsSettings { Width = 2560, Height = 1440, EnableUIScale = true };
        settings.SetUIScaleEnabled(false, 3840, 2160, 1.5f);
        settings.SetUIScaleEnabled(true, 3840, 2160, 1.5f);
        Assert.AreEqual((2560, 1440), (settings.Width, settings.Height), "off and on again changes nothing");

        settings = new GraphicsSettings { Width = 1280, Height = 720, EnableUIScale = true };
        settings.SetUIScaleEnabled(false, 3840, 2160, 2f);
        settings.SetUIScaleEnabled(true, 3840, 2160, 2f);
        Assert.AreEqual((2560, 1440), (settings.Width, settings.Height), "on always gives a size some scale fits");

        foreach (float scaling in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            (int w, int h) = ((int)(3840 / scaling), (int)(2160 / scaling));
            settings = new GraphicsSettings { Width = w, Height = h };
            settings.SetUIScaleEnabled(true, 3840, 2160, scaling);
            Assert.AreEqual((3840, 2160), (settings.Width, settings.Height), $"on at {scaling:P0}");
            settings.SetUIScaleEnabled(false, 3840, 2160, scaling);
            Assert.AreEqual((w, h), (settings.Width, settings.Height), $"off again at {scaling:P0}");
        }

        settings = new GraphicsSettings { Width = 1920, Height = 1080 };
        settings.SetUIScaleEnabled(true, 3840, 2160, 1.5f);
        Assert.AreEqual((2880, 1620), (settings.Width, settings.Height));
        settings.SetUIScaleEnabled(false, 3840, 2160, 1.5f);
        Assert.AreEqual((1920, 1080), (settings.Width, settings.Height), "the size from before, not the biggest that fits");
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(1.5f,  WindowMode.Windowed)]
    [DataRow(2f,    WindowMode.Windowed)]
    [DataRow(1.25f, WindowMode.Borderless)]
    [DataRow(1.5f,  WindowMode.Borderless)]
    [DataRow(2f,    WindowMode.Borderless)]
    public void WithUIScaleOffWindowsScalingEnlargesThePictureNotTheResolution(float windowsScaling, WindowMode mode)
    {
        (int display, int displayH) = Game.DisplaySize;
        int sw = System.Math.Min(640, System.Math.Min((int)((display - 40) / windowsScaling), (int)((displayH - 80) / windowsScaling) * 4 / 3)) / 8 * 8;
        int sh = sw * 3 / 4;
        Assert.IsTrue(sh * windowsScaling + 80 <= displayH, $"setup: a {sw}x{sh} window at {windowsScaling:P0} fits the display");
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () =>
        {
            (int w, int h) = ((int)(sw * windowsScaling), (int)(sh * windowsScaling));
            Assert.AreEqual((w, h), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height), "the window is as big as Windows made it");
            Assert.AreEqual((sw, sh), BackBuffer(), "its back buffer is the size the player chose, stretched over the window as it is shown");
            Assert.AreEqual((sw, sh), (GameBase.ScreenWidth, GameBase.ScreenHeight), "the game draws the size the player chose");
            Assert.IsNull(GameBase.ScreenTarget, "straight into the back buffer");
            AssertEqual(1f, UIScale.ForScreens);
            var picture = GameBase.FitScreen(w, h, GameBase.ScreenWidth, GameBase.ScreenHeight);
            Assert.AreEqual(new Microsoft.Xna.Framework.Rectangle(0, 0, w, h), picture, "so the UI is that many times bigger, with no bars");

            Assert.AreEqual((0, 0), GameBase.WindowToScreen(0, 0));
            Assert.AreEqual((sw - 1, sh - 1), GameBase.WindowToScreen(w - 1, h - 1));
            Assert.AreEqual((sw / 2, sh / 2), GameBase.WindowToScreen(w / 2, h / 2));
            Assert.AreEqual((100, 200), GameBase.WindowToScreen((int)((100 + 0.5f) * windowsScaling), (int)((200 + 0.5f) * windowsScaling)));
            (int x, int y) = GameBase.ScreenToWindow(100, 200);
            Assert.AreEqual((100, 200), GameBase.WindowToScreen(x, y), "a cursor the game moves is read back where it was put");

            var pressed = Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            var released = Microsoft.Xna.Framework.Input.ButtonState.Released;
            var mouse = DefaultInputProvider.ToScreen(new Microsoft.Xna.Framework.Input.MouseState(w - 1, h - 1, 120, pressed, released, released, released, released));
            Assert.AreEqual((sw - 1, sh - 1), (mouse.X, mouse.Y), "the game reads the mouse in its own pixels");
            Assert.AreEqual((120, pressed), (mouse.ScrollWheelValue, mouse.LeftButton), "with its wheel and buttons");
        }, sw, sh);
    }

    [TestMethod]
    [DataRow(1.5f)]
    [DataRow(2f)]
    public void TheWindowsCursorIsAsBigAsTheStretchedPicture(float windowsScaling)
    {
        System.Windows.Forms.Cursor formCursor = Game.Form.Cursor;
        bool mouseVisible = Game.IsMouseVisible;
        try
        {
            Ship_Game.GameScreens.GameCursors.Initialize(Game, software: false);
            float unstretched = Ship_Game.GameScreens.GameCursors.Cinematic.HotSpot.X;
            Assert.IsTrue(unstretched > 0, "setup: the Cinematic cursor's hot spot is in its middle");
            ToolTip.CreateTooltip("a tip");
            AssertEqual(1, ToolTip.ActiveTipCount, "setup");
            ApplyGraphicsAndRestore(windowsScaling, WindowMode.Borderless, enableUIScale: false, () =>
            {
                AssertEqual(0, ToolTip.ActiveTipCount, "a tip drawn with the old scale's font is gone");
                Ship_Game.GameScreens.GameCursors.Draw(Game, Game.Manager.SpriteBatch, Vector2.Zero, software: false);
                AssertEqual(unstretched * windowsScaling, Ship_Game.GameScreens.GameCursors.Cinematic.HotSpot.X, "the cursor is enlarged with the picture");
            });
        }
        finally
        {
            Game.Form.Cursor = formCursor;
            Game.IsMouseVisible = mouseVisible;
            GameCursorTests.UnloadCursors();
        }
    }

    [TestMethod]
    public void InFullscreenAtALowerResolutionOnlyTheGamesScreenHasDepthAndMultisampling()
    {
        if (System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        ApplyGraphicsAndRestore(1f, WindowMode.Fullscreen, enableUIScale: false, () =>
        {
            PresentationParameters p = Game.GraphicsDevice.PresentationParameters;
            Assert.AreEqual(DepthFormat.None, p.DepthStencilFormat, "the window only shows the stretched screen");
            Assert.AreEqual(0, p.MultiSampleCount);
            Assert.AreNotEqual(DepthFormat.None, GameBase.ScreenTarget.DepthStencilFormat, "the game draws into its screen");
            Assert.AreEqual(GameBase.ScreenMultiSampleCount, GameBase.ScreenTarget.MultiSampleCount);
            using RenderTarget2D target = RenderTargets.Create(Game.GraphicsDevice, 64, 64);
            Assert.AreEqual(GameBase.ScreenTarget.DepthStencilFormat, target.DepthStencilFormat, "render targets match the screen");
            Assert.AreEqual(GameBase.ScreenTarget.MultiSampleCount, target.MultiSampleCount);
        });
        ApplyGraphicsAndRestore(1f, WindowMode.Borderless, enableUIScale: false, () =>
        {
            Assert.IsNull(GameBase.ScreenTarget);
            Assert.AreNotEqual(DepthFormat.None, Game.GraphicsDevice.PresentationParameters.DepthStencilFormat, "unstretched, the game draws into the window");
        });
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(2f, WindowMode.Borderless)]
    public void AWindowEnlargedByWindowsScalingKeepsDepthAndMultisamplingInItsBackBuffer(float windowsScaling, WindowMode mode)
    {
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () =>
        {
            PresentationParameters p = Game.GraphicsDevice.PresentationParameters;
            Assert.IsNull(GameBase.ScreenTarget, "the game draws into its back buffer, as at 100%");
            Assert.AreNotEqual(DepthFormat.None, p.DepthStencilFormat);
        });
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(2f, WindowMode.Borderless)]
    public void MovingOrRestoringAnEnlargedWindowKeepsItsBackBuffer(float windowsScaling, WindowMode mode)
    {
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () =>
        {
            (int, int) screen = (GameBase.ScreenWidth, GameBase.ScreenHeight);
            (int, int) window = (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height);
            System.Drawing.Point at = Game.Form.Location;
            Assert.AreEqual(screen, BackBuffer(), "setup");
            Assert.AreNotEqual(screen, window, "setup: an enlarged window");

            typeof(System.Windows.Forms.Form).GetMethod("OnResizeEnd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(Game.Form, new object[] { System.EventArgs.Empty });
            Assert.AreEqual(screen, BackBuffer(), "after a move, which MonoGame ends by sizing the backbuffer to the window");

            Game.Form.WindowState = System.Windows.Forms.FormWindowState.Minimized;
            Game.Form.WindowState = System.Windows.Forms.FormWindowState.Normal;
            Assert.AreEqual(screen, BackBuffer(), "after a restore from minimized");
            Assert.AreEqual(window, (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height), "in the same window");
            Assert.AreEqual(at, Game.Form.Location, "where it was");
        });
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(2f, WindowMode.Borderless)]
    public void AnAltTabRepairGivesAnEnlargedWindowItsBackBufferBackWhereThePlayerPutIt(float windowsScaling, WindowMode mode)
    {
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () =>
        {
            (int, int) screen = (GameBase.ScreenWidth, GameBase.ScreenHeight);
            System.Drawing.Size window = Game.Form.ClientSize;
            Game.Form.Location = new System.Drawing.Point(Game.Form.Left + 7, Game.Form.Top + 5);
            System.Drawing.Point at = Game.Form.Location;

            (Game.Graphics.PreferredBackBufferWidth, Game.Graphics.PreferredBackBufferHeight) = (window.Width, window.Height);
            Game.Graphics.ApplyChanges();
            Assert.AreEqual((window.Width, window.Height), BackBuffer(), "setup: the back buffer drifted to the window's size");

            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo applying = typeof(GameBase).GetField("Applying", flags);
            applying.SetValue(Game, true);
            try { Activate(); }
            finally { applying.SetValue(Game, false); }
            Assert.AreEqual((window.Width, window.Height), BackBuffer(), "an activation while graphics are applied leaves them to that Apply");

            Activate();
            Assert.AreEqual(screen, BackBuffer(), "repaired");
            Assert.AreEqual(screen, (GameBase.ScreenWidth, GameBase.ScreenHeight));
            Assert.AreEqual(window, Game.Form.ClientSize, "in the same window");
            Assert.AreEqual(at, Game.Form.Location, "where the player put it");
        });
    }

    [TestMethod]
    [DataRow(1.25f)]
    [DataRow(2f)]
    public void WithUIScaleOffFullscreenAbove100PercentStretchesTheBiggestResolutionsBackBufferOverTheDisplay(float windowsScaling)
    {
        if (System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        (int displayW, int displayH) = Game.DisplaySize;
        (int bw, int bh) = GameBase.BiggestResolution(false, displayW, displayH, windowsScaling);
        ApplyGraphicsAndRestore(windowsScaling, WindowMode.Fullscreen, enableUIScale: false, () =>
        {
            Assert.AreEqual((displayW, displayH), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height), "a window over the display");
            Assert.AreEqual(System.Windows.Forms.FormBorderStyle.None, Game.Form.FormBorderStyle);
            Assert.AreEqual((bw, bh), BackBuffer(), "the biggest resolution, stretched over the display by DXGI");
            Assert.IsNull(GameBase.ScreenTarget, "straight into the back buffer");
            Assert.AreEqual((bw, bh), (GameBase.ScreenWidth, GameBase.ScreenHeight));
            Assert.AreNotEqual(DepthFormat.None, Game.GraphicsDevice.PresentationParameters.DepthStencilFormat);
            Assert.AreEqual((bw - 1, bh - 1), GameBase.WindowToScreen(displayW - 1, displayH - 1), "the mouse maps over the whole display");
            Assert.AreEqual(Game.Form.Handle, GameBase.OwnFullscreenWindow, "the window a crash minimizes");
            Assert.AreEqual(WindowMode.Fullscreen, CurrentWindow().Mode, "the tests see it as Fullscreen");
        }, bw, bh);
        ApplyGraphicsAndRestore(windowsScaling, WindowMode.Fullscreen, enableUIScale: false, () =>
        {
            Assert.AreEqual((bw, bh), BackBuffer(), "a lower resolution is drawn into the same back buffer");
            Assert.AreEqual((400, 200), (GameBase.ScreenTarget.Width, GameBase.ScreenTarget.Height), "through the game's screen, for the black bars");
            Assert.AreEqual((400, 200), (GameBase.ScreenWidth, GameBase.ScreenHeight));
            var picture = GameBase.FitScreen(displayW, displayH, 400, 200);
            Assert.AreEqual((0, 0), GameBase.WindowToScreen(picture.X, picture.Y), "the mouse maps over the picture, not the bars beside it");
            Assert.AreEqual((200, 100), GameBase.WindowToScreen(picture.X + picture.Width / 2, picture.Y + picture.Height / 2));
            Assert.AreEqual(picture.Width / 400f, GameBase.ScreenStretch, 0.01f);
        }, 400, 200);
    }

    [TestMethod]
    public void AnAltTabRepairPutsAFullscreenWindowBackOverTheDisplay()
    {
        if (System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        (int displayW, int displayH) = Game.DisplaySize;
        (int bw, int bh) = GameBase.BiggestResolution(false, displayW, displayH, 2f);
        ApplyGraphicsAndRestore(2f, WindowMode.Fullscreen, enableUIScale: false, () =>
        {
            System.Drawing.Point overDisplay = Game.Form.Location;
            Game.Form.Location = new System.Drawing.Point(overDisplay.X + 7, overDisplay.Y + 5);
            (Game.Graphics.PreferredBackBufferWidth, Game.Graphics.PreferredBackBufferHeight) = (displayW, displayH);
            Game.Graphics.ApplyChanges();
            Assert.AreEqual((displayW, displayH), BackBuffer(), "setup: the back buffer drifted to the window's size");

            Activate();
            Assert.AreEqual((bw, bh), BackBuffer(), "repaired");
            Assert.AreEqual(overDisplay, Game.Form.Location, "over the display again");
            Assert.AreEqual((displayW, displayH), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height));
        }, bw, bh);
    }

    [TestMethod]
    [DataRow(WindowMode.Fullscreen)]
    [DataRow(WindowMode.Borderless)]
    public void AShownWindowStretchedOverTheDisplayIsMaximizedAndNeverShowsSmaller(WindowMode mode)
    {
        if (mode == WindowMode.Fullscreen && System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        (int displayW, int displayH) = Game.DisplaySize;
        (int bw, int bh) = GameBase.BiggestResolution(false, displayW, displayH, 2f);
        var sizes = new System.Collections.Generic.List<System.Drawing.Size>();
        void OnSizeChanged(object sender, System.EventArgs e) => sizes.Add(Game.Form.ClientSize);
        bool shown = Game.Visible;
        Game.Visible = Game.Form.Visible = true;
        try
        {
            ApplyGraphicsAndRestore(2f, mode, enableUIScale: false, () =>
            {
                Assert.AreEqual(System.Windows.Forms.FormWindowState.Maximized, Game.Form.WindowState);
                Assert.AreEqual((displayW, displayH), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height), "over the display");
                Assert.AreEqual((bw, bh), BackBuffer(), "the biggest resolution, stretched");
                Assert.AreEqual(2f, GameBase.ScreenStretch, 0.01f);
                Assert.AreEqual((bw - 1, bh - 1), GameBase.WindowToScreen(displayW - 1, displayH - 1), "the mouse maps over the whole display");

                Game.Form.SizeChanged += OnSizeChanged;
                GraphicsSettings settings = GraphicsSettings.FromGlobalStats();
                (settings.Mode, settings.Width, settings.Height, settings.EnableUIScale) = (mode, bw, bh, false);
                ApplyGraphics(settings);
                (Game.Graphics.PreferredBackBufferWidth, Game.Graphics.PreferredBackBufferHeight) = (displayW, displayH);
                Game.Graphics.ApplyChanges();
                Activate();
                Game.Form.SizeChanged -= OnSizeChanged;

                Assert.AreEqual((bw, bh), BackBuffer(), "applied again and repaired");
                Assert.AreEqual((displayW, displayH), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height));
                Assert.AreEqual(2f, GameBase.ScreenStretch, 0.01f);
                Assert.IsFalse(sizes.Any(s => s != new System.Drawing.Size(displayW, displayH)), "the window never showed smaller: " + string.Join(", ", sizes));
                Game.Form.Visible = false;
                Assert.AreEqual((bw, bh), BackBuffer(), "a later resize leaves the back buffer as it is");
            }, bw, bh);
        }
        finally
        {
            Game.Form.SizeChanged -= OnSizeChanged;
            Game.Visible = Game.Form.Visible = shown;
            Game.Form.WindowState = System.Windows.Forms.FormWindowState.Normal;
        }
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(2f, WindowMode.Borderless)]
    public void ApplyingAgainOrRepairingAnEnlargedWindowNeverShowsItSmaller(float windowsScaling, WindowMode mode)
    {
        if (mode == WindowMode.Fullscreen && System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () =>
        {
            System.Drawing.Size window = Game.Form.ClientSize;
            var sizes = new System.Collections.Generic.List<System.Drawing.Size>();
            void OnSizeChanged(object sender, System.EventArgs e) => sizes.Add(Game.Form.ClientSize);
            Game.Form.SizeChanged += OnSizeChanged;
            try
            {
                GraphicsSettings settings = GraphicsSettings.FromGlobalStats();
                (settings.Mode, settings.Width, settings.Height, settings.EnableUIScale) = (mode, GameBase.ScreenWidth, GameBase.ScreenHeight, false);
                ApplyGraphics(settings);
                (Game.Graphics.PreferredBackBufferWidth, Game.Graphics.PreferredBackBufferHeight) = (window.Width, window.Height);
                Game.Graphics.ApplyChanges();
                Activate();
            }
            finally { Game.Form.SizeChanged -= OnSizeChanged; }
            Assert.AreEqual(window, Game.Form.ClientSize, "setup: the same window after an Apply and a repair");
            Assert.AreNotEqual((window.Width, window.Height), BackBuffer(), "setup: stretched");
            Assert.AreEqual("", string.Join(", ", sizes), "the window never changed size on the way");
        }, 320, 240);
    }

    [TestMethod]
    public void AWindowAsBigAsTheDisplayAllowsIsStretchedEvenlyAndTheMouseFollowsIt()
    {
        (int displayW, int displayH) = Game.DisplaySize;
        (int sw, int sh) = GameBase.BiggestResolution(false, displayW, displayH, 1.25f);
        ApplyGraphicsAndRestore(1.25f, WindowMode.Windowed, enableUIScale: false, () =>
        {
            System.Drawing.Size client = Game.Form.ClientSize;
            Assert.IsTrue(client.Height <= GameBase.HeightInWindow(WindowMode.Windowed, displayH), "the window fits the height Windows allows");
            Assert.AreEqual(client.Width / (float)sw, client.Height / (float)sh, 0.01f, "stretched as much across as down");
            Assert.AreEqual((0, 0), GameBase.WindowToScreen(0, 0));
            Assert.AreEqual((sw - 1, sh - 1), GameBase.WindowToScreen(client.Width - 1, client.Height - 1), "the mouse maps over the whole window, as DXGI fills it");
            Assert.AreEqual((sw / 2, sh / 2), GameBase.WindowToScreen(client.Width / 2, client.Height / 2));
        }, sw, sh);
    }

    [TestMethod]
    [DataRow(1f, WindowMode.Windowed, false)]
    [DataRow(1f, WindowMode.Borderless, false)]
    [DataRow(1.25f, WindowMode.Windowed, true)]
    [DataRow(1.25f, WindowMode.Borderless, true)]
    public void NothingIsStretchedAt100PercentOrWithUIScaleOn(float windowsScaling, WindowMode mode, bool enableUIScale)
    {
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale, () =>
        {
            Assert.AreEqual((640, 480), BackBuffer());
            Assert.AreEqual((640, 480), (GameBase.ScreenWidth, GameBase.ScreenHeight));
            Assert.IsNull(GameBase.ScreenTarget);
            Assert.AreEqual((321, 123), GameBase.WindowToScreen(321, 123));
        });
    }

    [TestMethod]
    public void AnAltTabRestoreLeavesTheFontsAlone()
    {
        var oldScale = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        System.Reflection.FieldInfo restoring = typeof(GameBase).GetField("Restoring", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        try
        {
            SetUIScale(2f);
            Game.SetVirtualScreen(3840, 2160);
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            Font twoTimes = Get<Font[]>(Fonts.Arial12Bold, "ScaledFonts")[8];
            Assert.IsNotNull(twoTimes, "setup: the 2x fonts are loaded");
            restoring.SetValue(Game, true);
            ApplyGraphicsAndRestore(1f, WindowMode.Borderless, enableUIScale: false, () =>
            {
                Assert.AreSame(twoTimes, Get<Font[]>(Fonts.Arial12Bold, "ScaledFonts")[8], "the loading thread may be changing the fonts");
                Assert.IsFalse(twoTimes.XnaFont.Texture.IsDisposed);
            });
        }
        finally
        {
            restoring.SetValue(Game, false);
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = oldScale;
            Game.RestoreScreen();
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
        }
    }

    [TestMethod]
    [DataRow(1.25f, WindowMode.Windowed)]
    [DataRow(1f, WindowMode.Borderless)]
    [DataRow(1f, WindowMode.Fullscreen)]
    public void TheTestWindowStaysHiddenWhenTheTestsSwitchIt(float windowsScaling, WindowMode mode)
    {
        ApplyGraphicsAndRestore(windowsScaling, mode, enableUIScale: false, () => AssertEqual(Game.Visible, Game.Form.Visible, "while switched"));
        AssertEqual(Game.Visible, Game.Form.Visible, "after");
    }

    [TestMethod]
    [DataRow(1f, WindowMode.Borderless, System.Windows.Forms.FormBorderStyle.None)]
    [DataRow(1f, WindowMode.Windowed, System.Windows.Forms.FormBorderStyle.Fixed3D)]
    [DataRow(2f, WindowMode.Borderless, System.Windows.Forms.FormBorderStyle.None)]
    [DataRow(2f, WindowMode.Windowed, System.Windows.Forms.FormBorderStyle.Fixed3D)]
    public void LeavingFullscreenGivesTheWindowItsOwnBorderAndBackBuffer(float windowsScaling, WindowMode mode, System.Windows.Forms.FormBorderStyle border)
    {
        if (System.Diagnostics.Debugger.IsAttached)
            Assert.Inconclusive("under a debugger ApplyGraphics opens Fullscreen as Borderless");
        ApplyGraphicsAndRestore(windowsScaling, WindowMode.Fullscreen, enableUIScale: true, () =>
        {
            Assert.IsTrue(Game.Graphics.IsFullScreen, "setup");
            GraphicsSettings settings = CurrentWindow();
            (settings.Mode, settings.Width, settings.Height, settings.EnableUIScale) = (mode, 320, 240, false);
            ApplyGraphics(settings);
            Assert.IsFalse(Game.Graphics.IsFullScreen);
            Assert.AreEqual(border, Game.Form.FormBorderStyle);
            Assert.AreEqual((320, 240), BackBuffer());
            Assert.AreEqual((320, 240), (GameBase.ScreenWidth, GameBase.ScreenHeight));
        });
    }

    // what Windows calls when the game's window is activated, as after an Alt-Tab
    static void Activate()
        => typeof(GameBase).GetMethod("OnActivated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                           .Invoke(Game, new object[] { Game, System.EventArgs.Empty });

    static (int, int) BackBuffer()
    {
        var p = Game.GraphicsDevice.PresentationParameters;
        return (p.BackBufferWidth, p.BackBufferHeight);
    }

    static GraphicsSettings CurrentWindow()
    {
        GraphicsSettings current = GraphicsSettings.FromGlobalStats();
        if (GameBase.OwnFullscreenWindow != System.IntPtr.Zero)
        {
            (current.Mode, current.Width, current.Height, current.EnableUIScale) = (WindowMode.Fullscreen, GameBase.ScreenWidth, GameBase.ScreenHeight, false);
            return current;
        }
        (current.Width, current.Height) = BackBuffer();
        current.Mode = Game.Graphics.IsFullScreen ? WindowMode.Fullscreen
            : Game.Form.FormBorderStyle == System.Windows.Forms.FormBorderStyle.None ? WindowMode.Borderless : WindowMode.Windowed;
        current.EnableUIScale = true;
        return current;
    }

    static void ApplyGraphicsAndRestore(float windowsScaling, WindowMode mode, bool enableUIScale, System.Action test, int w = 640, int h = 480,
                                        float? uiScale = null)
    {
        GraphicsSettings before = CurrentWindow();
        float scaling = GlobalStats.WindowsScaling;
        try
        {
            GlobalStats.WindowsScaling = windowsScaling;
            GraphicsSettings settings = before.GetClone();
            (settings.Mode, settings.Width, settings.Height, settings.EnableUIScale) = (mode, w, h, enableUIScale);
            if (uiScale != null)
                settings.UIScale = uiScale.Value;
            ApplyGraphics(settings);
            test();
        }
        finally
        {
            GlobalStats.WindowsScaling = scaling;
            ApplyGraphics(before);
        }
    }

    [TestMethod]
    public void ADisplaySmallerThanTheScreensAreMadeForIsOfferedThreeQuarters()
    {
        LoadAllGameData();
        OnScreen(1366, 768, 1, () =>
        {
            OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
            UIElementV2[] all = AllElements(options).ToArray();
            UICheckBox enable = all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale));
            DropOptions<float> scales = all.OfType<DropOptions<float>>().Single();
            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual("0.75x", scales.ActiveName, "it starts at 0.75x where no bigger scale fits");
            AssertEqual(2, scales.Count, "0.75x and 1x");
            UILabel warning = all.OfType<UILabel>().Single(l => l.Text.Text == "(!)");
            AssertEqual(true, warning.Visible, "1366x768 at 0.75x is laid out in 1822x1024, under 1050 high");
        });
        OnScreen(1920, 1080, 1, () =>
        {
            (UICheckBox enable, DropOptions<float> scales) = OpenOptions();
            enable.HandleInput(ClickAt(enable.Center));
            Assert.IsFalse(Enumerable.Range(0, scales.Count).Any(i => { scales.ActiveIndex = i; return scales.ActiveName == "0.75x"; }),
                           "a display as big as the screens are made for is not offered 0.75x");
        });
    }

    [TestMethod]
    public void AtThreeQuartersTheGameDrawsABiggerScreenAndShrinksItOntoTheWindow()
    {
        LoadAllGameData();
        ApplyGraphicsAndRestore(1f, WindowMode.Windowed, enableUIScale: true, () =>
        {
            (int w, int h) = (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height);
            AssertEqual((UIScale.LayoutSize(w, UIScale.Shrink), UIScale.LayoutSize(h, UIScale.Shrink)), (GameBase.ScreenWidth, GameBase.ScreenHeight),
                        "the game draws the window's size over 0.75");
            Assert.IsNotNull(GameBase.ScreenTarget, "into its own render target");
            Assert.IsTrue(System.Math.Abs(GameBase.ScreenStretch - UIScale.Shrink) < 0.01f, $"shrunk onto the window, not by {GameBase.ScreenStretch}");
            AssertEqual((GameBase.ScreenWidth - 1, GameBase.ScreenHeight - 1), GameBase.WindowToScreen(w - 1, h - 1),
                        "the window's last pixel is the screen's last");
            Assert.AreEqual((w, h), GameBase.Resolution, "the resolution it shows at is the window's");
            GraphicsSettings current = Call<GraphicsSettings>(typeof(OptionsScreen), "CurrentSettings");
            Assert.AreEqual((w, h), (current.Width, current.Height), "Options shows the window's resolution");
            (int, int) saved = (GlobalStats.XRES, GlobalStats.YRES);
            try
            {
                GlobalStats.SaveSettings();
                Assert.AreEqual((w, h), (GlobalStats.XRES, GlobalStats.YRES), "the settings save the window's resolution, not the bigger screen's");
                Assert.IsTrue(Primitives2D.IsIntersectingScreen(new Vector2(GameBase.ScreenWidth - 10, GameBase.ScreenHeight - 10), 1f),
                              "drawing past the window's resolution but on the bigger screen is not culled");
            }
            finally { (GlobalStats.XRES, GlobalStats.YRES) = saved; }
            var osScale = typeof(Ship_Game.GameScreens.GameCursors).GetProperty("OSScale", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            AssertEqual(1f, (float)osScale.GetValue(null), "the Windows cursor keeps its size");

            foreach (bool vertical in new[] { false, true })
            {
                float[] peaks = LinePeaksAfterShrink(vertical);
                Assert.IsTrue(peaks.Length > 50, $"setup: {peaks.Length} lines found");
                Assert.IsTrue(peaks.Max() - peaks.Min() < 60,
                              $"lines one pixel thin come out about as bright as each other, not {peaks.Min():0} to {peaks.Max():0} (vertical {vertical})");
            }
        }, 1000, 700, uiScale: UIScale.Shrink); // neither side a multiple of 3, so the screen is not exactly the window over 0.75
    }

    // white lines one pixel thin, three pixels apart, drawn into the screen and shrunk onto the window: the brightest pixel of each
    static float[] LinePeaksAfterShrink(bool vertical)
    {
        Microsoft.Xna.Framework.Graphics.GraphicsDevice device = Game.GraphicsDevice;
        device.SetRenderTarget(GameBase.ScreenTarget);
        device.Clear(Microsoft.Xna.Framework.Color.Black);
        var batch = Game.Manager.SpriteBatch;
        batch.SafeBegin();
        int across = vertical ? GameBase.ScreenWidth : GameBase.ScreenHeight;
        for (int i = 0; i < across; i += 3)
        {
            var line = vertical ? new SDGraphics.Rectangle(i, 0, 1, GameBase.ScreenHeight) : new SDGraphics.Rectangle(0, i, GameBase.ScreenWidth, 1);
            batch.FillRectangle(line, Microsoft.Xna.Framework.Color.White);
        }
        batch.SafeEnd();
        Call<object>(Game, "StretchScreenTarget");
        var p = device.PresentationParameters;
        var pixels = new Microsoft.Xna.Framework.Color[p.BackBufferWidth * p.BackBufferHeight];
        device.GetBackBufferData(pixels);
        var cut = new float[vertical ? p.BackBufferWidth : p.BackBufferHeight];
        for (int i = 0; i < cut.Length; ++i)
            cut[i] = (vertical ? pixels[p.BackBufferHeight / 2 * p.BackBufferWidth + i] : pixels[i * p.BackBufferWidth + p.BackBufferWidth / 2]).R;
        var peaks = new System.Collections.Generic.List<float>();
        for (int i = 1; i < cut.Length - 1; ++i)
            if (cut[i] > 20 && cut[i] >= cut[i - 1] && cut[i] > cut[i + 1])
                peaks.Add(cut[i]);
        return peaks.ToArray();
    }

    [TestMethod]
    public void OptionsListsTheModesOfTheDisplayTheTestsFake()
    {
        LoadAllGameData();
        OnScreen(1920, 1080, 1, () =>
        {
            OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
            TickEnableUIScale(options);
            var resolution = AllElements(options).OfType<DropOptions<(int, int)>>().Single();
            Assert.IsTrue(resolution.Contains(s => s == (3840, 2160)), "a 4K display's own resolution");
            Assert.IsTrue(resolution.Contains(s => s == (3440, 1440)));
        });
    }

    [TestMethod]
    public void WithUIScaleOnThePlayerCanPick1xForTheDisplaysOwnPixels()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 2, () =>
        {
            var scales = AllElements(Open(new OptionsScreen(new MainMenuScreen()))).OfType<DropOptions<float>>().Single();
            Assert.IsTrue(scales.IndexOfEntry("1x") >= 0, "1x is listed while UI Scale is on");
            scales.OnValueChange(1f);
            GlobalStats.UIScale = 1f;
            AssertEqual(1f, UIScale.ForScreens, "and draws the UI at its normal size");
        });
    }

    [TestMethod]
    public void OptionsShowsTheRealResolutionAndOnlyTheScalesThatFit()
    {
        LoadAllGameData();
        foreach ((int w, int h, int scales) in new[] { (3840, 2160, 5), (2560, 1440, 4) })
        {
            OnScreen(w, h, 2, () =>
            {
                OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
                UIElementV2[] all = AllElements(options).ToArray();
                var resolution = all.OfType<DropOptions<(int, int)>>().Single();
                var scale = all.OfType<DropOptions<float>>().Single();
                AssertEqual($"{w} x {h}", resolution.ActiveName);
                AssertEqual("2x", scale.ActiveName);
                AssertEqual(scales, scale.Count, $"scales that fit {w}x{h}");
                AssertEqual(resolution.X, scale.X);
                var language = all.OfType<DropOptions<Language>>().Single();
                Assert.IsTrue(language.Right <= options.Rect.Right, $"the language list ends at {language.Right}, inside the window's {options.Rect.Right}");
            });
        }
    }

    class FullScreen : GameScreen
    {
        public FullScreen() : base(null, new Rectangle(0, 0, GameBase.ScreenWidth, GameBase.ScreenHeight), null) { }
    }

    [TestMethod]
    public void AScreenIsLaidOutAgainWhenTheScaleOrResolutionChanges()
    {
        OnScreen(2560, 1440, 1, () =>
        {
            FullScreen screen = Open(new FullScreen());
            void Expect(int width, int height, float scale, bool lowRes, int layoutWidth, int layoutHeight)
            {
                Game.SetVirtualScreen(width, height);
                SetUIScale(scale);
                Game.Manager.LoadContent(deviceWasReset: true);
                AssertEqual(lowRes, screen.LowRes, $"{width}x{height}");
                AssertEqual(new Rectangle(0, 0, layoutWidth, layoutHeight), screen.Rect);
            }
            Expect(2560, 1440, 1f, false, 2560, 1440);
            Expect(2560, 1440, 2f, true, 1280, 720);
            Expect(3840, 2160, 3f, true, 1280, 720);
            Expect(3840, 2160, 2f, false, 1920, 1080);
            Expect(1920, 1080, 2f, true, 1280, 720);
            Expect(2560, 1440, 1f, false, 2560, 1440);
        });
    }

    [TestMethod]
    public void AButtonsTextIsInItsMiddleAtEachScale()
    {
        LoadAllGameData();
        foreach (float scale in UIScale.Scales)
        {
            OnScreen((int)(1920 * scale), (int)(1080 * scale), scale, () =>
            {
                var button = new UIButton(ButtonStyle.Default, new Vector2(20, 20), GameText.NewGame);
                using var frame = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(Game.GraphicsDevice, (int)(300 * scale), (int)(100 * scale));
                Microsoft.Xna.Framework.Color[] with = Draw(button, frame);
                button.Text = "";
                Microsoft.Xna.Framework.Color[] without = Draw(button, frame);

                int[] ink = Enumerable.Range(0, with.Length).Where(i => with[i].R - without[i].R > 100).Select(i => i / frame.Width).ToArray();
                Assert.IsTrue(ink.Length > 0, "setup: no text drawn");
                float middle = (ink.Min() + ink.Max() + 1) / 2f;
                float wanted = (button.Y + button.Height / 2f) * scale;
                Assert.IsTrue(System.Math.Abs(middle - wanted) <= 1.5f, $"at {scale}x the text's middle is row {middle}, the button's {wanted}");
            });
        }
    }

    static Microsoft.Xna.Framework.Color[] Draw(UIElementV2 element, Microsoft.Xna.Framework.Graphics.RenderTarget2D frame, bool layout = true)
    {
        var batch = Game.Manager.SpriteBatch;
        Game.GraphicsDevice.SetRenderTarget(frame);
        Game.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Black);
        if (layout)
            element.PerformLayout();
        using (UIScale.Enter(new FullScreen()))
        {
            batch.SafeBegin();
            element.Draw(batch, new DrawTimes());
            batch.SafeEnd();
        }
        Game.GraphicsDevice.SetRenderTarget(null);
        var pixels = new Microsoft.Xna.Framework.Color[frame.Width * frame.Height];
        frame.GetData(pixels);
        return pixels;
    }

    [TestMethod]
    public void TheModsScreensListsAreTitledForWhatTheyHold()
    {
        LoadAllGameData();
        OnScreen(1920, 1080, 1, () =>
        {
            string[] titles = AllElements(Open(new ModManager(new MainMenuScreen()))).OfType<Submenu>()
                .SelectMany(s => s.Tabs).Select(t => t.Title).ToArray();
            CollectionAssert.AreEquivalent(new[] { Localizer.Token(GameText.LoadModification), Localizer.Token(GameText.AvailableModifications) }, titles);
        });
    }

    [TestMethod]
    public void TheResolutionListShowsASizeTheDisplayDoesNotList()
    {
        LoadAllGameData();
        OnScreen(2752, 1152, 1, () =>
        {
            var options = new OptionsScreen(new MainMenuScreen());
            Game.Manager.AddScreenAndLoadContent(options);
            AssertEqual("2752 x 1152", AllElements(options).OfType<DropOptions<(int, int)>>().Single().ActiveName);
        });
    }

    static void WithOptions(System.Action<OptionsScreen, UICheckBox, DropOptions<float>> test)
    {
        GraphicsSettings before = GraphicsSettings.FromGlobalStats();
        GraphicsSettings window = CurrentWindow();
        try
        {
            OnScreen(3840, 2160, 1, () =>
            {
                GlobalStats.UIScale = 1.5f;
                OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
                UIElementV2[] all = AllElements(options).ToArray();
                test(options, all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale)),
                     all.OfType<DropOptions<float>>().Single());
            });
        }
        finally
        {
            Call<object>(before, "SetGlobalStats");
            ApplyGraphics(window);
            Game.RestoreScreen();
        }
    }

    static (bool, float) SavedScale() => (GlobalStats.EnableUIScale, GlobalStats.UIScale);

    [TestMethod]
    public void ClosingOptionsWithoutApplyLeavesTheUIScaleAsItWas()
    {
        LoadAllGameData();
        WithOptions((options, enable, scales) =>
        {
            enable.HandleInput(ClickAt(enable.Center));
            scales.ActiveValue = 2f;
            scales.OnValueChange(2f);
            Assert.AreEqual((false, 1.5f), SavedScale(), "before Apply");
            options.ExitScreen();
            Game.Manager.Update(new UpdateTimes(1 / 60f, 0f));
            Assert.AreEqual((false, 1.5f), SavedScale(), "after closing");
            Assert.AreEqual((3840, 2160), (GlobalStats.XRES, GlobalStats.YRES));
        });
    }

    [TestMethod]
    public void ApplyChangesTheUIScaleAndTheCountdownPutsItBack()
    {
        LoadAllGameData();
        WithOptions((options, enable, scales) =>
        {
            enable.HandleInput(ClickAt(enable.Center));
            scales.OnValueChange(2f);
            Assert.IsFalse(Get<GraphicsSettings>(options, "Original").Equals(Get<GraphicsSettings>(options, "New")), "so Apply asks to keep the changes");
            Call<object>(options, "ApplyOptions");
            Assert.AreEqual((true, 2f), SavedScale());
            AssertEqual(UIScale.ForScreens, options.LayoutScale, "laid out again");
            for (int second = 0; second < 13; ++second)
                Game.Manager.Update(new UpdateTimes(1f, 0f));
            Assert.AreEqual((false, 1.5f), SavedScale(), "the countdown ran out");
            AssertEqual(1f, options.LayoutScale);
        });
    }

    sealed class BrokenScreen : MockGameScreen
    {
        public bool Broken;
        public override void LoadContent()
        {
            if (Broken)
                throw new System.InvalidOperationException("this screen does not load");
            base.LoadContent();
        }
    }

    [TestMethod]
    public void AScreenThatDoesNotLoadAtTheNewUIScalePutsTheOldOneBack()
    {
        LoadAllGameData();
        WithOptions((options, enable, scales) =>
        {
            BrokenScreen screen = Open(new BrokenScreen());
            enable.HandleInput(ClickAt(enable.Center));
            screen.Broken = true;
            Call<object>(options, "ApplyOptions");
            Assert.AreEqual((true, 1.25f), SavedScale());
            screen.Broken = false;
            Call<object>(options, "InvokePendingActions");
            Assert.AreEqual((false, 1.5f), SavedScale());
        });
    }

    [TestMethod]
    public void PickingAResolutionShowsTheScalesThatFitItBeforeApply()
    {
        LoadAllGameData();
        OnScreen(1440, 900, 1, () =>
        {
            UIElementV2[] all = AllElements(Open(new OptionsScreen(new MainMenuScreen()))).ToArray();
            var resolution = all.OfType<DropOptions<(int, int)>>().Single();
            var scales = all.OfType<DropOptions<float>>().Single();
            UICheckBox enable = all.OfType<UICheckBox>().Single(c => c.Text.Text == Localizer.Token(GameText.EnableUIScale));
            resolution.OnValueChange((3840, 2160));
            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual(5, scales.Count);
            resolution.OnValueChange((1920, 1080));
            AssertEqual(3, scales.Count);
            AssertEqual("1.25x", scales.ActiveName);
            resolution.OnValueChange((1440, 900));
            AssertEqual(2, scales.Count, "0.75x and 1x");

            resolution.OnValueChange((3840, 2160));
            scales.HandleInput(ClickAt(scales.Center));
            AssertEqual(true, scales.Open);
            enable.HandleInput(ClickAt(enable.Center));
            AssertEqual(false, scales.Open, "an open list closes when it is made again");
        });
    }

    [TestMethod]
    public void WithUIScaleOffTheResolutionIsNoBiggerThanTheDisplayWindowsScales()
    {
        Assert.AreEqual((1920, 1080), GameBase.BiggestResolution(false, 3840, 2160, 2f));
        Assert.AreEqual((2752, 1152), GameBase.BiggestResolution(false, 3440, 1440, 1.25f));
        Assert.AreEqual((1463, 823), GameBase.BiggestResolution(false, 2560, 1440, 1.75f));
        Assert.AreEqual((3840, 2160), GameBase.BiggestResolution(true, 3840, 2160, 2f));

        (int displayW, int displayH) = Game.DisplaySize;
        ApplyGraphicsAndRestore(2f, WindowMode.Borderless, enableUIScale: false, () =>
        {
            Assert.AreEqual(((int)System.MathF.Round(displayW / 2f), (int)System.MathF.Round(displayH / 2f)), (GameBase.ScreenWidth, GameBase.ScreenHeight));
            Assert.AreEqual((GameBase.ScreenWidth, GameBase.ScreenHeight), BackBuffer(), "stretched over the display by DXGI");
            Assert.AreEqual((displayW, displayH), (Game.Form.ClientSize.Width, Game.Form.ClientSize.Height));
        }, displayW, displayH);

        LoadAllGameData();
        float scaling = GlobalStats.WindowsScaling;
        try
        {
            GlobalStats.WindowsScaling = 2f;
            OnScreen(1280, 720, 1, () =>
            {
                AssertEqual((3840, 2160), Game.DisplaySize, "setup: a 4K display");
                var resolution = AllElements(Open(new OptionsScreen(new MainMenuScreen()))).OfType<DropOptions<(int, int)>>().Single();
                Assert.IsFalse(resolution.Contains(s => s.Item1 > 1920 || s.Item2 > 1080), "the list stops at the size Windows scales the display to");
                Assert.IsTrue(resolution.Contains(s => s == (1920, 1080)));
                Assert.IsTrue(resolution.Contains(s => s == (1280, 720)), "and shows the current size");
            });
        }
        finally
        {
            GlobalStats.WindowsScaling = scaling;
        }
    }

    [TestMethod]
    public void AWindowAsTallAsTheDisplayGetsTheSameHeightEachTimeWithItsTitleBarOnTheDisplay()
    {
        (int displayW, int displayH) = Game.DisplaySize;
        ApplyGraphicsAndRestore(1f, WindowMode.Windowed, enableUIScale: true, () =>
        {
            for (int i = 0; i < 2; ++i)
            {
                GraphicsSettings settings = CurrentWindow();
                (settings.Mode, settings.Width, settings.Height, settings.EnableUIScale) = (WindowMode.Windowed, displayW, displayH, true);
                ApplyGraphics(settings);
                AssertEqual(GameBase.HeightInWindow(WindowMode.Windowed, displayH), Game.Form.ClientSize.Height, $"apply {i + 1}");
                Assert.AreEqual((Game.Form.ClientSize.Width, Game.Form.ClientSize.Height), BackBuffer(), $"apply {i + 1}: the back buffer is the window it got");
                Assert.AreEqual(BackBuffer(), (GameBase.ScreenWidth, GameBase.ScreenHeight));
                Assert.IsTrue(Game.Form.Top >= System.Windows.Forms.Screen.PrimaryScreen.Bounds.Top, $"apply {i + 1}: the title bar is on the display");
            }
        }, displayW, displayH);
    }

    [TestMethod]
    public void OptionsShowsTheScalesThatFitAWindowWithATitleBar()
    {
        (int displayW, int displayH) = Game.DisplaySize;
        ApplyGraphicsAndRestore(1f, WindowMode.Windowed, enableUIScale: true, () =>
        {
            AssertEqual(GameBase.ScreenHeight, GameBase.HeightInWindow(WindowMode.Windowed, displayH));
            Assert.IsTrue(GameBase.ScreenHeight < displayH);
        }, displayW, displayH);
        AssertEqual(displayH, GameBase.HeightInWindow(WindowMode.Borderless, displayH));
        AssertEqual(480, GameBase.HeightInWindow(WindowMode.Windowed, 480));

        LoadAllGameData();
        OnScreen(3840, 2160, 1, () =>
        {
            OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
            TickEnableUIScale(options);
            var scales = AllElements(options).OfType<DropOptions<float>>().Single();
            AssertEqual(5, scales.Count);
            Get<GraphicsSettings>(options, "New").Mode = WindowMode.Fullscreen;
            Call<object>(options, "Fullscreen_OnClick", new UILabel(""));
            AssertEqual(WindowMode.Windowed, Get<GraphicsSettings>(options, "New").Mode);
            AssertEqual(ScalesThatFit(3840, GameBase.HeightInWindow(WindowMode.Windowed, 2160)), scales.Count);
        });

        foreach (int width in new[] { 3840, 3740 }) OnScreen(width, GameBase.HeightInWindow(WindowMode.Windowed, 2160), 1, () =>
        {
            GlobalStats.WindowMode = WindowMode.Windowed;
            OptionsScreen options = Open(new OptionsScreen(new MainMenuScreen()));
            AssertEqual($"{width} x 2160", AllElements(options).OfType<DropOptions<(int, int)>>().Single().ActiveName);
        });

        static int ScalesThatFit(int w, int h)
            => (UIScale.OffersShrink(w, h) ? 1 : 0) + 1 + UIScale.Scales.Count(s => s > 1f && UIScale.Fit(s, w, h) == s);
    }

    [TestMethod]
    public void TheArmoryFitsItsScreenAtAUIScale()
    {
        LoadAllGameData();
        OnScreen(2560, 1440, 1.5f, () =>
        {
            var armory = Open(new Ship_Game.GameScreens.Armory.ArmoryScreen(OpenUniverse(), null));
            Assert.IsTrue(armory.ScreenWidth < 2560, $"setup: the Armory is laid out narrower than the display, not {armory.ScreenWidth}");
            foreach (UIElementV2 e in AllElements(armory).Where(e => e.Visible))
                Assert.IsTrue(e.Right <= armory.ScreenWidth + 1 && e.Bottom <= armory.ScreenHeight + 1,
                              $"{e.GetType().Name} {e.Rect} lies inside the Armory's {armory.ScreenWidth}x{armory.ScreenHeight}");
        });
    }

    [TestMethod]
    public void ABatchBegunWithItsOwnTransformIsDrawnAtTheUIScale()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 2f, () =>
        {
            var screen = new FullScreen();
            AssertEqual(2f, screen.LayoutScale, "setup: the screen is laid out at 2x");
            var device = Game.GraphicsDevice;
            using var frame = new RenderTarget2D(device, 64, 64);
            var batch = Game.Manager.SpriteBatch;
            device.SetRenderTarget(frame);
            device.Clear(Microsoft.Xna.Framework.Color.Black);
            using (UIScale.Enter(screen))
            {
                batch.SafeBegin(SpriteBlendMode.AlphaBlend, Microsoft.Xna.Framework.Graphics.RasterizerState.CullNone,
                                Microsoft.Xna.Framework.Matrix.Identity);
                batch.FillRectangle(new SDGraphics.Rectangle(10, 10, 4, 4), Microsoft.Xna.Framework.Color.White);
                batch.SafeEnd();
            }
            device.SetRenderTarget(null);
            var pixels = new Microsoft.Xna.Framework.Color[64 * 64];
            frame.GetData(pixels);
            Assert.AreEqual(255, pixels[26 * 64 + 26].R, "a square at (10, 10) 4 wide covers (20, 20) to (28, 28) at 2x");
            Assert.AreEqual(0, pixels[12 * 64 + 12].R, "and not the unscaled (10, 10) to (14, 14)");
        });
    }
}
