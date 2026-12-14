using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmoryShareControl : UIElementV2
    {
        readonly TroopDesignEditor Editor;
        readonly LoadoutKind Kind;
        bool Dragging;
        bool Hovered;

        public static readonly Color[] ShareColors = { new(222, 100, 90), new(132, 200, 111), new(121, 138, 225) };
        static readonly string[] Gradients = { "NewUI/slider_grd_red", "NewUI/slider_grd_green", "NewUI/slider_grd_blue" };
        static readonly Color FrameColor = new(72, 61, 38);
        static readonly Color FrameHoverColor = new(164, 154, 133);
        const float BarHeight = 6f;
        const float TopRoom = 36f;
        const float BottomRoom = 38f;
        const float TriangleGrip = 0.08f;

        readonly SubTexture[] Fills = new SubTexture[3];
        readonly SubTexture Minute = ResourceManager.Texture("NewUI/slider_minute");
        readonly SubTexture MinuteHover = ResourceManager.Texture("NewUI/slider_minute_hover");
        readonly SubTexture Crosshair = ResourceManager.Texture("NewUI/slider_crosshair");
        readonly SubTexture CrosshairHover = ResourceManager.Texture("NewUI/slider_crosshair_hover");
        readonly SubTexture Field = ResourceManager.Texture("NewUI/slider_triangle");

        public ArmoryShareControl(TroopDesignEditor editor, LoadoutKind kind, in RectF rect) : base(rect)
        {
            Editor = editor;
            Kind = kind;
            for (int i = 0; i < Fills.Length; ++i)
                Fills[i] = ResourceManager.Texture(Gradients[i]);
        }

        LoadoutShare[] Pieces => Editor.Pieces(Kind);

        internal RectF Bar => new(X + 20, Y + 52, Width - 40, BarHeight);

        RectF BarGrip
        {
            get
            {
                RectF bar = Bar;
                return new RectF(bar.X - 10, bar.Y - 14, bar.W + 20, bar.H + 28);
            }
        }

        internal Vector2 Corner(int i)
        {
            float room = Height - TopRoom - BottomRoom;
            float h = Math.Max(Math.Min((Width - 60) * 0.866f, room), 10f);
            float side = h / 0.866f;
            float cx = X + Width / 2f;
            float top = Y + TopRoom + (room - h) / 2f;
            return i switch
            {
                0 => new Vector2(cx, top),
                1 => new Vector2(cx - side / 2f, top + h),
                _ => new Vector2(cx + side / 2f, top + h),
            };
        }

        internal static float[] Barycentric(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 v0 = b - a, v1 = c - a, v2 = p - a;
            float d00 = v0.X * v0.X + v0.Y * v0.Y;
            float d01 = v0.X * v1.X + v0.Y * v1.Y;
            float d11 = v1.X * v1.X + v1.Y * v1.Y;
            float d20 = v2.X * v0.X + v2.Y * v0.Y;
            float d21 = v2.X * v1.X + v2.Y * v1.Y;
            float denom = d00 * d11 - d01 * d01;
            if (Math.Abs(denom) < 0.0001f)
                return new[] { 1f, 0f, 0f };
            float v = (d11 * d20 - d01 * d21) / denom;
            float w = (d00 * d21 - d01 * d20) / denom;
            return new[] { 1f - v - w, v, w };
        }

        bool InGrip(LoadoutShare[] pieces, Vector2 cursor)
        {
            if (pieces.Length == 2)
                return BarGrip.HitTest(cursor);
            if (pieces.Length != 3)
                return false;
            float[] weights = Barycentric(cursor, Corner(0), Corner(1), Corner(2));
            return weights[0] >= -TriangleGrip && weights[1] >= -TriangleGrip && weights[2] >= -TriangleGrip;
        }

        public override bool HandleInput(InputState input)
        {
            LoadoutShare[] pieces = Pieces;
            if (pieces.Length < 2)
            {
                Dragging = Hovered = false;
                return false;
            }
            Vector2 cursor = input.CursorPosition;
            if (Dragging && !input.LeftMouseDown)
                Dragging = false;
            else if (!Dragging && input.LeftMouseClick && InGrip(pieces, cursor))
                Dragging = true;
            Hovered = Dragging || InGrip(pieces, cursor);
            if (!Dragging)
                return false;

            int[] percents;
            if (pieces.Length == 2)
            {
                RectF bar = Bar;
                float first = Math.Clamp((cursor.X - bar.X) / bar.W, 0f, 1f);
                percents = TroopDesign.SnapShares(new[] { first, 1f - first });
            }
            else
            {
                percents = TroopDesign.SnapShares(Barycentric(cursor, Corner(0), Corner(1), Corner(2)));
            }
            Editor.SetShares(Kind, percents);
            return true;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            LoadoutShare[] pieces = Pieces;
            if (pieces.Length == 1)
                batch.DrawString(Fonts.Arial14Bold, "100%", X + 20, Y + 26, ShareColors[0]);
            else if (pieces.Length == 2)
                DrawBar(batch, pieces);
            else if (pieces.Length == 3)
                DrawTriangle(batch, pieces);
        }

        void DrawBar(SpriteBatch batch, LoadoutShare[] pieces)
        {
            RectF bar = Bar;
            float split = bar.W * pieces[0].Percent / 100f;
            batch.Draw(Fills[0], new RectF(bar.X, bar.Y, split, bar.H), Color.White);
            batch.Draw(Fills[1], new RectF(bar.X + split, bar.Y, bar.W - split, bar.H), Color.White,
                       0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 1f);
            batch.DrawRectangle(bar, Hovered ? FrameHoverColor : FrameColor);

            SubTexture minute = Hovered ? MinuteHover : Minute;
            for (int i = 0; i <= 10; ++i)
                batch.Draw(minute, new RectF(bar.X + (int)((bar.W - 1) / 10f * i), bar.Bottom + 1, minute.Width, minute.Height), Color.White);

            DrawHandle(batch, new Vector2(bar.X + split, bar.CenterY));
            DrawLabel(batch, pieces[0], 0, bar.X, bar.Y - 34, alignRight: false);
            DrawLabel(batch, pieces[1], 1, bar.Right, bar.Y - 34, alignRight: true);
        }

        void DrawTriangle(SpriteBatch batch, LoadoutShare[] pieces)
        {
            Vector2 a = Corner(0), b = Corner(1), c = Corner(2);
            batch.Draw(Field, new RectF(b.X, a.Y, c.X - b.X, b.Y - a.Y), Color.White);
            Color frame = Hovered ? FrameHoverColor : FrameColor;
            batch.DrawLine(a, b, frame, 2f);
            batch.DrawLine(b, c, frame, 2f);
            batch.DrawLine(c, a, frame, 2f);

            DrawLabel(batch, pieces[0], 0, a.X, a.Y - TopRoom + 2, alignRight: false, centered: true);
            DrawLabel(batch, pieces[1], 1, X, b.Y + 8, alignRight: false);
            DrawLabel(batch, pieces[2], 2, Right, c.Y + 8, alignRight: true);

            var handle = new Vector2(
                (a.X * pieces[0].Percent + b.X * pieces[1].Percent + c.X * pieces[2].Percent) / 100f,
                (a.Y * pieces[0].Percent + b.Y * pieces[1].Percent + c.Y * pieces[2].Percent) / 100f);
            DrawHandle(batch, handle);
        }

        public static void DrawShareBar(SpriteBatch batch, in RectF rect, int index, int percent)
        {
            batch.Draw(ResourceManager.Texture(Gradients[index]), new RectF(rect.X, rect.Y, rect.W * percent / 100f, rect.H), Color.White);
            batch.DrawRectangle(rect, FrameColor);
        }

        void DrawHandle(SpriteBatch batch, Vector2 at)
        {
            SubTexture cross = Hovered ? CrosshairHover : Crosshair;
            batch.Draw(cross, new RectF(at.X - cross.Width / 2f, at.Y - cross.Height / 2f, cross.Width, cross.Height), Color.White);
        }

        void DrawLabel(SpriteBatch batch, LoadoutShare piece, int index, float x, float y, bool alignRight, bool centered = false)
        {
            Graphics.Font font = Fonts.Arial12Bold;
            string name = ItemName(piece.Item);
            string share = $"{piece.Percent}%";
            float nameX = Place(x, font.TextWidth(name), alignRight, centered);
            float shareX = Place(x, font.TextWidth(share), alignRight, centered);
            batch.DrawString(font, name, nameX, y, Colors.Cream);
            batch.DrawString(font, share, shareX, y + 15, ShareColors[index]);
        }

        float Place(float x, float width, bool alignRight, bool centered)
        {
            float at = centered ? x - width / 2f : alignRight ? x - width : x;
            return Math.Clamp(at, X, Math.Max(X, Right - width));
        }

        static string ItemName(string uid)
            => ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w) ? WeaponTemplate.GroundDisplayName(w) : uid;
    }
}
