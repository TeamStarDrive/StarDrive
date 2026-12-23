using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Ships;

namespace Ship_Game
{
    public sealed class CombatBomberListItem : CombatAssetListItem
    {
        public readonly Ship Bomber;

        public CombatBomberListItem(CombatScreen screen, Ship bomber)
            : base(screen, GameText.Bombard, GameText.BombardShipTip)
        {
            Bomber = bomber;
        }

        internal override object Asset => Bomber;
        internal override string Title => Bomber.VanityName;
        internal override string Details
        {
            get
            {
                string ordnance = $"{Localizer.Token(GameText.Ordnance)} {(Bomber.OrdnancePercent * 100f).String(0)}%";
                return Screen.IsBombing(Bomber) ? $"{ordnance}   {Localizer.Token(GameText.Bombarding)}" : ordnance;
            }
        }
        protected override Color TitleColor => Bomber.Loyalty.EmpireColor;
        protected override bool CanAct => Bomber.Active;

        public override void Update(float fixedDeltaTime)
        {
            LocalizedText text = Screen.IsBombing(Bomber) ? GameText.Cancel : GameText.Bombard;
            if (Action.Text.Text != text.Text)
                Action.Text = text;
            base.Update(fixedDeltaTime);
        }

        protected override void OnAction() => Screen.ToggleBombing(this);

        protected override void DrawPicture(SpriteBatch batch, in RectF rect)
        {
            SubTexture icon = Bomber.ShipData.Icon;
            if (icon != null)
                batch.Draw(icon, rect.Bevel(-4f), Color.White);
        }
    }
}
