using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public readonly struct DoctrineSlot : IEquatable<DoctrineSlot>
    {
        public readonly bool Garrison;
        public readonly bool Vehicles;
        public readonly int Index;

        public DoctrineSlot(bool garrison, bool vehicles, int index)
        {
            Garrison = garrison;
            Vehicles = vehicles;
            Index = index;
        }

        public static readonly DoctrineSlot None = new(false, false, -1);

        public bool IsNone => Index < 0;

        public bool Equals(DoctrineSlot other) => Garrison == other.Garrison && Vehicles == other.Vehicles && Index == other.Index;
        public override bool Equals(object obj) => obj is DoctrineSlot other && Equals(other);
        public override int GetHashCode() => (Garrison ? 1 : 0) + (Vehicles ? 2 : 0) + 4 * (Index + 1);
    }

    public sealed class TroopDoctrineScreen : GameScreen
    {
        public const int ShipsTab = 0;
        public const int GarrisonTab = 1;
        public const int TroopsTab = 0;
        public const int VehiclesTab = 1;
        const float Top = 100f;
        const float SideWidth = 320f;
        const float TabsHeight = 40f;
        const float ColumnHeader = 24f;
        const float RowHeight = 80f;
        const float NumbersWidth = 170f;
        static readonly Color PictureFill = new(14, 18, 28);
        static readonly Color SlotEdge = new(80, 90, 110);

        readonly ArmoryScreen Armory;
        public readonly Empire Player;
        TroopDoctrine Edited;
        TroopDoctrine Current;
        SubmenuScrollList<DoctrineDesignItem> DesignPanel;
        Submenu SlotsPanel;
        ScrollList<DoctrineStatsItem> StatsList;
        FloatSlider VehicleShare;
        RectF ActiveRect;
        RectF StatsRect;
        RectF SlotsRect;
        RectF NoteRect;
        string[] Note = Empty<string>.Array;
        string[] GarrisonNote = Empty<string>.Array;
        UIButton ExecuteButton;
        UIButton CancelButton;
        DoctrineDesignItem HeldItem;
        TroopDesign HoveredDesign;
        DoctrineSlot HoveredSlot = DoctrineSlot.None;
        Array<DoctrineRefit> Refits = new();
        float RefitCost;
        int RefitShips;
        int UnmarkedRefits;
        float StatsTimer;
        volatile bool Executing;
        Planet PlanetToView;

        public TroopDoctrineScreen(ArmoryScreen armory) : base(armory, toPause: null)
        {
            Armory = armory;
            Player = armory.Player;
            Name = "TroopDoctrineScreen";
            TransitionOnTime = 0.25f;
            Current = Player.CurrentDoctrine();
            Edited = Current.Clone();
        }

        public override void LoadContent()
        {
            RemoveAll();
            float bottom = ScreenHeight - 70f;
            var listRect = new RectF(5, Top, SideWidth, (bottom - Top) * 0.55f);
            ActiveRect = new RectF(5, listRect.Bottom + 10, SideWidth, bottom - listRect.Bottom - 10);
            Add(new Submenu(ActiveRect, GameText.ArmoryActiveItem)).SetBackground(Colors.TransparentBlackFill);
            DesignPanel = Add(new SubmenuScrollList<DoctrineDesignItem>(listRect, new LocalizedText[] { GameText.Troops, GameText.Vehicles }, 40));
            DesignPanel.SetBackground(Colors.TransparentBlackFill);
            ScrollList<DoctrineDesignItem> list = DesignPanel.List;
            list.EnableItemHighlight = true;
            list.OnClick = item => HeldItem = item.Setting != null ? item : null;
            list.OnDoubleClick = OnDesignDoubleClicked;
            list.OnHovered = item => HoveredDesign = item?.Shown;
            DesignPanel.OnTabChange = _ => FillDesigns();
            DesignPanel.SelectedIndex = TroopsTab;
            FillDesigns();

            float rightX = ScreenWidth - SideWidth - 5;
            StatsRect = new RectF(rightX, Top, SideWidth, bottom - Top);
            Add(new Submenu(StatsRect, GameText.Statistics)).SetBackground(Colors.TransparentBlackFill);
            StatsList = Add(new ScrollList<DoctrineStatsItem>(new RectF(rightX + 8, Top + 106, SideWidth - 16, bottom - Top - 114), 50));
            StatsList.EnableItemHighlight = true;
            StatsList.OnClick = item =>
            {
                if (item.Planet != null)
                    ViewColony(item.Planet);
            };

            float midX = SideWidth + 15;
            float midWidth = ScreenWidth - 2 * (SideWidth + 15);
            float width = Math.Min(1000f, midWidth);
            float height = TabsHeight + ColumnHeader + TroopDoctrine.Slots * RowHeight + 10;
            SlotsRect = new RectF(midX + (midWidth - width) / 2f, Top + 50, width, height);
            SlotsPanel = Add(new Submenu(SlotsRect, new LocalizedText[] { GameText.Ships, GameText.DoctrineGarrisonTab }));
            SlotsPanel.SetBackground(Colors.TransparentBlackFill);
            SlotsPanel.OnTabChange = _ => OnSlotsTabChanged();

            RectF share = SlotRect(new DoctrineSlot(true, true, 0));
            VehicleShare = Add(new FloatSlider(SliderStyle.Percent, new Rectangle((int)share.X + 6, (int)(share.Bottom + 24), 360, 40),
                                               GameText.GarrisonVehicleShare, 0f, 1f, Edited.GarrisonVehiclePercent / 100f));
            VehicleShare.Step = TroopDoctrine.GarrisonVehiclePercentStep / 100f;
            VehicleShare.OnChange = s => SetVehicleShare((int)Math.Round(s.AbsoluteValue * 100f));

            float buttonsY = SlotsRect.Bottom + 16f;
            ExecuteButton = ButtonMedium(0, 0, GameText.ExecuteBuildingWeapons, b => Execute());
            CancelButton = ButtonMedium(0, 0, GameText.Cancel, b => CancelEdits());
            CancelButton.Tooltip = GameText.CancelDoctrineTip;
            ExecuteButton.Pos = new Vector2(ScreenWidth / 2f - ExecuteButton.Width - 8f, buttonsY);
            CancelButton.Pos = new Vector2(ScreenWidth / 2f + 8f, buttonsY);
            NoteRect = new RectF(SlotsRect.X, buttonsY + ExecuteButton.Height + 12f, SlotsRect.W, bottom - buttonsY - ExecuteButton.Height - 12f);
            Note = Fonts.Arial12Bold.ParseText(Localizer.Token(GameText.DoctrineNote), NoteRect.W).Split('\n');
            GarrisonNote = Fonts.Arial12Bold.ParseText(Localizer.Token(GameText.GarrisonNote), NoteRect.W).Split('\n');

            CloseButton(ScreenWidth - 27, 75);
            base.LoadContent();
            SlotsPanel.SelectedIndex = ShipsTab;
        }

        void FillDesigns()
        {
            ScrollList<DoctrineDesignItem> list = DesignPanel.List;
            bool vehicles = DesignPanel.SelectedIndex == VehiclesTab;
            list.Reset();
            DoctrineDesignItem automatic = list.AddItem(new DoctrineDesignItem(this, Localizer.Token(GameText.Automatic)));
            for (int focus = 0; focus < Empire.AutomaticSettings.Length; ++focus)
                automatic.AddSubItem(new DoctrineDesignItem(this, Empire.AutomaticSettings[focus], vehicles));
            automatic.Expand(true);

            IReadOnlyList<Troop> unlocked = Player.GetUnlockedTroops();
            var bodies = new Array<Troop>();
            for (int i = 0; i < unlocked.Count; ++i)
                if (unlocked[i].IsVehicle == vehicles && ResourceManager.PremadeTroopDesign(unlocked[i].Name) is { IsCreature: false })
                    bodies.Add(unlocked[i]);
            bodies.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            for (int b = 0; b < bodies.Count; ++b)
            {
                Array<TroopDesign> designs = Player.BuildListTroopDesigns(bodies[b].Name, withObsolete: false);
                DoctrineDesignItem header = null;
                for (int i = 0; i < designs.Count; ++i)
                {
                    if (designs[i].IsAutomatic || !Player.FitsDoctrine(designs[i], vehicles))
                        continue;
                    header ??= list.AddItem(new DoctrineDesignItem(this, bodies[b].Name));
                    header.AddSubItem(new DoctrineDesignItem(this, designs[i].Name, vehicles));
                }
                header?.Expand(true);
            }
        }

        void OnSlotsTabChanged()
        {
            bool garrison = SlotsPanel.SelectedIndex == GarrisonTab;
            VehicleShare.Visible = garrison;
            HeldItem = null;
            UpdateStatistics();
        }

        public bool ShowsGarrison => SlotsPanel.SelectedIndex == GarrisonTab;

        public static string SettingName(string setting)
        {
            int focus = Array.IndexOf(Empire.AutomaticSettings, setting);
            return focus >= 0 ? Localizer.Token(AutomaticNames[focus]) : setting;
        }

        static readonly GameText[] AutomaticNames = { GameText.BalancedAutomatic, GameText.InfantryAutomatic, GameText.VehicleAutomatic };
        public static readonly GameText[] AutomaticTips = { GameText.DoctrineBalancedTip, GameText.DoctrineInfantryTip, GameText.DoctrineVehicleTip };

        public static string SettingAt(TroopDoctrine doctrine, DoctrineSlot slot)
            => slot.Garrison ? doctrine.Garrison(slot.Vehicles) : doctrine.Column(slot.Vehicles)[slot.Index];

        static void SetSettingAt(TroopDoctrine doctrine, DoctrineSlot slot, string setting)
        {
            if (!slot.Garrison)
                doctrine.Column(slot.Vehicles)[slot.Index] = setting;
            else if (slot.Vehicles)
                doctrine.GarrisonVehicles = setting;
            else
                doctrine.GarrisonInfantry = setting;
        }

        public bool Uses(string setting, bool vehicles)
        {
            if (ShowsGarrison)
                return Edited.Garrison(vehicles) == setting;
            return Array.IndexOf(Edited.Column(vehicles), setting) >= 0;
        }

        public bool HasUnexecutedChanges => !Edited.SameAs(Current);

        public bool CanExecute => !Executing && (HasUnexecutedChanges || UnmarkedRefits > 0);

        public bool SetSlot(DoctrineSlot slot, string setting)
        {
            bool fits = !slot.IsNone && Player.IsDoctrineSettingValid(setting, slot.Vehicles);
            if (fits)
                SetSettingAt(Edited, slot, setting);
            Edits(fits);
            return fits;
        }

        void SetVehicleShare(int percent)
        {
            if (Edited.GarrisonVehiclePercent == percent)
                return;
            Edited.GarrisonVehiclePercent = percent;
            UpdateStatistics();
        }

        void Edits(bool done)
        {
            UpdateStatistics();
            if (done)
                GameAudio.AcceptClick();
            else
                GameAudio.NegativeClick();
        }

        public void Execute()
        {
            if (!CanExecute)
            {
                GameAudio.NegativeClick();
                return;
            }
            Empire player = Player;
            TroopDoctrine doctrine = Edited.Clone();
            Executing = true;
            Armory.ParentUniverse.RunOnSimThread(() =>
            {
                try
                {
                    player.ExecuteDoctrine(doctrine);
                    player.StartMarkedRefits();
                }
                finally
                {
                    Executing = false;
                }
            });
            Current = Player.Filled(doctrine);
            Edited = Current.Clone();
            StatsTimer = 0f;
            GameAudio.AcceptClick();
        }

        public void CancelEdits()
        {
            if (!HasUnexecutedChanges)
            {
                GameAudio.NegativeClick();
                return;
            }
            Edited = Current.Clone();
            VehicleShare.AbsoluteValue = Edited.GarrisonVehiclePercent / 100f;
            Edits(true);
        }

        void OnDesignDoubleClicked(DoctrineDesignItem item)
        {
            HeldItem = null;
            if (item.Setting == null)
                return;
            bool vehicles = item.Vehicles;
            bool fits = Player.IsDoctrineSettingValid(item.Setting, vehicles);
            if (fits)
            {
                if (ShowsGarrison)
                    SetSettingAt(Edited, new DoctrineSlot(true, vehicles, 0), item.Setting);
                else
                    for (int slot = 0; slot < TroopDoctrine.Slots; ++slot)
                        Edited.Column(vehicles)[slot] = item.Setting;
            }
            Edits(fits);
        }

        public RectF SlotRect(DoctrineSlot slot)
        {
            float top = SlotsRect.Y + TabsHeight;
            if (slot.Garrison)
                return new RectF(SlotsRect.X + 10, top + ColumnHeader + (slot.Vehicles ? RowHeight : 0f), SlotsRect.W - 20, RowHeight - 6);
            float columnWidth = (SlotsRect.W - 30f) / 2f;
            float x = SlotsRect.X + 10 + (slot.Vehicles ? columnWidth + 10 : 0f);
            return new RectF(x, top + ColumnHeader + slot.Index * RowHeight, columnWidth, RowHeight - 6);
        }

        IEnumerable<DoctrineSlot> ShownSlots()
        {
            if (ShowsGarrison)
            {
                yield return new DoctrineSlot(true, false, 0);
                yield return new DoctrineSlot(true, true, 0);
                yield break;
            }
            for (int v = 0; v < 2; ++v)
                for (int i = 0; i < TroopDoctrine.Slots; ++i)
                    yield return new DoctrineSlot(false, v == 1, i);
        }

        DoctrineSlot SlotAt(Vector2 at)
        {
            foreach (DoctrineSlot slot in ShownSlots())
                if (SlotRect(slot).HitTest(at))
                    return slot;
            return DoctrineSlot.None;
        }

        public void ViewColony(Planet p)
        {
            PlanetToView = p;
            ExitScreen();
        }

        public override bool HandleInput(InputState input)
        {
            if (HeldItem != null && input.RightMouseClick)
            {
                HeldItem = null;
                return true;
            }
            HoveredSlot = SlotAt(input.CursorPosition);
            if (!HoveredSlot.IsNone)
            {
                if (!HoveredSlot.Garrison)
                    ToolTip.CreateTooltip(string.Format(Localizer.Token(GameText.DoctrineSlotTip), HoveredSlot.Index + 1));
                if (input.LeftMouseClick && HeldItem != null)
                {
                    SetSlot(HoveredSlot, HeldItem.Setting);
                    return true;
                }
                if (input.RightMouseClick)
                {
                    SetSlot(HoveredSlot, HoveredSlot.Garrison ? Empire.BalancedAutomatic : Empire.DefaultSlotSetting(HoveredSlot.Index));
                    return true;
                }
            }
            return base.HandleInput(input);
        }

        public override void ExitScreen()
        {
            HeldItem = null;
            if (HasUnexecutedChanges)
            {
                MakeMessageBox(this, ExecuteAndLeave, Leave, GameText.DoctrineNotExecuted,
                               Localizer.Token(GameText.ExecuteBuildingWeapons), Localizer.Token(GameText.DiscardTroopDesign));
                return;
            }
            Leave();
        }

        void ExecuteAndLeave()
        {
            Execute();
            Leave();
        }

        void Leave()
        {
            Planet view = PlanetToView;
            PlanetToView = null;
            base.ExitScreen();
            if (view != null)
                Armory.LeaveToColony(view);
        }

        public override void Update(float fixedDeltaTime)
        {
            StatsTimer -= fixedDeltaTime;
            if (StatsTimer <= 0f)
                UpdateStatistics();
            ExecuteButton.Enabled = CanExecute;
            CancelButton.Enabled = HasUnexecutedChanges;
            base.Update(fixedDeltaTime);
        }

        void UpdateStatistics()
        {
            if (Executing)
            {
                StatsTimer = 0f;
                return;
            }
            StatsTimer = 0.5f;
            var stale = new Array<Troop>();
            Refits = Player.DoctrineRefits(Edited, stale);
            RefitCost = 0f;
            UnmarkedRefits = stale.Count;
            var ships = new HashSet<Ship>();
            var byDesign = new Map<string, DoctrineStatsItem>();
            var rows = new Array<DoctrineStatsItem>();
            for (int i = 0; i < Refits.Count; ++i)
            {
                DoctrineRefit refit = Refits[i];
                float cost = Player.TroopRefitCost(refit.Squad, refit.Design);
                RefitCost += cost;
                if (refit.Squad.RefitTo != Empire.RefitMarkOf(refit.Design))
                    ++UnmarkedRefits;
                bool newShip = ships.Add(refit.Ship);
                string design = refit.Ship.ShipData.Name;
                if (!byDesign.TryGetValue(design, out DoctrineStatsItem row))
                {
                    row = new DoctrineStatsItem(design);
                    byDesign[design] = row;
                    rows.Add(row);
                }
                row.Add(newShip, cost);
            }
            RefitShips = ships.Count;

            StatsList.Reset();
            if (ShowsGarrison)
            {
                foreach (Planet p in Player.GetPlanets())
                    if (p.AutoBuildTroops)
                        StatsList.AddItem(new DoctrineStatsItem(p, Player));
                if (StatsList.NumEntries == 0)
                    StatsList.AddItem(DoctrineStatsItem.NoteItem(Localizer.Token(GameText.NoAutoGarrisonPlanets)));
                return;
            }
            rows.Sort((a, b) => b.Squads != a.Squads ? b.Squads.CompareTo(a.Squads) : string.CompareOrdinal(a.Title, b.Title));
            for (int i = 0; i < rows.Count; ++i)
                StatsList.AddItem(rows[i]);
            if (rows.Count == 0)
                StatsList.AddItem(DoctrineStatsItem.NoteItem(Localizer.Token(GameText.NoDoctrineRefits)));
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            batch.FillRectangle(new RectF(0, 0, ScreenWidth, ScreenHeight), new Color(12, 16, 24));
            base.Draw(batch, elapsed);
            string title = Localizer.Token(GameText.TroopDoctrine);
            batch.DrawString(Fonts.Arial20Bold, title, ScreenWidth / 2f - Fonts.Arial20Bold.TextWidth(title) / 2f, Top + 10, Colors.Cream);
            if (ShowsGarrison)
                DrawGarrison(batch);
            else
                DrawShipSlots(batch);
            DrawTotals(batch);
            string[] note = ShowsGarrison ? GarrisonNote : Note;
            for (int i = 0; i < note.Length; ++i)
                batch.DrawString(Fonts.Arial12Bold, note[i], ScreenWidth / 2f - Fonts.Arial12Bold.TextWidth(note[i]) / 2f,
                                 NoteRect.Y + i * (Fonts.Arial12Bold.LineSpacing + 2), Color.LightGray);
            DrawActiveItem(batch);
            DrawHeldItem(batch);
            batch.SafeEnd();
        }

        void DrawShipSlots(SpriteBatch batch)
        {
            float top = SlotsRect.Y + TabsHeight;
            float columnWidth = (SlotsRect.W - 30f) / 2f;
            DrawColumnTitle(batch, GameText.InfantrySlots, SlotsRect.X + 14, top);
            DrawColumnTitle(batch, GameText.VehicleSlots, SlotsRect.X + 24 + columnWidth, top);
            foreach (DoctrineSlot slot in ShownSlots())
                DrawSlot(batch, slot);
        }

        static void DrawColumnTitle(SpriteBatch batch, GameText title, float x, float y)
            => batch.DrawString(Fonts.Arial12Bold, Localizer.Token(title), x, y + 4, Color.Gold);

        void DrawGarrison(SpriteBatch batch)
        {
            foreach (DoctrineSlot slot in ShownSlots())
                DrawSlot(batch, slot);
        }

        void DrawSlot(SpriteBatch batch, DoctrineSlot slot)
        {
            RectF row = SlotRect(slot);
            string setting = SettingAt(Edited, slot);
            TroopDesign pick = Player.DoctrinePick(setting, slot.Vehicles);
            bool changed = setting != SettingAt(Current, slot);
            bool automatic = Empire.IsAutomaticSetting(setting);
            batch.FillRectangle(row, new Color(20, 26, 38).Alpha(0.63f));
            batch.DrawRectangle(row, HeldItem != null && slot.Equals(HoveredSlot) ? Color.White : SlotEdge);

            float x = row.X + 8;
            string label = slot.Garrison ? Localizer.Token(slot.Vehicles ? GameText.Vehicles : GameText.Infantry) : (slot.Index + 1).ToString();
            batch.DrawString(Fonts.Arial14Bold, label, x, row.CenterY - Fonts.Arial14Bold.LineSpacing / 2f, Colors.Cream);
            x += slot.Garrison ? 80f : 22f;

            float side = row.H - 10f;
            var box = new RectF(x, row.Y + 5, side, side);
            batch.FillRectangle(box, PictureFill);
            batch.DrawRectangle(box, SlotEdge);
            if (pick != null && ResourceManager.GetTroopTemplate(pick.Troop, out Troop body))
                batch.Draw(body.IconTexture, box.Bevel(-3f), automatic ? new Color(200, 200, 200) : Color.White);

            float textX = box.Right + 10;
            float lineY = row.Y + 10f;
            batch.DrawString(Fonts.Arial14Bold, SettingName(setting), textX, lineY, changed ? Color.Gold : automatic ? Colors.Cream : Color.White);
            lineY += Fonts.Arial14Bold.LineSpacing + 2;
            if (automatic && pick != null)
            {
                batch.DrawString(Fonts.Arial12, pick.Name, textX, lineY, Color.Gray);
                lineY += Fonts.Arial12.LineSpacing + 1;
            }
            if (changed)
                batch.DrawString(Fonts.Arial10, string.Format(Localizer.Token(GameText.ShipsNowUse), SettingName(SettingAt(Current, slot))),
                                 textX, lineY, Color.Gold);
            if (pick != null)
                DrawNumbers(batch, pick, row.Right - NumbersWidth - 8, row.Y + (row.H - 36f) / 2f);
        }

        void DrawNumbers(SpriteBatch batch, TroopDesign design, float x, float y)
        {
            Player.DoctrineStrengths(design, out float soldiers, out float vehicles);
            void Row(GameText label, string value, float rowY)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), x, rowY, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, x + NumbersWidth - Fonts.Arial12Bold.TextWidth(value), rowY, Color.White);
            }
            Row(GameText.Strength, $"{soldiers.String(1)} / {vehicles.String(1)}", y);
            Row(GameText.Cost, Player.TroopDesignActualCost(design).String(0), y + 18);
        }

        void DrawTotals(SpriteBatch batch)
        {
            float y = StatsRect.Y + 34;
            void Row(GameText label, string value)
            {
                batch.DrawString(Fonts.Arial14Bold, Localizer.Token(label), StatsRect.X + 14, y, Colors.Cream);
                batch.DrawString(Fonts.Arial14Bold, value, StatsRect.Right - 14 - Fonts.Arial14Bold.TextWidth(value), y, Color.White);
                y += 22;
            }
            Row(GameText.ProductionCost, RefitCost.String(0));
            Row(GameText.ShipsToRefit, RefitShips.ToString());
            Row(GameText.SquadsToRefit, Refits.Count.ToString());
            batch.FillRectangle(new RectF(StatsRect.X + 10, StatsRect.Y + 101, StatsRect.W - 20, 1), ArmoryScreen.SeparatorColor);
        }

        void DrawActiveItem(SpriteBatch batch)
        {
            TroopDesign design = HoveredDesign;
            if (design == null && !HoveredSlot.IsNone)
                design = Player.DoctrinePick(SettingAt(Edited, HoveredSlot), HoveredSlot.Vehicles);
            if (design == null || !ResourceManager.GetTroopTemplate(design.Troop, out Troop body))
                return;
            float textX = ActiveRect.X + 12;
            float y = ActiveRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, design.Name, textX, y, Colors.Cream);
            y += 20;
            batch.DrawString(Fonts.Arial10, $"{body.Name}, {ArmoryBodyItem.UnitsLine(body)}", textX, y, Color.Gray);
            y += 18;
            string loadout = Fonts.Arial10.ParseText(design.LoadoutSummary(body.Figures, body.IsVehicle), ActiveRect.W - 24);
            batch.DrawString(Fonts.Arial10, loadout, textX, y, Color.LightGray);
            y += Fonts.Arial10.MeasureString(loadout).Y + 10;
            Player.DoctrineStrengths(design, out float soldiers, out float vehicles);
            void Row(GameText label, string value)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), textX, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, ActiveRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, Color.White);
                y += 22;
            }
            Row(GameText.StrengthVsSoldiersVehicles, $"{soldiers.String(1)} / {vehicles.String(1)}");
            Row(GameText.Cost, Player.TroopDesignActualCost(design).String(0));
        }

        void DrawHeldItem(SpriteBatch batch)
        {
            Vector2 at = Input.CursorPosition;
            if (HeldItem == null || DesignPanel.Rect.HitTest(at))
                return;
            TroopDesign design = HeldItem.Shown;
            var box = new RectF(at.X - 32f, at.Y - 32f, 64f, 64f);
            if (design != null && ResourceManager.GetTroopTemplate(design.Troop, out Troop body))
                batch.Draw(body.IconTexture, box, Color.White);
            string name = SettingName(HeldItem.Setting);
            batch.DrawString(Fonts.Arial12Bold, name, at.X - Fonts.Arial12Bold.TextWidth(name) / 2f, box.Bottom + 2f, Color.White);
        }

        internal TroopDoctrine EditedForTesting => Edited;
        internal DoctrineDesignItem HeldItemForTesting => HeldItem;
        internal SubmenuScrollList<DoctrineDesignItem> DesignPanelForTesting => DesignPanel;
        internal Submenu SlotsPanelForTesting => SlotsPanel;
        internal ScrollList<DoctrineStatsItem> StatsListForTesting => StatsList;
        internal UIButton ExecuteButtonForTesting => ExecuteButton;
        internal UIButton CancelButtonForTesting => CancelButton;
        internal FloatSlider VehicleShareForTesting => VehicleShare;
        internal bool ExecutingForTesting => Executing;
        internal int RefitShipsForTesting => RefitShips;
        internal int RefitSquadsForTesting => Refits.Count;
        internal float RefitCostForTesting => RefitCost;
    }

    public sealed class DoctrineDesignItem : ScrollListItem<DoctrineDesignItem>
    {
        const float PictureSide = 30f;
        readonly TroopDoctrineScreen Screen;
        public readonly string Setting;
        public readonly bool Vehicles;

        public DoctrineDesignItem(TroopDoctrineScreen screen, string header) : base(header)
        {
            Screen = screen;
        }

        public DoctrineDesignItem(TroopDoctrineScreen screen, string setting, bool vehicles)
        {
            Screen = screen;
            Setting = setting;
            Vehicles = vehicles;
        }

        public TroopDesign Shown => Setting != null ? Screen.Player.DoctrinePick(Setting, Vehicles) : null;

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            int focus = Setting != null ? Array.IndexOf(Empire.AutomaticSettings, Setting) : -1;
            if (Hovered && focus >= 0)
                ToolTip.CreateTooltip(TroopDoctrineScreen.AutomaticTips[focus]);
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (IsHeader || Setting == null)
                return;
            bool automatic = Empire.IsAutomaticSetting(Setting);
            TroopDesign design = Shown;
            if (design != null && ResourceManager.GetTroopTemplate(design.Troop, out Troop body))
                batch.Draw(body.IconTexture, new RectF(X + 4, Y + 5, PictureSide, PictureSide), automatic ? new Color(170, 170, 170) : Color.White);
            float textX = X + 4 + PictureSide + 6;
            string name = TroopDoctrineScreen.SettingName(Setting);
            Color color = Screen.Uses(Setting, Vehicles) ? Color.White : Colors.Cream;
            batch.DrawString(Fonts.Arial12Bold, name, textX, Y + 4, color);
            if (design == null || !ResourceManager.GetTroopTemplate(design.Troop, out Troop shown))
                return;
            string line = automatic ? design.Name : design.LoadoutSummary(shown.Figures, shown.IsVehicle);
            batch.DrawString(Fonts.Arial8Bold, Fonts.Arial8Bold.FitText(line, Width - (textX - X) - 8), textX + 1, Y + 21, Color.Gray);
        }
    }

    public sealed class DoctrineStatsItem : ScrollListItem<DoctrineStatsItem>
    {
        public readonly string Title;
        public readonly Planet Planet;
        readonly Empire Owner;
        readonly string Note;
        public int Ships { get; private set; }
        public int Squads { get; private set; }
        public float Cost { get; private set; }

        public DoctrineStatsItem(string shipDesign)
        {
            Title = shipDesign;
        }

        public DoctrineStatsItem(Planet planet, Empire owner)
        {
            Planet = planet;
            Owner = owner;
            Title = planet.Name;
        }

        DoctrineStatsItem(string note, bool isNote)
        {
            Note = note;
        }

        public static DoctrineStatsItem NoteItem(string note) => new(note, isNote: true);

        public void Add(bool newShip, float cost)
        {
            if (newShip)
                ++Ships;
            ++Squads;
            Cost += cost;
        }

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            if (Hovered && Planet != null)
                ToolTip.CreateTooltip(GameText.ViewColonyTip);
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (Note != null)
            {
                batch.DrawString(Fonts.Arial10, Fonts.Arial10.ParseText(Note, Width - 12), X + 6, Y + 8, Color.Gray);
                return;
            }
            if (Planet != null)
            {
                batch.Draw(Planet.PlanetTexture, new RectF(X + 4, Y + 5, 40, 40), Color.White);
                batch.DrawString(Fonts.Arial12Bold, Title, X + 52, Y + 6, Colors.Cream);
                int squads = 0, vehicles = 0;
                foreach (Troop squad in Planet.Troops.GetTroopsOf(Owner))
                {
                    ++squads;
                    if (squad.IsVehicle)
                        ++vehicles;
                }
                string line = string.Format(Localizer.Token(GameText.PlanetGarrisonLine), Planet.GarrisonSize, squads - vehicles, vehicles);
                batch.DrawString(Fonts.Arial10, line, X + 52, Y + 26, Color.Gray);
                return;
            }
            batch.DrawString(Fonts.Arial12Bold, Fonts.Arial12Bold.FitText(Title, Width - 70), X + 8, Y + 6, Colors.Cream);
            batch.DrawString(Fonts.Arial10, string.Format(Localizer.Token(GameText.ShipDesignRefits), Ships, Squads), X + 8, Y + 26, Color.Gray);
            string cost = Cost.String(0);
            batch.DrawString(Fonts.Arial12Bold, cost, Right - 8 - Fonts.Arial12Bold.TextWidth(cost), CenterY - Fonts.Arial12Bold.LineSpacing / 2f, Color.White);
        }
    }
}
