using System;
using System.Collections.Generic;
using SDGraphics;
using SDUtils;
using Color = Microsoft.Xna.Framework.Color;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;

namespace Ship_Game.UI
{
    /// <summary>
    /// The UI Scale option (1x, 1.5x, 2x, 3x) and the scale context a screen is handled in.
    ///
    /// A screen is laid out at the screen size divided by its scale (1920x1080 on a 3840x2160 screen at 2x) and
    /// drawn through a matching transform, so its existing layout code is unchanged and everything comes out that
    /// many times bigger. While ScreenManager handles a screen, Current is its scale: sprite batches, scissor rects,
    /// the mouse, fonts and tooltips follow it.
    ///
    /// A layout that is not a whole number of pixels (2560 / 1.5) is rounded up (LayoutSize), and scissor rects round
    /// each edge to a pixel (ToScreen).
    ///
    /// Text is drawn from fonts baked at 1.5x, 2x and 3x (Font.AtlasFor), so it stays sharp. Textures are stretched from
    /// their 1x pixels. Native-resolution art could be added without layout changes: a `name@2x` image beside each
    /// texture, linked to it in TextureAtlas.CreateLookup and drawn by the SubTexture overloads in SpriteExtensions
    /// when stretched past its own size; cursors would load theirs in GameCursors.LoadCursor.
    /// </summary>
    public static class UIScale
    {
        public const int Max = 3;

        /// <summary>The scales the option offers, each where it leaves at least a MinLayoutWidth x MinLayoutHeight layout</summary>
        public static readonly float[] Scales = { 1f, 1.5f, 2f, 3f };

        // the smallest layout the game supports
        public const int MinLayoutWidth = 1280, MinLayoutHeight = 720;

        // per thread: LoadGame loads the UniverseScreen on a worker while the main thread draws
        [ThreadStatic] static GameScreen CurrentScreen;

        /// <summary>The scale of the screen being handled right now on this thread, 1 outside any screen</summary>
        public static float Current => CurrentScreen?.LayoutScale ?? 1f;

        /// <summary>The scale used until the player picks one: 2x from 1440 tall, 3x from 2880 (5K)</summary>
        public static float DefaultFor(int screenWidth, int screenHeight)
            => screenHeight >= 4 * MinLayoutHeight ? 3 : screenHeight >= 2 * MinLayoutHeight ? 2 : 1;

        /// <summary>The UI Scale option: the player's choice, else the default for this screen</summary>
        public static float Setting
        {
            get
            {
                float chosen = GlobalStats.UIScale;
                return chosen is >= 1 and <= Max ? chosen : DefaultFor(GameBase.ScreenWidth, GameBase.ScreenHeight);
            }
        }

        /// <summary>The largest scale up to `wanted` that leaves at least a MinLayoutWidth x MinLayoutHeight layout</summary>
        public static float Fit(float wanted, int screenWidth, int screenHeight)
        {
            for (int i = Scales.Length - 1; i > 0; --i)
            {
                float scale = Scales[i];
                if (scale <= wanted + 0.01f && LayoutSize(screenWidth, scale) >= MinLayoutWidth && LayoutSize(screenHeight, scale) >= MinLayoutHeight)
                    return scale;
            }
            return 1f;
        }

        /// <summary>screenPixels in a layout scale times bigger, rounded up so a full-screen layout covers every pixel (2560 at 1.5x is 1707)</summary>
        public static int LayoutSize(int screenPixels, float scale) => (int)MathF.Ceiling(screenPixels / scale - 0.001f);

        /// <summary>The scale screens get: the UI Scale option, at most what fits</summary>
        public static float ForScreens => Fit(Setting, GameBase.ScreenWidth, GameBase.ScreenHeight);

        /// <summary>The size a scaled screen is laid out in</summary>
        public static int LayoutWidth  => LayoutSize(GameBase.ScreenWidth,  ForScreens);
        public static int LayoutHeight => LayoutSize(GameBase.ScreenHeight, ForScreens);

        /// <summary>The whole screen in the current scale's layout coordinates, rounded up as GameScreen.ScreenWidth is</summary>
        public static Vector2 ScreenSize => new(LayoutSize(GameBase.ScreenWidth, Current), LayoutSize(GameBase.ScreenHeight, Current));

        /// <summary>The sprite transform for the current scale</summary>
        public static XnaMatrix Transform => XnaMatrix.CreateScale(Current, Current, 1f);

        /// <summary>A rect in the current scale's layout coordinates, as screen pixels</summary>
        public static Rectangle ToScreen(in Rectangle r)
        {
            float s = Current;
            if (s == 1f) return r;
            // each edge rounded on its own, so rects that touch in the layout still touch on the screen
            int x0 = (int)MathF.Round(r.X * s), y0 = (int)MathF.Round(r.Y * s);
            int x1 = (int)MathF.Round((r.X + r.Width) * s), y1 = (int)MathF.Round((r.Y + r.Height) * s);
            return new Rectangle(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>A layout coordinate rounded to a whole screen pixel</summary>
        public static float Snap(float layout)
        {
            float s = Current;
            return MathF.Round(layout * s) / s;
        }

        /// <summary>A point in the current scale's layout coordinates, as screen pixels</summary>
        public static Vector2 ToScreen(Vector2 pos) => Current == 1f ? pos : pos * Current;

        /// <summary>Handles `screen` in its scale until disposed: `using (UIScale.Enter(screen)) screen.Draw(...)`</summary>
        public static Scope Enter(GameScreen screen) => new(screen);

        public readonly struct Scope : IDisposable
        {
            readonly GameScreen PreviousScreen;

            internal Scope(GameScreen screen)
            {
                PreviousScreen = CurrentScreen;
                CurrentScreen = screen;
            }

            public void Dispose() => CurrentScreen = PreviousScreen;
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
            float expected = ForScreens;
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
        public readonly record struct TextDraw(string Screen, string Text, string Font, float PixelScale, RectF Rect, bool InWorld);

        /// <summary>When set, gets every text draw. Only tests set it.</summary>
        public static Action<TextDraw> OnTextDrawn;

        // the transform the sprite batch was begun with on this thread, before the UI Scale (for ReportText)
        [ThreadStatic] internal static XnaMatrix? BatchTransform;
        // text projected from the world (GameScreen.DrawStringProjected): placed and sized by the camera, not the layout
        [ThreadStatic] internal static bool DrawingInWorld;

        internal static void ReportText(Graphics.Font font, string text, Vector2 pos, float extraScale = 1f)
        {
            Action<TextDraw> report = OnTextDrawn;
            if (report == null || text.IsEmpty())
                return;
            float s = Current;
            Vector2 size = font.MeasureString(text) * extraScale;
            if (BatchTransform is XnaMatrix m) // where the batch's own transform (a camera, a zoom) puts it
            {
                pos = new(pos.X * m.M11 + pos.Y * m.M21 + m.M41, pos.X * m.M12 + pos.Y * m.M22 + m.M42);
                size *= m.M11;
            }
            report(new(CurrentScreen?.GetType().Name ?? "", text, font.Name, font.PixelScale * extraScale * s,
                       new RectF(pos.X * s, pos.Y * s, size.X * s, size.Y * s), DrawingInWorld));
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
