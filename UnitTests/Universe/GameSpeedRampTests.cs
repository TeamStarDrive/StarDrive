using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;

namespace UnitTests.Universe;

/// <summary>
/// The game speed ramps up by itself while the user config's RestrictAIPlayerInteraction locks the player out.
/// </summary>
[TestClass]
public class GameSpeedRampTests
{
    [TestMethod]
    public void TheGameSpeedRampsUpWhileTheConfigLocksThePlayerOut()
    {
        bool before = GlobalStats.RestrictAIPlayerInteraction;
        try
        {
            GlobalStats.RestrictAIPlayerInteraction = true;
            Assert.IsTrue(GlobalStats.AutoRampGameSpeed, "the config locks the player out, so the game speed ramps up");
            GlobalStats.RestrictAIPlayerInteraction = false;
            Assert.IsFalse(GlobalStats.AutoRampGameSpeed, "otherwise the player sets the game speed");
        }
        finally
        {
            GlobalStats.RestrictAIPlayerInteraction = before;
        }
    }
}
