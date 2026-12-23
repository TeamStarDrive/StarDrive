using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ship_Game;
using Ship_Game.UI;

namespace UnitTests.UI;

public class UIScaleTestBase : StarDriveTest
{
    protected static void OnScreen(int width, int height, float uiScale, Action test)
    {
        var oldScale = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        WindowMode oldMode = GlobalStats.WindowMode;
        (int oldX, int oldY) = (GlobalStats.XRES, GlobalStats.YRES);
        try
        {
            GlobalStats.WindowMode = WindowMode.Borderless;
            SetUIScale(uiScale);
            Game.SetVirtualScreen(width, height);
            test();
        }
        finally
        {
            GlobalStats.WindowMode = oldMode;
            CloseScreensAndRestore(oldScale);
            (GlobalStats.XRES, GlobalStats.YRES) = (oldX, oldY);
        }
    }

    protected static void ApplyGraphics(GraphicsSettings settings)
    {
        Game.ApplyGraphics(settings);
        Game.Form.Visible = Game.Visible;
    }

    protected static void SetUIScale(float uiScale)
    {
        GlobalStats.EnableUIScale = uiScale > 1f;
        GlobalStats.UIScale = uiScale;
    }

    protected static void CloseScreensAndRestore((bool Enabled, float Scale) old)
    {
        foreach (GameScreen screen in Game.Manager.Screens.Reverse().ToArray())
            Game.Manager.RemoveScreen(screen);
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

    const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    protected static T Get<T>(object owner, string member)
    {
        for (Type type = owner.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetField(member, AnyMember) is FieldInfo field)
                return (T)field.GetValue(owner);
            if (type.GetProperty(member, AnyMember) is PropertyInfo property)
                return (T)property.GetValue(owner);
        }
        throw new MissingMemberException(owner.GetType().Name, member);
    }

    protected static T Call<T>(object owner, string method, params object[] args)
    {
        for (Type type = owner as Type ?? owner.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetMethod(method, AnyMember) is MethodInfo found)
                return (T)found.Invoke(found.IsStatic ? null : owner, args);
        }
        throw new MissingMethodException(owner.ToString(), method);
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
