using System;
using System.Collections.Generic;
using System.Linq;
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
        foreach (RootNode root in Get<Map<string, RootNode>>(research, "RootNodes").Values.ToArray())
        {
            Call<object>(research, "PopulateNodesFromRoot", root);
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
    [DataRow(1920, 1080, 1.5f)]
    [DataRow(2880, 1620, 1.5f)]
    [DataRow(2560, 1440, 2f)]
    public void OnAScaledLayoutStackedNodesKeepTheirNamesClear(int w, int h, float scale)
    {
        OnScreen(w, h, scale, () =>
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
                        float gap = stacked[i].TitleRect.Y - stacked[i - 1].BaseRect.Bottom;
                        Assert.IsTrue(gap >= 0, $"{tree}: {stacked[i].TechName}'s name reaches {-gap} into {stacked[i - 1].TechName}");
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
        OnScreen(1920, 1080, 1.5f, () =>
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
    [DataRow(1680, 1050)]
    [DataRow(1920, 1080)]
    public void AtOneTimesEveryTreeOfUpToNineRowsFitsTheScreen(int w, int h)
    {
        OnScreen(w, h, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            int rowsSeen = 0;
            foreach (string tree in Trees(research))
            {
                int rows = research.SubNodes.Values.Select(n => (int)n.BaseRect.Y).Distinct().ToArray().Length;
                if (rows > 9)
                    continue;
                rowsSeen = System.Math.Max(rowsSeen, rows);
                foreach (TreeNode node in research.SubNodes.Values)
                {
                    Assert.IsTrue(node.BaseRect.Bottom <= h, $"{tree}: {node.TechName} reaches {node.BaseRect.Bottom}, below the screen");
                    Assert.IsTrue(node.BaseRect.Right <= w, $"{tree}: {node.TechName} reaches {node.BaseRect.Right}, past the screen");
                }
            }
            Assert.IsTrue(rowsSeen >= 9, $"setup: the deepest tree has only {rowsSeen} rows");
        });
    }

    [TestMethod]
    public void AClickOnTheResearchQueueDoesNotReachTheTreeBehindIt()
    {
        OnScreen(1920, 1080, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            Vector2 queueCenter = new(research.Queue.X + research.Queue.Width / 2, research.Queue.Y + research.Queue.Height / 2);
            int checkedNodes = 0;
            foreach (string tree in Trees(research))
            {
                foreach (TreeNode node in research.SubNodes.Values.Take(3))
                {
                    ++checkedNodes;
                    if (!research.Queue.IsOpen)
                        research.Queue.AddToResearchQueue(research.Player.TechEntries.First(t => t.CanBeResearched && !research.Player.Research.IsQueued(t.UID)));
                    Assert.IsTrue(research.Queue.IsOpen, "setup: the queue is open");
                    research.camera.Pos += research.camera.GetScreenSpaceFromWorldSpace(node.BaseRect.Center) - queueCenter;
                    Assert.IsTrue(research.camera.GetScreenSpaceFromWorldSpace(node.BaseRect.Center).Distance(queueCenter) < 2, "setup: the node is under the queue");
                    node.State = NodeState.Hover;
                    research.HandleInput(ClickAt(queueCenter * Ship_Game.UI.UIScale.Current));
                    AssertEqual(NodeState.Normal, node.State, $"{tree}: {node.TechName} took a click on the queue");

                    Vector2 open = new(400, 350);
                    research.camera.Pos += research.camera.GetScreenSpaceFromWorldSpace(node.BaseRect.Center) - open;
                    research.HandleInput(ClickAt(open * Ship_Game.UI.UIScale.Current));
                    AssertEqual(NodeState.Press, node.State, $"setup: {node.TechName} takes a click in the open");
                }
            }
            Assert.IsTrue(checkedNodes > 10, $"setup: only {checkedNodes} nodes");
        });
    }
    [TestMethod]
    public void AClickOnTheSearchOrCloseButtonDoesNotReachTheTreeBehindIt()
    {
        OnScreen(1920, 1080, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            UIButton search = AllElements(research).OfType<UIButton>().Single(b => b.Text.Text == "Search");
            CloseButton close = AllElements(research).OfType<CloseButton>().Single();
            int checkedNodes = 0;
            foreach (string tree in Trees(research))
            {
                foreach ((TreeNode node, Vector2 at) in research.SubNodes.Values.Take(3).SelectMany(n => new[] { (n, search.Center), (n, close.Center) }))
                {
                    ++checkedNodes;
                    research.camera.Pos += research.camera.GetScreenSpaceFromWorldSpace(node.BaseRect.Center) - at;
                    Assert.IsTrue(research.camera.GetScreenSpaceFromWorldSpace(node.BaseRect.Center).Distance(at) < 2, "setup: the node is under the button");
                    node.State = NodeState.Hover;
                    research.HandleInput(ClickAt(at * Ship_Game.UI.UIScale.Current));
                    AssertEqual(NodeState.Normal, node.State, $"{tree}: {node.TechName} took a click on the button at {at}");
                }
            }
            Assert.IsTrue(checkedNodes > 10, $"setup: only {checkedNodes} nodes");
        });
    }

    [TestMethod]
    public void AHintSaysWhenTheTreeRunsPastTheScreen()
    {
        OnScreen(1920, 1080, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            Assert.IsTrue(Trees(research).Any(tree => Get<bool>(research, "TreeRunsPastScreen")), "a 1280x720 layout cannot show every tree");
        });
        OnScreen(3840, 2160, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            Assert.IsTrue(Trees(research).Any(tree => !Get<bool>(research, "TreeRunsPastScreen")), "a tree that fits shows no hint");
        });
        OnScreen(1680, 1050, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            string[] hinted = Trees(research).Where(tree => Get<bool>(research, "TreeRunsPastScreen")).ToArray();
            Assert.AreEqual("", string.Join(", ", hinted), "at 1x no tree shows the hint");
        });
    }

    [TestMethod]
    public void TheHintCountsTheColumnsBehindTheOpenQueue()
    {
        OnScreen(1920, 1440, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            research.Queue.AddToResearchQueue(research.Player.TechEntries.First(t => t.CanBeResearched));
            UIButton toggle = AllElements(research.Queue).OfType<UIButton>().Single(b => b.Text.Text == Localizer.Token(GameText.HideQueue));
            bool HintWithQueue(bool open)
            {
                if (research.Queue.IsOpen != open)
                    toggle.OnClick(toggle);
                Assert.AreEqual(open, research.Queue.IsOpen, "setup: the queue opens and closes");
                return Get<bool>(research, "TreeRunsPastScreen");
            }
            string[] behindQueue = Trees(research).Where(tree => HintWithQueue(true) && !HintWithQueue(false)).ToArray();
            Assert.IsTrue(behindQueue.Length > 0, "a tree whose last column is behind the open queue shows the hint while the queue is open");
        });
    }

    [TestMethod]
    public void TheHintReadsClearlyOverTheNodesItCrosses()
    {
        OnScreen(1920, 1080, 1.5f, () =>
        {
            ResearchScreenNew research = OpenResearch();
            Microsoft.Xna.Framework.Color[] Drawn()
            {
                using var frame = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(Game.GraphicsDevice, 1920, 1080);
                Game.GraphicsDevice.SetRenderTarget(frame);
                Game.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Black);
                using (Ship_Game.UI.UIScale.Enter(research))
                    research.Draw(Game.Manager.SpriteBatch, new DrawTimes());
                Game.GraphicsDevice.SetRenderTarget(null);
                var pixels = new Microsoft.Xna.Framework.Color[1920 * 1080];
                frame.GetData(pixels);
                return pixels;
            }
            int crossed = 0;
            foreach (string tree in Trees(research))
            {
                if (!Get<bool>(research, "TreeRunsPastScreen"))
                    continue;
                var withNodes = Drawn();
                if (research.SubNodes.Values.Any(n => n.BaseRect.Y < 1080 / 1.5f - 38 / 1.5f && n.BaseRect.Bottom > 1080 / 1.5f - 75 / 1.5f && n.BaseRect.X < 700 / 1.5f))
                    ++crossed;
                research.SubNodes.Clear();
                var hintAlone = Drawn();
                int ink = 0;
                for (int y = 1080 - 75; y < 1080 - 38; ++y)
                    for (int x = 220; x < 700; ++x)
                    {
                        int i = y * 1920 + x;
                        if (hintAlone[i].R <= 30)
                            continue;
                        ++ink;
                        Assert.AreEqual(hintAlone[i], withNodes[i], $"{tree}: a node shows through the hint at {x},{y}");
                    }
                Assert.IsTrue(ink > 100, $"setup: {tree}'s hint is drawn");
            }
            Assert.IsTrue(crossed > 0, "setup: some tree has nodes along the hint's line");
        });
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

    [TestMethod]
    public void TheTreeIsDrawnWhereItTakesClicks()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            ResearchScreenNew research = OpenResearch();
            string tree = Trees(research).First();
            TreeNode far = research.SubNodes.Values.MaxBy(n => n.BaseRect.Right + n.BaseRect.Bottom);
            Vector2 center = research.camera.GetScreenSpaceFromWorldSpace(far.BaseRect.Center);
            using var frame = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(Game.GraphicsDevice, 1920, 1080);
            Game.GraphicsDevice.SetRenderTarget(frame);
            Game.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Black);
            research.Draw(Game.Manager.SpriteBatch, new DrawTimes());
            Game.GraphicsDevice.SetRenderTarget(null);
            var pixels = new Microsoft.Xna.Framework.Color[1920 * 1080];
            frame.GetData(pixels);
            int lit = 0;
            for (int y = (int)center.Y - 10; y < center.Y + 10; ++y)
                for (int x = (int)center.X - 10; x < center.X + 10; ++x)
                    if (pixels[y * 1920 + x].R + pixels[y * 1920 + x].G + pixels[y * 1920 + x].B > 90)
                        ++lit;
            Assert.IsTrue(lit > 40, $"{tree}: {far.TechName} is not drawn at {center}, where a click finds it ({lit} pixels lit)");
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
