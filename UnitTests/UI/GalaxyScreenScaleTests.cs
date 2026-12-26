using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.GameScreens;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace UnitTests.UI;

[TestClass]
public class GalaxyScreenScaleTests : UIScaleTestBase
{
    T OnUniverse<T>(float scale, Func<UniverseScreen, T> read)
    {
        T result = default;
        OnScreen((int)(1920 * scale), (int)(1080 * scale), scale, () =>
        {
            UniverseScreen u = OpenUniverse();
            for (int i = 0; i < 3; ++i) Game.Tick();
            result = read(u);
        });
        return result;
    }

    [TestMethod]
    public void TheMinimapCloudsAndDebugWindowFitTheScreenAtEachScale()
    {
        Rectangle oneX = OnUniverse(1, u => u.Minimap.Rect);
        foreach (float scale in UIScale.Scales)
        {
            OnUniverse(scale, u =>
            {
                AssertEqual(scale, u.LayoutScale);
                Assert.AreEqual((1920, 1080), (u.ScreenWidth, u.ScreenHeight), $"{scale}x");
                Assert.AreEqual(oneX, u.Minimap.Rect, $"{scale}x");
                Assert.AreEqual(new RectF(0, 0, 1920 * scale, 1080 * scale), Call<RectF>(typeof(Background), "CloudsRect", u), $"the clouds at {scale}x");

                u.ToggleDebugWindow();
                Game.Tick();
                RectF modes = u.DebugWin.ModesTab.RectF, module = u.DebugWin.ModuleInfoPanel.RectF;
                Assert.IsTrue(modes.Right <= 1920 && modes.Bottom <= 1080 && module.Right <= 1920, $"the debug window at {scale}x: {modes} {module}");
                return 0;
            });
        }
    }

    [TestMethod]
    public void AClickFindsTheSameWorldPositionAtEachScale()
    {
        (Vector2 OnScreen, Vector2 Clicked, Vector2 Planet) At(float scale) => OnUniverse(scale, u =>
        {
            Vector2 planet = u.Player.Capital.Position;
            Vector2 onScreen = u.ProjectToScreenPosition(planet).ToVec2f();
            return (onScreen, u.UnprojectToWorldPosition(onScreen), planet);
        });
        var oneX = At(1);
        Assert.IsTrue(oneX.OnScreen.X is > 0 and < 1920 && oneX.OnScreen.Y is > 0 and < 1080, $"setup: the capital is off screen at {oneX.OnScreen}");
        foreach (float scale in UIScale.Scales.Where(s => s > 1f))
        {
            var p = At(scale);
            Assert.IsTrue(p.OnScreen.Distance(oneX.OnScreen) < 1.5f, $"at {scale}x the capital is at {p.OnScreen}, at 1x {oneX.OnScreen}");
            Assert.IsTrue(p.Clicked.Distance(p.Planet) < 70f, $"at {scale}x a click on {p.Planet} finds {p.Clicked}");
        }
    }

    [TestMethod]
    public void ReloadingKeepsTheOpenPlanetAndTheView()
    {
        OnUniverse(2, u =>
        {
            Planet home = u.Player.GetPlanets()[0];
            u.SnapViewColony(home, combatView: false);
            for (int i = 0; i < 5; ++i) Game.Tick();
            Assert.IsTrue(u.LookingAtPlanet && u.workersPanel is ColonyScreen);
            u.CamPos = new Vector3d(home.Position.X + 50_000, home.Position.Y, 90_000);

            u.ReloadContent();
            Assert.IsTrue(u.LookingAtPlanet, "still looking at the planet");
            Assert.IsInstanceOfType(u.workersPanel, typeof(ColonyScreen));
            Assert.AreEqual(home, u.workersPanel.P);
            for (int i = 0; i < 5; ++i) Game.Tick();
            Assert.AreNotEqual(new Vector3d(home.Position, 2750), u.CamPos, "the camera went back to the capital");
            return 0;
        });
    }

    [TestMethod]
    public void FleetHotkeysGoByTheScreensPixelsNotItsLayout()
    {
        int answered = -1;
        OnScreen(2560, 1440, 2, () =>
        {
            UniverseScreen u = OpenUniverse();
            AssertEqual(2, u.LayoutScale);
            var list = new FleetButtonsList(new RectF(20, 60, 200, 500), u, u,
                onClick: _ => {}, onHotKey: b => answered = b.FleetKey, isSelected: _ => false);
            var keys = new MockInputProvider();
            var input = new InputState { Provider = keys };
            input.Update(new UpdateTimes(1 / 60f, 0f));
            keys.KeysDown.Add(SDGraphics.Input.Keys.LeftAlt);
            keys.KeysDown.Add(SDGraphics.Input.Keys.D6);
            input.Update(new UpdateTimes(1 / 60f, 0f));
            list.HandleInput(input);
        });
        AssertEqual(16, answered);
    }

    [TestMethod]
    public void TheBudgetsNetGainLinesUpWithAutoTaxesAboveIt()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            BudgetScreen budget = Open(new BudgetScreen(OpenUniverse()));
            UIElementV2[] all = AllElements(budget).ToArray();
            UILabel netGain = all.OfType<UILabel>().Single(l => l.Tooltip.Text == Localizer.Token(GameText.BudgetNetGainTip));
            AssertEqual(all.OfType<UICheckBox>().Single().X, netGain.X);
        });
    }

    [TestMethod]
    public void TheBlueprintsTextWrapsInsideItsPanelWhereverItIs()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            foreach (float x in new[] { 20f, 1400f })
            {
                var panel = new GovernorDetailsComponent(u, u, u.Player.Capital, new RectF(x, 500, 480, 400), selectedIndex: 3);
                panel.PerformLayout();
                foreach (string name in new[] { "Blueprintsoverview", "BlueprintsEnableGov" })
                {
                    var label = Get<UILabel>(panel, name);
                    Assert.IsTrue(label.Text.Text.Length > 0, $"setup: {name} has no text");
                    foreach (string line in label.Text.Text.Split('\n'))
                        Assert.IsTrue(label.Font.TextWidth(line) <= panel.Width - 20, $"{name} at x={x}: \"{line}\" is wider than the panel");
                }
            }
        });
    }

    [TestMethod]
    public void TheGameMenusButtonsAreInItsMiddle()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            GamePlayMenuScreen menu = Open(new GamePlayMenuScreen(OpenUniverse()));
            float center = AllElements(menu).OfType<Menu2>().Single().CenterX;
            UIButton[] buttons = AllElements(menu).OfType<UIButton>().ToArray();
            Assert.IsTrue(buttons.Length >= 4);
            foreach (UIButton button in buttons)
                Assert.AreEqual(center, button.CenterX, 1f, button.Text.Text);
        });
    }
}
