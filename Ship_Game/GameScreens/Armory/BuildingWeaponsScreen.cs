using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Gameplay;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class BuildingWeaponsScreen : GameScreen
    {
        const float Top = ArmoryFrame.Top;
        const float SideWidth = ArmoryFrame.SideWidth;
        const float RowHeight = 86f;
        const float MostSlotsWidth = 760f;
        const float PictureSide = 72f;
        static readonly Color PictureFill = new(14, 18, 28);
        static readonly Color SlotEdge = new(80, 90, 110);

        readonly ArmoryScreen Armory;
        public readonly Empire Player;
        string[] Edited;
        string[] Current;
        bool ShownOrdering;
        SubmenuScrollList<BuildingWeaponItem> WeaponPanel;
        ScrollList<BuildingPlanetItem> PlanetList;
        RectF ActiveRect;
        RectF StatsRect;
        RectF SlotsRect;
        RectF NoteRect;
        string[] Note = Empty<string>.Array;
        UIButton ExecuteButton;
        UIButton CancelButton;
        BuildingWeaponItem HeldItem;
        readonly Array<BuildingWeaponItem> Listed = new();
        IWeaponTemplate HoveredWeapon;
        int HoveredSlot = -1;
        Array<UIButton> PageTabs;
        float Clock;

        public int CombatBuildings { get; private set; }

        public BuildingWeaponsScreen(ArmoryScreen armory) : base(armory, toPause: null)
        {
            Armory = armory;
            Player = armory.Player;
            Name = "BuildingWeaponsScreen";
            TransitionOnTime = 0f;
            Edited = armory.BuildingDraft ?? Player.PendingBuildingSlotSettingsCopy() ?? Player.CurrentBuildingSlotSettings();
            Current = Player.CurrentBuildingSlotSettings();
        }

        public override void LoadContent()
        {
            RemoveAll();
            PageTabs = ArmoryFrame.AddTo(this, ArmoryPage.BuildingWeapons, Armory.ShowPage);
            float bottom = ArmoryFrame.Bottom;
            var listRect = new RectF(ArmoryFrame.Margin, Top, SideWidth, (bottom - Top) * 0.55f);
            ActiveRect = new RectF(ArmoryFrame.Margin, listRect.Bottom + 10, SideWidth, bottom - listRect.Bottom - 10);
            Add(new Submenu(ActiveRect, GameText.ArmoryActiveItem)).SetBackground(Colors.TransparentBlackFill);
            WeaponPanel = Add(new SubmenuScrollList<BuildingWeaponItem>(listRect, GameText.BuildingWeapons, 40));
            WeaponPanel.SetBackground(Colors.TransparentBlackFill);
            ScrollList<BuildingWeaponItem> list = WeaponPanel.List;
            list.EnableItemHighlight = true;
            list.OnClick = item => HeldItem = item.Setting != null ? item : null;
            list.OnDoubleClick = OnWeaponDoubleClicked;
            list.OnHovered = item => HoveredWeapon = item?.ShownWeapon;
            FillWeapons();

            float rightX = ArmoryFrame.RightX;
            StatsRect = new RectF(rightX, Top, SideWidth, bottom - Top);
            Add(new Submenu(StatsRect, GameText.Statistics)).SetBackground(Colors.TransparentBlackFill);
            PlanetList = Add(new ScrollList<BuildingPlanetItem>(new RectF(rightX + 8, Top + 62, SideWidth - 16, bottom - Top - 70), 74));
            PlanetList.EnableItemHighlight = true;
            PlanetList.OnClick = item => ViewColony(item.Planet);
            FillPlanets();

            float midX = ArmoryFrame.MiddleX;
            float midWidth = ArmoryFrame.MiddleWidth;
            float width = Math.Min(MostSlotsWidth, midWidth);
            SlotsRect = new RectF(midX + (midWidth - width) / 2f, Top + 50, width, 37 + Edited.Length * RowHeight);
            Add(new Submenu(SlotsRect, GameText.BuildingWeaponSlots)).SetBackground(Colors.TransparentBlackFill);

            float buttonsY = SlotsRect.Bottom + 16f;
            ExecuteButton = ButtonMedium(0, 0, GameText.ExecuteBuildingWeapons, b => Execute());
            CancelButton = ButtonMedium(0, 0, GameText.Cancel, b => CancelSwitch());
            CancelButton.Tooltip = GameText.CancelBuildingSwitchTip;
            ExecuteButton.Pos = new Vector2(ScreenWidth / 2f - ExecuteButton.Width - 8f, buttonsY);
            CancelButton.Pos = new Vector2(ScreenWidth / 2f + 8f, buttonsY);
            UpdateButtons();
            NoteRect = new RectF(SlotsRect.X, buttonsY + ExecuteButton.Height + 12f, SlotsRect.W, bottom - buttonsY - ExecuteButton.Height - 12f);
            string note = string.Format(Localizer.Token(GameText.ExecuteBuildingWeaponsNote), Player.BuildingSwitchTurnsFromNow);
            Note = Fonts.Arial12Bold.ParseText(note, NoteRect.W).Split('\n');
            base.LoadContent();
        }

        internal UIButton PageTabForTesting(ArmoryPage page) => PageTabs[(int)page];

        void FillWeapons()
        {
            ScrollList<BuildingWeaponItem> list = WeaponPanel.List;
            list.Reset();
            Listed.Clear();
            BuildingWeaponItem automatic = list.AddItem(new BuildingWeaponItem(Localizer.Token(GameText.Automatic)));
            for (int focus = 0; focus < Empire.AutomaticSettings.Length; ++focus)
                automatic.AddSubItem(Listing(new BuildingWeaponItem(this, Empire.AutomaticSettings[focus])));
            automatic.Expand(true);

            Array<IWeaponTemplate> weapons = Player.BuildingWeapons();
            if (weapons.Count == 0)
                list.AddItem(BuildingWeaponItem.NoteItem(Localizer.Token(GameText.NoBuildingWeaponsYet)));
            var categories = new Array<string>();
            for (int i = 0; i < weapons.Count; ++i)
            {
                string category = ArmoryScreen.WeaponCategory(weapons[i]);
                if (!categories.Contains(category))
                    categories.Add(category);
            }
            categories.Sort(ArmoryScreen.CompareCategories);
            for (int c = 0; c < categories.Count; ++c)
            {
                BuildingWeaponItem header = list.AddItem(new BuildingWeaponItem(categories[c]));
                for (int i = 0; i < weapons.Count; ++i)
                    if (ArmoryScreen.WeaponCategory(weapons[i]) == categories[c])
                        header.AddSubItem(Listing(new BuildingWeaponItem(this, weapons[i].UID)));
                header.Expand(true);
            }
        }

        BuildingWeaponItem Listing(BuildingWeaponItem item)
        {
            Listed.Add(item);
            return item;
        }

        void FillPlanets()
        {
            PlanetList.Reset();
            CombatBuildings = 0;
            foreach (Planet p in Player.GetPlanets())
            {
                int buildings = 0;
                int slots = 0;
                foreach (Building b in p.Buildings)
                {
                    int bs = b.GroundSlots;
                    if (bs <= 0)
                        continue;
                    ++buildings;
                    slots += bs;
                }
                if (buildings == 0)
                    continue;
                CombatBuildings += buildings;
                PlanetList.AddItem(new BuildingPlanetItem(p, buildings, slots));
            }
        }

        public static string SettingName(string setting)
        {
            int focus = Array.IndexOf(Empire.AutomaticSettings, setting);
            if (focus >= 0)
                return Localizer.Token(AutomaticNames[focus]);
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(setting);
            return w != null ? WeaponTemplate.GroundDisplayName(w) : setting;
        }

        static readonly GameText[] AutomaticNames = { GameText.BalancedAutomatic, GameText.InfantryAutomatic, GameText.VehicleAutomatic };
        public static readonly GameText[] AutomaticTips = { GameText.BalancedAutomaticTip, GameText.InfantryAutomaticTip, GameText.VehicleAutomaticTip };

        public static bool Unexecuted(Empire player, string[] draft)
            => !Empire.SameSettings(draft, player.PendingBuildingSlotSettingsCopy() ?? player.CurrentBuildingSlotSettings());

        public bool HasUnexecutedChanges => Unexecuted(Player, Edited);

        internal string EditedSettingForTesting(int slot) => Edited[slot];

        internal bool IsSlotChangedForTesting(int slot) => Edited[slot] != Player.CurrentBuildingSlotSettings()[slot];

        public bool Uses(string setting) => Array.IndexOf(Edited, setting) >= 0;

        public bool SetSlot(int slot, string setting)
        {
            bool fits = slot >= 0 && slot < Edited.Length && Player.IsBuildingSettingValid(setting);
            if (fits)
                Edited[slot] = setting;
            UpdateButtons();
            Placed(fits);
            return fits;
        }

        static void Placed(bool done)
        {
            if (done)
                GameAudio.AcceptClick();
            else
                GameAudio.NegativeClick();
        }

        public void Execute()
        {
            if (Armory.OrderingBuildingSwitch || !HasUnexecutedChanges)
            {
                GameAudio.NegativeClick();
                return;
            }
            string[] settings = (string[])Edited.Clone();
            bool valid = Player.CanOrderBuildingSwitch(settings);
            if (valid)
                Armory.QueueBuildingOrder(player => player.OrderBuildingSwitch(settings));
            Placed(valid);
            UpdateButtons();
        }

        public void CancelSwitch()
        {
            if (Armory.OrderingBuildingSwitch || Player.BuildingSwitchTurnsLeft == 0 && Empire.SameSettings(Edited, Current))
            {
                GameAudio.NegativeClick();
                return;
            }
            Armory.QueueBuildingOrder(player => player.CancelBuildingSwitch());
            Edited = Player.CurrentBuildingSlotSettings();
            UpdateButtons();
            GameAudio.AcceptClick();
        }

        void UpdateButtons()
        {
            ShownOrdering = Armory.OrderingBuildingSwitch;
            Current = Player.CurrentBuildingSlotSettings();
            ExecuteButton.Enabled = !ShownOrdering && HasUnexecutedChanges;
            CancelButton.Enabled = !ShownOrdering && (Player.BuildingSwitchTurnsLeft > 0 || !Empire.SameSettings(Edited, Current));
        }

        void OnWeaponDoubleClicked(BuildingWeaponItem item)
        {
            HeldItem = null;
            if (item.Setting == null)
                return;
            bool fits = Player.IsBuildingSettingValid(item.Setting);
            if (fits)
                for (int slot = 0; slot < Edited.Length; ++slot)
                    Edited[slot] = item.Setting;
            UpdateButtons();
            Placed(fits);
        }

        bool SlotHoverLit(int slot) => HeldItem != null && slot == HoveredSlot;

        internal bool SlotHoverLitForTesting(int slot) => SlotHoverLit(slot);

        public RectF SlotRow(int slot) => new(SlotsRect.X + 10, SlotsRect.Y + 31 + slot * RowHeight, SlotsRect.W - 20, RowHeight - 6);

        int SlotAt(Vector2 at)
        {
            for (int slot = 0; slot < Edited.Length; ++slot)
                if (SlotRow(slot).HitTest(at))
                    return slot;
            return -1;
        }

        public void ViewColony(Planet p) => Armory.LeaveToColony(p);

        public override bool HandleInput(InputState input)
        {
            if (HeldItem != null && input.RightMouseClick)
            {
                HeldItem = null;
                return true;
            }
            HoveredSlot = SlotAt(input.CursorPosition);
            if (HoveredSlot >= 0)
            {
                ToolTip.CreateTooltip(string.Format(Localizer.Token(GameText.BuildingWeaponSlotTip), HoveredSlot + 1));
                if (input.LeftMouseClick && HeldItem != null)
                {
                    SetSlot(HoveredSlot, HeldItem.Setting);
                    return true;
                }
                if (input.RightMouseClick)
                {
                    SetSlot(HoveredSlot, Empire.DefaultSlotSetting(HoveredSlot));
                    return true;
                }
            }
            if (base.HandleInput(input))
                return true;
            return Armory.EmpireUI != null && Armory.EmpireUI.HandleInput(input, Armory);
        }

        public override void ExitScreen() => Armory.ExitScreen();

        internal void KeepDraft() => Armory.BuildingDraft = HasUnexecutedChanges ? Edited : null;

        internal void LetGo() => HeldItem = null;

        internal void Close()
        {
            LetGo();
            base.ExitScreen();
        }

        public override void Update(float fixedDeltaTime)
        {
            Clock += fixedDeltaTime;
            if (ShownOrdering != Armory.OrderingBuildingSwitch)
                UpdateButtons();
            base.Update(fixedDeltaTime);
        }

        public string SwitchLine()
        {
            int turns = Player.BuildingSwitchTurnsLeft;
            if (turns <= 0)
                return null;
            return turns == 1 ? Localizer.Token(GameText.BuildingSwitchOneTurnLeft)
                              : string.Format(Localizer.Token(GameText.BuildingSwitchTurnsLeft), turns);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            batch.FillRectangle(new RectF(0, 0, ScreenWidth, ScreenHeight), new Color(12, 16, 24));
            base.Draw(batch, elapsed);
            string line = SwitchLine();
            if (line != null)
            {
                float alpha = 0.6f + 0.4f * (float)Math.Sin(Clock * 5f);
                batch.DrawString(Fonts.Arial20Bold, line, ScreenWidth / 2f - Fonts.Arial20Bold.TextWidth(line) / 2f, Top + 10, Color.Gold.Alpha(alpha));
            }
            for (int slot = 0; slot < Edited.Length; ++slot)
                DrawSlot(batch, slot, Current);
            DrawTotal(batch);
            for (int i = 0; i < Note.Length; ++i)
                batch.DrawString(Fonts.Arial12Bold, Note[i], ScreenWidth / 2f - Fonts.Arial12Bold.TextWidth(Note[i]) / 2f,
                                 NoteRect.Y + i * (Fonts.Arial12Bold.LineSpacing + 2), Color.LightGray);
            DrawActiveItem(batch);
            Armory.EmpireUI?.Draw(batch);
            DrawHeldItem(batch);
            batch.SafeEnd();
        }

        void DrawTotal(SpriteBatch batch)
        {
            string label = Localizer.Token(GameText.CombatBuildings);
            string count = CombatBuildings.ToString();
            batch.DrawString(Fonts.Arial14Bold, label, StatsRect.X + 14, StatsRect.Y + 34, Colors.Cream);
            batch.DrawString(Fonts.Arial14Bold, count, StatsRect.Right - 14 - Fonts.Arial14Bold.TextWidth(count), StatsRect.Y + 34, Color.White);
            batch.FillRectangle(new RectF(StatsRect.X + 10, StatsRect.Y + 57, StatsRect.W - 20, 1), ArmoryScreen.SeparatorColor);
        }

        void DrawSlot(SpriteBatch batch, int slot, string[] current)
        {
            RectF row = SlotRow(slot);
            string setting = Edited[slot];
            IWeaponTemplate w = SlotWeapon(slot);
            if (slot > 0)
                batch.FillRectangle(new RectF(row.X, row.Y - 3, row.W, 1), ArmoryScreen.SeparatorColor);
            if (SlotHoverLit(slot))
                batch.DrawRectangle(row, Color.White);
            string title = string.Format(Localizer.Token(GameText.BuildingWeaponSlot), slot + 1);
            batch.DrawString(Fonts.Arial14Bold, title, row.X + 4, row.CenterY - Fonts.Arial14Bold.LineSpacing / 2f, Colors.Cream);
            var box = new RectF(row.X + 70, row.Y + 4, PictureSide, PictureSide);
            batch.FillRectangle(box, PictureFill);
            batch.DrawRectangle(box, SlotEdge);
            SubTexture art = w != null ? ArmoryScreen.PictureOf(w) : null;
            if (art != null)
                ArmoryScreen.DrawPicture(batch, art, box, Color.White);

            bool automatic = Empire.IsAutomaticSetting(setting);
            bool changed = Edited[slot] != current[slot];
            float textX = box.Right + 14;
            batch.DrawString(Fonts.Arial14Bold, SettingName(setting), textX, row.Y + 14, changed ? Color.Gold : automatic ? Colors.Cream : Color.White);
            if (automatic && w != null)
                batch.DrawString(Fonts.Arial12, WeaponTemplate.GroundDisplayName(w), textX, row.Y + 36, Color.Gray);
            if (changed)
            {
                string now = string.Format(Localizer.Token(GameText.BuildingsNowUse), SettingName(current[slot]));
                batch.DrawString(Fonts.Arial10, now, textX, row.Y + 56, Color.Gold);
            }
            if (w != null)
                DrawSlotNumbers(batch, w, row.Right - 230f, row.Y + 12f, 220f);
        }

        IWeaponTemplate SlotWeapon(int slot) => Player.ShownBuildingSettingWeapon(Edited[slot]);

        internal IWeaponTemplate SlotWeaponForTesting(int slot) => SlotWeapon(slot);

        void DrawSlotNumbers(SpriteBatch batch, IWeaponTemplate w, float x, float y, float width)
        {
            void Row(GameText label, string value, float rowY)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), x, rowY, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, x + width - Fonts.Arial12Bold.TextWidth(value), rowY, Color.White);
            }
            Row(GameText.DpsVsSoldiersVehicles, WeaponTemplate.SoftHardText(Player.BuildingPickDamagePerSecond(w),
                Player.BuildingPickDamagePerSecond(w, Player.BuildingPickArmor), 2), y);
            Row(GameText.Range, WeaponTemplate.GroundRangeText(w), y + 17);
        }

        void DrawActiveItem(SpriteBatch batch)
        {
            IWeaponTemplate w = HoveredWeapon ?? (HoveredSlot >= 0 && HoveredSlot < Edited.Length ? SlotWeapon(HoveredSlot) : null);
            if (w == null)
                return;
            float textX = ActiveRect.X + 12;
            float top = ActiveRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, WeaponTemplate.GroundDisplayName(w), textX, top, Colors.Cream);
            batch.DrawString(Fonts.Arial10, Localizer.Token(GameText.ItemVehicleWeapon), textX, top + 20, Color.Gray);
            float y = top + 44;
            void Row(GameText label, string value, Color color)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), ActiveRect.X + 12, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, ActiveRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, color);
                y += 22;
            }
            ArmoryScreen.WeaponStatRows(w, Player, Row, forBuilding: true);
        }

        void DrawHeldItem(SpriteBatch batch)
        {
            Vector2 at = Input.CursorPosition;
            if (HeldItem == null || WeaponPanel.Rect.HitTest(at))
                return;
            IWeaponTemplate w = HeldItem.ShownWeapon;
            SubTexture art = w != null ? ArmoryScreen.PictureOf(w) : null;
            var box = new RectF(at.X - 48f, at.Y - 48f, 96f, 96f);
            if (art != null)
                ArmoryScreen.DrawPicture(batch, art, box, Color.White);
            string name = SettingName(HeldItem.Setting);
            batch.DrawString(Fonts.Arial12Bold, name, at.X - Fonts.Arial12Bold.TextWidth(name) / 2f, box.Bottom + 2f, Color.White);
        }

        internal BuildingWeaponItem HeldItemForTesting => HeldItem;
        internal ScrollList<BuildingWeaponItem> WeaponListForTesting => WeaponPanel.List;
        internal IReadOnlyList<BuildingWeaponItem> ListedForTesting => Listed;
        internal ScrollList<BuildingPlanetItem> PlanetListForTesting => PlanetList;
        internal UIButton ExecuteButtonForTesting => ExecuteButton;
        internal UIButton CancelButtonForTesting => CancelButton;
        internal int SlotCountForTesting => Edited.Length;
    }

    public sealed class BuildingWeaponItem : ScrollListItem<BuildingWeaponItem>
    {
        const float PictureSide = 30f;
        readonly BuildingWeaponsScreen Screen;
        public readonly string Setting;
        readonly string Note;

        public BuildingWeaponItem(string header) : base(header)
        {
        }

        public BuildingWeaponItem(BuildingWeaponsScreen screen, string setting)
        {
            Screen = screen;
            Setting = setting;
        }

        BuildingWeaponItem(string note, bool isNote)
        {
            Note = note;
        }

        public static BuildingWeaponItem NoteItem(string note) => new(note, isNote: true);

        public IWeaponTemplate ShownWeapon => Setting != null ? Screen.Player.ShownBuildingSettingWeapon(Setting) : null;

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            int focus = Setting != null ? Array.IndexOf(Empire.AutomaticSettings, Setting) : -1;
            if (Hovered && focus >= 0)
                ToolTip.CreateTooltip(BuildingWeaponsScreen.AutomaticTips[focus]);
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (IsHeader)
                return;
            if (Setting == null)
            {
                batch.DrawString(Fonts.Arial10, Note, X + 6, Y + 12, Color.Gray);
                return;
            }
            bool automatic = Empire.IsAutomaticSetting(Setting);
            IWeaponTemplate w = ShownWeapon;
            SubTexture art = w != null ? ArmoryScreen.PictureOf(w) : null;
            if (art != null)
                ArmoryScreen.DrawPicture(batch, art, new RectF(X + 4, Y + 5, PictureSide, PictureSide), automatic ? new Color(170, 170, 170) : Color.White);
            float textX = X + 4 + PictureSide + 6;
            string name = BuildingWeaponsScreen.SettingName(Setting);
            float nameY = (float)Math.Round(CenterY - Fonts.Arial12Bold.LineSpacing / 2f);
            batch.DrawString(Fonts.Arial12Bold, name, textX, nameY, Screen.Uses(Setting) ? Color.White : Colors.Cream);
            string note = automatic ? w != null ? $"({WeaponTemplate.GroundDisplayName(w)})" : "" : ArmoryScreen.PictureSizeText(w);
            batch.DrawString(Fonts.Arial10, note, textX + Fonts.Arial12Bold.TextWidth(name) + 6, nameY + 2, Color.Gray);
        }
    }

    public sealed class BuildingPlanetItem : ScrollListItem<BuildingPlanetItem>
    {
        public readonly Planet Planet;
        public readonly int Buildings;
        public readonly int Slots;

        public BuildingPlanetItem(Planet planet, int buildings, int slots)
        {
            Planet = planet;
            Buildings = buildings;
            Slots = slots;
        }

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            if (Hovered)
                ToolTip.CreateTooltip(GameText.ViewColonyTip);
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            batch.Draw(Planet.PlanetTexture, new RectF(X + 4, Y + 8, 56, 56), Color.White);
            batch.DrawString(Fonts.Arial12Bold, Planet.Name, X + 68, Y + 6, Colors.Cream);
            string population = string.Format(Localizer.Token(GameText.PlanetPopulationOf), Planet.PopulationBillion.String(1),
                                              Planet.MaxPopulationBillion.String(1));
            batch.DrawString(Fonts.Arial10, population, X + 68, Y + 24, Color.Gray);
            batch.DrawString(Fonts.Arial10, string.Format(Localizer.Token(GameText.PlanetCombatBuildings), Buildings), X + 68, Y + 38, Color.White);
            batch.DrawString(Fonts.Arial10, string.Format(Localizer.Token(GameText.PlanetTotalSlots), Slots), X + 68, Y + 52, Color.White);
        }
    }
}
