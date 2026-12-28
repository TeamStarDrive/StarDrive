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
        float ShownChance = -1f;
        bool ShownBarred;
        string ChanceText = "";

        public CombatSquadListItem(CombatScreen screen, Troop troop, bool inSpace)
            : base(screen, inSpace ? GameText.LandSquad : GameText.LaunchSquad, inSpace ? GameText.LandSquadTip : GameText.LaunchSquadTip)
        {
            Troop = troop;
            InSpace = inSpace;
        }

        internal override object Asset => Troop;
        internal override string Title => Troop.Design.NotEmpty() ? Troop.Design : Troop.DisplayName;
        const float RefreshSeconds = 0.5f;
        float RefreshTimer;
        string DetailsText;
        internal override string Details => DetailsText ??= DetailsNow();

        string DetailsNow() => $"{Localizer.Token(GameText.Level)} {Troop.Level}   {Localizer.Token(GameText.Strength)} {Troop.Strength.String(1)}";
        internal override string Note => InSpace ? Troop.HostShip?.VanityName ?? "" : "";
        internal override string Warning => ChanceText;
        protected override Color TitleColor => Troop.Loyalty.EmpireColor;
        protected override bool CanAct => InSpace ? Screen.SquadCanLand(Troop) : Screen.SquadCanLaunch(Troop);

        public override void Update(float fixedDeltaTime)
        {
            RefreshTimer -= fixedDeltaTime;
            if (DetailsText == null || RefreshTimer <= 0f)
            {
                RefreshTimer = RefreshSeconds;
                DetailsText = DetailsNow();
            }
            if (InSpace)
            {
                bool barred = Screen.LandingBarred;
                ShowChance(barred, barred ? 0f : AirDefense.LandingChance(Screen.P, Troop));
            }
            base.Update(fixedDeltaTime);
        }

        void ShowChance(bool barred, float chance)
        {
            if (barred == ShownBarred && chance == ShownChance)
                return;
            ShownBarred = barred;
            ShownChance = chance;
            string percent = chance.String(0);
            ChanceText = chance > 0f ? $"{Localizer.Token(GameText.InterceptChance)} {percent}%" : "";
            Action.Tooltip = barred ? GameText.TroopsLandOnlyWhereAtWar
                           : chance > 0f ? CombatScreen.TipWithInterceptChance(GameText.LandSquadTip, percent) : GameText.LandSquadTip;
        }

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
