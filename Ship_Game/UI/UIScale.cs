using System;
using System.Collections.Generic;
using SDGraphics;
using SDUtils;
using Color = Microsoft.Xna.Framework.Color;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;

namespace Ship_Game.UI
{
    /// <summary>
    /// The UI Scale option (1x, 2x, 3x) and the scale context a screen is handled in.
    ///
    /// A screen is laid out at the screen size divided by its scale (1920x1080 on a 3840x2160 screen at 2x) and
    /// drawn through a matching transform, so its existing layout code is unchanged and everything comes out that
    /// many times bigger. While ScreenManager handles a screen, Current is its scale: sprite batches, scissor rects,
    /// the mouse, fonts and tooltips follow it.
    ///
    /// Text is drawn from fonts baked at 2x and 3x (Font.AtlasFor), so it stays sharp. Textures are stretched from
    /// their 1x pixels. Native-resolution art could be added without layout changes: a `name@2x` image beside each
    /// texture, linked to it in TextureAtlas.CreateLookup and drawn by the SubTexture overloads in SpriteExtensions
    /// when stretched past its own size; cursors would load theirs in GameCursors.LoadCursor.
    /// </summary>
    public static class UIScale
    {
        public const int Max = 3;

        // the smallest layout the game supports
        public const int MinLayoutWidth = 1280, MinLayoutHeight = 720;

        // per thread: LoadGame loads the UniverseScreen on a worker while the main thread draws
        [ThreadStatic] static int CurrentOnThread; // 0 means 1x
        [ThreadStatic] static GameScreen CurrentScreenOnThread;

        /// <summary>The scale of the screen being handled right now on this thread, 1 outside any scaled screen</summary>
        public static int Current
        {
            get => CurrentOnThread == 0 ? 1 : CurrentOnThread;
            private set => CurrentOnThread = value;
        }

        /// <summary>The scale used until the player picks one: 2x from 1440 tall</summary>
        public static int DefaultFor(int screenWidth, int screenHeight) => screenHeight >= 2 * MinLayoutHeight ? 2 : 1;

        /// <summary>The UI Scale option: the player's choice, else the default for this screen</summary>
        public static int Setting
        {
            get
            {
                int chosen = GlobalStats.UIScale;
                return chosen is >= 1 and <= Max ? chosen : DefaultFor(GameBase.ScreenWidth, GameBase.ScreenHeight);
            }
        }

        /// <summary>The largest scale up to `wanted` that leaves at least a MinLayoutWidth x MinLayoutHeight layout</summary>
        public static int Fit(int wanted, int screenWidth, int screenHeight)
        {
            int scale = Math.Max(1, Math.Min(wanted, Max));
            while (scale > 1 && (screenWidth / scale < MinLayoutWidth || screenHeight / scale < MinLayoutHeight))
                --scale;
            return scale;
        }

        /// <summary>The scale screens get: the UI Scale option, at most what fits</summary>
        public static int ForScreens => Fit(Setting, GameBase.ScreenWidth, GameBase.ScreenHeight);

        /// <summary>The size a scaled screen is laid out in</summary>
        public static int LayoutWidth  => GameBase.ScreenWidth  / ForScreens;
        public static int LayoutHeight => GameBase.ScreenHeight / ForScreens;

        /// <summary>The whole screen in the current scale's layout coordinates</summary>
        public static Vector2 ScreenSize => GameBase.ScreenSize / Current;

        /// <summary>The sprite transform for the current scale, or null at 1x</summary>
        public static XnaMatrix? Transform => Current > 1 ? XnaMatrix.CreateScale(Current, Current, 1f) : null;

        /// <summary>A rect in the current scale's layout coordinates, as screen pixels</summary>
        public static Rectangle ToScreen(in Rectangle r)
        {
            int s = Current;
            return s == 1 ? r : new Rectangle(r.X * s, r.Y * s, r.Width * s, r.Height * s);
        }

        /// <summary>A layout coordinate rounded to a whole screen pixel</summary>
        public static float Snap(float layout)
        {
            int s = Current;
            return MathF.Round(layout * s) / s;
        }

        /// <summary>A point in the current scale's layout coordinates, as screen pixels</summary>
        public static Vector2 ToScreen(Vector2 pos) => Current == 1 ? pos : pos * Current;

        /// <summary>The screen being handled right now on this thread, null outside any screen</summary>
        public static GameScreen CurrentScreen
        {
            get => CurrentScreenOnThread;
            private set => CurrentScreenOnThread = value;
        }

        /// <summary>Handles `screen` in its scale until disposed: `using (UIScale.Enter(screen)) screen.Draw(...)`</summary>
        public static Scope Enter(GameScreen screen) => new(screen);

        public readonly struct Scope : IDisposable
        {
            readonly int PreviousScale;
            readonly GameScreen PreviousScreen;
            readonly InputState Input;

            internal Scope(GameScreen screen)
            {
                PreviousScale = Current;
                PreviousScreen = CurrentScreen;
                bool mainThread = System.Threading.Thread.CurrentThread.ManagedThreadId == GameBase.MainThreadId;
                Input = mainThread ? screen?.Input : null;
                Current = screen?.LayoutScale ?? 1;
                CurrentScreen = screen;
                Input?.SetCursorScale(Current);
            }

            public void Dispose()
            {
                Current = PreviousScale;
                CurrentScreen = PreviousScreen;
                Input?.SetCursorScale(PreviousScale);
            }
        }

        ///////////////////////////////////////////////////////////////////////////////////////////
        // Debug overlay: Ctrl+Shift+F12 draws text that is not scaled in magenta and logs it once per screen

        public static readonly Color GapColor = Color.Magenta;
        const int MaxLoggedGapsPerScreen = 20;
        static readonly Map<string, HashSet<string>> LoggedGaps = new();

        /// <summary>TRUE if the debug overlay is on and `font` comes out smaller than the UI Scale wants</summary>
        public static bool IsGap(Graphics.Font font, string text)
        {
            if (!GlobalStats.UIScaleDebug)
                return false;
            int expected = ForScreens;
            if (expected <= 1 || font.PixelScale * Current >= expected - 0.01f)
                return false;

            string where = CurrentScreen?.GetType().Name ?? "<outside screens>";
            lock (LoggedGaps)
            {
                if (!LoggedGaps.TryGetValue(where, out HashSet<string> texts))
                    LoggedGaps.Add(where, texts = new());
                if (texts.Count < MaxLoggedGapsPerScreen && text.NotEmpty() && texts.Add(text))
                {
                    string sample = text.Length > 60 ? text.Substring(0, 60) + "..." : text;
                    Log.Write(ConsoleColor.Magenta, $"UIScale gap: {where} \"{sample.Replace('\n', ' ')}\" font={font.Name}x{font.PixelScale * Current:0.##} wants x{expected}");
                }
            }
            return true;
        }

        /// <summary>A piece of text as drawn, in screen pixels, for screen tests (OnTextDrawn)</summary>
        public readonly record struct TextDraw(string Screen, string Text, string Font, float PixelScale, RectF Rect);

        /// <summary>When set, gets every text draw. Only tests set it.</summary>
        public static Action<TextDraw> OnTextDrawn;

        internal static void ReportText(Graphics.Font font, string text, Vector2 pos, float extraScale = 1f)
        {
            Action<TextDraw> report = OnTextDrawn;
            if (report == null || text.IsEmpty())
                return;
            int s = Current;
            Vector2 size = font.MeasureString(text) * (extraScale * s);
            report(new(CurrentScreen?.GetType().Name ?? "", text, font.Name, font.PixelScale * extraScale * s,
                       new RectF(pos.X * s, pos.Y * s, size.X, size.Y)));
        }

        /// <summary>Turns the debug overlay on or off, and starts its gap log over</summary>
        public static void ToggleDebug()
        {
            GlobalStats.UIScaleDebug = !GlobalStats.UIScaleDebug;
            lock (LoggedGaps)
                LoggedGaps.Clear();
            Log.Write(ConsoleColor.Magenta, $"UIScale debug overlay {(GlobalStats.UIScaleDebug ? "ON" : "OFF")}: UI Scale x{ForScreens}");
        }
    }
}
