using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;

namespace UnitTests.UI;

[TestClass]
public class ResearchTreeLayoutTests : UIScaleTestBase
{
    static IEnumerable<string> Trees(ResearchScreenNew research)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var roots = (Map<string, RootNode>)typeof(ResearchScreenNew).GetField("RootNodes", flags).GetValue(research);
        MethodInfo populate = typeof(ResearchScreenNew).GetMethod("PopulateNodesFromRoot", flags);
        foreach (RootNode root in roots.Values.ToArray())
        {
            populate.Invoke(research, new object[] { root });
            yield return root.Entry.UID;
        }
    }

    ResearchScreenNew OpenResearch()
    {
        UniverseScreen u = OpenUniverse();
        foreach (TechEntry tech in u.Player.TechEntries)
            tech.Discovered = true;
        return Open(new ResearchScreenNew(u, u, u.EmpireUI));
    }

    [TestMethod]
    [DataRow(1920, 1080)]
    [DataRow(1280, 720)]
    public void StackedNodesKeepTheirNamesClear(int w, int h)
    {
        OnScreen(w, h, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            int stackedNodes = 0;
            foreach (string tree in Trees(research))
            {
                foreach (IGrouping<float, TreeNode> column in Enumerable.GroupBy(research.SubNodes.Values, n => n.BaseRect.X))
                {
                    TreeNode[] stacked = column.OrderBy(n => n.BaseRect.Y).ToArray();
                    for (int i = 1; i < stacked.Length; ++i)
                    {
                        ++stackedNodes;
                        float apart = stacked[i].BaseRect.Y - stacked[i - 1].BaseRect.Y;
                        Assert.IsTrue(apart >= 115, $"{tree}: {stacked[i].TechName} is {apart} under {stacked[i - 1].TechName}");
                    }
                }
            }
            Assert.IsTrue(stackedNodes > 20, $"setup: only {stackedNodes} nodes are stacked");
        });
    }

    static InputState MiddleDragBy(Vector2 distance)
    {
        Vector2 from = new(Math.Max(distance.X, 0) + 5, Math.Max(distance.Y, 0) + 5);
        var mouse = new MockInputProvider { MousePos = from };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.MiddleMouse = SDGraphics.Input.ButtonState.Pressed;
        for (int i = 0; i < 30; ++i)
            input.Update(new UpdateTimes(1 / 60f, 0f));
        mouse.MousePos = new Vector2(5, 5);
        input.Update(new UpdateTimes(1 / 60f, 0f));
        return input;
    }

    [TestMethod]
    public void EveryNodeCanBeDraggedIntoViewOnTheSmallestLayout()
    {
        OnScreen(1280, 720, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            RectF view = new(0, 0, research.Queue.X, 720);
            int outside = 0;
            foreach (string tree in Trees(research))
            {
                foreach (TreeNode node in research.SubNodes.Values)
                {
                    RectF n = node.BaseRect;
                    if (n.Right <= view.Right && n.Bottom <= view.Bottom)
                        continue;
                    ++outside;
                    research.camera.Pos = research.ScreenCenter;
                    research.HandleInput(MiddleDragBy(new Vector2(n.Right - view.Right, n.Bottom - view.Bottom)));
                    Vector2 corner = n.BotRight - research.camera.Pos + research.ScreenCenter;
                    Assert.IsTrue(corner.X <= view.Right + 1 && corner.Y <= view.Bottom + 1, $"{tree}: {node.TechName} stays at {corner}");
                }
            }
            Assert.IsTrue(outside > 0, "setup: every tree fits the smallest layout without dragging");
        });
    }

    [TestMethod]
    public void UnlockIconsAreAsBigAsTheirArt()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            int icons = 0;
            foreach (string tree in Trees(research))
                foreach (TreeNode node in research.SubNodes.Values)
                    foreach (UnlockItem item in UnlockItem.CreateUnlocksList(node.Entry.Tech, research.Player, maxUnlocks: 4))
                    {
                        ++icons;
                        UnlocksGrid.GridItem shown = new UnlocksGrid(new[] { item }, new RectF(0, 0, 32, 32)).GridOfUnlocks[0];
                        Assert.AreEqual(new RectF(0, 0, 32, 32), shown.Rect, node.TechName);
                    }
            Assert.IsTrue(icons > 10, $"setup: only {icons} unlocks");
        });
    }
}
