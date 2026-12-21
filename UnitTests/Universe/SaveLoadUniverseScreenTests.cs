using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using System;
using Ship_Game.GameScreens.LoadGame;
using System.IO;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.GameScreens.Universe.Debug;
using Ship_Game.Ships;
using Microsoft.Xna.Framework.Graphics;
using System.Reflection;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;

namespace UnitTests.Universe
{
    /// <summary>
    /// Attempts to TEST and ENSURE that Universe remains consistent
    /// AFTER saving and then loading again
    /// </summary>
    [TestClass]
    public class SaveLoadUniverseScreenTests : StarDriveTest
    {
        public SaveLoadUniverseScreenTests()
        {
        }

        [TestMethod]
        public void EnsureSaveGamesFitInMemory()
        {
            int shipsPerEmpire = 600;

            CreateCustomUniverseSandbox(numOpponents:6, galSize:GalSize.Large);
            Universe.SingleSimulationStep(TestSimStep);

            // unlock all techs so we get full selection of ships
            foreach (Empire e in Universe.UState.Empires)
            {
                ResearchDebugUnlocks.UnlockAllResearch(e, unlockBonuses: true);
            }
            Universe.SingleSimulationStep(TestSimStep);

            // spawn a sick amount of cruisers at each empire's capital
            foreach (Empire e in Universe.UState.Empires)
            {
                if (e.Capital != null)
                {
                    IShipDesign bestShip = ShipBuilder.BestShipWeCanBuild(RoleName.cruiser, e)
                                        ?? ShipBuilder.BestShipWeCanBuild(RoleName.carrier, e)
                                        ?? ShipBuilder.BestShipWeCanBuild(RoleName.frigate, e)
                                        ?? ShipBuilder.BestShipWeCanBuild(RoleName.prototype, e);
                    
                    Assert.IsNotNull(bestShip, $"failed to choose best ship for {e}");
                    for (int i = 0; i < shipsPerEmpire; ++i)
                    {
                        Ship.CreateShipNearPlanet(Universe.UState, bestShip.Name, e, e.Capital, true);
                    }
                }
            }
            Universe.SingleSimulationStep(TestSimStep);

            // now try to save the game
            Log.Write($"ShipsCount: {Universe.UState.Objects.NumShips}");
            Universe.Save("MemoryStressTest", throwOnError:true);
        }

        [TestMethod]
        public void EnsureSaveGameIntegrity()
        {
            CreateDeveloperSandboxUniverse("United", numOpponents:1, paused:true);

            // manually run a few turns
            for (int i = 0; i < 60; ++i)
                Universe.SingleSimulationStep(TestSimStep);

            SavedGame save1 = Universe.Save("UnitTest.IntegrityTest");
            if (save1 == null) throw new AssertFailedException("Save1 failed");

            UniverseScreen us = LoadSave(save1.SaveFile);
            SavedGame save2 = us.Save("UnitTest.IntegrityTest");
            if (save1 == null) throw new AssertFailedException("Save2 failed");

            Array<string> results = save1.State.MemberwiseCompare(save2.State);
            results.ForEach(Console.WriteLine);

            Log.Write($"Total Mismatches: {results.Count}");

            // TODO: disabling these tests right now because it's really hard to fix in one go
            //AssertMemberwiseEqual(snap1, snap2, "SaveGame did not load correctly");
        }

        [TestMethod]
        public void ApplyingGraphicsOptionsInAGameKeepsTheExploredSpace()
        {
            CreateCustomUniverseSandbox(numOpponents: 1, GalSize.Tiny);
            GraphicsDevice device = Game.GraphicsDevice;
            using (var white = new Texture2D(device, 1, 1))
            using (var batch = new SpriteBatch(device))
            {
                white.SetData(new[] { XnaColor.White });
                device.SetRenderTarget((RenderTarget2D)Universe.FogMap);
                device.Clear(XnaColor.Transparent);
                batch.Begin(blendState: BlendState.Opaque);
                batch.Draw(white, new XnaRectangle(0, 0, 512, 256), XnaColor.White);
                batch.End();
                device.SetRenderTarget(null);
            }
            var export = Universe.ContentManager.RawContent.TexExport;
            byte[] explored = export.ToAlphaBytes(Universe.FogMap);
            Assert.IsTrue(explored[0] == 255 && explored[explored.Length - 1] == 0, "setup: the top half explored, the bottom not");

            PresentationParameters before = device.PresentationParameters;
            (int width, int height) = (before.BackBufferWidth, before.BackBufferHeight);
            GraphicsSettings settings = GraphicsSettings.FromGlobalStats();
            settings.Mode = WindowMode.Borderless;
            (settings.Width, settings.Height) = (width - 32, height - 32);
            Game.Manager.AddScreenNoLoad(Universe);
            try
            {
                Game.ApplyGraphics(settings);
                Assert.AreEqual(width - 32, device.PresentationParameters.BackBufferWidth, "setup: Apply resized the back buffer");
                Game.Manager.LoadContent(deviceWasReset: true);
                CollectionAssert.AreEqual(explored, export.ToAlphaBytes(Universe.FogMap));
            }
            finally
            {
                Game.Manager.RemoveScreen(Universe);
                (settings.Width, settings.Height) = (width, height);
                Game.ApplyGraphics(settings);
            }
        }

        [TestMethod]
        public void OptionsAreGrayedOutWhileAGameIsBeingSaved()
        {
            CreateCustomUniverseSandbox(numOpponents: 1, GalSize.Tiny);
            Game.Manager.AddScreenNoLoad(Universe);
            var menu = new GamePlayMenuScreen(Universe);
            Game.Manager.AddScreenAndLoadContent(menu);
            try
            {
                var options = (UIButton)typeof(GamePlayMenuScreen).GetField("OptionsButton", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(menu);
                Universe.IsSaving = true;
                menu.Update(TestSimStep.FixedTime);
                Assert.IsFalse(options.Enabled, "Options grayed out while the save is written");
                Universe.IsSaving = false;
                menu.Update(TestSimStep.FixedTime);
                Assert.IsTrue(options.Enabled, "and back once it is written");
            }
            finally
            {
                Universe.IsSaving = false;
                Game.Manager.RemoveScreen(menu);
                Game.Manager.RemoveScreen(Universe);
            }
        }
    }
}
