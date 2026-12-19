using System;
using System.IO;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Texture;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public readonly struct PaintRule
    {
        public readonly float Hue;
        public readonly float HueRange;
        public readonly bool Gray;
        public readonly float MaxBrightness;
        public readonly bool Mask;

        public PaintRule(float hue, float hueRange, bool gray, float maxBrightness, bool mask)
        {
            Hue = hue;
            HueRange = hueRange;
            Gray = gray;
            MaxBrightness = maxBrightness;
            Mask = mask;
        }

        public static bool Of(Troop body, out PaintRule rule)
        {
            if (body == null || (body.PaintHue < 0f && !body.PaintGray && !body.PaintMask))
            {
                rule = default;
                return false;
            }
            rule = new(body.PaintHue, body.PaintHueRange, body.PaintGray, body.PaintMaxBrightness, body.PaintMask);
            return true;
        }
    }

    public sealed class TroopPaint : IDisposable
    {
        public const string MaskFolder = "Paint";
        const float MinSaturation = 0.25f;
        const float HueFade = 12f;
        const float GrayMaxSaturation = 0.2f;
        const float GrayMinBrightness = 0.3f;
        const float ReferenceShare = 0.95f;

        readonly PaintRule Rule;
        readonly GraphicsDevice Device;
        readonly string ReferencePicture;
        float Reference = -1f;
        readonly Map<SubTexture, SubTexture> Pictures = new();
        public bool IsDisposed { get; private set; }

        public TroopPaint(in PaintRule rule, GraphicsDevice device, string referencePicture)
        {
            Rule = rule;
            Device = device;
            ReferencePicture = referencePicture;
        }

        public SubTexture Of(SubTexture picture, string folder)
        {
            if (IsDisposed || picture == null)
                return null;
            if (Pictures.TryGetValue(picture, out SubTexture paint))
                return paint;
            paint = Create(folder + "/" + picture.Name, picture.Width, picture.Height);
            Pictures[picture] = paint;
            return paint;
        }

        SubTexture Create(string picture, int pictureWidth, int pictureHeight)
        {
            if (Reference < 0f)
                Reference = ReferenceOf(ReferencePicture);
            Color[] art = LoadPixels(picture, out int width, out int height);
            if (art == null || width != pictureWidth || height != pictureHeight)
                return null;
            Color[] mask = null;
            if (Rule.Mask)
            {
                mask = LoadPixels(MaskOf(picture), out int maskWidth, out int maskHeight);
                if (mask == null || maskWidth != width || maskHeight != height)
                    return null;
            }
            Color[] layer = Layer(art, mask, Rule, Reference);
            var texture = new Texture2D(Device, width, height, false, SurfaceFormat.Color);
            texture.SetData(layer);
            return new SubTexture(Path.GetFileName(picture), texture, picture);
        }

        float ReferenceOf(string picture)
        {
            Color[] art = LoadPixels(picture, out _, out _);
            if (art == null)
                return 1f;
            if (!Rule.Mask)
                return BrightnessReference(art, null, Rule);
            Color[] mask = LoadPixels(MaskOf(picture), out _, out _);
            return mask == null || mask.Length != art.Length ? 1f : BrightnessReference(art, mask, Rule);
        }

        public static string MaskOf(string picture)
        {
            int slash = picture.LastIndexOf('/');
            return slash < 0 ? MaskFolder + "/" + picture
                             : picture.Substring(0, slash + 1) + MaskFolder + picture.Substring(slash);
        }

        internal static Color[] LoadPixels(string picture, out int width, out int height)
        {
            width = height = 0;
            try
            {
                FileInfo png = ResourceManager.GetModOrVanillaFile(picture + ".png");
                if (png != null)
                    return ImageUtils.LoadPngPixels(png.FullName, out width, out height);
                FileInfo dds = ResourceManager.GetModOrVanillaFile(picture + ".dds");
                if (dds == null)
                    return null;
                using FileStream stream = dds.OpenRead();
                var reader = new DxtReader(stream);
                int count = reader.Width * reader.Height;
                if (count == 0 || reader.DecodedImage.Length < count)
                    return null;
                width = reader.Width;
                height = reader.Height;
                var pixels = new Color[count];
                Array.Copy(reader.DecodedImage, pixels, count);
                return pixels;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Log.Warning($"Troop paint: cannot read {picture}: {e.Message}");
                width = height = 0;
                return null;
            }
        }

        public static float Brightness(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) / 255f;

        static float Smooth(float from, float to, float x)
        {
            if (x <= from) return 0f;
            if (x >= to) return 1f;
            float t = (x - from) / (to - from);
            return t * t * (3f - 2f * t);
        }

        static void HueAndSaturation(Color c, out float hue, out float saturation)
        {
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            int range = max - min;
            saturation = max == 0 ? 0f : range / (float)max;
            if (range == 0)
            {
                hue = 0f;
                return;
            }
            float h;
            if (max == c.R)      h = (c.G - c.B) / (float)range;
            else if (max == c.G) h = 2f + (c.B - c.R) / (float)range;
            else                 h = 4f + (c.R - c.G) / (float)range;
            hue = h * 60f;
            if (hue < 0f)
                hue += 360f;
        }

        public static float HueDistance(float a, float b)
        {
            float d = Math.Abs(a - b) % 360f;
            return Math.Min(d, 360f - d);
        }

        public static float Weight(Color c, in PaintRule rule)
        {
            if (c.A == 0)
                return 0f;
            HueAndSaturation(c, out float hue, out float saturation);
            float brightness = Brightness(c);
            float weight;
            if (rule.Gray)
            {
                weight = (1f - Smooth(GrayMaxSaturation, GrayMaxSaturation + 0.1f, saturation))
                       * Smooth(GrayMinBrightness - 0.08f, GrayMinBrightness + 0.04f, brightness);
            }
            else
            {
                float distance = HueDistance(hue, rule.Hue);
                weight = (1f - Smooth(rule.HueRange, rule.HueRange + HueFade, distance))
                       * Smooth(MinSaturation - 0.1f, MinSaturation + 0.05f, saturation)
                       * Smooth(0.06f, 0.16f, brightness);
            }
            if (rule.MaxBrightness < 1f)
                weight *= 1f - Smooth(rule.MaxBrightness, rule.MaxBrightness + 0.06f, brightness);
            return weight;
        }

        static float WeightAt(Color[] art, Color[] mask, int i, in PaintRule rule)
        {
            if (art[i].A == 0)
                return 0f;
            if (mask == null)
                return Weight(art[i], rule);
            Color m = mask[i];
            return m.A / 255f * Brightness(m);
        }

        public static float BrightnessReference(Color[] art, Color[] mask, in PaintRule rule)
        {
            var painted = new float[art.Length];
            int count = 0;
            for (int i = 0; i < art.Length; ++i)
                if (WeightAt(art, mask, i, rule) > 0.5f)
                    painted[count++] = Brightness(art[i]);
            if (count == 0)
                return 1f;
            float[] sorted = new float[count];
            Array.Copy(painted, sorted, count);
            Array.Sort(sorted);
            return Math.Max(sorted[(int)(sorted.Length * ReferenceShare)], 0.05f);
        }

        public static Color[] Layer(Color[] art, Color[] mask, in PaintRule rule, float reference)
        {
            var layer = new Color[art.Length];
            for (int i = 0; i < art.Length; ++i)
            {
                float weight = WeightAt(art, mask, i, rule);
                if (weight <= 0f)
                    continue;
                float alpha = weight * art[i].A / 255f;
                float shade = Math.Min(1f, Brightness(art[i]) / reference) * alpha;
                byte gray = (byte)(shade * 255f + 0.5f);
                layer[i] = new Color(gray, gray, gray, (byte)(alpha * 255f + 0.5f));
            }
            return layer;
        }

        public void Dispose()
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
            foreach (SubTexture paint in Pictures.Values)
                paint?.Texture.Dispose();
            Pictures.Clear();
        }
    }
}
