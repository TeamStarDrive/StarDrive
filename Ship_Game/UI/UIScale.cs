using System;
using SDGraphics;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;

namespace Ship_Game.UI
{
    public static class UIScale
    {
        public const int Max = 3;

        public static readonly float[] Scales = { 1f, 1.25f, 1.5f, 2f, 3f };

        public const int MinLayoutWidth = 1280, MinLayoutHeight = 720;

        // the smallest layout the game's screens are made for
        public const int SupportedLayoutWidth = 1680, SupportedLayoutHeight = 1050;

        // a picture laid out this much bigger than the display, then shrunk onto it, offered on displays smaller than the
        // supported layout
        public const float Shrink = 0.75f;

        public static bool OffersShrink(int width, int height) => width < SupportedLayoutWidth || height < SupportedLayoutHeight;

        // the scale a resolution gets from the UI Scale settings: Shrink where it is picked and offered, else the biggest that fits
        public static float Picked(bool enabled, float chosen, int width, int height)
        {
            if (!enabled)
                return 1f;
            return chosen < 1f && OffersShrink(width, height) ? Shrink : Fit(chosen, width, height);
        }

        [ThreadStatic] static GameScreen CurrentScreen;

        public static float Current => CurrentScreen?.LayoutScale ?? 1f;

        public static float Chosen => Math.Clamp(GlobalStats.UIScale, Scales[0], Max);
        public static float Setting => GlobalStats.EnableUIScale ? Chosen : 1f;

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

        public static float StartFor(float windowsScaling)
        {
            float start = Scales[1];
            foreach (float scale in Scales)
                if (scale <= windowsScaling + 0.01f)
                    start = Math.Max(start, scale);
            return start;
        }

        public static int LayoutSize(int screenPixels, float scale) => (int)MathF.Ceiling(screenPixels / scale - 0.001f);

        public static float ForScreens => Fit(Setting, GameBase.ScreenWidth, GameBase.ScreenHeight);

        public static int LayoutWidth  => LayoutSize(GameBase.ScreenWidth,  ForScreens);
        public static int LayoutHeight => LayoutSize(GameBase.ScreenHeight, ForScreens);

        public static Vector2 ScreenSize => new(LayoutSize(GameBase.ScreenWidth, Current), LayoutSize(GameBase.ScreenHeight, Current));

        public static XnaMatrix Transform => XnaMatrix.CreateScale(Current, Current, 1f);

        public static Rectangle ToScreen(in Rectangle r)
        {
            float s = Current;
            if (s == 1f) return r;
            int x0 = (int)MathF.Round(r.X * s), y0 = (int)MathF.Round(r.Y * s);
            int x1 = (int)MathF.Round((r.X + r.Width) * s), y1 = (int)MathF.Round((r.Y + r.Height) * s);
            return new Rectangle(x0, y0, x1 - x0, y1 - y0);
        }

        public static float Snap(float layout)
        {
            float s = Current;
            return s == 1f ? MathF.Round(layout) : MathF.Ceiling(layout * s - 0.5f) / s;
        }

        public static Vector2 ToScreen(Vector2 pos) => Current == 1f ? pos : pos * Current;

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
    }
}
