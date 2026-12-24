using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.GameScreens.ShipDesign;

namespace UnitTests.UI;

[TestClass]
public class FleetDesignInputTests : UIScaleTestBase
{
    [TestMethod]
    [DataRow("Requisition...")]
    [DataRow("Save Design...")]
    [DataRow("Load Design...")]
    public void TheHoveredDesignsInfoDoesNotTakeAButtonsClick(string text)
    {
        OnScreen(1280, 720, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            FleetDesignScreen fleets = Open(new FleetDesignScreen(u, u.EmpireUI));
            var info = Get<ShipInfoOverlayComponent>(fleets, "ShipInfoOverlay");
            UIButton button = AllElements(fleets).OfType<UIButton>().First(b => b.Text.Text == text);
            int clicks = 0;
            button.OnClick = b => ++clicks;

            var design = ResourceManager.Ships.GetDesign("Vulcan Scout");
            info.ShowToLeftOf(new Vector2(button.Right + 200, button.Y), design);
            Assert.IsTrue(info.Visible && info.Rect.HitTest(button.Center), $"setup: {info.Rect} is not over the button");
            Assert.AreSame(info, fleets.GetElements().Last(), "setup: the info is drawn over the buttons");

            var mouse = new MockInputProvider { MousePos = button.Center };
            var input = new InputState { Provider = mouse };
            foreach (ButtonState state in new[] { ButtonState.Released, ButtonState.Pressed, ButtonState.Released })
            {
                mouse.LeftMouse = state;
                input.Update(new UpdateTimes(1 / 60f, 0f));
                fleets.HandleInput(input);
            }
            Assert.AreEqual(1, clicks);
        });
    }
}
