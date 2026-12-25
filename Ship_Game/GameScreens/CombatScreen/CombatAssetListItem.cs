using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    public abstract class CombatAssetListItem : ScrollListItem<CombatAssetListItem>
    {
        protected readonly CombatScreen Screen;
        internal readonly UIButton Action;
        static readonly Color NoteColor = new(150, 170, 200);

        protected CombatAssetListItem(CombatScreen screen, in LocalizedText action, in LocalizedText tip)
        {
            Screen = screen;
            Action = Button(ButtonStyle.Small, 0f, 0f, action, b => OnAction());
            Action.Tooltip = tip;
        }

        internal abstract object Asset { get; }
        internal abstract string Title { get; }
        internal abstract string Details { get; }
        internal virtual string Note => "";
        internal virtual string Warning => "";
        protected abstract Color TitleColor { get; }
        protected abstract bool CanAct { get; }
        protected abstract void OnAction();
        protected abstract void DrawPicture(SpriteBatch batch, in RectF rect);

        public override void PerformLayout()
        {
            Action.Pos = new Vector2(Right - Action.Width - 4f, CenterY - Action.Height / 2f);
            base.PerformLayout();
        }

        public override void Update(float fixedDeltaTime)
        {
            Action.Enabled = CanAct;
            base.Update(fixedDeltaTime);
        }

        public override bool HandleInput(InputState input)
        {
            bool captured = base.HandleInput(input);
            if (!Action.Enabled && Action.Visible && Action.Rect.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(Action.Tooltip);
            return captured;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.FillRectangle(Rect, (Hovered ? Color.Black.AddRgb(0.2f) : Color.Black).Alpha(0.3f));
            DrawPicture(batch, new RectF(X + 2, Y, Height, Height));

            float x = X + Height + 6f;
            float width = Action.X - 6f - x;
            string note = Note;
            float y = note.IsEmpty() ? CenterY - 15f : Y + 3f;
            batch.DrawString(Fonts.Arial12Bold, Fonts.Arial12Bold.FitText(Title, width), x, y, TitleColor);
            string details = Fonts.Arial10.FitText(Details, width);
            batch.DrawString(Fonts.Arial10, details, x, y + 16f, Color.Gold);
            string warning = Warning;
            if (warning.NotEmpty())
            {
                float warningX = x + Fonts.Arial10.MeasureString(details).X + 12f;
                if (warningX < x + width)
                    batch.DrawString(Fonts.Arial10, Fonts.Arial10.FitText(warning, x + width - warningX), warningX, y + 16f, Color.Red);
            }
            if (note.NotEmpty())
                batch.DrawString(Fonts.Arial10, Fonts.Arial10.FitText(note, width), x, y + 29f, NoteColor);
            base.Draw(batch, elapsed);
        }
    }
}
