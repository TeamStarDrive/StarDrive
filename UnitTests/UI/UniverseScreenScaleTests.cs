using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.UI;
using Ship_Game.Ships;
using Ship_Game.GameScreens;
using Ship_Game.GameScreens.ShipDesign;
using Ship_Game.GameScreens.Espionage;
using Ship_Game.Universe.SolarBodies;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// The galaxy screen (UniverseScreen) at 1x, 2x and 3x:
/// the HUD scales, the galaxy itself keeps drawing at the screen's full resolution.
/// </summary>
[TestClass]
public class UniverseScreenScaleTests : ScreenTest
{
    UniverseScreen OpenUniverse()
    {
        CreateCustomUniverseSandbox(numOpponents: 1, GalSize.Tiny);
        Universe.UState.Paused = true;
        Game.Manager.AddScreenNoLoad(Universe);
        return Universe;
    }

    [TestMethod]
    public void TheHudScalesWell()
    {
        // the top bar ("Ships Array", "Fleets", ...), StarDate, Ships/Planets counters and status text
        ScreenShot[] shots = CaptureAtEachScale("Universe", OpenUniverse);
        AssertScalesWell(shots, typeof(UniverseScreen));
        foreach (string button in new[] { "Ships Array", "Fleets", "Shipyard", "Empire", "Espionage", "Diplomacy" })
            Assert.IsTrue(shots[0].Texts.Any(t => t.Text == button), $"no \"{button}\" button in the top bar");
    }

    // the screens the top bar's buttons open: their whole rows, not only the text, as big as the UI Scale
    [TestMethod]
    public void ShipsArrayScalesWell()
        => AssertScalesWell(CaptureAtEachScale("ShipsArray", () => { var u = OpenUniverse(); return new ShipListScreen(u, u.EmpireUI); }),
                            typeof(ShipListScreen));

    [TestMethod]
    public void EmpireScalesWell()
        => AssertScalesWell(CaptureAtEachScale("Empire", () => { var u = OpenUniverse(); return new EmpireManagementScreen(u, u.EmpireUI); }),
                            typeof(EmpireManagementScreen));

    // the other screens the galaxy screen opens
    ScreenShot[] CheckOpened<TScreen>(Func<UniverseScreen, TScreen> open, bool textIsInPicture = false) where TScreen : GameScreen
    {
        ScreenShot[] shots = CaptureAtEachScale(typeof(TScreen).Name, () => open(OpenUniverse()));
        AssertScalesWell(shots, typeof(TScreen), textIsInPicture: textIsInPicture);
        return shots;
    }

    // (the planet and exotic systems lists need the suns' icons, which unit tests do not load)
    [TestMethod] public void FleetsScalesWell()        => CheckOpened(u => new FleetDesignScreen(u, u.EmpireUI));
    [TestMethod] public void ShipyardScalesWell()      => CheckOpened(u => new ShipDesignScreen(u, u.EmpireUI));
    [TestMethod] public void ResearchScalesWell()      => CheckOpened(u => new ResearchScreenNew(u, u, u.EmpireUI));
    [TestMethod] public void BudgetScalesWell()        => CheckOpened(u => new BudgetScreen(u));
    [TestMethod] public void DiplomacyScalesWell()     => CheckOpened(u => new MainDiplomacyScreen(u));
    [TestMethod] public void InfiltrationScalesWell()  => CheckOpened(u => new InfiltrationScreen(u));
    [TestMethod] public void PatrolsScalesWell()       => CheckOpened(u => new EmpirePatrolsScreen(u, u.Player));
    // the Escape menu's buttons are in the middle of it, and it is in the middle of the screen
    [TestMethod]
    public void GameMenuScalesWell()
        => AssertCenteredAcross(CheckOpened(u => new GamePlayMenuScreen(u)), typeof(GamePlayMenuScreen),
                                Localizer.Token(GameText.Save), Localizer.Token(GameText.Options), Localizer.Token(GameText.ExitToWindows));
    [TestMethod] public void YouLoseScalesWell()       => CheckOpened(u => new YouLoseScreen(u), textIsInPicture: true); // its message is in the picture
    // the victory message is centered under the centered title
    [TestMethod]
    public void YouWinScalesWell()
        => AssertCenteredAcross(CheckOpened(u => new YouWinScreen(u, GameText.Paused)), typeof(YouWinScreen), Localizer.Token(GameText.Paused));

    [TestMethod]
    public void TheBudgetsNetGainLinesUpWithAutoTaxesAboveIt()
    {
        (float autoTaxes, float netGain) = OnUniverse(1, u =>
        {
            var budget = new BudgetScreen(u);
            Game.Manager.AddScreenAndLoadContent(budget);
            UIElementV2[] all = AllElements(budget).ToArray();
            UILabel net = all.OfType<UILabel>().Single(l => l.Tooltip.Text == Localizer.Token(GameText.BudgetNetGainTip));
            return (all.OfType<UICheckBox>().Single().X, net.X);
        });
        AssertEqual(autoTaxes, netGain);
    }

    // the debug window is drawn inside the galaxy screen, so it is laid out at the galaxy screen's scale: all of it on screen
    [TestMethod]
    public void TheDebugWindowFitsTheScreenAtEachScale()
    {
        foreach (float scale in UIScale.Scales)
        {
            (float layoutScale, RectF modes, RectF module, float width, float height) = OnUniverse(scale, u =>
            {
                u.ToggleDebugWindow();
                for (int i = 0; i < 3; ++i) Game.Tick();
                var d = u.DebugWin;
                return (d.LayoutScale, d.ModesTab.RectF, d.ModuleInfoPanel.RectF, u.ScreenWidth, u.ScreenHeight);
            });
            AssertEqual(scale, layoutScale, "laid out as the galaxy screen");
            Assert.IsTrue(modes.Right <= width && modes.Bottom <= height, $"at {scale}x the debug modes end at {modes.Right},{modes.Bottom}, past {width}x{height}");
            Assert.IsTrue(module.Right <= width, $"at {scale}x the module panel ends at {module.Right}, past {width}");
        }
    }

    // a new UI Scale (or graphics setting) loads the galaxy screen again: the planet open in it opens again,
    // and the camera stays where it was
    [TestMethod]
    public void ReloadingTheGalaxyScreenKeepsTheOpenPlanetAndTheView()
    {
        OnUniverse(2, u =>
        {
            Planet home = u.Player.GetPlanets()[0];
            u.SnapViewColony(home, combatView: false);
            for (int i = 0; i < 5; ++i) Game.Tick();
            Assert.IsTrue(u.LookingAtPlanet && u.workersPanel is ColonyScreen);
            var camera = new Vector3d(home.Position.X + 50_000, home.Position.Y, 90_000);
            u.CamPos = camera;

            u.ReloadContent();
            // checked before any input: a planet view without its panel throws there, on the UI thread
            Assert.IsTrue(u.LookingAtPlanet, "still looking at the planet");
            Assert.IsInstanceOfType(u.workersPanel, typeof(ColonyScreen));
            Assert.AreEqual(home, u.workersPanel.P);
            for (int i = 0; i < 5; ++i) Game.Tick();
            Assert.AreNotEqual(new Vector3d(home.Position, 2750), u.CamPos, "the camera went back to the capital");
            return 0;
        });
    }
    [TestMethod] public void BlueprintsScalesWell()    => CheckOpened(u => new BlueprintsScreen(u, u.Player));
    // the planet and exotic systems lists show each system's sun icon, which unit tests load only for these
    // their rows are the systems of a new random galaxy at each scale
    [TestMethod]
    public void PlanetListScalesWell()
    {
        ScreenShot[] shots = CaptureAtEachScale(nameof(PlanetListScreen),
            () => { var u = OpenUniverse(); SunType.LoadMissingIcons(); return new PlanetListScreen(u, u.EmpireUI); });
        AssertScalesWell(shots, typeof(PlanetListScreen), sameTextAtEachScale: false);
    }
    [TestMethod]
    public void ExoticSystemsScalesWell()
    {
        ScreenShot[] shots = CaptureAtEachScale(nameof(ExoticSystemsListScreen),
            () => { var u = OpenUniverse(); SunType.LoadMissingIcons(); return new ExoticSystemsListScreen(u, u.EmpireUI); });
        AssertScalesWell(shots, typeof(ExoticSystemsListScreen), sameTextAtEachScale: false);
    }

    // the loading screen of a saved game, once it has loaded: its tip is random, so only the rest is compared
    [TestMethod]
    public void LoadingASavedGameScalesWell()
    {
        CreateCustomUniverseSandbox(numOpponents: 1, GalSize.Tiny);
        SavedGame save = Universe.Save("UnitTest.UIScaleLoading", throwOnError: true);
        try
        {
            ScreenShot[] shots = CaptureAtEachScale("LoadUniverseScreen", () => new LoadUniverseScreen(save.SaveFile),
                                                    ready: s => ((LoadUniverseScreen)s).IsLoaded);
            // "Click to Continue!" sits just above the tip
            AssertScalesWell(shots, typeof(LoadUniverseScreen), TextsNotAtEveryScale(shots).Append(Localizer.Token(GameText.ClickToContinue)).ToArray(),
                             textIsInPicture: true);
        }
        finally
        {
            save.SaveFile.Delete();
        }
    }

    // the module list's rows end in rotate/turret icons: before its scrollbar, which is drawn over the rows' right end
    [TestMethod]
    public void ShipyardModuleIconsAreClearOfTheScrollBar()
    {
        foreach (float scale in UIScale.Scales)
        {
            (float iconsRight, float scrollBarLeft) = OnUniverse(scale, u =>
            {
                var design = new ShipDesignScreen(u, u.EmpireUI);
                Game.Manager.AddScreenAndLoadContent(design);
                for (int i = 0; i < 5; ++i) Game.Tick();
                ModuleSelectScrollList list = design.ModuleSelectComponent.ModuleSelectList;
                var row = new ModuleSelectListItem(u.Player, "row") { List = list };
                return (row.IconsRight, list.ScrollBarLeft);
            });
            Assert.IsTrue(iconsRight <= scrollBarLeft - 2,
                          $"at {scale}x the module icons end at {iconsRight}, under the scrollbar at {scrollBarLeft}");
        }
    }

    // the Active Module panel scrolls when a module's stats run past its bottom: on the smallest layout (720 tall)
    // a weapon has more than fit; a module with a few stats fits and does not scroll
    [TestMethod]
    public void ShipyardActiveModuleStatsScrollWhenTheyDoNotFit()
    {
        float mostScroll = 0f, leastScroll = 0f;
        OnScreen(1280, 720, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            var design = new ShipDesignScreen(u, u.EmpireUI);
            Game.Manager.AddScreenAndLoadContent(design);
            ModuleSelection panel = design.ModuleSelectComponent;
            float most = 0f, least = float.MaxValue;
            foreach (ShipModule m in ResourceManager.ShipModuleTemplates.Where(m => m.IsWeapon).Take(25)
                                     .Concat(ResourceManager.ShipModuleTemplates.Where(m => !m.IsWeapon).Take(25)))
            {
                design.SetActiveModule(m.UID, ModuleOrientation.Normal, 0, "");
                Game.Tick(); Game.Tick(); // the first draw measures the stats, the next has the scroll
                most = Math.Max(most, panel.ActiveModMaxScroll);
                least = Math.Min(least, panel.ActiveModMaxScroll);
            }
            (mostScroll, leastScroll) = (most, least);
        });
        Assert.IsTrue(mostScroll > 0f, "no module's stats run past the Active Module panel at 1280x720: nothing to test");
        Assert.AreEqual(0f, leastScroll, "a module with few stats fits the panel and does not scroll");
    }

    // the mouse wheel over the Active Module panel scrolls its stats only when they run past its bottom;
    // otherwise the wheel is left for the rest of the shipyard
    [TestMethod]
    public void ShipyardActiveModuleTakesTheWheelOnlyWhenItScrolls()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            var design = new ShipDesignScreen(u, u.EmpireUI);
            Game.Manager.AddScreenAndLoadContent(design);
            ModuleSelection panel = design.ModuleSelectComponent;
            ShipModule fits = ResourceManager.ShipModuleTemplates.First(m => !m.IsWeapon);
            design.SetActiveModule(fits.UID, ModuleOrientation.Normal, 0, "");
            Game.Tick(); Game.Tick();
            AssertEqual(0f, panel.ActiveModMaxScroll, "its stats fit");

            Vector2 over = panel.ActiveModSubMenu.Center;
            var mouse = new MockInputProvider { MousePos = over };
            var input = new InputState { Provider = mouse };
            input.Update(new UpdateTimes(1 / 60f, 0f));
            mouse.ScrollWheel = -120;
            input.Update(new UpdateTimes(1 / 60f, 0f));
            Assert.IsTrue(input.ScrollOut);
            Assert.IsFalse(panel.HandleInput(input), "the panel took the wheel with nothing to scroll");
        });
    }

    // the clouds over the galaxy's background cover the whole screen at every scale, not a quarter of it at 2x
    [TestMethod]
    public void TheBackgroundCloudsCoverTheWholeScreenAtEachScale()
    {
        foreach (float scale in UIScale.Scales)
        {
            RectF clouds = OnUniverse(scale, u => Background.CloudsRect(u));
            Assert.AreEqual(new RectF(0, 0, 1920 * scale, 1080 * scale), clouds, $"the clouds at {scale}x");
        }
    }

    // in every tech tree, nodes stacked in a column leave a gap between them: the lower one's title does not
    // touch the upper one's base. The trees with the most rows space them closest: (menu height - 40) / 9
    [TestMethod]
    public void ResearchNodesStackedInAColumnDoNotTouch()
    {
        foreach ((int w, int h) in new[] { (1920, 1080), (1280, 720) })
        {
            string closest = "";
            OnScreen(w, h, 1, () =>
            {
                UniverseScreen u = OpenUniverse();
                var research = new ResearchScreenNew(u, u, u.EmpireUI);
                Game.Manager.AddScreenAndLoadContent(research);
                float least = float.MaxValue; string where = "";
                foreach (RootNode root in research.RootNodes.Values.ToArray())
                {
                    research.PopulateNodesFromRoot(root);
                    foreach (IGrouping<float, TreeNode> column in Enumerable.GroupBy(research.SubNodes.Values, n => n.BaseRect.X))
                    {
                        TreeNode[] stacked = column.OrderBy(n => n.BaseRect.Y).ToArray();
                        for (int i = 1; i < stacked.Length; ++i)
                        {
                            float gap = stacked[i].DrawnTitleRect.Y - stacked[i - 1].DrawnRect.Bottom;
                            if (gap < least) { least = gap; where = $"{stacked[i - 1].TechName} / {stacked[i].TechName}, gap {gap:0.#}"; }
                        }
                    }
                }
                closest = where;
            });
            Assert.IsFalse(closest.Contains("gap -") || closest.EndsWith("gap 0") || closest.EndsWith("gap 1"),
                           $"at {w}x{h} the closest stacked nodes touch: {closest}");
            Log.Write($"research nodes at {w}x{h}: closest {closest}");
        }
    }

    // the blueprints tab's texts wrap to the panel's width wherever the panel is: in Empire Management it is
    // far to the right, where wrapping to its Right edge (a screen position) let them run past it
    [TestMethod]
    public void TheBlueprintsTabsTextWrapsInsideItsPanelWhereverItIs()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            foreach (float x in new[] { 20f, 1400f })
            {
                var panel = new GovernorDetailsComponent(u, u, u.Player.Capital, new RectF(x, 500, 480, 400), selectedIndex: 3);
                panel.PerformLayout();
                float maxWidth = panel.Width - 20; // the text starts 10 in from the panel's left, and keeps 10 from its right
                foreach (UILabel label in panel.BlueprintsWrappedTexts)
                {
                    string[] lines = label.Text.Text.Split('\n');
                    Assert.IsTrue(lines.Length > 0 && lines[0].Length > 0, "setup: the text is there");
                    foreach (string line in lines)
                        Assert.IsTrue(label.Font.TextWidth(line) <= maxWidth,
                                      $"panel at x={x}: \"{line}\" is {label.Font.TextWidth(line):0} wide, the panel fits {maxWidth:0}");
                }
            }
        });
    }

    // in Fleet Design, the info shown when hovering a design in the list is drawn over the
    // Requisition... / Save Design... buttons, not under them: it comes after them in drawing order
    [TestMethod]
    public void TheHoveredDesignsInfoIsDrawnOverTheFleetButtons()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            var fleets = new FleetDesignScreen(u, u.EmpireUI);
            Game.Manager.AddScreenAndLoadContent(fleets);
            var elements = fleets.GetElements().ToList();
            int overlay = elements.FindIndex(e => e is ShipInfoOverlayComponent);
            int lastButton = elements.FindLastIndex(e => e is BlueButton);
            Assert.IsTrue(overlay >= 0 && lastButton >= 0, "setup: the screen has the overlay and its buttons");
            Assert.IsTrue(overlay > lastButton, $"the overlay is drawn at {overlay}, before the last button at {lastButton}");
        });
    }

    // the Shipyard's bottom bar: the role and name boxes, then the buttons spaced evenly to the right edge, none
    // overlapping and all on screen, also on the narrowest layout (1280 wide: a 1440p screen at 2x)
    [TestMethod]
    public void TheShipyardsBottomBarDoesNotOverlap()
    {
        foreach ((int w, int h) in new[] { (1920, 1080), (1280, 720) })
        {
            OnScreen(w, h, 1, () =>
            {
                UniverseScreen u = OpenUniverse();
                var design = new ShipDesignScreen(u, u.EmpireUI);
                Game.Manager.AddScreenAndLoadContent(design);
                RectF[] parts = design.BottomBarParts;
                for (int i = 0; i < parts.Length; ++i)
                {
                    Assert.IsTrue(parts[i].X >= 0 && parts[i].Right <= w, $"at {w}x{h} part {i} {parts[i]} is off screen");
                    if (i > 0)
                        Assert.IsTrue(parts[i].X >= parts[i - 1].Right + 4, $"at {w}x{h} part {i} {parts[i]} touches part {i - 1} {parts[i - 1]}");
                }
                float[] gaps = Enumerable.Range(3, parts.Length - 3).Select(i => parts[i].X - parts[i - 1].Right).ToArray();
                Assert.IsTrue(gaps.Max() - gaps.Min() <= 2, $"at {w}x{h} the buttons are not evenly spaced: {string.Join(", ", gaps)}");
            });
        }
    }

    // the items a tech unlocks, beside its icon, are 20% bigger than their art's 32 px, and their box stays below
    // the node's title, so it never reaches the node stacked above
    [TestMethod]
    public void ResearchUnlockIconsAreBiggerAndStayInTheirNode()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            var research = new ResearchScreenNew(u, u, u.EmpireUI);
            Game.Manager.AddScreenAndLoadContent(research);
            int checkedNodes = 0;
            foreach (RootNode root in research.RootNodes.Values.ToArray())
            {
                research.PopulateNodesFromRoot(root);
                foreach (TreeNode node in research.SubNodes.Values)
                {
                    if (node.UnlocksGrid.GridOfUnlocks.IsEmpty) continue;
                    ++checkedNodes;
                    foreach (UnlocksGrid.GridItem gi in node.UnlocksGrid.GridOfUnlocks)
                        Assert.IsTrue(gi.Rect.W >= 38f, $"{node.TechName}: an unlock is {gi.Rect.W} wide, not 20% over 32");
                    Assert.IsTrue(node.UnlocksRect.Y >= node.TitleRect.Y,
                        $"{node.TechName}: the unlocks box starts at {node.UnlocksRect.Y}, above the node's title at {node.TitleRect.Y}");
                }
            }
            Assert.IsTrue(checkedNodes > 10, $"only {checkedNodes} nodes with unlocks were checked");
        });
    }

    // runs `read` on the galaxy screen opened at `scale`, after a few frames
    T OnUniverse<T>(float scale, Func<UniverseScreen, T> read)
    {
        T result = default;
        OnScreen((int)(1920 * scale), (int)(1080 * scale), scale, () =>
        {
            UniverseScreen u = OpenUniverse();
            for (int i = 0; i < 5; ++i) Game.Tick();
            result = read(u);
        });
        return result;
    }

    // fleets 10 to 15 answer their keys on screens at least 1024 pixels tall, 16 to 20 from 1440 (the Codex says so):
    // the screen's pixels, so 2560x1440 at 2x, laid out in 1280x720, still answers Alt+6 for fleet 16
    [TestMethod]
    public void FleetHotkeysGoByTheScreensPixelsNotItsLayout()
    {
        int answered = -1;
        OnScreen(2560, 1440, 2, () =>
        {
            UniverseScreen u = OpenUniverse();
            AssertEqual(2, u.LayoutScale);
            var list = new Ship_Game.GameScreens.FleetDesign.FleetButtonsList(new RectF(20, 60, 200, 500), u, u,
                onClick: _ => {}, onHotKey: b => answered = b.FleetKey, isSelected: _ => false);
            EnableMockInput(true);
            Game.Tick();
            MockInput.KeysDown.Add(SDGraphics.Input.Keys.LeftAlt);
            MockInput.KeysDown.Add(SDGraphics.Input.Keys.D6);
            Game.Tick();
            list.HandleInput(Game.Manager.input);
            MockInput.KeysDown.Clear();
        });
        AssertEqual(16, answered, "Alt+6 selects fleet 16 on a 1440-pixel screen at 2x");
    }

    [TestMethod]
    public void TheMinimapIsLaidOutTheSameAndDrawnBiggerAtEachScale()
    {
        Rectangle oneX = OnUniverse(1, u => u.Minimap.Rect);
        foreach (float scale in UIScale.Scales.Where(s => s > 1f))
        {
            (Rectangle minimap, int w, int h, float layoutScale) = OnUniverse(scale, u => (u.Minimap.Rect, u.ScreenWidth, u.ScreenHeight, u.LayoutScale));
            Assert.AreEqual(scale, layoutScale, "the galaxy screen is not drawn at the UI Scale");
            Assert.AreEqual((1920, 1080), (w, h), $"the HUD's layout at {scale}x");
            Assert.AreEqual(oneX, minimap, $"the minimap moved at {scale}x");
            // in the bottom right corner, so on the screen it is `scale` times as big
            Assert.AreEqual(1920f, minimap.Right, 1f);
            Assert.AreEqual(1080f, minimap.Bottom, 1f);
        }
    }

    [TestMethod]
    public void ClicksLandOnTheSameWorldPositionAtEachScale()
    {
        // where the capital is on the HUD's layout, and the world position a click there finds
        (Vector2 onScreen, Vector2 clicked, Vector2 planet) At(float scale) => OnUniverse(scale, u =>
        {
            Vector2 planet = u.Player.Capital.Position;
            Vector2 onScreen = u.ProjectToScreenPosition(planet).ToVec2f();
            return (onScreen, u.UnprojectToWorldPosition(onScreen), planet);
        });

        var oneX = At(1);
        Assert.IsTrue(oneX.onScreen.X is > 0 and < 1920 && oneX.onScreen.Y is > 0 and < 1080, $"capital off screen at {oneX.onScreen}");
        foreach (float scale in UIScale.Scales)
        {
            var p = scale == 1f ? oneX : At(scale);
            // the camera sees the same galaxy, so the planet is in the same place on the HUD's layout
            Assert.AreEqual(oneX.onScreen.X, p.onScreen.X, 1f, $"capital on screen X at {scale}x");
            Assert.AreEqual(oneX.onScreen.Y, p.onScreen.Y, 1f, $"capital on screen Y at {scale}x");
            // and a click there lands on it (a few world units per pixel at the starting zoom)
            Assert.AreEqual(p.planet.X, p.clicked.X, 50f, $"click X at {scale}x");
            Assert.AreEqual(p.planet.Y, p.clicked.Y, 50f, $"click Y at {scale}x");
        }
    }
}
