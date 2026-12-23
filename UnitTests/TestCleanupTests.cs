using System.IO;
using System.Reflection;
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
        var left = new MainMenuScreen();
        Game.Manager.AddScreen(left);
        AssertEqual(screens + 1, Game.Manager.NumScreens, "setup: the screen is queued");

        Cleanup();
        AssertEqual(screens, Game.Manager.NumScreens);
        Assert.IsTrue(left.IsDisposed, "the screen's content is released");
    }

    [TestMethod]
    public void TheTestsHaveASettingsFileOfTheirOwn()
    {
        string settings = (string)typeof(GlobalStats).GetField("ConfigFile", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Assert.IsTrue(settings.StartsWith(Path.GetTempPath()), settings);
        Assert.IsTrue(File.Exists(settings));
        AssertEqual(false, GlobalStats.EnableUIScale, "the game's defaults, not the player's settings");
    }
}
