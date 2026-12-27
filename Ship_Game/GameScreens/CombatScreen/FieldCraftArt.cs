using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Mesh;
using Color = Microsoft.Xna.Framework.Color;
using XnaRect = Microsoft.Xna.Framework.Rectangle;

namespace Ship_Game
{
    public sealed class FieldCraftArt : IDisposable
    {
        public const string Folder = "Textures/GroundCombat/Crafts";
        public const string FallbackStyle = "Terran";
        public const int Frames = 4;

        sealed class Picture
        {
            public Color[] Straight;
            public int Width;
            public int Height;
            public Texture2D Texture;
            public XnaRect? Bounds;
        }

        sealed class Craft
        {
            public string Name;
            public string[] FramePaths;
            public string WreckPath;
        }

        readonly GraphicsDevice Device;
        readonly Map<string, Picture> Pictures = new();
        readonly Map<(string Style, string Own, bool Shuttle), Craft> Crafts = new();
        readonly Map<string, float> PaintLightnesses = new();
        readonly Map<(string Path, uint Color), Texture2D> Painted = new();
        public bool IsDisposed { get; private set; }

        public FieldCraftArt(GraphicsDevice device)
        {
            Device = device;
        }

        public static string KindOf(bool shuttle) => shuttle ? "shuttle" : "troop";

        public string CraftOf(string style, Empire loyalty, bool shuttle) => CraftFor(style, loyalty, shuttle).Name;

        Craft CraftFor(string style, Empire loyalty, bool shuttle)
        {
            style ??= "";
            string own = loyalty?.data.ShipType ?? "";
            if (Crafts.TryGetValue((style, own, shuttle), out Craft craft))
                return craft;
            string kind = KindOf(shuttle);
            string name = HasCraft(own, kind) ? $"{own}_{kind}" : HasCraft(style, kind) ? $"{style}_{kind}" : $"{FallbackStyle}_{kind}";
            craft = new Craft { Name = name, FramePaths = new string[Frames], WreckPath = $"{Folder}/Wrecks/{name}" };
            for (int i = 0; i < Frames; ++i)
                craft.FramePaths[i] = $"{Folder}/{name}_{i}";
            Crafts[(style, own, shuttle)] = craft;
            return craft;
        }

        bool HasCraft(string style, string kind) => style.NotEmpty() && Load($"{Folder}/{style}_{kind}_0") != null;

        Picture FrameOf(string style, Empire loyalty, bool shuttle, int frame, out Craft craft, out string path)
        {
            craft = CraftFor(style, loyalty, shuttle);
            path = craft.FramePaths[frame.Clamped(0, Frames - 1)];
            return Load(path);
        }

        public Texture2D Frame(string style, Empire loyalty, bool shuttle, int frame)
        {
            if (IsDisposed)
                return null;
            Picture picture = FrameOf(style, loyalty, shuttle, frame, out Craft craft, out string path);
            if (picture == null)
                return null;
            Microsoft.Xna.Framework.Vector4 tint = loyalty?.HullTint ?? default;
            return tint.W > 0f ? PaintedOf(craft.Name, path, picture, new Color(tint.X, tint.Y, tint.Z)) : picture.Texture;
        }

        public Texture2D Wreck(string style, Empire loyalty, bool shuttle)
        {
            if (IsDisposed)
                return null;
            return Load(CraftFor(style, loyalty, shuttle).WreckPath)?.Texture;
        }

        public XnaRect BoundsOf(string style, Empire loyalty, bool shuttle, int frame)
        {
            Picture picture = IsDisposed ? null : FrameOf(style, loyalty, shuttle, frame, out _, out _);
            if (picture == null)
                return XnaRect.Empty;
            picture.Bounds ??= BoundsOf(picture.Straight, picture.Width, picture.Height);
            return picture.Bounds.Value;
        }

        public float CoverOf(string style, Empire loyalty, bool shuttle, int frame, XnaRect area)
        {
            Picture picture = IsDisposed ? null : FrameOf(style, loyalty, shuttle, frame, out _, out _);
            if (picture == null || area.Width <= 0 || area.Height <= 0)
                return 0f;
            int shown = 0;
            for (int y = Math.Max(area.Top, 0); y < Math.Min(area.Bottom, picture.Height); ++y)
                for (int x = Math.Max(area.Left, 0); x < Math.Min(area.Right, picture.Width); ++x)
                    if (picture.Straight[y * picture.Width + x].A > 0)
                        ++shown;
            return shown / (float)(area.Width * area.Height);
        }

        public static XnaRect BoundsOf(Color[] pixels, int width, int height)
        {
            int left = width, top = height, right = -1, bottom = -1;
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    if (pixels[y * width + x].A == 0)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
            return right < 0 ? XnaRect.Empty : new XnaRect(left, top, right - left + 1, bottom - top + 1);
        }

        public static string MaskOf(string path) => TroopPaint.MaskOf(path);

        Picture Load(string path)
        {
            if (Pictures.TryGetValue(path, out Picture picture))
                return picture;
            Color[] straight = TroopPaint.LoadPixels(path, out int width, out int height);
            picture = straight == null ? null : new Picture { Straight = straight, Width = width, Height = height,
                                                               Texture = Create(straight, width, height) };
            Pictures[path] = picture;
            return picture;
        }

        Texture2D PaintedOf(string craft, string path, Picture picture, Color color)
        {
            var key = (path, color.PackedValue);
            if (Painted.TryGetValue(key, out Texture2D painted))
                return painted ?? picture.Texture;
            Color[] mask = TroopPaint.LoadPixels(MaskOf(path), out int width, out int height);
            if (mask != null && width == picture.Width && height == picture.Height)
            {
                Vector3 tint = HullPaint.OklabOf(color.R / 255f, color.G / 255f, color.B / 255f);
                float lift = HullPaint.Lift(tint.X, PaintLightnessOf(craft), HullPaintLift.ShareOf(null));
                var pixels = new Color[picture.Straight.Length];
                for (int i = 0; i < pixels.Length; ++i)
                    pixels[i] = HullPaint.Painted(picture.Straight[i], mask[i].R / 255f, tint, lift);
                painted = Create(pixels, width, height);
            }
            Painted[key] = painted;
            return painted ?? picture.Texture;
        }

        float PaintLightnessOf(string craft)
        {
            if (PaintLightnesses.TryGetValue(craft, out float lightness))
                return lightness;
            string path = $"{Folder}/{craft}_0";
            Picture picture = Load(path);
            Color[] mask = picture != null ? TroopPaint.LoadPixels(MaskOf(path), out _, out _) : null;
            lightness = picture != null && mask?.Length == picture.Straight.Length ? PaintLightness(picture.Straight, mask) : 0f;
            PaintLightnesses[craft] = lightness;
            return lightness;
        }

        // the average OKLab lightness of the texels the mask paints, weighted as the shader grays them, as a model's is measured
        public static float PaintLightness(Color[] picture, Color[] mask)
        {
            double sum = 0.0, weight = 0.0;
            for (int i = 0; i < picture.Length; ++i)
            {
                float grayed = Math.Min(1f, mask[i].R * 2f / 255f);
                if (grayed <= 0f || picture[i].A == 0)
                    continue;
                Color c = picture[i];
                sum += HullPaint.OklabOf(c.R / 255f, c.G / 255f, c.B / 255f).X * grayed;
                weight += grayed;
            }
            return weight > 0.0 ? (float)(sum / weight) : 0f;
        }

        Texture2D Create(Color[] straight, int width, int height)
        {
            if (Device == null)
                return null;
            var level = new Color[straight.Length];
            for (int i = 0; i < level.Length; ++i)
            {
                Color c = straight[i];
                level[i] = new Color(c.R * c.A / 255, c.G * c.A / 255, c.B * c.A / 255, c.A);
            }
            var texture = new Texture2D(Device, width, height, true, SurfaceFormat.Color);
            texture.SetData(0, null, level, 0, level.Length);
            for (int l = 1; l < texture.LevelCount; ++l)
            {
                level = Halved(level, width, height, out width, out height);
                texture.SetData(l, null, level, 0, level.Length);
            }
            return texture;
        }

        static Color[] Halved(Color[] pixels, int width, int height, out int halfWidth, out int halfHeight)
        {
            halfWidth = Math.Max(width / 2, 1);
            halfHeight = Math.Max(height / 2, 1);
            var half = new Color[halfWidth * halfHeight];
            for (int y = 0; y < halfHeight; ++y)
            {
                int y0 = Math.Min(2 * y, height - 1), y1 = Math.Min(2 * y + 1, height - 1);
                for (int x = 0; x < halfWidth; ++x)
                {
                    int x0 = Math.Min(2 * x, width - 1), x1 = Math.Min(2 * x + 1, width - 1);
                    Color a = pixels[y0 * width + x0], b = pixels[y0 * width + x1];
                    Color c = pixels[y1 * width + x0], d = pixels[y1 * width + x1];
                    half[y * halfWidth + x] = new Color((a.R + b.R + c.R + d.R + 2) / 4, (a.G + b.G + c.G + d.G + 2) / 4,
                                                        (a.B + b.B + c.B + d.B + 2) / 4, (a.A + b.A + c.A + d.A + 2) / 4);
                }
            }
            return half;
        }

        public void Dispose()
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
            foreach (Picture picture in Pictures.Values)
                picture?.Texture?.Dispose();
            foreach (Texture2D painted in Painted.Values)
                painted?.Dispose();
            Pictures.Clear();
            Crafts.Clear();
            Painted.Clear();
        }
    }
}
