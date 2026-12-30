using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Universe;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using XnaRect = Microsoft.Xna.Framework.Rectangle;

namespace Ship_Game
{
    // a squad's figure as the Armory draws it: a vehicle's large frames where it has them, else its unit frame,
    // cropped to its solid pixels and fitted into a box (4060, 4061)
    public sealed class TroopPicture
    {
        const float MostUpscale = 2f;
        readonly UniverseState Universe;
        readonly Map<string, Rectangle> SolidAreas = new();
        readonly Map<string, bool> LargeFramesOf = new();

        public TroopPicture(UniverseState universe)
        {
            Universe = universe;
        }

        public readonly struct Look
        {
            public readonly SubTexture Frame;
            public readonly SubTexture Paint;
            public readonly Rectangle Solid;
            public readonly Rectangle Source;
            public readonly RectF Drawn;

            public Look(SubTexture frame, SubTexture paint, in Rectangle solid, in RectF drawn)
            {
                Frame = frame;
                Paint = paint;
                Solid = solid;
                Source = new Rectangle(frame.Rect.X + solid.X, frame.Rect.Y + solid.Y, solid.Width, solid.Height);
                Drawn = drawn;
            }
        }

        public Look LookOf(Troop squad, in RectF area, float share, Color? color)
        {
            bool isLarge = HasLargeFrames(squad);
            string large = isLarge ? squad.LargeFramePath(share) : null;
            SubTexture frame;
            SubTexture paint;
            if (isLarge)
            {
                frame = ResourceManager.TextureOrNull(large);
                paint = color != null ? squad.PicturePaint(large) : null;
            }
            else
            {
                frame = squad.UnitFrame(Universe, share);
                paint = color != null ? squad.PaintOf(Universe, frame) : null;
            }
            Rectangle solid = SolidArea(squad, isLarge, frame);
            float fit = Math.Min(isLarge ? 1f : MostUpscale, Math.Min(area.W / solid.Width, area.H / solid.Height));
            float w = solid.Width * fit;
            float h = solid.Height * fit;
            return new Look(frame, paint, solid, new RectF(area.CenterX - w / 2f, area.CenterY - h / 2f, w, h));
        }

        public void Draw(SpriteBatch batch, Troop squad, in RectF area, float share, Color? color, Color tint)
        {
            Look look = LookOf(squad, area, share, color);
            Rectangle source = look.Source;
            Rectangle solid = look.Solid;
            var drawn = new XnaRect((int)look.Drawn.X, (int)look.Drawn.Y, (int)look.Drawn.W, (int)look.Drawn.H);
            batch.Draw(look.Frame.Texture, drawn, new XnaRect(source.X, source.Y, source.Width, source.Height), tint);
            if (look.Paint != null)
                batch.Draw(look.Paint.Texture, drawn, new XnaRect(solid.X, solid.Y, solid.Width, solid.Height), Tinted(color.Value, tint));
        }

        static Color Tinted(Color color, Color tint)
            => new(color.R * tint.R / 255, color.G * tint.G / 255, color.B * tint.B / 255, color.A * tint.A / 255);

        bool HasLargeFrames(Troop squad)
        {
            if (LargeFramesOf.TryGetValue(squad.Name, out bool has))
                return has;
            int frames = Math.Max(squad.num_idle_frames, 1);
            has = squad.LargeFramePath(0f) != null;
            for (int i = 0; has && i < frames; ++i)
                has = ResourceManager.TextureOrNull(squad.LargeFramePath((i + 0.5f) / frames)) != null;
            LargeFramesOf[squad.Name] = has;
            return has;
        }

        Rectangle SolidArea(Troop squad, bool large, SubTexture shown)
        {
            string key = large ? squad.Name + "/Large" : squad.Name;
            if (SolidAreas.TryGetValue(key, out Rectangle known))
                return known;
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1, width = 0, height = 0;
            int frames = Math.Max(squad.num_idle_frames, 1);
            for (int i = 0; i < frames; ++i)
            {
                float share = (i + 0.5f) / frames;
                string picture = large ? "Textures/" + squad.LargeFramePath(share) : squad.FramePath(squad.UnitFrame(Universe, share));
                Color[] pixels = TroopPaint.LoadPixels(picture, out width, out height);
                if (pixels == null)
                    continue;
                for (int y = 0; y < height; ++y)
                {
                    for (int x = 0; x < width; ++x)
                    {
                        if (pixels[y * width + x].A <= 16)
                            continue;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                }
            }
            if (right < 0)
                known = new Rectangle(0, 0, shown.Width, shown.Height);
            else
                known = new Rectangle(left, top, right - left + 1, bottom - top + 1);
            SolidAreas[key] = known;
            return known;
        }
    }
}
