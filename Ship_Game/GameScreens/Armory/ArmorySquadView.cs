using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmorySquadView : UIElementV2
    {
        readonly ArmoryScreen Screen;
        const int MaxColumns = 5;
        const float PictureScale = 0.5f;
        int Hovered = -1;

        public ArmorySquadView(ArmoryScreen screen, in RectF rect) : base(rect)
        {
            Screen = screen;
        }

        TroopDesignEditor Editor => Screen.Editor;

        int Columns => Math.Max(1, Math.Min(Editor.Units, MaxColumns));
        int Rows => Math.Max(1, (Editor.Units + MaxColumns - 1) / MaxColumns);

        RectF CellOf(int unit)
        {
            float w = Width / Columns;
            float h = Height / Rows;
            int column = unit % Columns;
            int row = unit / Columns;
            float cellW = Math.Min(w, h * 1.1f);
            float rowWidth = cellW * Math.Min(Columns, Editor.Units - row * Columns);
            float x = X + (Width - rowWidth) / 2f + column * cellW;
            return new RectF(x + 4, Y + row * h + 4, cellW - 8, h - 8);
        }

        public override bool HandleInput(InputState input)
        {
            Hovered = -1;
            if (Editor.Design == null || !HitTest(input.CursorPosition))
                return false;
            for (int i = 0; i < Editor.Units; ++i)
            {
                if (!CellOf(i).HitTest(input.CursorPosition))
                    continue;
                Hovered = i;
                if (input.LeftMouseClick)
                {
                    GameAudio.AcceptClick();
                    Screen.SelectUnit(i);
                    return true;
                }
            }
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.FillRectangle(RectF, new Color(22, 28, 24));
            batch.DrawRectangle(RectF, new Color(60, 70, 80));
            Troop squad = Editor.Squad;
            if (squad == null)
                return;

            float share = elapsed.CurrentGameTime * 0.6f % 1f;
            for (int i = 0; i < Editor.Units; ++i)
            {
                RectF cell = CellOf(i);
                bool selected = i == Editor.SelectedUnit;
                if (selected || i == Hovered)
                    batch.DrawRectangle(cell, selected ? Color.Gold : new Color(120, 120, 120), selected ? 2f : 1f);

                SubTexture frame = squad.UnitFrame(Screen.ParentUniverse.UState, attacking: false, share);
                float labelHeight = Fonts.Arial10.LineSpacing + 6;
                float fit = Math.Min(cell.W / frame.Width, (cell.H - labelHeight) / frame.Height) * PictureScale;
                float w = frame.Width * fit;
                float h = frame.Height * fit;
                var at = new XnaVector2(cell.X + (cell.W - w) / 2f, cell.Y + (cell.H - labelHeight - h) / 2f);
                Rectangle sub = frame.Rect;
                batch.Draw(frame.Texture, at, new XnaRect(sub.X, sub.Y, sub.Width, sub.Height), Color.White, 0f,
                           XnaVector2.Zero, fit, SpriteEffects.None, 0f);

                string label = Editor.UnitLabel(i);
                float lw = Fonts.Arial10.TextWidth(label);
                batch.DrawString(Fonts.Arial10, label, cell.X + (cell.W - lw) / 2f, cell.Bottom - labelHeight + 2,
                                 selected ? Color.Gold : Color.LightGray);
            }
        }
    }
}
