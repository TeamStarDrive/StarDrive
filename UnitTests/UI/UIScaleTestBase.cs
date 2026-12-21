using System;
using System.Collections.Generic;
using System.Linq;
using Ship_Game;
using Ship_Game.UI;

namespace UnitTests.UI;

public class UIScaleTestBase : StarDriveTest
{
    protected static void OnScreen(int width, int height, float uiScale, Action test)
    {
        var oldScale = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        try
        {
            SetUIScale(uiScale);
            Game.SetVirtualScreen(width, height);
            test();
        }
        finally
        {
            CloseScreensAndRestore(oldScale);
        }
    }

    protected static void SetUIScale(float uiScale)
    {
        GlobalStats.EnableUIScale = uiScale > 1f;
        GlobalStats.UIScale = uiScale;
    }

    protected static void CloseScreensAndRestore((bool Enabled, float Scale) old)
    {
        foreach (GameScreen screen in Game.Manager.Screens.Reverse().ToArray())
            Game.Manager.RemoveScreen(screen); // ExitScreen would save the player's settings
        Game.Manager.ClearScene();
        (GlobalStats.EnableUIScale, GlobalStats.UIScale) = old;
        Game.RestoreScreen();
    }

    protected UniverseScreen OpenUniverse()
    {
        CreateCustomUniverseSandbox(numOpponents: 1, GalSize.Tiny);
        Universe.UState.Paused = true;
        Game.Manager.AddScreenNoLoad(Universe);
        return Universe;
    }

    protected static T Open<T>(T screen) where T : GameScreen
    {
        Game.Manager.AddScreenAndLoadContent(screen);
        return screen;
    }

    protected static IEnumerable<UIElementV2> AllElements(UIElementContainer container)
    {
        foreach (UIElementV2 e in container.GetElements())
        {
            yield return e;
            if (e is SplitElement split)
            {
                yield return split.First;
                yield return split.Second;
            }
            if (e is UIElementContainer inner)
                foreach (UIElementV2 nested in AllElements(inner))
                    yield return nested;
        }
    }
}
