using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

[TestClass]
public class GameCursorTests : StarDriveTest
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ACursorThatWillNotLoadIsReplacedByTheDefaultOne(bool software)
    {
        (string path, ModEntry mod) = (GlobalStats.ModPath, GlobalStats.ActiveMod);
        string folder = Directory.CreateTempSubdirectory("StarDriveCursors").FullName;
        System.Windows.Forms.Cursor formCursor = Game.Form.Cursor;
        bool mouseVisible = Game.IsMouseVisible;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "Cursors"));
            File.WriteAllText(Path.Combine(folder, "Cursors/Aggressive.png"), "not a picture");
            GlobalStats.ModPath = folder.Replace('\\', '/') + "/";
            GlobalStats.ActiveMod = (ModEntry)RuntimeHelpers.GetUninitializedObject(typeof(ModEntry));
            ResourceManager.InitContentDir();

            GameCursors.Initialize(Game, software);
            Assert.AreSame(GameCursors.DefaultOSCursor, GameCursors.Aggressive);
            GameCursors.SetCurrentCursor(GameCursors.Aggressive);
            GameCursors.Draw(Game, Game.Manager.SpriteBatch, new Vector2(10, 10), software);
        }
        finally
        {
            (GlobalStats.ModPath, GlobalStats.ActiveMod) = (path, mod);
            ResourceManager.InitContentDir();
            Game.Form.Cursor = formCursor;
            Game.IsMouseVisible = mouseVisible;
            UnloadCursors();
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void UnloadCursors()
    {
        FieldInfo[] fields = typeof(GameCursors).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(GameCursor)).ToArray();
        foreach (GameCursor cursor in fields.Select(f => (GameCursor)f.GetValue(null)).Where(c => c != null).Distinct())
        {
            cursor.OSCursor?.Dispose();
            cursor.SoftwareCursor?.Dispose();
        }
        foreach (FieldInfo field in fields)
            field.SetValue(null, null);
        foreach (string name in new[] { "CurrentOSCursor", "TargetForm" })
            typeof(GameCursors).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
    }
}
