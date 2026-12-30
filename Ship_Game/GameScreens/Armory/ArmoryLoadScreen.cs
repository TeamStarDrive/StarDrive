using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmoryLoadScreen : GameScreen
    {
        readonly ArmoryScreen Screen;
        UITextEntry Filter;
        string DefaultFilterText;
        ScrollList<LoadItem> Designs;
        TroopInfoOverlayComponent Overlay;
        TroopDesign Selected;
        const int MessageWidth = 540;

        public ArmoryLoadScreen(ArmoryScreen screen) : base(screen, toPause: null)
        {
            Screen = screen;
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
        }

        sealed class LoadItem : ScrollListItem<LoadItem>
        {
            readonly ArmoryLoadScreen Screen;
            public readonly TroopDesign Design;
            public readonly bool CanBuild;
            readonly GameText? WhyNot;
            string Strength;
            float StrengthWidth;
            string Kind;

            public LoadItem(ArmoryLoadScreen screen, string header) : base(header)
            {
                Screen = screen;
            }

            public LoadItem(ArmoryLoadScreen screen, TroopDesign design)
            {
                Screen = screen;
                Design = design;
                CanBuild = screen.Screen.Player.CanBuildTroopDesign(design);
                WhyNot = WhyNotBuildable(design, screen.Screen.Player);
                if (design.IsPlayerDesign)
                    AddCancel(new(-30, 0), GameText.DeleteTroopDesignTip, () => Screen.PromptDelete(design));
            }

            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                base.Draw(batch, elapsed);
                if (Design == null)
                    return;
                batch.DrawString(Fonts.Arial12Bold, Design.Name, X + 10, Y + 4, CanBuild ? Screen.Screen.Player.EmpireColor : Color.Gray);
                if (Kind == null)
                {
                    Strength = StrengthText(Design, Screen.Screen.Player);
                    StrengthWidth = Strength.Length > 0 ? Fonts.Arial8Bold.TextWidth(Strength) + StrengthGap : 0f;
                    Kind = Design.IsPlayerDesign ? Localizer.Token(GameText.TroopDesignYours) : Localizer.Token(GameText.TroopDesignPremade);
                    if (WhyNot is GameText why)
                        Kind += "  " + Localizer.Token(why);
                }
                batch.DrawString(Fonts.Arial8Bold, Strength, X + 12, Y + 20, Color.Orange);
                batch.DrawString(Fonts.Arial8Bold, Kind, X + 12 + StrengthWidth, Y + 20, Color.DarkGray);
            }
        }

        internal const float StrengthGap = 8f;

        // a design's strength for the player, as the colony's build list shows it (4059)
        internal static string StrengthText(TroopDesign design, Empire player)
            => ResourceManager.TryCreateTroop(design, player, out Troop sample)
                ? string.Format(Localizer.Token(GameText.ShipStrengthShort), sample.StrDisplayFor(player))
                : "";

        public override void LoadContent()
        {
            RemoveAll();
            Rect = new(ScreenWidth / 2 - 250, ScreenHeight / 2 - 300, 500, 600);

            var listRect = new RectF(X + 20, Y + 60, Width - 40, Height - 80);
            var list = Add(new SubmenuScrollList<LoadItem>(listRect, GameText.AvailableDesigns));
            list.SetBackground(new Menu1(Rect));
            Designs = list.List;
            Designs.EnableItemHighlight = true;
            Designs.OnClick = item => Selected = item.Design;
            Designs.OnDoubleClick = item =>
            {
                Selected = item.Design;
                LoadSelected();
            };

            DefaultFilterText = Localizer.Token(GameText.ChooseATroopDesignToLoad);
            Filter = Add(new UITextEntry(X + 20, Y + 20, listRect.W - 120, Fonts.Arial20Bold, DefaultFilterText));
            Filter.AutoCaptureOnKeys = true;
            Filter.AutoCaptureLoseFocusTime = 0.5f;
            Filter.OnTextChanged = Fill;
            Filter.OnTextInputCapture = () =>
            {
                if (Filter.Text == DefaultFilterText)
                    Filter.Text = "";
            };

            ButtonSmall(listRect.Right - 88, Filter.Y - 2, GameText.Load, b => LoadSelected());
            Overlay = Add(new TroopInfoOverlayComponent(this, Screen.ParentUniverse.UState));
            Designs.OnHovered = item => Overlay.ShowToLeftOf(item?.Pos ?? Vector2.Zero, item?.Design);
            Fill(null);
            base.LoadContent();
        }

        internal static GameText? WhyNotBuildable(TroopDesign design, Empire player)
        {
            if (player.CanBuildTroopDesign(design))
                return null;
            return ResourceManager.TroopDesignCannotMove(design) ? GameText.TroopDesignCannotMove : GameText.TroopDesignNeedsResearch;
        }

        public static bool Shows(TroopDesign design, Empire player) => !design.IsAIDesign || player.CanBuildTroopDesign(design);

        void Fill(string filter)
        {
            if (filter == DefaultFilterText)
                filter = null;
            filter = filter?.ToLower();
            Selected = null;
            Designs.Reset();

            Array<Troop> bodies = Screen.Editor.Bodies();
            for (int b = 0; b < bodies.Count; ++b)
            {
                string body = bodies[b].Name;
                var designs = new Array<TroopDesign>();
                foreach (TroopDesign design in ResourceManager.TroopDesigns)
                {
                    if (design.Troop != body || !Shows(design, Screen.Player))
                        continue;
                    if (filter.NotEmpty() && !design.Name.ToLower().Contains(filter) && !body.ToLower().Contains(filter))
                        continue;
                    designs.Add(design);
                }
                if (designs.Count == 0)
                    continue;
                designs.Sort(d => (d.IsPlayerDesign ? "0" : "1") + d.Name);
                LoadItem group = Designs.AddItem(new LoadItem(this, body));
                for (int i = 0; i < designs.Count; ++i)
                    group.AddSubItem(new LoadItem(this, designs[i]));
                group.Expand(true);
            }
        }

        void PromptDelete(TroopDesign design)
        {
            if (Screen.Player.PlanetsBuildingTroopDesign(design.Name) is { Length: > 0 } planets)
            {
                RefuseDelete(string.Format(Localizer.Token(GameText.DesignInOurQueuesNoDelete), design.Name, planets));
                return;
            }
            if (Screen.Player.ShipDesignsNaming(design.Name) is { Length: > 0 } ships)
            {
                RefuseDelete(string.Format(Localizer.Token(GameText.TroopDesignInShipDesignsNoDelete), design.Name, ships));
                return;
            }
            if (Screen.Player.DoctrineSlotsHolding(design.Name, Screen.DoctrineDraft) is { Length: > 0 } slots)
            {
                RefuseDelete(string.Format(Localizer.Token(GameText.TroopDesignInDoctrineNoDelete), design.Name, slots));
                return;
            }
            ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.ConfirmDeleteDesign), design.Name),
                                                         width: MessageWidth)
            {
                Accepted = () =>
                {
                    if (ResourceManager.DeleteTroopDesign(design.Name))
                        GameAudio.EchoAffirmative();
                    else
                        GameAudio.NegativeClick();
                    Fill(Filter.Text);
                }
            });
        }

        void RefuseDelete(string why)
        {
            GameAudio.NegativeClick();
            ScreenManager.AddScreen(new MessageBoxScreen(this, why, MessageBoxButtons.Ok, MessageWidth));
        }

        void LoadSelected()
        {
            if (Selected == null)
            {
                GameAudio.NegativeClick();
                return;
            }
            GameAudio.AcceptClick();
            Screen.Edit(Selected);
            ExitScreen();
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            base.Draw(batch, elapsed);
            batch.SafeEnd();
        }
    }
}
