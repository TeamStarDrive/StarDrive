using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmorySaveScreen : GameScreen
    {
        readonly ArmoryScreen Screen;
        UITextEntry NameEntry;
        ScrollList<SavedDesignItem> Designs;
        TroopInfoOverlayComponent Overlay;
        const int MessageWidth = 540;

        public ArmorySaveScreen(ArmoryScreen screen) : base(screen, toPause: null)
        {
            Screen = screen;
            Rect = new Rectangle(ScreenWidth / 2 - 250, ScreenHeight / 2 - 300, 500, 600);
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
        }

        sealed class SavedDesignItem : ScrollListItem<SavedDesignItem>
        {
            public readonly TroopDesign Design;
            readonly bool CanBuild;
            readonly Empire Player;
            string Strength;
            float StrengthWidth;
            string Kind;

            public SavedDesignItem(TroopDesign design, bool canBuild, Empire player)
            {
                Design = design;
                CanBuild = canBuild;
                Player = player;
            }

            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                base.Draw(batch, elapsed);
                batch.DrawString(Fonts.Arial12Bold, Design.Name, X + 6, Y + 4, CanBuild ? Colors.Cream : Color.Gray);
                if (Kind == null)
                {
                    Strength = ArmoryLoadScreen.StrengthText(Design, Player);
                    StrengthWidth = Strength.Length > 0 ? Fonts.Arial8Bold.TextWidth(Strength) + ArmoryLoadScreen.StrengthGap : 0f;
                    Kind = Design.IsPlayerDesign ? Design.Troop : $"{Design.Troop}  {Localizer.Token(GameText.ReservedDesignNameLabel)}";
                }
                batch.DrawString(Fonts.Arial8Bold, Strength, X + 8, Y + 20, Color.Orange);
                batch.DrawString(Fonts.Arial8Bold, Kind, X + 8 + StrengthWidth, Y + 20, Design.IsPlayerDesign ? Color.Green : Color.IndianRed);
            }
        }

        public override void LoadContent()
        {
            var bkg = new RectF(Rect.X + 20, Rect.Y + 20, Rect.Width - 40, 80);
            Submenu background = Add(new Submenu(bkg, GameText.SaveTroopDesign));
            background.SetBackground(new Menu1(Rect));

            var listRect = new RectF(background.X, background.Y + 90, background.Width, Rect.Height - background.Height - 50);
            var list = Add(new SubmenuScrollList<SavedDesignItem>(listRect, GameText.SimilarDesignNames));
            Designs = list.List;
            Designs.EnableItemHighlight = true;
            Designs.OnClick = item => NameEntry.Text = item.Design.Name;

            NameEntry = Add(new UITextEntry(background.Pos + new Vector2(20, 40), GameText.DesignName));
            NameEntry.Text = Screen.Editor.Design.Name;
            NameEntry.Color = Colors.Cream;
            NameEntry.OnTextChanged = ShowSimilar;
            ShowSimilar(NameEntry.Text);

            ButtonSmall(background.Right - 88, NameEntry.Y - 2, GameText.Save, b => TrySave());
            Overlay = Add(new TroopInfoOverlayComponent(this, Screen.ParentUniverse.UState));
            Designs.OnHovered = item => Overlay.ShowToLeftOf(item?.Pos ?? Vector2.Zero, item?.Design);
            base.LoadContent();
        }

        public static bool ListsAsSimilar(TroopDesign design, string body, Empire player, string filter)
            => design.Troop == body && ArmoryLoadScreen.Shows(design, player) && design.Name.ToLower().Contains(filter);

        void ShowSimilar(string name)
        {
            string filter = (name ?? "").ToLower();
            var items = new Array<SavedDesignItem>();
            foreach (TroopDesign design in ResourceManager.TroopDesigns)
                if (ListsAsSimilar(design, Screen.Editor.Body.Name, Screen.Player, filter))
                    items.Add(new SavedDesignItem(design, Screen.Player.CanBuildTroopDesign(design), Screen.Player));
            items.Sort(i => i.Design.Name);
            Designs.SetItems(items);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            base.Draw(batch, elapsed);
            batch.SafeEnd();
        }

        void Message(string text)
        {
            GameAudio.NegativeClick();
            ScreenManager.AddScreen(new MessageBoxScreen(this, text, MessageBoxButtons.Ok, MessageWidth));
        }

        void TrySave()
        {
            NameEntry.StopInput();
            string name = NameEntry.Text;
            if (name.IsEmpty())
            {
                Message(Localizer.Token(GameText.EnterDesignName));
                return;
            }

            TroopDesign existing = null;
            foreach (TroopDesign design in ResourceManager.TroopDesigns)
                if (string.Equals(design.Name, name, StringComparison.OrdinalIgnoreCase))
                    existing = design;

            if (existing != null && !existing.IsPlayerDesign)
            {
                Message(string.Format(Localizer.Token(GameText.TroopDesignNameReserved), name));
                return;
            }
            if (!ResourceManager.IsUsableTroopDesignName(name))
            {
                Message(string.Format(Localizer.Token(GameText.TroopDesignNameUnusable), name));
                return;
            }
            if (existing != null)
            {
                GameAudio.NegativeClick();
                ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.OverwriteDesignQuestion), name),
                                                             width: MessageWidth)
                {
                    Accepted = () => Save(name)
                });
                return;
            }
            Save(name);
        }

        void Save(string name)
        {
            Screen.Editor.SetName(name);
            if (!Screen.Editor.Save())
            {
                Screen.OnDesignChanged();
                Message(string.Format(Localizer.Token(GameText.TroopDesignNotSaved), name));
                return;
            }
            GameAudio.AffirmativeClick();
            Empire player = Screen.Player;
            string saved = Screen.Editor.Design.Name;
            Screen.ParentUniverse.RunOnSimThread(() => player.RepriceQueuedTroopDesign(saved));
            Screen.OnDesignChanged();
            ExitScreen();
        }
    }
}
