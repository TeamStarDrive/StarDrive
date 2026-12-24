using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    public sealed class ColonySquadListItem : ScrollListItem<ColonySquadListItem>
    {
        public const int RowHeight = 40;

        readonly Planet Planet;
        public readonly Troop Troop;
        public readonly string Title;
        internal readonly UIButton Launch;

        public ColonySquadListItem(string title)
        {
            Title = title;
        }

        public ColonySquadListItem(Planet planet, Troop troop, bool launchable)
        {
            Planet = planet;
            Troop = troop;
            if (launchable)
            {
                Launch = Button(ButtonStyle.Small, 0f, 0f, GameText.LaunchSquad, b => OnLaunch());
                Launch.Tooltip = GameText.LaunchSquadTip;
            }
        }

        bool CanLaunch => Troop.Loyalty == Planet.Universe.Player && Troop.CanLaunch && Planet.Troops.Contains(Troop);

        void OnLaunch()
        {
            if (!CanLaunch)
            {
                GameAudio.NegativeClick();
                return;
            }
            Planet.QueueLaunch(Troop);
            GameAudio.TroopTakeOff();
        }

        public override void PerformLayout()
        {
            if (Launch != null)
                Launch.Pos = new Vector2(Right - Launch.Width - 4f, CenterY - Launch.Height / 2f);
            base.PerformLayout();
        }

        public override void Update(float fixedDeltaTime)
        {
            if (Troop != null)
            {
                if (Launch != null)
                    Launch.Enabled = CanLaunch;
                RefreshTimer -= fixedDeltaTime;
                if (Details == null || RefreshTimer <= 0f)
                {
                    RefreshTimer = RefreshSeconds;
                    Details = string.Format(Localizer.Token(GameText.SquadRowDetails), Troop.Level, Troop.Strength.String(1),
                                            Troop.LivingUnits, Troop.TotalUnits);
                    HPShare = Troop.MaxHP > 0f ? Troop.HP / Troop.MaxHP : 0f;
                }
            }
            base.Update(fixedDeltaTime);
        }

        const float RefreshSeconds = 0.5f;
        float RefreshTimer;
        internal string Details;
        float HPShare;

        public override bool HandleInput(InputState input)
        {
            bool captured = base.HandleInput(input);
            if (Launch is { Enabled: false, Visible: true } && Launch.Rect.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(Launch.Tooltip);
            return captured;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            if (Troop == null)
            {
                batch.DrawString(Fonts.Arial12Bold, Title, X + 4f, Bottom - Fonts.Arial12Bold.LineSpacing - 4f, Color.Gold);
                return;
            }

            Color empire = Troop.Loyalty.EmpireColor;
            batch.FillRectangle(Rect, (Hovered ? Color.Black.AddRgb(0.2f) : Color.Black).Alpha(0.3f));
            batch.FillRectangle(new RectF(X, Y, 3f, Height), empire);
            Troop.Draw(Planet.Universe, batch, new RectF(X + 5f, Y, Height, Height));

            float x = X + Height + 9f;
            float right = Launch != null ? Launch.X - 6f : Right - 6f;
            float width = right - x;
            string title = Troop.Design.NotEmpty() ? Troop.Design : Troop.DisplayName;
            batch.DrawString(Fonts.Arial12Bold, Fonts.Arial12Bold.FitText(title, width), x, Y + 4f, empire);
            if (Details != null)
                batch.DrawString(Fonts.Arial10, Fonts.Arial10.FitText(Details, width), x, Y + 20f, Color.Gold);

            var bar = new RectF(x, Y + Height - 5f, width, 3f);
            batch.FillRectangle(bar, Color.Black);
            batch.FillRectangle(new RectF(bar.X, bar.Y, bar.W * HPShare, bar.H), empire);
            base.Draw(batch, elapsed);
        }
    }
}
