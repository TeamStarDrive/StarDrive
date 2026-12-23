using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using Ship_Game;
using Ship_Game.Ships;
using Ship_Game.UI;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.UI;

[TestClass]
public class ShipyardLayoutTests : UIScaleTestBase
{
    ShipDesignScreen OpenShipyard()
    {
        UniverseScreen u = OpenUniverse();
        return Open(new ShipDesignScreen(u, u.EmpireUI));
    }

    static UIButton Button(ShipDesignScreen shipyard, GameText text)
        => AllElements(shipyard).OfType<UIButton>().First(b => b.Text.Text == Localizer.Token(text));

    [TestMethod]
    [DataRow(1920, 1080)]
    [DataRow(1280, 720)]
    public void TheBottomBarDoesNotOverlap(int w, int h)
    {
        OnScreen(w, h, 1, () =>
        {
            ShipDesignScreen shipyard = OpenShipyard();
            var nameBox = Get<Rectangle>(shipyard, "SearchBar");
            UIButton[] left = { Button(shipyard, GameText.NormalDesign), Button(shipyard, GameText.OmitOldModules) };
            UIButton[] right = { Button(shipyard, GameText.SymmetricDesign), Button(shipyard, GameText.ToggleOverlay),
                                 Button(shipyard, GameText.Load), Button(shipyard, GameText.SaveAs) };
            var parts = new List<RectF>(left.Select(b => new RectF(b.Rect)))
            {
                new(nameBox.X - nameBox.Width - 12, nameBox.Y, nameBox.Width, nameBox.Height),
                new(nameBox),
            };
            parts.AddRange(right.Select(b => new RectF(b.Rect)));

            for (int i = 0; i < parts.Count; ++i)
            {
                Assert.IsTrue(parts[i].X >= 0 && parts[i].Right <= w, $"part {i} {parts[i]} is off the screen");
                if (i > 0)
                    Assert.IsTrue(parts[i].X >= parts[i - 1].Right + 4, $"part {i} {parts[i]} touches part {i - 1} {parts[i - 1]}");
            }
            float[] gaps = Enumerable.Range(4, right.Length).Select(i => parts[i].X - parts[i - 1].Right).ToArray();
            Assert.IsTrue(gaps.Max() - gaps.Min() <= 2, $"the buttons are not evenly spaced: {string.Join(", ", gaps)}");
            foreach (UIButton button in right)
                AssertEqual(left[0].Y, button.Y, $"{button.Text.Text} is not in line with the buttons on the left");
        });
    }

    [TestMethod]
    public void TheModuleListsIconsAreClearOfItsScrollBar()
    {
        foreach (float scale in UIScale.Scales)
        {
            OnScreen((int)(1920 * scale), (int)(1080 * scale), scale, () => AssertClear($"1920x1080 layout at {scale}x"));
        }
        OnScreen(1280, 720, 1, () => AssertClear("1280x720"));

        void AssertClear(string layout)
        {
            ShipDesignScreen shipyard = OpenShipyard();
            ModuleSelectScrollList list = Get<ModuleSelectScrollList>(shipyard.ModuleSelectComponent, "ModuleSelectList");
            var row = new ModuleSelectListItem(shipyard.Player, "row") { List = list };
            float iconsRight = list.X + 15 + 260 + Get<float>(row, "IconsShift");
            Assert.IsTrue(iconsRight <= list.ScrollBarLeft - 2, $"{layout}: the icons end at {iconsRight}, the scrollbar starts at {list.ScrollBarLeft}");
        }
    }

    [TestMethod]
    public void TheModuleListDrawsItsIconsClearOfItsScrollBar()
    {
        OnScreen(1280, 720, 1, () =>
        {
            ShipDesignScreen shipyard = OpenShipyard();
            ModuleSelectScrollList list = Get<ModuleSelectScrollList>(shipyard.ModuleSelectComponent, "ModuleSelectList");
            ShipModule rotates = ResourceManager.ShipModuleTemplates.First(m => !m.DisableRotation && m.InstalledWeapon == null && !m.IsObsolete(shipyard.Player));
            var row = new ModuleSelectListItem(shipyard.Player, rotates) { List = list };
            row.Rect = new RectF(list.X, list.Y + 60, list.Width, 40);
            Assert.IsTrue(Get<float>(row, "IconsShift") < 0f, "setup: the icons do not need to move at 1280x720");

            using var frame = new RenderTarget2D(Game.GraphicsDevice, 1280, 720);
            Game.GraphicsDevice.SetRenderTarget(frame);
            Game.GraphicsDevice.Clear(XnaColor.Black);
            SpriteBatch batch = Game.Manager.SpriteBatch;
            batch.SafeBegin();
            row.Draw(batch, new DrawTimes());
            batch.SafeEnd();
            Game.GraphicsDevice.SetRenderTarget(null);
            var pixels = new XnaColor[1280 * 720];
            frame.GetData(pixels);

            int right = 0;
            for (int y = (int)row.Y; y < row.Y + 30; ++y)
                for (int x = (int)list.X + 200; x < 1280; ++x)
                    if (pixels[y * 1280 + x].A > 0 && pixels[y * 1280 + x].R + pixels[y * 1280 + x].G + pixels[y * 1280 + x].B > 60)
                        right = System.Math.Max(right, x);
            Assert.IsTrue(right > list.X + 200, "setup: the rotation icon is drawn");
            Assert.IsTrue(right < list.ScrollBarLeft - 1, $"the rotation icon reaches {right}, the scrollbar starts at {list.ScrollBarLeft}");
        });
    }

    static IEnumerable<string> TallModules => ResourceManager.ShipModuleTemplates.Where(m => m.IsWeapon).Select(m => m.UID).Take(25);

    [TestMethod]
    public void AllOfTheActiveModulesStatsScrollIntoView()
    {
        OnScreen(1280, 720, 1, () =>
        {
            ShipDesignScreen shipyard = OpenShipyard();
            ModuleSelection panel = shipyard.ModuleSelectComponent;
            RectF module = AllElements(shipyard).OfType<Submenu>().Single(s => s.Tabs.Count > 0 && s.Tabs[0].Title == "Active Module").RectF;
            int viewBottom = (int)module.Bottom - 8;
            using var frame = new RenderTarget2D(Game.GraphicsDevice, 1280, 720);
            int scrolled = 0;
            foreach (string uid in TallModules)
            {
                shipyard.SetActiveModule(uid, ModuleOrientation.Normal, 0, "");
                Draw(shipyard, frame);
                if (Get<float>(panel, "ActiveModMaxScroll") <= 0f)
                    continue;
                ++scrolled;
                ScrollToTheEnd(panel, module.Center);
                XnaColor[] pixels = Draw(shipyard, frame);
                for (int y = viewBottom - 4; y < viewBottom; ++y)
                    for (int x = (int)module.X + 12; x < module.Right - 12; ++x)
                        Assert.IsTrue(pixels[y * frame.Width + x].G < 150, $"{uid}: a stat is still cut off at the panel's bottom ({x},{y}) when scrolled to the end");
            }
            Assert.IsTrue(scrolled > 0, "setup: no module's stats run past the panel");
        });
    }

    static XnaColor[] Draw(ShipDesignScreen shipyard, RenderTarget2D frame)
    {
        Game.GraphicsDevice.SetRenderTarget(frame);
        Game.GraphicsDevice.Clear(XnaColor.Black);
        SpriteBatch batch = Game.Manager.SpriteBatch;
        batch.SafeBegin();
        shipyard.ModuleSelectComponent.Update(1 / 60f);
        shipyard.ModuleSelectComponent.Draw(batch, new DrawTimes());
        batch.SafeEnd();
        Game.GraphicsDevice.SetRenderTarget(null);
        var pixels = new XnaColor[frame.Width * frame.Height];
        frame.GetData(pixels);
        return pixels;
    }

    static InputState WheelDownAt(Vector2 pos)
    {
        var mouse = new MockInputProvider { MousePos = pos };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.ScrollWheel = -120;
        input.Update(new UpdateTimes(1 / 60f, 0f));
        return input;
    }

    static void ScrollToTheEnd(ModuleSelection panel, Vector2 over)
    {
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(panel.HandleInput(WheelDownAt(over)), "the wheel scrolls stats that do not fit");
    }

    [TestMethod]
    public void TheActiveModuleTakesTheWheelOnlyWhenItScrolls()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            ShipDesignScreen shipyard = OpenShipyard();
            ModuleSelection panel = shipyard.ModuleSelectComponent;
            shipyard.SetActiveModule(ResourceManager.ShipModuleTemplates.First(m => !m.IsWeapon).UID, ModuleOrientation.Normal, 0, "");
            using var frame = new RenderTarget2D(Game.GraphicsDevice, 1920, 1080);
            Draw(shipyard, frame);
            AssertEqual(0f, Get<float>(panel, "ActiveModMaxScroll"), "its stats fit");
            RectF module = AllElements(shipyard).OfType<Submenu>().Single(s => s.Tabs.Count > 0 && s.Tabs[0].Title == "Active Module").RectF;
            Assert.IsFalse(panel.HandleInput(WheelDownAt(module.Center)), "the panel took the wheel with nothing to scroll");
        });
    }

    [TestMethod]
    public void AStatShowsItsTipOnlyWhereItIsInView()
    {
        OnScreen(1280, 720, 1, () =>
        {
            ShipDesignScreen shipyard = OpenShipyard();
            RectF module = AllElements(shipyard).OfType<Submenu>().Single(s => s.Tabs.Count > 0 && s.Tabs[0].Title == "Active Module").RectF;
            using var frame = new RenderTarget2D(Game.GraphicsDevice, 1280, 720);
            var mouse = new MockInputProvider();
            var input = new InputState { Provider = mouse };
            InputState before = shipyard.Input;
            shipyard.Input = input;
            try
            {
                int TipsBetween(float top, float bottom)
                {
                    int tips = 0;
                    for (float y = top; y < bottom; y += 5)
                    {
                        mouse.MousePos = new Vector2(module.X + 15, y);
                        input.Update(new UpdateTimes(1 / 60f, 0f));
                        ToolTip.Clear();
                        Draw(shipyard, frame);
                        tips += ToolTip.ActiveTipCount;
                    }
                    ToolTip.Clear();
                    return tips;
                }
                int inView = 0;
                foreach (string uid in TallModules.Take(8))
                {
                    shipyard.SetActiveModule(uid, ModuleOrientation.Normal, 0, "");
                    inView += TipsBetween(module.Y + 40, module.Bottom - 10);
                    AssertEqual(0, TipsBetween(module.Bottom - 7, module.Bottom + 150), $"{uid}: a stat below the panel shows its tip");
                }
                Assert.IsTrue(inView > 0, "setup: the stats in view show their tips");
            }
            finally
            {
                shipyard.Input = before;
            }
        });
    }
}
