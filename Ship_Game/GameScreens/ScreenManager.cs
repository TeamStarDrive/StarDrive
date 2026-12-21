using Ship_Game.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.GameScreens;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.UI;
using Ship_Game.Utils;
using SynapseGaming.LightingSystem.Core;
using SynapseGaming.LightingSystem.Lights;
using SynapseGaming.LightingSystem.Rendering;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Matrix = SDGraphics.Matrix;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;
using GraphicsDeviceManager = Microsoft.Xna.Framework.GraphicsDeviceManager;
using SDGraphics.Sprites;
#pragma warning disable CA2213

namespace Ship_Game
{
    public sealed class ScreenManager : IDisposable
    {
        readonly Array<GameScreen> GameScreens = new();
        /// <summary>Reloads the open screens laid out at another UI Scale, after the setting changed</summary>
        public void ReloadScreensLaidOutAtAnotherScale(GameScreen except = null)
        {
            foreach (GameScreen screen in GameScreens.ToArr())
            {
                if (screen == except || !screen.LaidOutAtAnotherScale) continue;
                try
                {
                    screen.ReloadContent();
                }
                catch (Exception e)
                {
                    Log.Error(e, $"{screen.GetType().Name} failed to load again at UI Scale {UI.UIScale.ForScreens}");
                }
            }
        }
        readonly IGraphicsDeviceService GraphicsDeviceService;
        readonly SceneState GameSceneState;
        readonly SceneInterface SceneInter;
        readonly GameBase GameInstance;

        public LightRigIdentity LightRigIdentity = LightRigIdentity.Unknown;

        public LightingSystemManager LightSysManager;
        public SceneEnvironment Environment;
        public InputState input;
        public AudioHandle Music = new();
        public string CurrentMusic { get; private set; }

        public GraphicsDeviceManager Graphics;
        public GraphicsDevice GraphicsDevice;
        public SpriteBatch SpriteBatch;
        public SpriteRenderer SpriteRenderer;

        // Thread safe screen queue
        readonly SafeQueue<GameScreen> PendingScreens = new();

        public Rectangle TitleSafeArea { get; private set; }
        public int NumScreens => GameScreens.Count + PendingScreens.Count;
        public GameScreen Current => GameScreens[GameScreens.Count-1];
        GameScreen LastTopScreen;
        public IReadOnlyList<GameScreen> Screens => GameScreens;

        public Vector2 ScreenCenter => GameBase.ScreenCenter;

        public static ScreenManager Instance { get; private set; }
        public static GameScreen CurrentScreen => Instance.Current;

        public ScreenManager(GameBase game, GraphicsDeviceManager graphics)
        {
            Instance = this;
            GameInstance = game;
            Graphics = graphics;
            GraphicsDevice = graphics.GraphicsDevice;
            GraphicsDeviceService = (IGraphicsDeviceService)game.Services.GetService(typeof(IGraphicsDeviceService))
                                  ?? throw new InvalidOperationException("No graphics device service.");

            GraphicsDevice.DeviceReset += GraphicsDeviceService_DeviceReset;
            GraphicsDevice.DeviceResetting += GraphicsDevice_DeviceResetting;
            GraphicsDevice.DeviceLost += GraphicsDevice_DeviceLost;
            GraphicsDevice.Disposing += GraphicsDevice_Disposing;

            input = new();
            LightSysManager = new(game.Services);
            GameSceneState = new();
            SceneInter = new(graphics);
            SceneInter.CreateDefaultManagers(useDeferredRendering:false, usePostProcessing:true);
            SceneInter.AddManager(new GameLightManager(graphics));
        }

        // Phase 3.8.B: forwards a ShadowMapComponent (constructed and owned
        // by the active screen, e.g. UniverseScreen) to SceneInterface so
        // RenderScene's depth pre-pass has a target. Pass null on screen
        // unload to detach before disposing the component. SceneInter is
        // private; the screen can't reach it directly, so the screen calls
        // here when it loads/unloads its own renderer state.
        public void AttachShadowMap(Ship_Game.Graphics.ShadowMapComponent component)
        {
            SceneInter.ShadowMap = component;
        }

        void GraphicsDeviceService_DeviceReset(object sender, EventArgs e)
        {
            Log.Write(ConsoleColor.Green, "GraphicsDevice Reset");
        }

        void GraphicsDevice_DeviceResetting(object sender, EventArgs e)
        {
            Log.Write(ConsoleColor.Green, "GraphicsDevice Resetting");
        }

        void GraphicsDevice_DeviceLost(object sender, EventArgs e)
        {
            string reason = TryGetDeviceRemovedReason(GraphicsDevice);
            Log.Write(ConsoleColor.Green, reason != null
                ? $"GraphicsDevice Lost [DeviceRemovedReason: {reason}]"
                : "GraphicsDevice Lost");
        }

        // DXGI device-removed diagnostic. Reflectively pulls the MonoGame WindowsDX
        // backend's internal SharpDX D3D11 device and queries DeviceRemovedReason,
        // which is the call MS explicitly directs us to in the
        // "GPU device instance has been suspended" message. Returns null if any
        // step fails so callers can fall back to the original message.
        static string TryGetDeviceRemovedReason(GraphicsDevice gd)
        {
            try
            {
                var fld = typeof(GraphicsDevice).GetField("_d3dDevice",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                object d3dDevice = fld?.GetValue(gd);
                if (d3dDevice == null) return null;
                object result = d3dDevice.GetType().GetProperty("DeviceRemovedReason")?.GetValue(d3dDevice);
                if (result == null) return null;
                object codeObj = result.GetType().GetProperty("Code")?.GetValue(result);
                if (codeObj is not int code) return result.ToString();
                return $"{DecodeDxgiHResult(code)} (0x{code:X8})";
            }
            catch (Exception ex)
            {
                return $"(query failed: {ex.GetType().Name})";
            }
        }

        static string DecodeDxgiHResult(int hr) => (uint)hr switch
        {
            0x00000000 => "S_OK",
            0x887A0001 => "DXGI_ERROR_INVALID_CALL",
            0x887A0002 => "DXGI_ERROR_NOT_FOUND",
            0x887A0005 => "DXGI_ERROR_DEVICE_REMOVED",
            0x887A0006 => "DXGI_ERROR_DEVICE_HUNG",
            0x887A0007 => "DXGI_ERROR_DEVICE_RESET",
            0x887A000A => "DXGI_ERROR_WAS_STILL_DRAWING",
            0x887A0020 => "DXGI_ERROR_DRIVER_INTERNAL_ERROR",
            0x887A0026 => "DXGI_ERROR_ACCESS_LOST",
            0x887A0027 => "DXGI_ERROR_ACCESS_DENIED",
            0x80070057 => "E_INVALIDARG",
            0x8007000E => "E_OUTOFMEMORY",
            _ => "UNKNOWN_HRESULT"
        };

        static bool IsDxgiDeviceRemovedHResult(int hr)
        {
            uint u = (uint)hr;
            return u == 0x887A0005 || u == 0x887A0006 || u == 0x887A0007
                || u == 0x887A0020 || u == 0x887A0026 || u == 0x887A0027;
        }

        void GraphicsDevice_Disposing(object sender, EventArgs e)
        {
            Log.Write(ConsoleColor.Green, "GraphicsDevice Disposing");
        }

        class GameLightManager : LightManager
        {
            public GameLightManager(IGraphicsDeviceService device) : base(device) {}

            // TODO: maybe improve it here?
        }

        public void UpdatePreferences(LightingSystemPreferences preferences)
        {
            lock (SceneInter)
                SceneInter.ApplyPreferences(preferences);
        }

        public void UpdateViewports()
        {
            for (int i = 0; i < GameScreens.Count; ++i)
                GameScreens[i].UpdateViewport();
        }

        // @warning This is not thread safe!
        // @warning Using this WILL cause screens to be Drawn before they are UPDATED!
        // @warning THIS SHOULD NOT BE USED IN MOST CASES
        public void AddScreenAndLoadContent(GameScreen screen)
        {
            if (screen == null)
            {
                Log.Error("GameScreen parameter cannot be null");
                return;
            }

            if (GameBase.MainThreadId != Thread.CurrentThread.ManagedThreadId)
            {
                Log.Error("GameScreens can only be added on the main thread! Use AddScreen!");
                AddScreen(screen);
                return;
            }
            
            // @todo What is this hack doing here? It appears to prohibit new popups while DiplomacyScreen is visible
            if (screen is not Codex.CodexScreen)
            {
                foreach (GameScreen gs in GameScreens)
                    if (gs is DiplomacyScreen)
                        return;
            }

            GameScreens.Add(screen);

            // @note LoadContent is allowed to remove current screen as well
            screen.InvokeLoadContent();
        }

        // @note This is thread safe. Screen is added during next update of ScreenManager
        public void AddScreen(GameScreen screen)
        {
            PendingScreens.PushToFront(screen);
        }

        void AddPendingScreens()
        {
            while (PendingScreens.TryDequeue(out GameScreen screen))
                AddScreenAndLoadContent(screen);
        }

        // exits all other screens and goes to specified screen
        public void GoToScreen(GameScreen screen, bool clear3DObjects)
        {
            ExitAll(clear3DObjects);
            AddScreenAndLoadContent(screen);
        }

        public void AddScreenNoLoad(GameScreen screen)
        {
            GameScreens.Add(screen);
        }

        public bool IsShowing<T>() where T : GameScreen
        {
            return FindScreen<T>() != null;
        }

        public T FindScreen<T>() where T : GameScreen
        {
            foreach (GameScreen gs in GameScreens)
                if (gs is T gt) return gt;
            return null;
        }

        public bool IsMainThread => Thread.CurrentThread.ManagedThreadId == GameBase.MainThreadId;

        void ErrorMustBeOnMainThread(string functionName)
        {
            Log.Error($"{functionName}() must only be called on main draw thread!");
        }

        ////////////////////////////////////////////////////////////////////////////////////
        
        readonly ChangePendingListSafe<ISceneObject> PendingObjects = new ChangePendingListSafe<ISceneObject>();
        readonly ChangePendingListSafe<(ILight,bool)> PendingLights = new ChangePendingListSafe<(ILight,bool)>();
        public int ActiveDynamicLights;

        void SubmitPendingObjects(ISubmit<ISceneObject> manager, ChangePendingListSafe<ISceneObject> pendingList)
        {
            Array<PendingItem<ISceneObject>> pending = pendingList.MovePendingItems();
            for (int i = 0; i < pending.Count; ++i)
            {
                PendingItem<ISceneObject> p = pending[i];
                if (p.Add)
                    manager.Submit(p.Item);
                else
                    manager.Remove(p.Item);
            }
        }
        void SubmitPendingLights(ISubmit<ILight> manager, ChangePendingListSafe<(ILight,bool)> pendingList)
        {
            Array<PendingItem<(ILight,bool)>> pending = pendingList.MovePendingItems();
            for (int i = 0; i < pending.Count; ++i)
            {
                PendingItem<(ILight,bool)> p = pending[i];
                bool dynamic = p.Item.Item2;
                if (p.Add)
                {
                    if (dynamic)
                    {
                        if (ActiveDynamicLights >= GlobalStats.MaxDynamicLightSources)
                            continue; // don't add more
                        ++ActiveDynamicLights;
                    }
                    manager.Submit(p.Item.Item1);
                }
                else
                {
                    if (manager.Remove(p.Item.Item1))
                    {
                        if (dynamic)
                            --ActiveDynamicLights;
                    }
                }
            }
        }

        public void AddObject(ISceneObject so)
        {
            if (so != null)
                PendingObjects.Add(so);
        }
        
        public void RemoveObject(ISceneObject so)
        {
            if (so != null)
                PendingObjects.Remove(so);
        }
        
        public void AddLight(ILight light, bool dynamic)
        {
            if (light != null)
                PendingLights.Add((light,dynamic));
        }
        public void RemoveLight(ILight light, bool dynamic)
        {
            if (light != null)
            {
                PendingLights.Remove((light,dynamic));
            }
        }

        public void RemoveAllLights(LightRigIdentity identity = LightRigIdentity.Unknown)
            => AssignLightRig(identity);

        public void AssignLightRig(LightRigIdentity identity)
        {
            lock (SceneInter)
            {
                LightRigIdentity = identity;
                SceneInter.LightManager.Clear();
                PendingLights.Clear();
                ActiveDynamicLights = 0;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////////

        public void ClearScene()
        {
            lock (SceneInter)
            {
                PendingObjects.Clear();
                SceneInter.ObjectManager.Clear();
                RemoveAllLights();
            }
        }

        // This must be called when Graphics Device is reset!
        public void UnloadSceneObjects()
        {
            lock (SceneInter)
            {
                SceneInter.Unload();
                LightSysManager.Dispose(); // must be called on Graphics Device reset!
                ActiveDynamicLights = 0;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////////

        public void UpdateSceneObjects(float deltaTime)
        {
            if (!IsMainThread)
                ErrorMustBeOnMainThread(nameof(UpdateSceneObjects));
            lock (SceneInter)
            {
                SceneInter.Update(deltaTime);
            }
        }

        public void RenderSceneObjects()
        {
            if (!IsMainThread)
                ErrorMustBeOnMainThread(nameof(RenderSceneObjects));
            lock (SceneInter)
            {
                SceneInter.RenderManager.Render();
            }
        }

        public void BeginFrameRendering(DrawTimes elapsed, ref Matrix view, ref Matrix projection)
        {
            if (!IsMainThread)
                ErrorMustBeOnMainThread(nameof(BeginFrameRendering));

            XnaMatrix xnaView = view;
            XnaMatrix xnaProj = projection;

            lock (SceneInter)
            {
                SubmitPendingObjects(SceneInter.ObjectManager, PendingObjects);
                SubmitPendingLights(SceneInter.LightManager, PendingLights);

                GameSceneState.BeginFrameRendering(ref xnaView, ref xnaProj, elapsed.RealTime.Seconds, Environment, true);
                SceneInter.BeginFrameRendering(GameSceneState);
            }
        }

        public void EndFrameRendering()
        {
            if (!IsMainThread)
                ErrorMustBeOnMainThread(nameof(EndFrameRendering));

            lock (SceneInter)
            {
                SceneInter.EndFrameRendering();
                GameSceneState.EndFrameRendering();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// The Draw loop works on visible real time between frames,
        /// since the delta time varies greatly between threads
        /// </summary>
        readonly DrawTimes DrawLoopTime = new();

        public void Draw()
        {
            DrawLoopTime.UpdateBeforeRendering(GameBase.Base.TotalElapsed);

            SpriteBatch batch = SpriteBatch;
            if (batch == null)
                return; // ScreenManager was disposed

            // the engine is still reloading graphics resources; wait a bit...
            if (ResourceManager.WhitePixel == null || ResourceManager.WhitePixel.IsDisposed)
                return;

            SpriteRenderer.RecycleBuffers();

            GameScreen[] screens = GameScreens.ToArray();
            for (int i = 0; i < screens.Length; ++i)
            {
                GameScreen screen = screens[i];
                if (screen.Visible && !screen.IsDisposed && screen.DidRunUpdate)
                {
                    ToolTip.SuppressNewTips = !screen.DidHandleInput;
                    try
                    {
                        using (UIScale.Enter(screen)) // a screen scaled by the UI Scale option draws bigger
                            screen.Draw(batch, DrawLoopTime);
                    }
                    catch (ObjectDisposedException e)
                    {
                        // When user device goes to sleep, graphics resources are lost
                        // So all screens need to be reloaded
                        Log.Error(e, "Draw Screen failed: Object Disposed, attempting to reload all screens");
                        return; // we can't continue this loop anyways
                    }
                    catch (Exception e)
                    {
                        string extra = IsDxgiDeviceRemovedHResult(e.HResult)
                            ? $" [DeviceRemovedReason: {TryGetDeviceRemovedReason(GraphicsDevice) ?? "(unavailable)"}]"
                            : "";
                        Log.Error(e, $"Draw Screen failed: {screen.GetType().GetTypeName()}{extra}");
                        // a screen that failed while drawing into its own render target would leave it bound
                        try { GameBase.DrawToScreen(GraphicsDevice); }
                        catch (Exception unbind) { Log.Error(unbind, "Draw Screen failed: could not unbind its render target"); }
                        if (!batch.SafeEnd())
                        {
                            Log.Error("Draw Screen fatal error: batch end failed");
                            screen.Dispose();
                            GameScreens.Remove(screen);
                        }
                    }
                    finally
                    {
                        ToolTip.SuppressNewTips = false;
                    }
                }
            }

            ToolTip.Draw(batch, DrawLoopTime);

            // draw software cursor / or update OS cursor
            // don't use software cursor in loading screens
            bool software = GlobalStats.UseSoftwareCursor && !IsShowing<GameLoadingScreen>();
            GameCursors.Draw(GameInstance, batch, input.CursorPosition, software);
        }

        public void ExitAll(bool clear3DObjects)
        {
            var screens = GameScreens.ToArray(); /*grab an atomic copy*/

            // exit screens in reverse
            for (int i = screens.Length - 1; i >= 0; --i)
            {
                GameScreen screen = screens[i];
                if (!screen.IsExiting) // exit only if we're not already exiting
                    screen.ExitScreen();
            }

            // forcefully remove any screens that didn't get removed during ExitScreen,
            // since some screens have transition effects
            foreach (GameScreen screen in GameScreens.ToArray())
                RemoveScreen(screen);

            if (clear3DObjects)
            {
                ClearScene();
            }
        }

        public void FadeBackBufferToBlack(int alpha)
        {
            SpriteBatch.SafeBegin();
            SpriteBatch.Draw(ResourceManager.Blank, new SDGraphics.RectF(0, 0, UIScale.ScreenSize.X, UIScale.ScreenSize.Y), new Color((byte)0, (byte)0, (byte)0, (byte)alpha));
            SpriteBatch.SafeEnd();
        }

        public void UpdateGraphicsDevice()
        {
            GraphicsDevice = Graphics.GraphicsDevice;
            if (SpriteBatch == null || SpriteBatch.GraphicsDevice != GraphicsDevice)
            {
                SpriteBatch?.Dispose();
                SpriteBatch = new(GraphicsDevice);
            }
            if (SpriteRenderer == null || SpriteRenderer.Device != GraphicsDevice)
            {
                SpriteRenderer?.Dispose();
                SpriteRenderer = new(GraphicsDevice);
            }
        }

        /// <summary>
        /// Clears the screen before rendering new content
        /// </summary>
        public void ClearScreen(Color color)
        {
            GraphicsDevice.Clear(color);
        }

        public void LoadContent(bool deviceWasReset)
        {
            Log.Write("ScreenManager.LoadContent");
            UpdateGraphicsDevice();

            // Construct from code rather than loading example/scene_environment.xnb — the
            // baked XNB embeds SynapseGaming.LightingSystem.Processors.SceneEnvironmentReader_Pro
            // which doesn't exist post-SunBurn-purge. SceneEnvironment is now a plain data
            // carrier (ambient + fog); defaults are fine for the menu/ship-design path. If
            // per-scene environments come back in Phase 3, populate the properties here.
            Environment = new SceneEnvironment();

            if (deviceWasReset) // recover
            {
                foreach (GameScreen screen in GameScreens)
                {
                    screen.ReloadContent();
                }
            }
            else // first time init
            {
                foreach (GameScreen screen in GameScreens)
                {
                    screen.InvokeLoadContent();
                }
            }

            Viewport viewport = GameBase.Viewport;
            TitleSafeArea = new Rectangle(
                (int)(viewport.X + viewport.Width  * 0.05f),
                (int)(viewport.Y + viewport.Height * 0.05f),
                (int)(viewport.Width  * 0.9f),
                (int)(viewport.Height * 0.9f));
        }

        // @warning This unloads ALL game content
        // and is designed to be called only from ResourceManager!
        public void UnsafeUnloadAllGameContent()
        {
            Log.Info("ScreenManager.UnloadAllGameContent");

            // @warning We only unload the content. And then reload later.
            foreach (GameScreen screen in GameScreens)
            {
                screen.UnloadContent();
            }

            UnloadSceneObjects();
            GameInstance.Content.Unload();
        }

        public void RemoveScreen(GameScreen screen)
        {
            screen.DidHandleInput = false;
            if (GraphicsDeviceService?.GraphicsDevice != null)
            {
                screen.UnloadContent();
                screen.Dispose();
            }

            GameScreens.Remove(screen);
            screen.OnScreenRemoved();
        }

        float HotloadTimer;
        const float HotloadInterval = 1.0f;

        class Hotloadable
        {
            public string File;
            public DateTime LastModified;
            public Action<FileInfo> OnModified;
            public GameScreen Screen;
        }
        // every access takes this lock; worker threads register targets too
        readonly Map<string, Hotloadable> HotLoadTargets = new();

        public void ResetHotLoadTargets()
        {
            lock (HotLoadTargets)
                HotLoadTargets.Clear();
        }

        // HotLoading allows for modifying game content while the game is running
        // Different content managers are triggered through `OnModified`
        // which will reload appropriate subsystems
        // @param relativePath File to check
        // @param onModified Event to trigger if File was changed
        public FileInfo AddHotLoadTarget(GameScreen screen, string relativePath, Action<FileInfo> onModified)
        {
            FileInfo file = ResourceManager.GetModOrVanillaFile(relativePath);
            if (file == null)
                throw new FileNotFoundException($"No such file: {relativePath}");

            AddHotLoadTarget(screen, file, onModified);
            return file;
        }

        // HotLoading allows for modifying game content while the game is running
        // Different content managers are triggered through `OnModified`
        // which will reload appropriate subsystems
        // @param file File to check
        // @param onModified Event to trigger if File was changed
        public void AddHotLoadTarget(GameScreen screen, FileInfo file, Action<FileInfo> onModified)
        {
            string key = file.Name;
            var target = new Hotloadable {
                File = file.FullName,
                LastModified = file.LastWriteTimeUtc,
                OnModified = onModified
            };
            lock (HotLoadTargets)
                HotLoadTargets[key] = target;
            if (screen != null)
            {
                screen.OnExit += () =>
                {
                    RemoveHotLoadTarget(key);
                };
            }
        }

        // Adds a GameScreen as a HotLoad target
        // @note HotLoad is removed when screen exits
        // @note GameScreen.ReloadContent() is called when file is modified
        public FileInfo AddHotLoadTarget(GameScreen screen, string relativePath)
        {
            FileInfo file = ResourceManager.GetModOrVanillaFile(relativePath);
            if (file == null)
                throw new FileNotFoundException($"No such file: {relativePath}");

            var target = new Hotloadable {
                File = file.FullName,
                LastModified = file.LastWriteTimeUtc,
                Screen = screen
            };
            lock (HotLoadTargets)
                HotLoadTargets[relativePath] = target;
            screen.OnExit += () =>
            {
                RemoveHotLoadTarget(relativePath);
            };
            return file;
        }

        /// <summary>
        /// Adds a generic HotLoad target.
        /// This is the newest and most streamlined overload, where loading is
        /// always done via `onModified` callback.
        /// 
        /// HotLoading allows for modifying game content while the game is running.
        /// Different content managers are triggered through `OnModified`
        /// which will reload appropriate subsystems.
        /// 
        /// </summary>
        /// <param name="relativePath">File to check</param>
        /// <param name="onModified">Event to trigger if File was changed</param>
        public void LoadAndEnableHotLoad(string relativePath, Action<FileInfo> onModified)
        {
            FileInfo file = ResourceManager.GetModOrVanillaFile(relativePath);
            if (file == null)
                throw new FileNotFoundException($"No such file: {relativePath}");

            AddHotLoadTarget(null, file, onModified);
            onModified(file); // Load It!
        }

        // Remove an entry from registered hot load targets
        public void RemoveHotLoadTarget(string key)
        {
            lock (HotLoadTargets)
                HotLoadTargets.Remove(key);
        }

        // Remove every hot load target that still calls `onModified`, leaving targets re-registered by others
        public void RemoveHotLoadTargets(Action<FileInfo> onModified)
        {
            lock (HotLoadTargets)
            {
                foreach (string key in HotLoadTargets.Keys.ToArr())
                {
                    if (HotLoadTargets[key].OnModified == onModified)
                        HotLoadTargets.Remove(key);
                }
            }
        }

        bool TryGetHotLoadTarget(string key, out Hotloadable hot)
        {
            lock (HotLoadTargets)
                return HotLoadTargets.TryGetValue(key, out hot);
        }

        void PerformHotLoadTasks(UpdateTimes elapsed)
        {
            HotloadTimer += elapsed.RealTime.Seconds;
            if (HotloadTimer < HotloadInterval) return;

            HotloadTimer = 0f;

            // OnModified/ReloadContent is allowed to modify HotLoadTargets
            // so to avoid collection modification issues, we iterate by KEY
            string[] keys;
            lock (HotLoadTargets)
                keys = HotLoadTargets.Keys.ToArr();
            foreach (string targetKey in keys)
            {
                if (TryGetHotLoadTarget(targetKey, out Hotloadable hot))
                {
                    DateTime lastWrite;
                    string name;
                    FileInfo info;
                    try
                    {
                        info = new FileInfo(hot.File);
                        lastWrite = info.LastWriteTimeUtc;
                        name = info.Name;
                    }
                    catch (Exception ex) // IOException, UnauthorizedAccessException, SecurityException, etc.
                    {
                        Log.WarningVerbose($"HotLoad stat failed for {hot.File}: {ex.Message}");
                        continue; // retry on next hot-load interval
                    }

                    if (lastWrite != hot.LastModified)
                    {
                        Log.Write(ConsoleColor.Magenta, $"HotLoading content: {name}...");
                        hot.LastModified = lastWrite; // update
                        hot.OnModified?.Invoke(info);
                        hot.Screen?.ReloadContent();
                        return;
                    }
                }
            }
        }

        public void StartMusic(string musicName)
        {
            if (CurrentMusic != musicName || Music.IsStopped)
            {
                GameAudio.ConfigureAudioSettings(GlobalStats.MusicVolume, GlobalStats.EffectsVolume);
                StopMusic();
                CurrentMusic = musicName;
                Music = GameAudio.PlayMusic(musicName);
            }
        }

        public void StopMusic()
        {           
            GameAudio.StopGenericMusic(fadeout: true);
            CurrentMusic = null;
        }
        void OpenCodex(string uid)
        {
            GameAudio.TacticalPause();
            var codex = new Codex.CodexScreen(Current);
            if (uid != null)
                codex.OpenAt(uid);
            AddScreen(codex);
        }

        public void Update(UpdateTimes elapsed)
        {
            PerformHotLoadTasks(elapsed);
            input.Update(elapsed); // analyze input state for this frame
            if (input.IsCtrlKeyDown && input.IsShiftKeyDown && input.KeyPressed(SDGraphics.Input.Keys.F12))
                UIScale.ToggleDebug();
            AddPendingScreens();

            GameScreen topScreen = GameScreens.NotEmpty ? Current : null;
            if (LastTopScreen != topScreen)
            {
                LastTopScreen = topScreen;
                ToolTip.Clear();
            }

            bool otherScreenHasFocus = !StarDriveGame.Instance?.IsActive ?? false;
            bool coveredByOtherScreen = false;
            bool inputCaptured = false;

            if (!otherScreenHasFocus && input.CodexHelp && GameScreens.NotEmpty
                && Current is not Codex.CodexScreen && !Current.IsExiting)
            {
                string codexUid = ToolTip.GetActiveCodexUid();
                if (codexUid != null || Current.HelpKeyOpensCodex)
                    OpenCodex(codexUid);
            }
            
            Array<GameScreen> frontToBack = new(); // valid screens ordered from topmost to back
            Array<GameScreen> backToFront = new();

            // since GameScreens are allowed to be removed randomly during their HandleInput,
            // we always create a copy of current screens, and double check if the screen still exists
            GameScreen[] activeScreens = GameScreens.ToArr();
            for (int i = activeScreens.Length - 1; i >= 0; --i)
            {
                GameScreen screen = activeScreens[i];
                if (!GameScreens.ContainsRef(screen))
                    continue; // this screen was removed while we were processing HandleInput events

                // 1. Handle Input
                screen.DidHandleInput = !otherScreenHasFocus && !screen.IsExiting && !inputCaptured;
                if (screen.DidHandleInput)
                {
                    using (UIScale.Enter(screen)) // and sees the mouse in its own layout
                        inputCaptured = screen.HandleInput(input);
                    if (screen.IsDisposed)
                        continue; // HandleInput is allowed to Dispose this screen
                }

                // 2. Add the screen to Update list
                if (screen.PreUpdate(elapsed, otherScreenHasFocus, coveredByOtherScreen))
                {
                    frontToBack.Add(screen);
                    backToFront.Insert(0, screen);
                }

                // update visibility flags
                if (screen.ScreenState is ScreenState.TransitionOn or ScreenState.Active)
                {
                    otherScreenHasFocus = true;

                    if (!screen.IsPopup)
                        coveredByOtherScreen = true;
                }
            }

            // 4. trigger inactive in front-to-back order
            foreach (GameScreen screen in frontToBack)
            {
                if (!screen.Visible && screen.IsScreenActive)
                    screen.OnBecomeInActive();
            }
            
            // 5. trigger active in back-to-front order
            foreach (GameScreen screen in backToFront)
            {
                if (screen.Visible && !screen.IsScreenActive)
                    screen.OnBecomeActive();
            }
            
            // 6. update the screens in back-to-front order
            GameScreen topMost = frontToBack.Find(s => s.Visible);
            foreach (GameScreen screen in backToFront)
            {
                if (screen.Visible)
                {
                    using (UIScale.Enter(screen))
                        screen.Update(elapsed, isTopMost: screen == topMost);
                }
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~ScreenManager() { Dispose(false); }

        void Dispose(bool disposing)
        {
            Mem.Dispose(ref SpriteBatch);
            Mem.Dispose(ref SpriteRenderer);
            Mem.Dispose(ref LightSysManager);
            PendingScreens.Dispose();
        }
    }
}