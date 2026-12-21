using System;
using System.IO;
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
            GameCursors.DefaultOSCursor = null; // as in every other test
            Directory.Delete(folder, recursive: true);
        }
    }
}
