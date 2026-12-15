using System;
using System.Collections.Generic;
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
    public sealed class ArmoryRefitScreen : GameScreen
    {
        readonly ArmoryScreen Screen;
        readonly TroopDesign Design;
        readonly Empire Player;
        readonly bool Vehicles;
        ScrollList<RefitRow> Rows;
        readonly Array<RefitRow> TypeRows = new();
        RectF ListRect;
        string Note;
        int NoteLines;
        string Title;
        string TotalsText;
        UIButton RefitButton;
        UIButton CancelButton;
        static readonly GameText[] Columns = { GameText.RefitColumnSquads, GameText.RefitColumnNow, GameText.RefitColumnLater, GameText.Cost };
        static readonly Color BoxColor = new(96, 81, 49);
        static readonly Color TypeRowFill = new(40, 34, 22);
        static readonly Color ColumnColor = new(255, 220, 140);
        const float RowHeight = 30f;
        const float ColumnWidth = 66f;

        public ArmoryRefitScreen(ArmoryScreen screen, TroopDesign design) : base(screen, toPause: null)
        {
            Screen = screen;
            Design = design;
            Player = screen.Player;
            Vehicles = ResourceManager.GetTroopTemplate(design.Troop, out Troop body) && body.IsVehicle;
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
        }

        internal sealed class RefitRow : ScrollListItem<RefitRow>
        {
            readonly ArmoryRefitScreen Popup;
            public readonly RefitRow TypeRow;
            public readonly string Body;
            public readonly string ShownName;
            public readonly Array<Troop> Squads = new();
            public readonly Array<RefitRow> Designs = new();
            public int Now;
            public int Later;
            public float Cost;
            public float NowCost;
            public bool Ticked;
            string Shown;
            string[] Values;
            public bool IsType => TypeRow == null;
            Graphics.Font Font => IsType ? Fonts.Arial12Bold : Fonts.Arial12;
            float TextOffset => IsType ? 48f : 48f + RowHeight + 4f;

            public RefitRow(ArmoryRefitScreen popup, string body, string label, RefitRow typeRow)
            {
                Popup = popup;
                Body = body;
                ShownName = label;
                TypeRow = typeRow;
            }

            public void Add(Troop squad, bool now, float cost)
            {
                Squads.Add(squad);
                if (now)
                {
                    ++Now;
                    NowCost += cost;
                }
                else
                {
                    ++Later;
                }
                Cost += cost;
            }

            internal string ShownForTesting => Shown;
            internal float TextXForTesting => Popup.ListRect.X + TextOffset;

            public void Prepare()
            {
                Shown = Fit(Font, ShownName, Popup.ColumnX(0) - 8f - (Popup.ListRect.X + TextOffset));
                Values = new[] { Squads.Count.ToString(), Now.ToString(), Later.ToString(), Cost.String(0) };
            }

            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                if (IsType)
                    batch.FillRectangle(Rect, TypeRowFill);
                base.Draw(batch, elapsed);
                Graphics.Font font = Font;
                float boxX = X + (IsType ? 8f : 28f);
                DrawBox(batch, new Rectangle((int)boxX, (int)(CenterY - 6f), 12, 12), Ticked);
                if (!IsType && Squads.Count > 0)
                {
                    int size = (int)Height - 2;
                    Squads[0].Draw(Popup.Screen.ParentUniverse.UState, batch, new Rectangle((int)(X + 48f), (int)Y + 1, size, size));
                }
                float textY = CenterY - font.LineSpacing / 2f;
                batch.DrawString(font, Shown, X + TextOffset, textY, Colors.Cream);
                for (int c = 0; c < Values.Length; ++c)
                    batch.DrawString(font, Values[c], Popup.ColumnX(c), textY, Colors.Cream);
            }
        }

        static string Fit(Graphics.Font font, string text, float width)
        {
            if (font.TextWidth(text) <= width)
                return text;
            for (int n = text.Length - 1; n > 0; --n)
            {
                string cut = text.Substring(0, n) + "...";
                if (font.TextWidth(cut) <= width)
                    return cut;
            }
            return "...";
        }

        static void DrawBox(SpriteBatch batch, Rectangle box, bool ticked)
        {
            batch.DrawRectangle(box, BoxColor);
            if (ticked)
                batch.Draw(ResourceManager.Texture("NewUI/Checkmark10x"), box.Bevel(-1), Color.White);
        }

        float ColumnX(int column) => ListRect.Right - 24f - (4 - column) * ColumnWidth;

        public override void LoadContent()
        {
            RemoveAll();
            Rect = new(ScreenWidth / 2 - 330, ScreenHeight / 2 - 290, 660, 580);
            Note = Fonts.Arial12.ParseText(Localizer.Token(GameText.RefitSquadsNote), Width - 40);
            NoteLines = Note.Split('\n').Length;
            float listTop = Y + 56 + NoteLines * Fonts.Arial12.LineSpacing + 30;
            ListRect = new RectF(X + 16, listTop, Width - 32, Bottom - 90 - listTop);
            Rows = Add(new ScrollList<RefitRow>(ListRect, (int)RowHeight));
            Rows.EnableItemHighlight = true;
            Rows.OnClick = Toggle;
            RefitButton = ButtonMedium(Right - 296, Bottom - 44, GameText.RefitSquads, b => Refit());
            CancelButton = ButtonMedium(Right - 148, Bottom - 44, GameText.Cancel, b => ExitScreen());
            Title = string.Format(Localizer.Token(Vehicles ? GameText.RefitVehiclesTitle : GameText.RefitInfantryTitle), Design.Name);
            Fill();
            base.LoadContent();
        }

        void Fill()
        {
            TypeRows.Clear();
            Rows.Reset();
            var designs = new Map<string, RefitRow>();
            Array<SquadForRefit> squads = Player.SquadsForRefit(Design);
            for (int i = 0; i < squads.Count; ++i)
            {
                Troop squad = squads[i].Squad;
                RefitRow type = TypeRows.Find(t => t.Body == squad.Name);
                if (type == null)
                {
                    type = new RefitRow(this, squad.Name, squad.DisplayNameEmpire(Player), null);
                    TypeRows.Add(type);
                }
                string label = DesignLabel(squad);
                if (!designs.TryGetValue(squad.Name + "\n" + label, out RefitRow row))
                {
                    row = new RefitRow(this, squad.Name, label, type);
                    designs[squad.Name + "\n" + label] = row;
                    type.Designs.Add(row);
                }
                float cost = Player.TroopRefitCost(squad, Design);
                row.Add(squad, squads[i].Now, cost);
                type.Add(squad, squads[i].Now, cost);
            }
            TypeRows.Sort(t => t.ShownName);
            for (int t = 0; t < TypeRows.Count; ++t)
            {
                RefitRow type = TypeRows[t];
                type.Designs.Sort(d => d.ShownName);
                Rows.AddItem(type);
                for (int d = 0; d < type.Designs.Count; ++d)
                {
                    RefitRow row = type.Designs[d];
                    row.Ticked = AllMarked(row.Squads);
                    row.Prepare();
                    Rows.AddItem(row);
                }
                type.Ticked = AllTicked(type.Designs);
                type.Prepare();
            }
            UpdateTotals();
        }

        void UpdateTotals()
        {
            Totals(out int now, out int later, out float cost);
            TotalsText = string.Format(Localizer.Token(GameText.RefitTotals), now, later, cost.String(0));
        }

        bool AllMarked(Array<Troop> squads)
        {
            for (int i = 0; i < squads.Count; ++i)
                if (squads[i].RefitTo != Design.Name)
                    return false;
            return true;
        }

        static bool AllTicked(Array<RefitRow> rows)
        {
            for (int i = 0; i < rows.Count; ++i)
                if (!rows[i].Ticked)
                    return false;
            return true;
        }

        string DesignLabel(Troop squad)
        {
            if (squad.Design == Design.Name)
                return string.Format(Localizer.Token(GameText.RefitEarlierGear), squad.Design);
            return squad.Design ?? squad.DisplayNameEmpire(Player);
        }

        void Toggle(RefitRow row)
        {
            bool ticked = !row.Ticked;
            if (row.IsType)
            {
                row.Ticked = ticked;
                for (int d = 0; d < row.Designs.Count; ++d)
                    row.Designs[d].Ticked = ticked;
            }
            else
            {
                row.Ticked = ticked;
                row.TypeRow.Ticked = AllTicked(row.TypeRow.Designs);
            }
            UpdateTotals();
            GameAudio.AcceptClick();
        }

        void Totals(out int now, out int later, out float cost)
        {
            now = later = 0;
            cost = 0f;
            for (int t = 0; t < TypeRows.Count; ++t)
            {
                Array<RefitRow> designs = TypeRows[t].Designs;
                for (int d = 0; d < designs.Count; ++d)
                {
                    RefitRow row = designs[d];
                    if (!row.Ticked)
                        continue;
                    now += row.Now;
                    later += row.Later;
                    cost += row.NowCost;
                }
            }
        }

        void Refit()
        {
            var marked = new Array<Troop>();
            var cleared = new Array<Troop>();
            for (int t = 0; t < TypeRows.Count; ++t)
            {
                Array<RefitRow> designs = TypeRows[t].Designs;
                for (int d = 0; d < designs.Count; ++d)
                    (designs[d].Ticked ? marked : cleared).AddRange(designs[d].Squads);
            }
            Empire player = Player;
            string design = Design.Name;
            Screen.ParentUniverse.RunOnSimThread(() =>
            {
                player.SetRefitMarks(marked, cleared, design);
                player.StartMarkedRefits();
            });
            GameAudio.AcceptClick();
            ExitScreen();
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            batch.FillRectangle(Rect, new Color(16, 18, 24));
            batch.DrawRectangle(Rect, new Color(230, 180, 60), 2);
            batch.DrawString(Fonts.Arial20Bold, Title, X + 16, Y + 12, Colors.Cream);
            batch.DrawString(Fonts.Arial12, Note, X + 16, Y + 46, Color.Gray);
            float headY = ListRect.Y - 22;
            batch.DrawString(Fonts.Arial12Bold, Localizer.Token(GameText.RefitColumnType), ListRect.X + 48, headY, ColumnColor);
            for (int c = 0; c < Columns.Length; ++c)
                batch.DrawString(Fonts.Arial12Bold, Localizer.Token(Columns[c]), ColumnX(c), headY, ColumnColor);
            if (TypeRows.Count == 0)
                batch.DrawString(Fonts.Arial12, Localizer.Token(GameText.RefitNoSquads), ListRect.X + 12, ListRect.Y + 12, Color.Gray);
            batch.DrawLine(new Vector2(X + 12, Bottom - 84), new Vector2(Right - 12, Bottom - 84), BoxColor);
            batch.DrawString(Fonts.Arial12, TotalsText, X + 16, Bottom - 74, Colors.Cream);
            base.Draw(batch, elapsed);
            batch.SafeEnd();
        }

        internal IReadOnlyList<RefitRow> RowsForTesting => Rows.AllEntries;
        internal UIButton RefitButtonForTesting => RefitButton;
        internal string TotalsTextForTesting => TotalsText;
        internal UIButton CancelButtonForTesting => CancelButton;
        internal float ColumnXForTesting(int column) => ColumnX(column);
        internal void ToggleForTesting(RefitRow row) => Toggle(row);
        internal void RefitForTesting() => Refit();
        internal void TotalsForTesting(out int now, out int later, out float cost) => Totals(out now, out later, out cost);
    }
}
