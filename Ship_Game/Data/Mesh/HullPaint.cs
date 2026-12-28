using System;
using SDGraphics;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game.Data.Mesh;

// MeshLighting.fx's hull paint (OklabOf, LinearOfOklab, PaintLift, PaintAt) for pictures painted on the CPU
public static class HullPaint
{
    static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow(Math.Max(c + 0.055f, 0f) / 1.055f, 2.4f);

    static float Srgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;

    public static Vector3 OklabOf(float r, float g, float b)
    {
        r = Linear(r); g = Linear(g); b = Linear(b);
        float l = MathF.Cbrt(Math.Max(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b, 0f));
        float m = MathF.Cbrt(Math.Max(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b, 0f));
        float s = MathF.Cbrt(Math.Max(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b, 0f));
        return new Vector3(0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                           1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                           0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
    }

    public static Vector3 LinearOfOklab(float lightness, float a, float b)
    {
        float l = lightness + 0.3963377774f * a + 0.2158037573f * b;
        float m = lightness - 0.1055613458f * a - 0.0638541728f * b;
        float s = lightness - 0.0894841775f * a - 1.2914855480f * b;
        l = l * l * l; m = m * m * m; s = s * s * s;
        return new Vector3(4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s,
                           -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s,
                           -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s);
    }

    public static float Lift(float colorLightness, float paintLightness, float liftShare)
    {
        if (paintLightness < 0.01f)
            paintLightness = 1f;
        float target = liftShare * colorLightness;
        return target > paintLightness ? MathF.Log(1f - target) / MathF.Log(1f - paintLightness) : 1f;
    }

    static bool Shows(in Vector3 c) => Math.Min(c.X, Math.Min(c.Y, c.Z)) >= 0f && Math.Max(c.X, Math.Max(c.Y, c.Z)) <= 1f;

    public static Vector3 PaintAt(float lightness, float a, float b, float strength)
    {
        float chroma = MathF.Sqrt(a * a + b * b);
        float hueA = chroma > 0.0001f ? a / chroma : 0f;
        float hueB = chroma > 0.0001f ? b / chroma : 0f;
        float shown = 0f;
        for (int i = 0; i < 7; ++i)
        {
            float tried = shown + chroma * MathF.Pow(2f, -1f - i);
            if (Shows(LinearOfOklab(lightness, hueA * tried, hueB * tried)))
                shown = tried;
        }
        float cut = shown * MathF.Pow(Math.Max(strength, 0f), 0.6f);
        Vector3 c = LinearOfOklab(lightness, hueA * cut, hueB * cut);
        return new Vector3(Srgb(c.X.Clamped(0f, 1f)), Srgb(c.Y.Clamped(0f, 1f)), Srgb(c.Z.Clamped(0f, 1f)));
    }

    // a straight texel painted as the shader paints it, `paint` being the tint map's red; its alpha is kept
    public static Color Painted(Color texel, float paint, in Vector3 tint, float lift)
    {
        if (paint <= 0f || texel.A == 0)
            return texel;
        float grayed = Math.Min(paint * 2f, 1f);
        float r = texel.R / 255f, g = texel.G / 255f, b = texel.B / 255f;
        float lightness = OklabOf(r, g, b).X.Clamped(0f, 1f);
        lightness += (1f - MathF.Pow(1f - lightness, lift) - lightness) * grayed;
        Vector3 c = PaintAt(lightness, tint.Y, tint.Z, paint);
        return new Color(r + (c.X - r) * grayed, g + (c.Y - g) * grayed, b + (c.Z - b) * grayed) { A = texel.A };
    }
}
