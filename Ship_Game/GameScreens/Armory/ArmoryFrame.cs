using System;
using SDGraphics;
using SDUtils;
using Ship_Game.UI;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public enum ArmoryPage
    {
        TroopDesigns,
        BuildingWeapons,
        TroopDoctrine,
    }

    public static class ArmoryFrame
    {
        public const float SideWidth = 320f;
        public const float Top = 134f;
        public const float Margin = 5f;
        const int TitleTop = 44;
        const int TitleHeight = 80;
        const float TopBarGap = 12f;
        const float TabGap = 6f;
        const float TabsRightInset = 28f;
        public static float Bottom(GameScreen screen) => screen.ScreenHeight - 70f;
        public static float MiddleX => Margin + SideWidth + 10f;
        public static float MiddleWidth(GameScreen screen) => screen.ScreenWidth - 2f * MiddleX;
        public static float RightX(GameScreen screen) => screen.ScreenWidth - SideWidth - Margin;
        static readonly GameText[] PageTitles = { GameText.TroopDesigns, GameText.BuildingWeapons, GameText.TroopDoctrine };
        static readonly GameText[] PageTips = { GameText.TroopDesignsTip, GameText.OpenBuildingWeaponsTip, GameText.OpenTroopDoctrineTip };

        public static Rectangle TitleRect(GameScreen screen)
        {
            int right = (int)(EmpireUIOverlay.MainMenuButtonX(screen.ScreenWidth) - TopBarGap);
            return new Rectangle(2, TitleTop, right - 2, TitleHeight);
        }

        public static Array<UIButton> AddTo(GameScreen screen, ArmoryPage page, Action<ArmoryPage> open)
        {
            Rectangle title = TitleRect(screen);
            screen.Add(new Menu2(title));
            SubTexture tabLook = UIButton.StyleTexture();
            float total = PageTitles.Length * tabLook.Width + (PageTitles.Length - 1) * TabGap;
            float x = title.Right - TabsRightInset - total;
            float y = title.Y + (title.Height - tabLook.Height) / 2f;
            var tabs = new Array<UIButton>();
            for (int i = 0; i < PageTitles.Length; ++i)
            {
                var shown = (ArmoryPage)i;
                UIButton tab = screen.Add(new UIButton(shown == page ? ButtonStyle.Military : ButtonStyle.Default, PageTitles[i]));
                tab.Pos = new Vector2(x + i * (tabLook.Width + TabGap), y);
                tab.Tooltip = PageTips[i];
                if (shown == page)
                {
                    tab.Hover = tab.Normal;
                    tab.Pressed = tab.Normal;
                    tab.ClickSfx = null;
                }
                else
                {
                    tab.OnClick = b => open(shown);
                }
                tabs.Add(tab);
            }
            var label = new Rectangle(title.X, title.Y, (int)x - title.X, title.Height);
            screen.Add(new UILabel(label, GameText.Armory, Fonts.Laserian14, Colors.Cream) { TextAlign = TextAlign.Center });
            screen.Add(new CloseButton(screen.ScreenWidth - 27, 75));
            return tabs;
        }
    }
}
