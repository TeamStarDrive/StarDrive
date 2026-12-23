using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens.MainMenu;

namespace UnitTests;

[TestClass]
public class TestCleanupTests : StarDriveTest
{
    [TestMethod]
    public void AScreenOneTestLeavesQueuedDoesNotOpenInTheNext()
    {
        int screens = Game.Manager.NumScreens;
        Game.Manager.AddScreen(new MainMenuScreen());
        AssertEqual(screens + 1, Game.Manager.NumScreens, "setup: the screen is queued");

        Cleanup();
        AssertEqual(screens, Game.Manager.NumScreens);
    }
}
