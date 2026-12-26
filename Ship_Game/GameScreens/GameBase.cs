using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Data;
using Ship_Game.Graphics;
using Ship_Game.UI;
using SynapseGaming.LightingSystem.Core;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game
{
    public class GameBase : Game
    {
        #pragma warning disable CA2213 // managed by Game
        public GraphicsDeviceManager Graphics;
        #pragma warning restore CA2213
        LightingSystemPreferences Preferences;
        public static ScreenManager ScreenManager;
        public ScreenManager Manager => ScreenManager;

        // the size the game draws at: the backbuffer's, or ScreenTarget's while a lower resolution is stretched or a 0.75x
        // screen is shrunk
        public static int ScreenWidth  { get; protected set; }
        public static int ScreenHeight { get; protected set; }

        // the window's size while a 0.75x screen is shrunk onto it
        protected static (int Width, int Height)? ShrunkOnto;

        // the resolution the game shows at: its screen's size, or the window's while a 0.75x screen is shrunk onto it
        public static (int Width, int Height) Resolution => ShrunkOnto ?? (ScreenWidth, ScreenHeight);
        public static Viewport Viewport;
        public static Vector2 ScreenSize   { get; protected set; }
        public static Vector2 ScreenCenter { get; protected set; }
        public static int MainThreadId { get; protected set; }

        public static GameBase Base;
        public new GameContentManager Content { get; }
        public static GameContentManager GameContent => Base?.Content;

        public int FrameId { get; protected set; }
        public UpdateTimes Elapsed { get; protected set; }

        /// <summary>
        /// Total elapsed Game time while the Game window has been active
        /// </summary>
        public float TotalElapsed { get; protected set; }

        Form WindowForm;
        public Form Form => WindowForm ??= (Form)Control.FromHandle(Window.Handle);

        /// <summary>
        /// TRUE if GraphicsDevice is not null or disposed
        /// </summary>
        public bool IsDeviceGood => GraphicsDevice is { IsDisposed: false, GraphicsDeviceStatus: GraphicsDeviceStatus.Normal };

        public GameBase()
        {
            MainThreadId = Thread.CurrentThread.ManagedThreadId;
            Base = this;

            string contentDir = Path.Combine(Directory.GetCurrentDirectory(), "Content");
            base.Content = Content = new GameContentManager(Services, "Game", contentDir);

            Graphics = new GraphicsDeviceManager(this)
            {
                PreferredDepthStencilFormat = DepthFormat.Depth16, // only supported: Depth24Stencil8,
            };
            Graphics.PreferMultiSampling = true;
            Graphics.GraphicsProfile = GraphicsProfile.HiDef;
            Graphics.HardwareModeSwitch = false; // fullscreen is a borderless window covering the display
            Graphics.ApplyChanges();
            KeepScreenFormats();
        }

        // the game's screen while fullscreen shows a lower resolution than the display's, stretched over the display each
        // frame, or while a 0.75x screen is drawn bigger than the window and shrunk onto it
        public static RenderTarget2D ScreenTarget { get; private set; }
        static SpriteBatch ScreenTargetBatch;

        public virtual (int Width, int Height) DisplaySize
        {
            get
            {
                DisplayMode display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
                return (display.Width, display.Height);
            }
        }

        public virtual IEnumerable<(int Width, int Height)> DisplayModes()
        {
            foreach (DisplayMode mode in GraphicsAdapter.DefaultAdapter.SupportedDisplayModes)
                yield return (mode.Width, mode.Height);
        }

        internal static DepthFormat ScreenDepthFormat { get; private set; } = DepthFormat.Depth16;
        internal static int ScreenMultiSampleCount { get; private set; }

        void KeepScreenFormats()
        {
            if (GraphicsDevice == null)
                return;
            PresentationParameters p = GraphicsDevice.PresentationParameters;
            (ScreenDepthFormat, ScreenMultiSampleCount) = (p.DepthStencilFormat, p.MultiSampleCount);
        }

        // sends drawing back to the game's screen after a pass into another render target
        public static void DrawToScreen(GraphicsDevice device) => device.SetRenderTarget(ScreenTarget);

        // where a screen of this size lands in an area: as large as fits without changing its shape, centered
        internal static XnaRectangle FitScreen(int areaWidth, int areaHeight, int screenWidth, int screenHeight)
        {
            float scale = Math.Min(areaWidth / (float)screenWidth, areaHeight / (float)screenHeight);
            int w = (int)Math.Round(screenWidth * scale);
            int h = (int)Math.Round(screenHeight * scale);
            return new XnaRectangle((areaWidth - w) / 2, (areaHeight - h) / 2, w, h);
        }

        internal static (int Width, int Height) BiggestResolution(bool enableUIScale, int displayWidth, int displayHeight, float windowsScaling)
        {
            return enableUIScale ? (displayWidth, displayHeight)
                : ((int)MathF.Round(displayWidth / windowsScaling), (int)MathF.Round(displayHeight / windowsScaling));
        }

        static readonly MethodInfo ReadBoundsAgain = typeof(Control).GetMethod("UpdateBounds", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes);

        static Size WindowFrameSize = new(-1, -1);

        // how much bigger a Windowed window is than its client area
        static Size WindowFrame
        {
            get
            {
                if (WindowFrameSize.Height < 0)
                {
                    using var form = new Form { FormBorderStyle = FormBorderStyle.Fixed3D };
                    _ = form.Handle;
                    WindowFrameSize = form.Size - form.ClientSize;
                }
                return WindowFrameSize;
            }
        }

        internal static int HeightInWindow(WindowMode mode, int height)
        {
            if (mode != WindowMode.Windowed)
                return height;
            return Math.Min(height, SystemInformation.MaxWindowTrackSize.Height - WindowFrame.Height);
        }

        internal static (int Width, int Height) EnlargedByWindows(int width, int height, int displayWidth, int displayHeight, float windowsScaling)
        {
            float scale = Math.Min(windowsScaling, Math.Min(displayWidth / (float)width, displayHeight / (float)height));
            if (scale <= 1f)
                return (width, height);
            return (Enlarge(width, displayWidth), Enlarge(height, displayHeight));

            int Enlarge(int size, int display)
            {
                int enlarged = (int)MathF.Round(size * scale);
                return display - enlarged <= MathF.Ceiling(windowsScaling) ? display : enlarged;
            }
        }

        // a window pixel as a pixel of a screen drawn into r; both directions map pixel centers so a round trip returns the same pixel
        internal static (int X, int Y) WindowToScreen(int x, int y, in XnaRectangle r, int screenWidth, int screenHeight)
        {
            int sx = (int)Math.Floor((x - r.X + 0.5f) * screenWidth / r.Width);
            int sy = (int)Math.Floor((y - r.Y + 0.5f) * screenHeight / r.Height);
            return (Math.Clamp(sx, 0, screenWidth - 1), Math.Clamp(sy, 0, screenHeight - 1));
        }

        internal static (int X, int Y) ScreenToWindow(int x, int y, in XnaRectangle r, int screenWidth, int screenHeight)
        {
            return (r.X + (int)Math.Floor((x + 0.5f) * r.Width / screenWidth),
                    r.Y + (int)Math.Floor((y + 0.5f) * r.Height / screenHeight));
        }

        public static bool PresentStretched { get; private set; }
        // the game's own Fullscreen window, used with UI Scale off above 100%, which a crash can minimize from any thread
        public static IntPtr OwnFullscreenWindow { get; private set; }
        public static bool Stretched => ScreenTarget != null || PresentStretched;

        static bool TryGetScreenTargetInWindow(out XnaRectangle bounds)
        {
            bounds = default;
            if (!Stretched || Base?.Window == null)
                return false;
            Size client = Base.Form.ClientSize;
            if (client.Width <= 0 || client.Height <= 0)
                return false;
            bounds = PresentStretched && ScreenTarget == null ? new XnaRectangle(0, 0, client.Width, client.Height)
                                      : FitScreen(client.Width, client.Height, ScreenWidth, ScreenHeight);
            return true;
        }

        public static float ScreenStretch { get; private set; } = 1f;

        public static (int X, int Y) WindowToScreen(int x, int y)
        {
            return TryGetScreenTargetInWindow(out XnaRectangle r) ? WindowToScreen(x, y, r, ScreenWidth, ScreenHeight) : (x, y);
        }

        public static (int X, int Y) ScreenToWindow(int x, int y)
        {
            return TryGetScreenTargetInWindow(out XnaRectangle r) ? ScreenToWindow(x, y, r, ScreenWidth, ScreenHeight) : (x, y);
        }

        // a screen of another size than the backbuffer's gets its own render target
        void UpdateScreenTarget(int width, int height, PresentationParameters p, bool toScreenTarget)
        {
            if (ScreenTarget != null)
            {
                GraphicsDevice.SetRenderTarget(null);
                ScreenTarget.Dispose();
                ScreenTarget = null;
            }
            ScreenStretch = 1f;
            if (!toScreenTarget)
                return;

            ScreenTarget = new RenderTarget2D(GraphicsDevice, width, height, mipMap: false, p.BackBufferFormat,
                                              ScreenDepthFormat, ScreenMultiSampleCount, p.RenderTargetUsage);
            ScreenStretch = FitScreen(p.BackBufferWidth, p.BackBufferHeight, width, height).Width / (float)width;
            if (ScreenTargetBatch == null || ScreenTargetBatch.GraphicsDevice != GraphicsDevice)
            {
                ScreenTargetBatch?.Dispose();
                ScreenTargetBatch = new SpriteBatch(GraphicsDevice);
            }
        }

        // draws the game's screen over the display at the end of a frame, with black bars where the shapes differ
        protected void StretchScreenTarget()
        {
            if (ScreenTarget == null)
                return;
            GraphicsDevice device = GraphicsDevice;
            device.SetRenderTarget(null);
            PresentationParameters p = device.PresentationParameters;
            XnaRectangle area = FitScreen(p.BackBufferWidth, p.BackBufferHeight, ScreenWidth, ScreenHeight);
            if (area.Width < ScreenWidth)
            {
                ShrinkScreenTarget(device, area);
            }
            else
            {
                ScreenTargetBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp,
                                        DepthStencilState.None, RasterizerState.CullNone);
                ScreenTargetBatch.Draw(ScreenTarget, area, XnaColor.White);
                ScreenTargetBatch.End();
            }
            // the next frame starts with the blending and culling a default sprite batch leaves
            device.BlendState = BlendState.AlphaBlend;
            device.RasterizerState = RasterizerState.CullCounterClockwise;
        }

        static readonly BlendState AddUp = new()
        {
            ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
            AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
        };

        // four draws of the screen a quarter pixel apart each way, each a quarter as bright, adding up to an average of
        // the screen's pixels each display pixel covers
        void ShrinkScreenTarget(GraphicsDevice device, in XnaRectangle area)
        {
            device.Clear(XnaColor.Black);
            var scale = new XnaVector2(area.Width / (float)ScreenWidth, area.Height / (float)ScreenHeight);
            ScreenTargetBatch.Begin(SpriteSortMode.Immediate, AddUp, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            for (int i = 0; i < 4; ++i)
            {
                byte quarter = (byte)(i < 3 ? 64 : 63);
                var at = new XnaVector2(area.X + (i % 2 == 0 ? -0.25f : 0.25f), area.Y + (i < 2 ? -0.25f : 0.25f));
                ScreenTargetBatch.Draw(ScreenTarget, at, null, new XnaColor(quarter, quarter, quarter, quarter), 0f, XnaVector2.Zero, scale,
                                       SpriteEffects.None, 0f);
            }
            ScreenTargetBatch.End();
        }

        void UpdateRendererPreferences(ref GraphicsSettings settings)
        {
            var p = new LightingSystemPreferences
            {
                MaxAnisotropy   = settings.MaxAnisotropy,
                ShadowQuality   = GlobalStats.GetShadowQuality(settings.ShadowDetail),
                ShadowDetail    = (DetailPreference) settings.ShadowDetail,
                EffectDetail    = (DetailPreference) settings.EffectDetail,
                TextureQuality  = (DetailPreference) settings.TextureQuality,
                TextureSampling = (SamplingPreference) settings.TextureSampling,
                PostProcessingDetail = DetailPreference.High,
            };

            if (Preferences != null && Preferences.Equals(p))
                return; // nothing changed.

            if (StarDriveGame.Instance != null)
            {
                Log.Write(ConsoleColor.Magenta, "Apply 3D Graphics Preferences:");
                Log.Write(ConsoleColor.Magenta, $"  Resolution:      {settings.Width}x{settings.Height} Mode:{settings.Mode}");
                Log.Write(ConsoleColor.Magenta, $"  ShadowQuality:   {p.ShadowQuality}");
                Log.Write(ConsoleColor.Magenta, $"  ShadowDetail:    {p.ShadowDetail}");
                Log.Write(ConsoleColor.Magenta, $"  EffectDetail:    {p.EffectDetail}");
                Log.Write(ConsoleColor.Magenta, $"  TextureQuality:  {p.TextureQuality}");
                Log.Write(ConsoleColor.Magenta, $"  TextureSampling: {p.TextureSampling}");
                Log.Write(ConsoleColor.Magenta, $"  MaxAnisotropy:   {p.MaxAnisotropy}");
            }

            Preferences = p;
            ScreenManager?.UpdatePreferences(p);
        }

        bool PrepareScreenFormats(int screenWidth, int screenHeight, bool throughTarget, int backBufferWidth, int backBufferHeight)
        {
            bool toScreenTarget = throughTarget && (screenWidth != backBufferWidth || screenHeight != backBufferHeight);
            Graphics.PreferMultiSampling = !toScreenTarget;
            Graphics.PreferredDepthStencilFormat = toScreenTarget ? DepthFormat.None : DepthFormat.Depth16;
            return toScreenTarget;
        }

        bool ApplySettings(ref GraphicsSettings settings, int screenWidth, int screenHeight, bool throughTarget,
                           int backBufferWidth, int backBufferHeight)
        {
            Graphics.PreferredBackBufferWidth  = backBufferWidth;
            Graphics.PreferredBackBufferHeight = backBufferHeight;
            bool toScreenTarget = PrepareScreenFormats(screenWidth, screenHeight, throughTarget, backBufferWidth, backBufferHeight);
            GraphicsDevice before = Graphics.GraphicsDevice;
            Graphics.ApplyChanges();
            if (!toScreenTarget)
                KeepScreenFormats();
            bool deviceChanged = before != Graphics.GraphicsDevice;

            PresentationParameters p = GraphicsDevice.PresentationParameters;
            UpdateScreenTarget(screenWidth, screenHeight, p, toScreenTarget);
            ScreenWidth  = ScreenTarget?.Width  ?? p.BackBufferWidth;
            ScreenHeight = ScreenTarget?.Height ?? p.BackBufferHeight;
            ScreenSize   = new Vector2(ScreenWidth, ScreenHeight);
            ScreenCenter = ScreenSize * 0.5f;
            Viewport     = ScreenTarget != null ? new Viewport(0, 0, ScreenWidth, ScreenHeight) : GraphicsDevice.Viewport;

            UpdateRendererPreferences(ref settings);
            ScreenManager?.UpdateViewports();
            return deviceChanged;
        }

        // the last settings ApplyGraphics applied and the backbuffer size they left, which OnActivated restores if the backbuffer drifts
        GraphicsSettings LastAppliedSettings;
        int AppliedBackBufferWidth, AppliedBackBufferHeight;
        bool Restoring; // re-entrancy guard for OnActivated → ApplyGraphics → ApplyChanges

        bool Applying;

        // @return TRUE if graphics device changed
        public bool ApplyGraphics(GraphicsSettings settings)
        {
            Applying = true;
            try { return ApplyGraphicsNow(settings); }
            finally { Applying = false; }
        }

        bool ApplyGraphicsNow(GraphicsSettings settings)
        {
            DisplayMode currentMode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;

            // check if resolution from graphics settings is ok:
            (int maxWidth, int maxHeight) = BiggestResolution(settings.EnableUIScale, currentMode.Width, currentMode.Height, GlobalStats.WindowsScaling);
            if (maxWidth < settings.Width || maxHeight < settings.Height)
            {
                settings.Width  = maxWidth;
                settings.Height = maxHeight;
            }

            if (settings.Width <= 0 || settings.Height <= 0)
            {
                settings.Width  = 800;
                settings.Height = 600;
            }
            Form form = Form;
            if (Debugger.IsAttached && settings.Mode == WindowMode.Fullscreen)
                settings.Mode = WindowMode.Borderless;

            // MonoGame's fullscreen is a borderless window covering the display, so its backbuffer is the display's size;
            // with UI Scale off above 100% the game's own window covers the display,
            // with the biggest resolution's backbuffer stretched over it
            bool fullscreen = settings.Mode == WindowMode.Fullscreen;
            bool windowOverDisplay = fullscreen && !settings.EnableUIScale && GlobalStats.WindowsScaling > 1f;
            bool monoGameFullscreen = fullscreen && !windowOverDisplay;
            Size screen = windowOverDisplay ? Screen.FromControl(form).Bounds.Size : new Size(currentMode.Width, currentMode.Height);
            (int windowWidth, int windowHeight) = windowOverDisplay ? (screen.Width, screen.Height)
                : settings.EnableUIScale ? (settings.Width, HeightInWindow(settings.Mode, settings.Height))
                : EnlargedByWindows(settings.Width, settings.Height, currentMode.Width, HeightInWindow(settings.Mode, currentMode.Height), GlobalStats.WindowsScaling);
            bool presentStretched = windowOverDisplay || (!fullscreen && !settings.EnableUIScale && (windowWidth != settings.Width || windowHeight != settings.Height));
            (int backBufferWidth, int backBufferHeight) = monoGameFullscreen ? (currentMode.Width, currentMode.Height)
                : windowOverDisplay ? BiggestResolution(false, screen.Width, screen.Height, GlobalStats.WindowsScaling)
                : presentStretched ? (settings.Width, settings.Height) : (windowWidth, windowHeight);
            // with UI Scale at Shrink the game draws a layout that much bigger and shrinks it onto the window
            bool shrunk = UIScale.Picked(settings.EnableUIScale, settings.UIScale, windowWidth, windowHeight) < 1f;
            (int screenWidth, int screenHeight) = shrunk
                ? (UIScale.LayoutSize(windowWidth, UIScale.Shrink), UIScale.LayoutSize(windowHeight, UIScale.Shrink))
                : (settings.Width, settings.Height);
            PrepareScreenFormats(screenWidth, screenHeight, fullscreen || shrunk, backBufferWidth, backBufferHeight);

            // the border is set before the backbuffer size: changing it fires a resize, and MonoGame then takes the form's size as the backbuffer's
            SetBorder(form, settings.Mode);

            Graphics.PreferredBackBufferWidth  = backBufferWidth;
            Graphics.PreferredBackBufferHeight = backBufferHeight;
            Graphics.SynchronizeWithVerticalRetrace = settings.VSync;

            if (!monoGameFullscreen && Graphics.IsFullScreen)
            {
                Graphics.ToggleFullScreen(); // Exiting fullscreen — always safe
                SetBorder(form, settings.Mode);
            }
            else if (monoGameFullscreen && !Graphics.IsFullScreen)
            {
                // with no hardware mode switch DXGI is not asked for exclusive fullscreen, so this fallback is only a guard
                if (!TryEnterFullScreen(maxAttempts: 2, retryDelayMs: 500))
                {
                    settings.Mode = WindowMode.Borderless;
                    monoGameFullscreen = false;
                    presentStretched = !settings.EnableUIScale && (windowWidth != settings.Width || windowHeight != settings.Height);
                    (backBufferWidth, backBufferHeight) = presentStretched ? (settings.Width, settings.Height) : (windowWidth, windowHeight);
                }
            }

            // each reset sizes the window to the backbuffer: a shown stretched window covering the display is maximized, which keeps
            // its size as MonoGame's fullscreen does, a smaller one keeps its size by a minimum size, which WinForms keeps
            // within the work area, and a hidden one is sized again afterwards
            bool coversDisplay = presentStretched && settings.Mode != WindowMode.Windowed && (windowWidth, windowHeight) == (screen.Width, screen.Height);
            bool maximized = coversDisplay && form.Visible;
            bool pinned = presentStretched && !coversDisplay;
            if (!monoGameFullscreen)
            {
                // MonoGame resizes the backbuffer to a resized window unless the window is the preferred size already
                if (presentStretched)
                    (Graphics.PreferredBackBufferWidth, Graphics.PreferredBackBufferHeight) = (windowWidth, windowHeight);
                if (maximized)
                {
                    if (!windowOverDisplay && form.WindowState != FormWindowState.Maximized)
                        form.Location = Screen.PrimaryScreen.Bounds.Location;
                    form.WindowState = FormWindowState.Maximized;
                }
                else
                {
                    form.WindowState = FormWindowState.Normal;
                    if (Restoring && presentStretched)
                        form.ClientSize = new Size(windowWidth, windowHeight);
                    else
                        SizeAndCenter(form, windowWidth, windowHeight);
                }
                if (!presentStretched)
                    (backBufferWidth, backBufferHeight) = (form.ClientSize.Width, form.ClientSize.Height);
            }

            Size stretchedClient = form.ClientSize;
            if (pinned)
                form.MinimumSize = settings.Mode == WindowMode.Windowed ? form.ClientSize + WindowFrame : form.ClientSize;
            bool deviceChanged;
            try
            {
                deviceChanged = ApplySettings(ref settings, screenWidth, screenHeight, settings.Mode == WindowMode.Fullscreen || shrunk,
                                              backBufferWidth, backBufferHeight);
            }
            finally
            {
                form.MinimumSize = Size.Empty;
                if (maximized)
                {
                    (Graphics.PreferredBackBufferWidth, Graphics.PreferredBackBufferHeight) = (windowWidth, windowHeight);
                    ReadBoundsAgain.Invoke(form, null);
                }
                else if (presentStretched)
                {
                    (Graphics.PreferredBackBufferWidth, Graphics.PreferredBackBufferHeight) = (windowWidth, windowHeight);
                    // WinForms leaves a pinned window's ClientSize at the size MonoGame asked for, not the size the window kept
                    if (pinned)
                        form.ClientSize = stretchedClient;
                    else if (Restoring && !windowOverDisplay)
                        form.ClientSize = new Size(windowWidth, windowHeight);
                    else
                        SizeAndCenter(form, windowWidth, windowHeight);
                }
            }
            PresentStretched = presentStretched;
            ShrunkOnto = shrunk ? (windowWidth, windowHeight) : null;
            OwnFullscreenWindow = windowOverDisplay ? form.Handle : IntPtr.Zero;
            if (presentStretched)
            {
                (Graphics.PreferredBackBufferWidth, Graphics.PreferredBackBufferHeight) = (form.ClientSize.Width, form.ClientSize.Height);
                ScreenStretch = FitScreen(form.ClientSize.Width, form.ClientSize.Height, ScreenWidth, ScreenHeight).Width / (float)ScreenWidth;
            }

            PresentationParameters pp = GraphicsDevice.PresentationParameters;
            Log.Write(ConsoleColor.Cyan, $"ApplyGraphics: backbuffer={pp.BackBufferWidth}x{pp.BackBufferHeight} form={form.ClientSize.Width}x{form.ClientSize.Height} screen={ScreenWidth}x{ScreenHeight}");

            LastAppliedSettings = settings.GetClone();
            ToolTip.Clear();
            if (!Restoring)
                Fonts.UseScale(UIScale.ForScreens);
            AppliedBackBufferWidth = pp.BackBufferWidth;
            AppliedBackBufferHeight = pp.BackBufferHeight;
            return deviceChanged;
        }

        static void SizeAndCenter(Form form, int width, int height)
        {
            form.ClientSize = new Size(width, height);

            // set form to the center of the primary screen
            var bounds = Screen.PrimaryScreen.Bounds;
            Size size = bounds.Size;
            var pt = new System.Drawing.Point(
                size.Width / 2 - width / 2,
                size.Height / 2 - height / 2);

            // but also make sure that we stay inside the screen, otherwise XNA mouse cursor
            // position reporting goes crazy
            if (pt.X < bounds.Left) pt.X = bounds.Left;
            if (pt.Y < bounds.Top) pt.Y = bounds.Top;
            form.Location = pt;
        }

        static void SetBorder(Form form, WindowMode mode)
        {
            form.FormBorderStyle = mode == WindowMode.Windowed ? FormBorderStyle.Fixed3D : FormBorderStyle.None;
        }

        // if the backbuffer comes back from a deactivation at another size than ApplyGraphics left, the last settings are applied again
        protected override void OnActivated(object sender, EventArgs args)
        {
            base.OnActivated(sender, args);

            if (Restoring || Applying) return;
            if (LastAppliedSettings == null || Graphics == null || GraphicsDevice == null)
                return;
            if (LastAppliedSettings.Mode != WindowMode.Fullscreen && !PresentStretched)
                return;

            PresentationParameters p = GraphicsDevice.PresentationParameters;
            if (p.BackBufferWidth == AppliedBackBufferWidth
                && p.BackBufferHeight == AppliedBackBufferHeight)
                return;

            Log.Warning($"Alt-tab restore: backbuffer drifted to {p.BackBufferWidth}x{p.BackBufferHeight}, restoring to {AppliedBackBufferWidth}x{AppliedBackBufferHeight}");
            Restoring = true;
            try { ApplyGraphics(LastAppliedSettings); }
            finally { Restoring = false; }
        }

        // DXGI_ERROR_NOT_CURRENTLY_AVAILABLE — SetFullscreenState rejected the
        // transition. Catching by HRESULT avoids a dependency on SharpDX's
        // exception type here in GameBase; any wrapper that surfaces this code
        // gets handled the same way.
        const int DXGI_ERROR_NOT_CURRENTLY_AVAILABLE = unchecked((int)0x887A0022);

        // enters fullscreen, retrying if DXGI rejects it, and false after the last attempt with IsFullScreen reset
        bool TryEnterFullScreen(int maxAttempts, int retryDelayMs)
        {
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    Graphics.IsFullScreen = true;
                    Graphics.ApplyChanges();
                    return true;
                }
                catch (Exception ex) when (ex.HResult == DXGI_ERROR_NOT_CURRENTLY_AVAILABLE)
                {
                    // Reset the flag so a stale "true" doesn't leak into the
                    // Borderless fallback path or the next retry.
                    Graphics.IsFullScreen = false;
                    if (attempt < maxAttempts)
                    {
                        Log.Warning($"DXGI rejected fullscreen (attempt {attempt}/{maxAttempts}); retrying in {retryDelayMs}ms: {ex.Message}");
                        Thread.Sleep(retryDelayMs);
                    }
                    else
                    {
                        Log.Warning($"DXGI rejected fullscreen after {maxAttempts} attempts; falling back to Borderless: {ex.Message}");
                    }
                }
            }
            return false;
        }

        public void InitializeAudio()
        {
            GameAudio.Initialize(null, "Audio/AudioConfig.yaml");
        }

        protected void UpdateGame(GameTime gameTime)
        {
            if (Log.IsTerminating) // game is crashing, don't update anymore
            {
                Thread.Sleep(15);
                return;
            }

            try
            {
                ++FrameId;
                TotalElapsed = (float)gameTime.TotalGameTime.TotalSeconds;
                float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
                Elapsed = new UpdateTimes(deltaTime, TotalElapsed);

                if (IsDeviceGood) // only Update if device is OK
                {
                    // 1. Handle Input and 2. Update for each game screen
                    ScreenManager.Update(Elapsed);
                }

                base.Update(gameTime); // MonoGame Update
            }
            catch (Exception ex)
            {
                Log.ErrorDialog(ex, "UpdateGame() failed", Program.SCREEN_UPDATE_FAILURE);
            }
        }

        protected override void Dispose(bool disposing)
        {
            GameAudio.Destroy();
            if (ScreenManager != null)
                ResourceManager.UnloadAllData(ScreenManager);
            Mem.Dispose(ref ScreenManager);

            base.Dispose(disposing); // disposes Graphics
        }
    }
}