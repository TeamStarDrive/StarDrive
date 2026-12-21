using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
            var nameBox = (Rectangle)typeof(ShipDesignScreen).GetField("SearchBar", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shipyard);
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
}
