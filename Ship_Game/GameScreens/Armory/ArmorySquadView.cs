using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmorySquadView : UIElementV2
    {
        readonly ArmoryScreen Screen;

        public ArmorySquadView(ArmoryScreen screen, in RectF rect) : base(rect)
        {
            Screen = screen;
        }

        TroopDesignEditor Editor => Screen.Editor;

        public override bool HandleInput(InputState input) => false;

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.FillRectangle(RectF, new Color(22, 28, 24));
            batch.DrawRectangle(RectF, new Color(60, 70, 80));
            Troop squad = Editor.Squad;
            if (squad == null)
                return;

            float share = elapsed.CurrentGameTime * 0.6f % 1f;
            SubTexture frame = squad.UnitFrame(Screen.ParentUniverse.UState, attacking: false, share);
            float fit = Math.Min(1f, Math.Min((Width - 8) / frame.Width, (Height - 8) / frame.Height));
            float w = frame.Width * fit;
            float h = frame.Height * fit;
            var at = new XnaVector2(X + (Width - w) / 2f, Y + (Height - h) / 2f);
            Rectangle sub = frame.Rect;
            batch.Draw(frame.Texture, at, new XnaRect(sub.X, sub.Y, sub.Width, sub.Height), Color.White, 0f,
                       XnaVector2.Zero, fit, SpriteEffects.None, 0f);
        }
    }
}
