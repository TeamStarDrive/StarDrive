using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;
using SDGraphics.Input;

namespace UnitTests
{
    public class TestGameDummy : GameDummy
    {
        readonly AutoResetEvent Started;
        public InputState Input => ScreenManager.input;
        bool CachedVisibility;
        public bool Visible;

        public TestGameDummy(AutoResetEvent started, int width, int height, bool show)
            : base(width, height, show)
        {
            Started = started;
            CachedVisibility = Visible = show;
            if (Directory.GetCurrentDirectory() == @"C:\Projects\BlackBox\UnitTests\bin\Release")
                Directory.SetCurrentDirectory("/Projects/BlackBox/game");
            GlobalStats.XRES = (int)ScreenSize.X; // Required for DrawLine...
            GlobalStats.YRES = (int)ScreenSize.Y;
            ScreenCenter = ScreenSize * 0.5f;
            IsFixedTimeStep = false;
        }
        
        protected override void BeginRun()
        {
            base.BeginRun();
            Fonts.LoadFonts(Content, GlobalStats.Language);
            ResourceManager.CreateCoreGfxResources();
            Started.Set();
        }

        protected override void Update(GameTime gameTime)
        {
            if (CachedVisibility != Visible)
            {
                CachedVisibility = Visible;
                Form.Visible = Visible;
            }

            // Always Update, even if game is not visible
            // Let the ScreenManager/GameScreen system figure out what to do
            base.Update(gameTime);

            if (Input.IsKeyDown(Keys.Escape))
                Visible = false;
        }

        protected override void Draw(GameTime gameTime)
        {
            // Always Draw, even if game is not visible
            // Because we want our unit tests to go through the entire system
            ScreenManager.UpdateGraphicsDevice();
            ScreenManager.ClearScreen(new Color(40,40,40));

            try
            {
                Batch.SafeBegin();
                ScreenManager.Draw();
                foreach (var c in Components)
                    if (c is TestGameComponent tc) tc.Draw();
            }
            finally
            {
                Batch.SafeEnd();
            }
        }

        static readonly (int Width, int Height)[] CommonDisplayModes =
            { (1280, 720), (1280, 1024), (1600, 900), (1920, 1080), (1920, 1200), (2560, 1440), (3440, 1440), (3840, 2160) };
        (int Width, int Height)? VirtualDisplay;

        public override (int Width, int Height) DisplaySize => VirtualDisplay ?? base.DisplaySize;

        public override IEnumerable<(int Width, int Height)> DisplayModes()
        {
            if (VirtualDisplay is not { } display)
                return base.DisplayModes();
            return CommonDisplayModes.Where(m => m.Width <= display.Width && m.Height <= display.Height).Append(display);
        }

        public void SetVirtualScreen(int width, int height)
        {
            VirtualDisplay = (Math.Max(width, 3840), Math.Max(height, 2160));
            ScreenWidth  = width;
            ScreenHeight = height;
            ScreenSize   = new Vector2(width, height);
            ScreenCenter = ScreenSize * 0.5f;
            Viewport     = new Viewport(0, 0, width, height);
            (GlobalStats.XRES, GlobalStats.YRES) = (width, height);
            ShrunkOnto = null;
            ScreenManager.UpdateViewports();
        }

        public void RestoreScreen()
        {
            PresentationParameters p = GraphicsDevice.PresentationParameters;
            SetVirtualScreen(p.BackBufferWidth, p.BackBufferHeight);
            VirtualDisplay = null;
        }

        public void AddComponent(TestGameComponent component)
        {
            component.Game = this;
            Components.Add(component);
        }

        public void RemoveComponent(TestGameComponent component)
        {
            Components.Remove(component);
        }

        public void DrawText(float x, float y, string text)
        {
            Batch.DrawString(Fonts.Arial14Bold, text, new Vector2(x,y), Color.White);
        }

        public void DrawText(float x, float y, string text, Color color)
        {
            Batch.DrawString(Fonts.Arial14Bold, text, new Vector2(x,y), color);
        }

        public void ShowAndRun(TestGameComponent component = null,
                               GameScreen screen = null)
        {
            if (component != null)
                AddComponent(component);
            if (screen != null)
                ScreenManager.AddScreenAndLoadContent(screen);

            Visible = true;
            while (Visible)
            {
                if (component is { Visible: false } || screen is { Visible: false })
                    break;
                // Game.Tick() runs one Update+Draw frame in MonoGame; the XNA wrapper's RunOne is gone.
                Tick();
            }
            
            if (component != null)
                RemoveComponent(component);
            if (screen != null)
                ScreenManager.RemoveScreen(screen);

            Thread.Sleep(100); // ughh, some weird window related bug
        }
    }
}