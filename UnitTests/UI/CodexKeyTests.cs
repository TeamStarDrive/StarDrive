using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics.Input;
using Ship_Game;

namespace UnitTests.UI;

/// <summary>
/// On the map Backspace does not open the Codex.
/// </summary>
[TestClass]
public class CodexKeyTests : StarDriveTest
{
    public CodexKeyTests()
    {
        CreateUniverseAndPlayerEmpire();
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
    }

    [TestMethod]
    public void BackspaceOnTheMapOpensNoCodex()
    {
        GlobalStats.TakingInput = false;
        int screens = Universe.ScreenManager.NumScreens;
        try
        {
            MockInput.KeysDown.Add(Keys.Back);
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
            Universe.EmpireUI.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.KeysDown.Clear();
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
        }
        AssertEqual(screens, Universe.ScreenManager.NumScreens, "Backspace on the map opens no screen, the Codex included");
    }
}
