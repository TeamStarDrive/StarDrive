using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.MainMenu;
using Ship_Game.GameScreens.NewGame;
using Ship_Game.UI;

namespace UnitTests.UI;

/// <summary>
/// The screens drawn at the UI Scale (GameScreen.ScalesWithUI), run by the engine at 1x, 2x and 3x.
/// At each scale all of a screen's own text must be that many times bigger than at 1x, in the same place
/// scaled, on the screen, and not overlapping other text. Frames are saved to ScreenTest.ShotsFolder.
/// </summary>
[TestClass]
public class UIScaleScreenTests : ScreenTest
{
    static T Open<T>(T screen) where T : GameScreen
    {
        Game.Manager.AddScreenAndLoadContent(screen);
        return screen;
    }

    static MainMenuScreen MainMenu() => Open(new MainMenuScreen());
    static RaceDesignScreen RaceDesign() => Open(new RaceDesignScreen(MainMenu()));

    ScreenShot[] CheckScreen(Type screen, Func<GameScreen> open, string[] textChangesWithScale = null, bool textIsInPicture = false)
    {
        LoadAllGameData();
        ScreenShot[] shots = CaptureAtEachScale(screen.Name, open);
        AssertScalesWell(shots, screen, textChangesWithScale, textIsInPicture);
        return shots;
    }

    [TestMethod] public void MainMenuScales()   => CheckScreen(typeof(MainMenuScreen), MainMenu);
    // the UI Scale dropdown shows the scale it was drawn at
    [TestMethod] public void OptionsScales()    => CheckScreen(typeof(OptionsScreen), () => new OptionsScreen(MainMenu()),
                                                               textChangesWithScale: new[] { "1x", "2x", "3x", "1920 x 1080" }); // and the screen's resolution
    [TestMethod] public void MessageBoxScales() => CheckScreen(typeof(MessageBoxScreen), () => new MessageBoxScreen(MainMenu(), "Is this text as big as the UI Scale?"));
    [TestMethod]
    public void ModsScales()
    {
        ScreenShot[] shots = CheckScreen(typeof(ModManager), () => new ModManager(MainMenu()));
        // one panel loads the mod named in it, the other lists the installed mods: each titled for what it is
        var titles = shots[0].Of<ModManager>().Select(t => t.Text.ToUpperInvariant()).ToArray();
        AssertEqual(1, titles.Count(t => t == Localizer.Token(GameText.LoadModification).ToUpperInvariant()), "one Load Modification panel");
        AssertEqual(1, titles.Count(t => t == Localizer.Token(GameText.AvailableModifications).ToUpperInvariant()), "one Available Modifications list");
    }

    // Options on a 3840x2160 screen at 2x, laid out in 1920x1080
    [TestMethod]
    public void OptionsShowsTheRealResolutionAndOnlyTheScalesThatFit()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 2, () =>
        {
            var options = Open(new OptionsScreen(MainMenu()));
            AssertEqual(2, options.LayoutScale);
            UIElementV2[] all = AllElements(options).ToArray();

            var resolution = all.OfType<DropOptions<Microsoft.Xna.Framework.Graphics.DisplayMode>>().Single();
            if (resolution.IndexOfEntry("3840 x 2160") >= 0) // the modes listed are the test machine's own
                AssertEqual("3840 x 2160", resolution.ActiveName, "the screen's resolution, not its 1920x1080 layout");
            else
                Assert.AreNotEqual("1920 x 1080", resolution.ActiveName, "not the layout's size");

            var scales = all.OfType<DropOptions<float>>().Single();
            AssertEqual(4, scales.Count, "3840x2160 fits 1x, 1.5x, 2x and 3x");
            AssertEqual("2x", scales.ActiveName);

            // the drop-downs down the left column (resolution, scale, language) start in one line; the sound device's
            // keeps its own place, wider and further left
            UIElementV2[] dropDowns = all.Filter(e => e.GetType().IsGenericType && e.GetType().GetGenericTypeDefinition() == typeof(DropOptions<>)
                                                      && e.GetType().GenericTypeArguments[0].Name != "MMDevice");
            AssertEqual(3, dropDowns.Length);
            foreach (UIElementV2 dropDown in dropDowns)
                AssertEqual(resolution.X, dropDown.X, $"{dropDown.GetType().GenericTypeArguments[0].Name} is not in line with the Resolution drop-down");
        });
        OnScreen(2560, 1440, 2, () =>
        {
            var options = Open(new OptionsScreen(MainMenu()));
            AssertEqual(3, AllElements(options).OfType<DropOptions<float>>().Single().Count, "3x needs 3840x2160, so 2560x1440 lists 1x, 1.5x and 2x");
        });
    }
    [TestMethod] public void AvailableModsScales() => CheckScreen(typeof(AvailableModsScreen), () => new AvailableModsScreen(MainMenu()));
    // its controls are text in the slide picture, which scales with the screen
    [TestMethod] public void TutorialScales()   => CheckScreen(typeof(TutorialScreen), () => new TutorialScreen(MainMenu()), textIsInPicture: true);
    [TestMethod] public void CodexScales()      => CheckScreen(typeof(Ship_Game.Codex.CodexScreen), () => new Ship_Game.Codex.CodexScreen(MainMenu()));
    [TestMethod] public void LoadGameScales()   => CheckScreen(typeof(LoadSaveScreen), () => new LoadSaveScreen(MainMenu()));
    [TestMethod] public void RaceDesignScales() => CheckScreen(typeof(RaceDesignScreen), RaceDesign);
    // with many traits the description and the points summary under it do not fit in their panel: the summary is
    // rows of the description's list, so a scrollbar appears and it scrolls into view, never drawn past the panel
    [TestMethod]
    public void TheRaceDescriptionAndPointsSummaryScrollInTheirPanel()
    {
        LoadAllGameData();
        OnScreen(1280, 720, 1, () =>
        {
            RaceDesignScreen race = RaceDesign();
            foreach (TraitEntry t in race.AllTraits)
                t.Selected = true;
            race.DoRaceDescription();
            ScrollList<UITextBox.TextBoxItem> list = race.DescriptionTextList.ItemsList;
            list.Update(0f);

            int selected = race.AllTraits.Count(t => t.Selected && t.Trait.Cost >= 0);
            Assert.IsTrue(list.NumEntries > selected, $"the summary's rows are in the list: {list.NumEntries} rows for {selected} positive traits");
            Assert.IsTrue(list.ShouldDrawScrollBar, "the description and summary do not fit, so the panel has a scrollbar");
        });
    }
    // the loading screen of a new game, once the (tiny) galaxy is made: its tip is random, so only the rest is compared
    [TestMethod]
    public void CreatingANewGameScales()
    {
        LoadAllGameData();
        ScreenShot[] shots = CaptureAtEachScale("CreatingNewGameScreen", () =>
        {
            RaceDesignScreen race = RaceDesign();
            race.P.GalaxySize = GalSize.Tiny;
            race.P.NumOpponents = 1;
            return race.CreateNewGame();
        }, ready: s => ((CreatingNewGameScreen)s).IsLoaded);
        // "Click to Continue!" sits just above the tip
        AssertScalesWell(shots, typeof(CreatingNewGameScreen), TextsNotAtEveryScale(shots).Append(Localizer.Token(GameText.ClickToContinue)).ToArray(),
                         textIsInPicture: true);
    }
    [TestMethod] public void LoadRaceScales()   => CheckScreen(typeof(LoadRaceScreen), () => new LoadRaceScreen(RaceDesign()));
    [TestMethod] public void LoadSetupScales()  => CheckScreen(typeof(LoadNewGameSetupScreen), () => new LoadNewGameSetupScreen(RaceDesign()));
    [TestMethod] public void GameSetupScales()  => CheckScreen(typeof(GameSetupScreen), () => new GameSetupScreen(RaceDesign()));
    [TestMethod] public void RuleOptionsScales()
    {
        CheckScreen(typeof(RuleOptionsScreen), () =>
        {
            RaceDesignScreen race = RaceDesign();
            return new RuleOptionsScreen(race, race);
        });
    }

    [TestMethod]
    public void TwoTimesFallsBackToOneAndAHalfWhenTheScreenIsTooShort()
    {
        LoadAllGameData();
        // 3440x1440 under 125% Windows scaling, as the game saw it before it was DPI-aware
        ScreenShot shot = Capture("MainMenu_2752x1152_asked2x", 2752, 1152, 2, MainMenu);
        AssertEqual(1.5f, shot.UIScale, "a 2x layout would be 576 tall, under the 720 minimum; 1.5x leaves 768");
    }

    // the letters of "New Game", as drawn in the frame, in the middle of the button: measured on the picture,
    // from the rows that hold its cream ink, so it checks what the player sees
    [TestMethod]
    public void MainMenuButtonTextIsInTheMiddleOfTheButton()
    {
        LoadAllGameData();
        UIButton newGame = null;
        foreach (ScreenShot shot in CaptureAtEachScale("MainMenuButtons", () =>
                 {
                     MainMenuScreen menu = MainMenu();
                     Assert.IsTrue(menu.Find("buttons", out UIList list) && list.Find("new_game", out newGame));
                     return menu;
                 }))
        {
            float scale = shot.UIScale;
            UIScale.TextDraw text = shot.Of<MainMenuScreen>().First(t => t.Text == newGame.Text.Text);
            (int top, int bottom) = InkRows(shot.PngPath, text.Rect);
            float inkCenter = (top + bottom + 1) / 2f;
            float buttonCenter = (newGame.Y + newGame.Height / 2f) * scale;
            Assert.AreEqual(buttonCenter, inkCenter, 1.5f, $"{shot.Name}: ink rows {top}..{bottom}, button center {buttonCenter}");
        }
    }

    // the first and last rows in `area` with the menu's cream text color in them
    static (int Top, int Bottom) InkRows(string png, SDGraphics.RectF area)
    {
        using var image = new System.Drawing.Bitmap(png);
        int top = -1, bottom = -1;
        for (int y = (int)area.Y; y < (int)area.Bottom && y < image.Height; ++y)
        {
            for (int x = (int)area.X; x < (int)area.Right && x < image.Width; ++x)
            {
                System.Drawing.Color c = image.GetPixel(x, y);
                if (c.R > 200 && c.G > 190 && c.B is > 120 and < 220) // cream, not the plate's grey highlight
                {
                    if (top < 0) top = y;
                    bottom = y;
                    break;
                }
            }
        }
        Assert.IsTrue(top >= 0, $"no text ink found in {area} of {png}");
        return (top, bottom);
    }

    // what Options' Apply does after a new UI Scale or resolution
    static void ReloadAllScreens() => Game.Manager.ReloadScreensLaidOutAtAnotherScale();

    [TestMethod]
    public void ANewScaleSetsTheLowResLayoutAgain()
    {
        LoadAllGameData();
        OnScreen(2560, 1440, 1, () =>
        {
            MainMenuScreen menu = MainMenu();
            AssertEqual(false, menu.LowRes, "2560x1440 at 1x");

            GlobalStats.UIScale = 2;
            ReloadAllScreens();
            AssertEqual(2, menu.LayoutScale);
            AssertEqual(true, menu.LowRes, "laid out in 1280x720 at 2x");

            GlobalStats.UIScale = 1;
            ReloadAllScreens();
            AssertEqual(false, menu.LowRes, "2560x1440 at 1x again");
        });
    }

    // the game picks the scale: 2x at 3840x2160, 1x at 1920x1080, the same 1920x1080 layout
    [TestMethod]
    public void AFullScreenScreenStaysFullScreenWhenResolutionAndScaleChangeTogether()
    {
        LoadAllGameData();
        OnScreen(3840, 2160, 0, () =>
        {
            MainMenuScreen menu = MainMenu();
            AssertEqual(2, menu.LayoutScale);
            AssertEqual(new SDGraphics.Rectangle(0, 0, 1920, 1080), menu.Rect);

            Game.SetVirtualScreen(1920, 1080);
            ReloadAllScreens();
            AssertEqual(1, menu.LayoutScale);
            AssertEqual(new SDGraphics.Rectangle(0, 0, 1920, 1080), menu.Rect, "1920x1080 at 1x");

            Game.SetVirtualScreen(3840, 2160);
            ReloadAllScreens();
            AssertEqual(2, menu.LayoutScale);
            AssertEqual(new SDGraphics.Rectangle(0, 0, 1920, 1080), menu.Rect, "back to 3840x2160 at 2x");
        });
    }

    // the negative traits' column starts at least 15 to the right of the longest positive trait's name,
    // whichever font the resolution picks (Arial 10 low-res, 12 Bold, 14 Bold hi-res)
    [TestMethod]
    public void TheNegativeTraitsColumnClearsTheLongestPositiveTrait()
    {
        LoadAllGameData();
        foreach ((int w, int h) in new[] { (1280, 720), (1920, 1080), (2560, 1440) })
        {
            OnScreen(w, h, 1, () =>
            {
                RaceDesignScreen race = RaceDesign();
                foreach (TraitEntry t in race.AllTraits) // the race's own traits, so the two picked share the first row
                    t.Selected = false;
                TraitEntry longest = race.AllTraits.Filter(t => t.Trait.Cost >= 0)
                                         .FindMax(t => t.Trait.LocalizedName.Text.Length);
                TraitEntry negative = race.AllTraits.First(t => t.Trait.Cost < 0 && t != longest);
                longest.Selected = true;
                negative.Selected = true;
                race.DoRaceDescription();

                RaceDesignScreen.SummaryRow[] rows = race.DescriptionTextList.ItemsList.AllEntries
                    .Select(item => item.Elem).OfType<RaceDesignScreen.SummaryRow>().ToArray();
                Assert.IsTrue(rows.Any(r => r.LeftText.Contains(longest.Trait.LocalizedName.Text) && r.RightText.NotEmpty()),
                              $"setup: at {w}x{h} a row shows {longest.Trait.LocalizedName.Text} beside a negative trait");
                foreach (RaceDesignScreen.SummaryRow row in rows)
                {
                    float gap = row.NegativeX - row.Font.TextWidth(row.LeftText);
                    Assert.IsTrue(gap >= 15, $"at {w}x{h} \"{row.LeftText}\" is {gap} from the negative column");
                }
            });
        }
    }

    // Combined Arms has a main menu of its own (Mods/Combined Arms/UI/MMenu.CA.yaml): captured at 1x and at 4K's 2x,
    // to compare with vanilla's. The mod is switched on for this test only, without saving it to the settings.
    [TestMethod]
    public void CombinedArmsMainMenu()
    {
        var globals = new System.IO.FileInfo("Mods/Combined Arms/Globals.yaml");
        if (!globals.Exists)
            Assert.Inconclusive("Combined Arms is not installed in game/Mods");
        try
        {
            // as LoadItAll loads a mod, without LoadItAll's SaveActiveMod (LoadAllGameData loads vanilla)
            LoadedExtraData = true;
            ScreenManager.Instance.UpdateGraphicsDevice();
            ResourceManager.UnloadAllData(ScreenManager.Instance);
            typeof(ResourceManager).GetMethod("LoadAllResources", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .Invoke(null, new object[] { ScreenManager.Instance, new ModEntry(GamePlayGlobals.Deserialize(globals)) });
            Assert.IsTrue(GlobalStats.HasMod, "setup: Combined Arms is the active mod");
            ScreenShot oneX = Capture("CombinedArmsMainMenu_1x", 1920, 1080, 1, MainMenu, seconds: 4);
            ScreenShot twoX = Capture("CombinedArmsMainMenu_3840x2160_2x", 3840, 2160, 2, MainMenu, seconds: 4);
            Capture("CombinedArmsMainMenu_3440x1440_1x", 3440, 1440, 1, MainMenu, seconds: 4); // ultrawide 21:9
            Capture("CombinedArmsMainMenu_3440x1440_2x", 3440, 1440, 2, MainMenu, seconds: 4);
            UIScale.TextDraw[] texts = Merged(twoX.Of<MainMenuScreen>());
            UIScale.TextDraw[] overlapping = Overlapping(texts);
            if (overlapping.Length > 0)
                Assert.Fail($"{twoX.Name} (see {twoX.PngPath}, and {oneX.PngPath}):\n{Describe(overlapping)}");
        }
        finally
        {
            GlobalStats.SetActiveModNoSave(null);
        }
    }

    // rows in the traits list are one height: on the narrow 720-tall layout and at 1080, each fits the longest
    // description its trait can show (excluded by every trait that excludes it), so none runs into the next title
    [TestMethod]
    public void EveryTraitsLongestDescriptionFitsItsRow()
    {
        LoadAllGameData();
        foreach ((int w, int h) in new[] { (1280, 720), (1920, 1080) })
        {
            OnScreen(w, h, 1, () =>
            {
                RaceDesignScreen race = RaceDesign();
                for (int tab = 0; tab < race.Traits.NumTabs; ++tab)
                {
                    race.Traits.SelectedIndex = tab;
                    race.TraitsList.PerformLayout();
                    foreach (TraitsListItem row in race.TraitsList.AllEntries.Take(1))
                    {
                        float textWidth = TraitsListItem.TextAreaWidth(row.Width);
                        foreach (TraitsListItem item in race.TraitsList.AllEntries)
                        {
                            string longest = TraitsListItem.LongestDescription(item.Trait, race.AllTraits);
                            int lines = row.DescrFont.ParseText(longest, textWidth).Split('\n').Length;
                            float needed = row.TitleFont.LineSpacing + lines * row.DescrFont.LineSpacing;
                            Assert.IsTrue(needed <= row.Height,
                                $"at {w}x{h} \"{item.Trait.Trait.LocalizedName.Text}\" needs {needed} of a {row.Height} row: {lines} lines");
                        }
                    }
                }
            });
        }
    }

    // 720 tall is the smallest layout the game supports, and what a 1440-tall screen gets at 2x
    [TestMethod]
    public void RaceDesignFitsTheSmallestLayout()
    {
        LoadAllGameData();
        ScreenShot shot = Capture("RaceDesign_3440x1440_2x", 3440, 1440, 2, RaceDesign);
        AssertEqual(2, shot.UIScale);
        UIScale.TextDraw[] off = OffScreen(shot, shot.Of(typeof(RaceDesignScreen)));
        if (off.Length > 0)
            Assert.Fail($"{shot.Name}: {off.Length} texts off the {shot.Width}x{shot.Height} screen (see {shot.PngPath}):\n{Describe(off)}");
    }
}
