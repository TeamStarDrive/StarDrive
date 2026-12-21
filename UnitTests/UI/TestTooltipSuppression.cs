using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics.Input;
using Ship_Game;
using Rectangle = SDGraphics.Rectangle;

namespace UnitTests.UI
{
    [TestClass]
    public class TestTooltipSuppression : StarDriveTest
    {
        class TipScreen : GameScreen
        {
            public int Draws;
            readonly GameText Text;
            readonly string CodexUid;

            public TipScreen(bool popup, GameText text, string codexUid)
                : base(null, new Rectangle(0, 0, GameBase.ScreenWidth, GameBase.ScreenHeight), toPause: null)
            {
                IsPopup = popup;
                Text = text;
                CodexUid = codexUid;
            }

            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                ++Draws;
                if (CodexUid != null)
                    ToolTip.CreateTooltip(Text, codexUid: CodexUid);
            }
        }

        class HelpScreen : TipScreen
        {
            public HelpScreen() : base(popup: false, GameText.Total2, null) {}
            public override bool HelpKeyOpensCodex => true;
        }

        [TestInitialize]
        public void ClearScreens() => RemoveAllScreens();

        [TestCleanup]
        public void ClearScreensAndTips()
        {
            RemoveAllScreens();
            ToolTip.Clear();
        }

        static void RemoveAllScreens()
        {
            var screens = Game.Manager.Screens;
            for (int i = screens.Count - 1; i >= 0; --i)
                Game.Manager.RemoveScreen(screens[i]);
        }

        static void PressKey(Keys key)
        {
            Game.Tick();
            MockInput.KeysDown.Add(key);
            Game.Tick();
            MockInput.KeysDown.Remove(key);
            Game.Tick();
        }

        static void PressHelpKey() => PressKey(Keys.F1);

        [TestMethod]
        public void HelpKeyOpensTheCodexOnScreensThatAskForIt()
        {
            Game.Manager.AddScreenAndLoadContent(new HelpScreen());
            PressHelpKey();
            AssertTrue(Game.Manager.IsShowing<Ship_Game.Codex.CodexScreen>());
        }

        [TestMethod]
        public void HelpKeyDoesNothingOnOtherScreens()
        {
            Game.Manager.AddScreenAndLoadContent(new TipScreen(popup: false, GameText.Total2, null));
            PressHelpKey();
            AssertFalse(Game.Manager.IsShowing<Ship_Game.Codex.CodexScreen>());
        }

        [TestMethod]
        public void TheHelpKeyClosesTheCodexAndBackspaceDoesNot()
        {
            GlobalStats.TakingInput = false;
            Game.Manager.AddScreenAndLoadContent(new HelpScreen());
            PressHelpKey();
            var codex = Game.Manager.FindScreen<Ship_Game.Codex.CodexScreen>();
            Assert.IsNotNull(codex, "F1 opens the Codex");

            PressKey(Keys.Back);
            AssertFalse(codex.IsExiting, "Backspace leaves the Codex open");
            PressHelpKey();
            AssertTrue(codex.IsExiting, "F1 closes it");
        }

        [TestMethod]
        public void ScreenReceivingInputCreatesTooltips()
        {
            var screen = new TipScreen(popup: false, GameText.Total2, "tip_owner");
            Game.Manager.AddScreenAndLoadContent(screen);
            Game.Tick();

            AssertTrue(screen.DidHandleInput);
            AssertEqual("tip_owner", ToolTip.GetActiveCodexUid());
        }

        [TestMethod]
        public void CoveredScreenCannotCreateTooltips()
        {
            var covered = new TipScreen(popup: false, GameText.Total2, "tip_owner");
            Game.Manager.AddScreenAndLoadContent(covered);
            Game.Tick();
            AssertEqual("tip_owner", ToolTip.GetActiveCodexUid());

            var popup = new TipScreen(popup: true, GameText.Income, null);
            Game.Manager.AddScreenAndLoadContent(popup);

            int drawsBefore = covered.Draws;
            Game.Tick();

            AssertTrue(popup.DidHandleInput);
            AssertFalse(covered.DidHandleInput);
            AssertTrue(covered.Draws > drawsBefore, "the covered screen must still draw, which is why its tips used to stick");
            AssertEqual(0, ToolTip.ActiveTipCount, "a tooltip must not survive over a screen opened on top of the one that made it");
            Assert.IsNull(ToolTip.GetActiveCodexUid());
        }
    }
}
