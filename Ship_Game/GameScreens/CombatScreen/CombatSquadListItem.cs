using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;

namespace Ship_Game
{
    public sealed class CombatSquadListItem : CombatAssetListItem
    {
        public readonly Troop Troop;
        public readonly bool InSpace;

        public CombatSquadListItem(CombatScreen screen, Troop troop, bool inSpace)
            : base(screen, inSpace ? GameText.LandSquad : GameText.LaunchSquad, inSpace ? GameText.LandSquadTip : GameText.LaunchSquadTip)
        {
            Troop = troop;
            InSpace = inSpace;
        }

        internal override object Asset => Troop;
        internal override string Title => Troop.Design.NotEmpty() ? Troop.Design : Troop.DisplayName;
        internal override string Details => $"{Localizer.Token(GameText.Level)} {Troop.Level}   {Localizer.Token(GameText.Strength)} {Troop.Strength.String(1)}";
        internal override string Note => InSpace ? Troop.HostShip?.VanityName ?? "" : "";
        protected override Color TitleColor => Troop.Loyalty.EmpireColor;
        protected override bool CanAct => InSpace ? Screen.SquadCanLand(Troop) : Screen.SquadCanLaunch(Troop);

        protected override void OnAction()
        {
            if (InSpace)
                Screen.LandSquad(this);
            else
                Screen.LaunchSquad(this);
        }

        protected override void DrawPicture(SpriteBatch batch, in RectF rect)
            => Troop.Draw(Screen.P.Universe, batch, rect);
    }
}
