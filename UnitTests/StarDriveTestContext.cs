using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Data;
using UnitTests.UI;

namespace UnitTests
{
    /// <summary>
    /// Shared global state between all StarDrive tests
    ///
    /// This sets up the shared Game instance which is the most expensive part of game tests
    /// </summary>
    [TestClass] // -- required for AssemblyInitialize to be detected
    public static class StarDriveTestContext
    {
        public static TestGameDummy Game { get; private set; }
        public static GameContentManager Content { get; private set; }
        public static MockInputProvider MockInput { get; private set; }
        
        public static string StarDriveAbsolutePath { get; private set; }

        [AssemblyInitialize]
        public static void InitializeStarDriveTests(TestContext context)
        {
            ConfigureAssembly();

            var s1 = Stopwatch.StartNew();
            CreateGameInstance();
            Log.Info($"CreateGameInstance elapsed: {s1.Elapsed.TotalMilliseconds:0.##}ms");

            var s2 = Stopwatch.StartNew();
            LoadStarterContent();
            Log.Info($"LoadStarterContent elapsed: {s2.Elapsed.TotalMilliseconds:0.##}ms");
        }

        [AssemblyCleanup]
        public static void TeardownStarDriveTests()
        {
            Game?.Dispose();
            Game = null;
            Cleanup();
        }
        
        static readonly string SettingsFolder = Path.Combine(Path.GetTempPath(), "StarDriveTests", Environment.ProcessId.ToString());

        static void CreateGameInstance()
        {
            if (Directory.Exists(SettingsFolder))
                Directory.Delete(SettingsFolder, recursive: true);
            Directory.CreateDirectory(SettingsFolder);
            string settings = Path.Combine(SettingsFolder, "StarDrive.user.config");
            File.Copy(Path.Combine(Directory.GetCurrentDirectory(), "StarDrive.dll.config"), settings);
            typeof(GlobalStats).GetField("ConfigFile", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, settings);
            GlobalStats.LoadConfig();
            // Tests must always run against vanilla content. The net8 testhost
            // ignores UnitTests/app.config (where ActiveMod=""), so LoadConfig can
            // pick up the developer's active mod from the user config and load its
            // roster instead of the base ships the tests expect. Fully reset to
            // vanilla: this clears ActiveMod (so HasMod is false and InitContentDir
            // won't reject the empty ModPath), ModPath, and Defaults. It does NOT
            // SaveActiveMod, so the developer's real mod selection is untouched.
            GlobalStats.SetActiveModNoSave(null);
            GlobalStats.VanillaDefaults.EnableSalvageOps = true; // the tests run with salvage ops on, whatever vanilla ships

            GlobalStats.RestrictAIPlayerInteraction = false; // the tests run with the AI free to fight the player, whatever the user config says

            Log.Initialize(enableSentry: false, showHeader: false);
            Log.VerboseLogging = true;

            // This allows us to completely load UniverseScreen inside UnitTests
            GlobalStats.DrawStarfield = false;
            GlobalStats.DrawNebulas = false;

            // @note: This is slow! It can take 500-1000ms
            //        Which is why we only do it ONCE
            Game = new TestGameDummy(new AutoResetEvent(false), 1024, 1024, show:false);
            Game.Create();
            Content = Game.Content;
            Game.Manager.input.Provider = MockInput = new MockInputProvider();
        }

        // loads all testing content
        public static void LoadStarterContent()
        {
            GlobalStats.IsUnitTest = true;
            ResourceManager.LoadContentForTesting();
            ReloadStarterShips();
        }

        public static void ReloadStarterShips()
        {
            // some basic ships that we always use
            string[] designs = { "TEST_Vulcan Scout", "Vulcan Scout", "Rocket Scout", "Vingscout",
                                 "Fang Strafer", "Terran-Prototype", "Colony Ship",
                                 "Small Transport", "Supply Shuttle", "Subspace Projector", "Basic Research Station",
                                 "Terran Constructor", "Wisp Scout", "Basic Mining Station", "Cordrazine Basic Mining Station",
                                 "Kulrathi Basic Mining Station", "Draylok Basic Mining Station"};
            ResourceManager.LoadStarterShipsForTesting(designs, clearAll: true);
        }

        public static void Cleanup()
        {
            Parallel.ClearPool(); // Dispose all thread pool Threads
            Log.Close();
            try { Directory.Delete(SettingsFolder, recursive: true); } catch (IOException) {}
        }

        // destroys the graphics resources disposed so far, as presenting a frame does in the game
        public static void FlushGraphics()
        {
            Game?.GraphicsDevice?.Flush();
        }

        public static void EnableMockInput(bool enabled)
        {
            if (enabled)
                Game.Manager.input.Provider = MockInput = new MockInputProvider();
            else
                Game.Manager.input.Provider = new DefaultInputProvider();
        }

        static void ConfigureAssembly()
        {
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => Cleanup();
            
            Directory.SetCurrentDirectory("../../../game");
            StarDriveAbsolutePath = Directory.GetCurrentDirectory();
            ResourceManager.InitContentDir();
            // Phase 1.6: XNA 3.1 + XNAnimation removed; MonoGame is loaded normally via NuGet.

            try
            {
                Thread.CurrentThread.Name = "StarDriveTest";
            }
            catch {}
        }

    }
}
