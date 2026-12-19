using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Gameplay;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmoryScreen : GameScreen
    {
        public readonly UniverseScreen ParentUniverse;
        public readonly EmpireUIOverlay EmpireUI;
        public readonly TroopDesignEditor Editor;
        public Empire Player => ParentUniverse.Player;
        string ScreenToLaunch;

        const float Top = 100f;
        const float SideWidth = 320f;
        const float CardGap = 12f;
        const float PictureHeight = 104f;
        const float SlotsTop = PictureHeight + 32f;
        const float SlotGap = 6f;
        const float SlotTitleHeight = 16f;
        const float BoxPadding = 4f;
        const float BoxGap = 6f;
        const float HintSpace = 40f;
        const float ScrollBarWidth = 10f;
        const float LeastCardScale = 0.3f;
        public const int CardsPerLine = 5;
        public const int TeamTableRows = 5;
        const float TableRow = 20f;
        const float TableHead = 22f;
        const float TableGap = 10f;
        static readonly string[] SlotNumbers = { "1", "2", "3", "4", "5", "6" };
        readonly Map<(string, int), string[]> WrappedNames = new();
        public static readonly Vector2 EquipmentPicture = new(96f, 96f);
        public static readonly Vector2 InfantryWeaponPicture = new(144f, 96f);
        public static readonly Vector2 VehicleWeaponPicture = new(144f, 144f);

        ScrollList<ArmoryBodyItem> BodyList;
        SubmenuScrollList<ArmoryItem> GearPanel;
        UITextEntry NameEntry;
        UIButton RefitButton;
        RectF NameBox;
        static readonly Color NameBoxFill = new(54, 54, 54);
        RectF CardsArea;
        ScrollList<TeamStatsItem> TeamTable;
        RectF TeamTableFrame;
        readonly Array<UIButton> TeamButtons = new();
        readonly Array<UICheckBox> TeamChecks = new();
        float CardWidth;
        float CardScale = 1f;
        int ShownLines = 1;
        int FirstLine;
        bool CardsScroll;
        RectF StatsRect;
        RectF ColorRect;
        RectF GearStatsRect;
        IWeaponTemplate HoveredGear;
        IWeaponTemplate HoveredSlotGear;
        GroundGear HoveredPiece;
        GroundGear HoveredSlotPiece;
        readonly Array<RectF> SwatchRects = new();
        int DraggedSwatch = -1;
        ArmoryItem HeldItem;
        string Hint;
        const int BuildingsTab = 3;
        SubmenuScrollList<BuildingSlotItem> SlotPanel;
        UIButton ExecuteButton;
        RectF ExecuteNoteRect;
        string ExecuteNote;
        string[] PendingPicks = Empty<string>.Array;

        static readonly LoadoutKind[] Kinds = { LoadoutKind.Weapons, LoadoutKind.Armor, LoadoutKind.Gear };
        static readonly GameText[] KindTitles = { GameText.ArmoryWeapons, GameText.TroopArmor, GameText.ArmoryGear };

        static readonly Color[] FixedColors =
        {
            new(200, 50, 50), new(235, 125, 40), new(230, 200, 50), new(130, 200, 60), new(50, 160, 80), new(40, 170, 160),
            new(60, 190, 230), new(60, 100, 220), new(140, 80, 210), new(210, 80, 180), new(225, 225, 225),
        };

        public ArmoryScreen(UniverseScreen universe, EmpireUIOverlay empireUI) : base(universe, toPause: universe)
        {
            ParentUniverse = universe;
            EmpireUI = empireUI;
            Name = "ArmoryScreen";
            TransitionOnTime = 0.5f;
            Editor = new TroopDesignEditor(universe.Player);
        }

        public override void LoadContent()
        {
            RemoveAll();
            if (Editor.Design == null)
            {
                Array<Troop> bodies = Editor.Bodies();
                if (bodies.Count > 0)
                    Editor.NewDesign(bodies[0]);
            }
            if (Editor.Design != null)
                CreateGUI();
            else
                CreateEmptyGUI();
            base.LoadContent();
        }

        void CreateEmptyGUI()
        {
            string note = Localizer.Token(GameText.NoTroopBodiesYet);
            Label(ScreenWidth / 2f - Fonts.Arial14Bold.TextWidth(note) / 2f, ScreenHeight / 2f, note, Fonts.Arial14Bold);
            CloseButton(ScreenWidth - 27, 75);
        }

        void CreateGUI()
        {
            float bottom = ScreenHeight - 70f;
            var gearRect = new RectF(5, Top, SideWidth, (bottom - Top) * 0.5f);
            GearStatsRect = new RectF(5, gearRect.Bottom + 10, SideWidth, bottom - gearRect.Bottom - 10);
            Add(new Submenu(GearStatsRect, GameText.ArmoryActiveItem)).SetBackground(Colors.TransparentBlackFill);

            float rightX = ScreenWidth - SideWidth - 5;
            var bodiesRect = new RectF(rightX, Top, SideWidth, (bottom - Top) * 0.3f);
            var bodies = Add(new SubmenuScrollList<ArmoryBodyItem>(bodiesRect, GameText.TroopBodies, 40));
            bodies.SetBackground(Colors.TransparentBlackFill);
            BodyList = bodies.List;
            BodyList.EnableItemHighlight = true;
            BodyList.OnClick = OnBodyClicked;
            FillBodies();

            StatsRect = new RectF(rightX, bodiesRect.Bottom + 10, SideWidth, 244);
            Add(new Submenu(StatsRect, GameText.TroopSquad)).SetBackground(Colors.TransparentBlackFill);
            ColorRect = new RectF(rightX, StatsRect.Bottom + 10, SideWidth, 120);
            Add(new Submenu(ColorRect, GameText.SquadColor)).SetBackground(Colors.TransparentBlackFill);
            LayoutSwatches();
            Checkbox(new Vector2(ColorRect.X + 12, ColorRect.Y + 84), () => Editor.Design?.IsDefault == true,
                     b => Editor.SetDefault(b), GameText.DefaultForAutomaticBuilds, GameText.DefaultForAutomaticBuildsTip);
            CreateBuildingWeapons(rightX, bottom);

            float midX = SideWidth + 15;
            float midWidth = ScreenWidth - 2 * (SideWidth + 15);
            NameBox = new RectF(ScreenWidth / 2f - 105f, ScreenHeight - 50f, 210f, 25f);
            NameEntry = Add(new UITextEntry(NameBox.X + 3, NameBox.Y, NameBox.W - 6, NameBox.H, Fonts.Arial20Bold, ""));
            NameEntry.Text = Editor.Design?.Name ?? "";
            NameEntry.OnTextChanged = text => Editor.SetName(text);
            UpdateNameLook();

            CardsArea = new RectF(midX, Top + 50, midWidth, bottom - Top - 50);
            Hint = Fonts.Arial10.ParseText(Localizer.Token(GameText.ArmoryHint), CardsArea.W);
            TeamTable = Add(new ScrollList<TeamStatsItem>(CardsArea, (int)TableRow));
            TeamTable.ItemPadding = Vector2.Zero;
            TeamTable.EnableItemEvents = false;
            LayoutCards();

            GearPanel = Add(new SubmenuScrollList<ArmoryItem>(gearRect,
                new LocalizedText[] { GameText.ArmoryTabWeapons, GameText.ArmoryTabArmor, GameText.ArmoryTabGear, GameText.ArmoryTabBuildings }, 40));
            GearPanel.SetBackground(Colors.TransparentBlackFill);
            GearPanel.List.EnableItemHighlight = true;
            GearPanel.List.OnClick = item =>
            {
                if (!item.IsHeader)
                    HeldItem = item.UID != null ? item : null;
            };
            GearPanel.List.OnDoubleClick = OnGearDoubleClicked;
            GearPanel.List.OnDragOut = OnGearDragged;
            GearPanel.List.OnHovered = item =>
            {
                HoveredGear = item?.Weapon;
                HoveredPiece = item?.Piece;
            };
            GearPanel.OnTabChange = _ => FillGear();
            GearPanel.SelectedIndex = 0;
            FillGear();

            UIList bottomRight = AddList(new Vector2(ScreenWidth - 250f, ScreenHeight - 50f));
            bottomRight.LayoutStyle = ListLayoutStyle.ResizeList;
            bottomRight.Direction = new Vector2(-1, 0);
            bottomRight.Padding = new Vector2(16f, 2f);
            UIButton save = bottomRight.Add(ButtonStyle.Medium, GameText.SaveAs, click: b => OpenSave());
            save.Hotkey = InputBindings.FromString("Ctrl+S");
            bottomRight.Add(ButtonStyle.Medium, GameText.Load, click: b => OpenLoad());
            bottomRight.Add(ButtonStyle.Medium, GameText.NewTroopDesign, click: b => Replace(Editor.Body, null)).Tooltip = GameText.NewTroopDesignTip;
            RefitButton = bottomRight.Add(ButtonStyle.Medium, GameText.RefitSquads, click: b => OpenRefit());
            RefitButton.Tooltip = GameText.RefitSquadsTip;

            CloseButton(ScreenWidth - 27, 75);
        }

        void CreateBuildingWeapons(float rightX, float bottom)
        {
            if (PendingPicks.Length == 0)
            {
                PendingPicks = new string[BuildingSlotCount()];
                for (int slot = 0; slot < PendingPicks.Length; ++slot)
                    PendingPicks[slot] = Player.PickedBuildingWeapon(slot)?.UID;
            }
            float top = ColorRect.Bottom + 10;
            var slotsRect = new RectF(rightX, top, SideWidth, Math.Max(90f, bottom - top - 80f));
            SlotPanel = Add(new SubmenuScrollList<BuildingSlotItem>(slotsRect, GameText.BuildingWeapons, 28));
            SlotPanel.SetBackground(Colors.TransparentBlackFill);
            for (int slot = 0; slot < PendingPicks.Length; ++slot)
                SlotPanel.List.AddItem(new BuildingSlotItem(this, slot));
            ExecuteButton = ButtonMedium(0, 0, GameText.ExecuteBuildingWeapons, b => ExecuteBuildingPicks());
            ExecuteButton.Tooltip = GameText.ExecuteBuildingWeaponsNote;
            ExecuteButton.Pos = new Vector2(rightX, slotsRect.Bottom + 6f);
            ExecuteNoteRect = new RectF(rightX, ExecuteButton.Bottom + 4f, SideWidth, bottom - ExecuteButton.Bottom - 4f);
            ExecuteNote = Fonts.Arial10.ParseText(Localizer.Token(GameText.ExecuteBuildingWeaponsNote), ExecuteNoteRect.W);
        }

        static int BuildingSlotCount()
        {
            int most = 1;
            foreach (Building b in ResourceManager.BuildingsDict.Values)
                most = Math.Max(most, Building.GroundSlotsOf(b));
            return most;
        }

        internal IWeaponTemplate PendingBuildingWeapon(int slot)
            => slot >= 0 && slot < PendingPicks.Length ? ResourceManager.GetGroundWeaponOrNull(PendingPicks[slot]) : null;

        internal bool IsSlotChanged(int slot)
            => slot >= 0 && slot < PendingPicks.Length && PendingPicks[slot] != Player.PickedBuildingWeapon(slot)?.UID;

        internal bool BuildingPicksPending
        {
            get
            {
                for (int slot = 0; slot < PendingPicks.Length; ++slot)
                    if (IsSlotChanged(slot))
                        return true;
                return false;
            }
        }

        internal bool SetBuildingSlot(int slot, string weaponUID)
        {
            bool fits = slot >= 0 && slot < PendingPicks.Length
                        && (weaponUID == null || Player.CanArmBuildings(ResourceManager.GetGroundWeaponOrNull(weaponUID)));
            if (fits)
                PendingPicks[slot] = weaponUID;
            Placed(fits);
            return fits;
        }

        internal void ExecuteBuildingPicks()
        {
            if (!BuildingPicksPending)
            {
                GameAudio.NegativeClick();
                return;
            }
            Player.SetBuildingWeaponPicks(PendingPicks);
            for (int slot = 0; slot < PendingPicks.Length; ++slot)
                PendingPicks[slot] = Player.PickedBuildingWeapon(slot)?.UID;
            GameAudio.AcceptClick();
        }

        internal bool Highlights(string uid)
        {
            if (GearPanel?.SelectedIndex == BuildingsTab)
                return System.Array.IndexOf(PendingPicks, uid) >= 0;
            return Editor.Design?.Uses(uid) == true;
        }

        internal ScrollList<ArmoryBodyItem> BodyListForTesting => BodyList;
        internal ScrollList<BuildingSlotItem> SlotListForTesting => SlotPanel.List;
        internal UIButton ExecuteButtonForTesting => ExecuteButton;
        internal void SelectGearTabForTesting(int tab)
        {
            GearPanel.SelectedIndex = tab;
            FillGear();
        }
        internal ScrollList<ArmoryItem> GearListForTesting => GearPanel.List;
        internal IReadOnlyList<ArmoryItem> ListedGearForTesting => ListedGear;
        internal RectF SlotRectForTesting(int figure, LoadoutKind kind, int slot = 0) => SlotRect(figure, (int)kind, slot);
        internal RectF PictureRectForTesting(int figure, LoadoutKind kind, int slot = 0) => PictureRect(figure, (int)kind, slot);
        internal bool CardShownForTesting(int figure) => CardShown(figure);
        internal bool CardsScrollForTesting => CardsScroll;
        internal float CardScaleForTesting => CardScale;
        internal RectF CardsAreaForTesting => CardsArea;
        internal ScrollList<TeamStatsItem> TeamTableForTesting => TeamTable;
        internal RectF TeamTableFrameForTesting => TeamTableFrame;

        internal void SetCardsAreaForTesting(RectF area)
        {
            CardsArea = area;
            LayoutCards();
        }
        internal ArmoryItem HeldGearForTesting => HeldItem;
        internal Array<UIButton> TeamButtonsForTesting => TeamButtons;
        internal Array<UICheckBox> TeamChecksForTesting => TeamChecks;

        void FillBodies()
        {
            BodyList.Reset();
            Array<Troop> bodies = Editor.Bodies();
            AddBodyGroup(bodies, GameText.Infantry, vehicles: false);
            AddBodyGroup(bodies, GameText.Vehicles, vehicles: true);
        }

        void AddBodyGroup(Array<Troop> bodies, GameText title, bool vehicles)
        {
            ArmoryBodyItem group = null;
            for (int i = 0; i < bodies.Count; ++i)
            {
                if (bodies[i].IsVehicle != vehicles)
                    continue;
                group ??= BodyList.AddItem(new ArmoryBodyItem(this, Localizer.Token(title)));
                group.AddSubItem(new ArmoryBodyItem(this, bodies[i]));
            }
            group?.Expand(true);
        }

        static readonly GameText[] CategoryOrder =
        {
            GameText.ArmoryCategoryKinetic, GameText.ArmoryCategoryEnergy, GameText.ArmoryCategoryPlasma, GameText.ArmoryCategoryMissile,
            GameText.ArmoryCategoryArmor, GameText.ArmoryCategoryShields, GameText.ArmoryCategoryKits,
        };

        public static string WeaponCategory(IWeaponTemplate w)
        {
            if (w.Tag_Kinetic) return Localizer.Token(GameText.ArmoryCategoryKinetic);
            if (w.Tag_Energy || w.Tag_Beam) return Localizer.Token(GameText.ArmoryCategoryEnergy);
            if (w.Tag_Plasma) return Localizer.Token(GameText.ArmoryCategoryPlasma);
            if (w.Tag_Missile) return Localizer.Token(GameText.ArmoryCategoryMissile);
            return w.WeaponType.NotEmpty() ? w.WeaponType : Localizer.Token(GameText.ArmoryCategoryOther);
        }

        public static string PieceCategory(GroundGear piece)
        {
            if (piece.Slot == GearSlot.Armor)
                return Localizer.Token(GameText.ArmoryCategoryArmor);
            if (piece.ShieldPowerMax > 0f)
                return Localizer.Token(GameText.ArmoryCategoryShields);
            if (piece.HealPerSecond > 0f)
                return Localizer.Token(GameText.ArmoryCategoryKits);
            return Localizer.Token(GameText.ArmoryCategoryOther);
        }

        static int CategoryRank(string category)
        {
            for (int i = 0; i < CategoryOrder.Length; ++i)
                if (Localizer.Token(CategoryOrder[i]) == category)
                    return i;
            return category == Localizer.Token(GameText.ArmoryCategoryOther) ? CategoryOrder.Length + 1 : CategoryOrder.Length;
        }

        readonly Array<ArmoryItem> ListedGear = new();
        readonly Map<string, bool> ClosedGearCategories = new();

        void AddGearCategories(Array<(string Category, ArmoryItem Item)> items)
        {
            var categories = new Array<string>();
            for (int i = 0; i < items.Count; ++i)
                if (!categories.Contains(items[i].Category))
                    categories.Add(items[i].Category);
            categories.Sort((a, b) =>
            {
                int byRank = CategoryRank(a).CompareTo(CategoryRank(b));
                return byRank != 0 ? byRank : string.CompareOrdinal(a, b);
            });
            for (int c = 0; c < categories.Count; ++c)
            {
                ArmoryItem header = GearPanel.List.AddItem(ArmoryItem.Category(categories[c]));
                for (int i = 0; i < items.Count; ++i)
                {
                    if (items[i].Category != categories[c])
                        continue;
                    header.AddSubItem(items[i].Item);
                    ListedGear.Add(items[i].Item);
                }
                header.Expand(!ClosedGearCategories.TryGetValue(GearPanel.SelectedIndex + ":" + categories[c], out bool closed) || !closed);
            }
        }

        void RememberGearCategories()
        {
            IReadOnlyList<ArmoryItem> shown = GearPanel.List.AllEntries;
            for (int i = 0; i < shown.Count; ++i)
                if (shown[i].IsHeader)
                    ClosedGearCategories[ShownGearTab + ":" + shown[i].HeaderText] = !shown[i].Expanded;
        }

        int ShownGearTab;

        void FillGear()
        {
            RememberGearCategories();
            ShownGearTab = GearPanel.SelectedIndex;
            GearPanel.List.Reset();
            ListedGear.Clear();
            HoveredGear = null;
            HoveredPiece = null;
            HeldItem = null;
            if (Editor.Design == null)
                return;
            switch (GearPanel.SelectedIndex)
            {
                case 1:
                case 2:
                    bool armorTab = GearPanel.SelectedIndex == 1;
                    Array<GroundGear> pieces = Editor.PiecesFor(armorTab ? GearSlot.Armor : GearSlot.Equipment);
                    if (pieces.Count == 0)
                        GearPanel.List.AddItem(new ArmoryItem(this, Localizer.Token(armorTab ? GameText.NoTroopArmorYet : GameText.NoTroopGearYet)));
                    var listedPieces = new Array<(string, ArmoryItem)>();
                    for (int i = 0; i < pieces.Count; ++i)
                        listedPieces.Add((PieceCategory(pieces[i]), new ArmoryItem(this, pieces[i])));
                    AddGearCategories(listedPieces);
                    break;
                case BuildingsTab:
                    Array<IWeaponTemplate> forBuildings = Player.BuildingWeapons();
                    if (forBuildings.Count == 0)
                        GearPanel.List.AddItem(new ArmoryItem(this, Localizer.Token(GameText.NoBuildingWeaponsYet)));
                    AddGearCategories(WeaponItems(forBuildings));
                    break;
                default:
                    AddGearCategories(WeaponItems(Editor.WeaponsFor()));
                    break;
            }
        }

        Array<(string, ArmoryItem)> WeaponItems(Array<IWeaponTemplate> weapons)
        {
            var items = new Array<(string, ArmoryItem)>();
            for (int i = 0; i < weapons.Count; ++i)
                items.Add((WeaponCategory(weapons[i]), new ArmoryItem(this, weapons[i])));
            return items;
        }

        void LayoutSwatches()
        {
            SwatchRects.Clear();
            float x = ColorRect.X + 12;
            float y = ColorRect.Y + 40;
            for (int i = 0; i < FixedColors.Length + 2; ++i)
                SwatchRects.Add(new RectF(x + i * 23, y, 20, 20));
        }

        static readonly Color OriginalSwatch = new(96, 81, 49);
        static Color? SwatchColor(int i) => i == 0 ? null : i == 1 ? TroopDesign.OwnersColor : FixedColors[i - 2];
        Color SwatchFill(int i) => i == 1 ? Player.EmpireColor : FixedColors[i - 2];
        static GameText SwatchTip(int i)
            => i == 0 ? GameText.SquadColorOriginalTip : i == 1 ? GameText.SquadColorEmpireTip : GameText.SquadColorTip;

        int CardAt(Vector2 pos)
        {
            for (int f = 0; f < Editor.Figures; ++f)
                if (CardShown(f) && CardRect(f).HitTest(pos))
                    return f;
            return -1;
        }

        int CardLines => (Math.Max(Editor.Figures, 1) + CardsPerLine - 1) / CardsPerLine;

        bool CardShown(int figure)
        {
            int line = figure / CardsPerLine - FirstLine;
            return line >= 0 && line < ShownLines;
        }

        float CardHeight => ButtonsTop + 84f;

        RectF CardRect(int figure)
        {
            int line = figure / CardsPerLine - FirstLine;
            int column = figure % CardsPerLine;
            return new RectF(CardsArea.X + column * (CardWidth + CardGap), CardsArea.Y + line * (CardHeight + CardGap),
                             CardWidth, CardHeight);
        }

        void MeasureCards()
        {
            int perLine = Math.Clamp(Editor.Figures, 1, CardsPerLine);
            float available = CardsArea.H - HintSpace - TableHeight;
            CardsScroll = false;
            for (int pass = 0; pass < 2; ++pass)
            {
                float width = CardsArea.W - (CardsScroll ? ScrollBarWidth + CardGap : 0f);
                CardWidth = (width - (perLine - 1) * CardGap) / perLine;
                CardScale = 1f;
                float natural = CardHeight;
                if (natural > available)
                {
                    float pictures = PicturesHeight();
                    CardScale = Math.Clamp((available - (natural - pictures)) / pictures, LeastCardScale, 1f);
                }
                ShownLines = Math.Max(1, (int)((available + CardGap) / (CardHeight + CardGap)));
                if (CardsScroll || CardLines <= ShownLines)
                    break;
                CardsScroll = true;
            }
            FirstLine = Math.Clamp(FirstLine, 0, Math.Max(0, CardLines - ShownLines));
        }

        float PicturesHeight()
        {
            float height = 0f;
            for (int k = 0; k < Kinds.Length; ++k)
                height += SlotLines(k) * PictureHeightOf(k);
            return height;
        }

        void ScrollCards(int lines)
        {
            int first = Math.Clamp(FirstLine + lines, 0, Math.Max(0, CardLines - ShownLines));
            if (first == FirstLine)
                return;
            FirstLine = first;
            LayoutCards();
        }

        RectF ScrollBarRect => new(CardsArea.Right - ScrollBarWidth, CardsArea.Y, ScrollBarWidth,
                                   ShownLines * (CardHeight + CardGap) - CardGap);

        RectF ScrollThumbRect
        {
            get
            {
                RectF bar = ScrollBarRect;
                float h = Math.Max(20f, bar.H * ShownLines / CardLines);
                float top = bar.Y + (bar.H - h) * FirstLine / Math.Max(1, CardLines - ShownLines);
                return new RectF(bar.X, top, bar.W, h);
            }
        }

        public static Vector2 PictureSize(IWeaponTemplate w) => w.GroundMount == GroundMount.Vehicle ? VehicleWeaponPicture : InfantryWeaponPicture;

        public static string PictureSizeText(IWeaponTemplate w) => w.GroundMount == GroundMount.Vehicle ? "(3x3)" : "(3x2)";

        public static SubTexture PictureOf(IWeaponTemplate w)
            => w != null && w.GroundPicture.NotEmpty() ? ResourceManager.TextureOrNull(w.GroundPicture) : null;

        public static void DrawPicture(SpriteBatch batch, SubTexture picture, in RectF box, Color color)
        {
            float fit = Math.Min(box.W / picture.Width, box.H / picture.Height);
            float w = picture.Width * fit;
            float h = picture.Height * fit;
            batch.Draw(picture, new RectF(box.CenterX - w / 2f, box.CenterY - h / 2f, w, h), color);
        }

        Vector2 SlotPictureSize(int kind)
        {
            if (Kinds[kind] != LoadoutKind.Weapons)
                return EquipmentPicture;
            return Editor.Body?.IsVehicle == true ? VehicleWeaponPicture : InfantryWeaponPicture;
        }

        int SlotsOf(int kind) => Math.Max(Editor.SlotsOf(Kinds[kind]), 1);
        int SlotsPerLine(int kind) => Kinds[kind] == LoadoutKind.Gear ? Troop.MostGearSlots : 3;
        int SlotLines(int kind) => (SlotsOf(kind) + SlotsPerLine(kind) - 1) / SlotsPerLine(kind);
        int BoxesInLine(int kind) => Math.Min(SlotsOf(kind), SlotsPerLine(kind));
        float BoxWidth(int kind) => (CardWidth - 16f - (BoxesInLine(kind) - 1) * BoxGap) / BoxesInLine(kind);
        float PictureFit(int kind) => Math.Min(1f, (BoxWidth(kind) - 8f) / SlotPictureSize(kind).X) * CardScale;
        float PictureHeightOf(int kind) => SlotPictureSize(kind).Y * PictureFit(kind);
        float BoxHeight(int kind) => SlotTitleHeight + PictureHeightOf(kind) + BoxPadding;
        float SlotHeightOf(int kind) => SlotLines(kind) * BoxHeight(kind) + (SlotLines(kind) - 1) * BoxGap;

        float SlotTop(int kind)
        {
            float top = SlotsTop;
            for (int k = 0; k < kind; ++k)
                top += SlotHeightOf(k) + SlotGap;
            return top;
        }

        float ChecksTop => SlotTop(Kinds.Length) + 4f;
        float ButtonsTop => ChecksTop + 26f;

        int TableRowsShown => Math.Clamp(Editor.Figures, 1, TeamTableRows);

        float TableListHeight => TableRowsShown * TableRow + ScrollListBase.PaddingTop + ScrollListBase.PaddingBot;

        float TableFrameHeight => TableHead + TableRowsShown * TableRow + 6f;

        float TableHeight => TableGap + TableFrameHeight;

        static readonly GameText[] TeamColumns =
        {
            GameText.TroopDamageColumn, GameText.Range, GameText.Speed, GameText.TroopArmor, GameText.ItemShieldPower,
            GameText.TroopHealsColumn, GameText.Cost,
        };

        static string RangeText(in TroopDesignEditor.TeamStats s) => s.Weapon != null ? WeaponTemplate.GroundRangeText(s.Weapon) : "-";

        bool TeamCannotMove(in TroopDesignEditor.TeamStats s) => !(s.Speed > 0f) && Editor.Body?.UnitSpeed > 0f;

        RectF SlotRect(int figure, int kind, int slot = 0)
        {
            RectF card = CardRect(figure);
            float w = BoxWidth(kind);
            float h = BoxHeight(kind);
            int perLine = SlotsPerLine(kind);
            int line = slot / perLine;
            int inLine = Math.Min(perLine, SlotsOf(kind) - line * perLine);
            float lineWidth = inLine * w + (inLine - 1) * BoxGap;
            float x = card.CenterX - lineWidth / 2f + slot % perLine * (w + BoxGap);
            return new RectF(x, card.Y + SlotTop(kind) + line * (h + BoxGap), w, h);
        }

        RectF PictureRect(int figure, int kind, int slot)
        {
            RectF box = SlotRect(figure, kind, slot);
            float fit = PictureFit(kind);
            Vector2 size = SlotPictureSize(kind);
            float w = size.X * fit;
            float h = size.Y * fit;
            return new RectF(box.CenterX - w / 2f, box.Y + SlotTitleHeight, w, h);
        }

        void LayoutCards()
        {
            for (int i = 0; i < TeamButtons.Count; ++i)
                TeamButtons[i].RemoveFromParent();
            TeamButtons.Clear();
            for (int i = 0; i < TeamChecks.Count; ++i)
                TeamChecks[i].RemoveFromParent();
            TeamChecks.Clear();
            WrappedNames.Clear();
            MeasureCards();
            bool vehicles = Editor.Body?.IsVehicle == true;
            for (int f = 0; f < Editor.Figures; ++f)
            {
                if (!CardShown(f))
                    continue;
                int figure = f;
                RectF card = CardRect(f);
                TeamChecks.Add(Checkbox(new Vector2(card.X + 12, card.Y + ChecksTop), () => Editor.ClosesIn(figure),
                                        b => Editor.SetClosesIn(figure, b), GameText.CloseInTeam, GameText.CloseInTeamTip));
                UIButton copy = ButtonMedium(0, 0, GameText.CopyToAllTeams, b => Placed(Editor.CopyToAll(figure)));
                copy.Tooltip = vehicles ? GameText.CopyToAllVehiclesTip : GameText.CopyToAllTeamsTip;
                copy.Pos = new Vector2(card.CenterX - copy.Width / 2f, card.Y + ButtonsTop);
                UIButton clear = ButtonMedium(0, 0, GameText.ClearTroopTeam, b => Placed(Editor.Clear(figure)));
                clear.Tooltip = vehicles ? GameText.ClearVehicleTip : GameText.ClearTroopTeamTip;
                clear.Pos = new Vector2(card.CenterX - clear.Width / 2f, card.Y + ButtonsTop + copy.Height + 6f);
                TeamButtons.Add(copy);
                TeamButtons.Add(clear);
            }
            LayoutTeamTable();
        }

        void LayoutTeamTable()
        {
            int lines = Math.Min(ShownLines, CardLines);
            float top = CardsArea.Y + lines * (CardHeight + CardGap) - CardGap + TableGap;
            TeamTableFrame = new RectF(CardsArea.X, top, CardsArea.W, TableFrameHeight);
            TeamTable.RectF = new RectF(CardsArea.X, top + TableHead - ScrollListBase.PaddingTop, CardsArea.W, TableListHeight);
            TeamTable.RequiresLayout = true;
            if (TeamTable.NumEntries == Editor.Figures)
                return;
            var rows = new Array<TeamStatsItem>();
            for (int f = 0; f < Editor.Figures; ++f)
                rows.Add(new TeamStatsItem(this, f));
            TeamTable.SetItems(rows);
        }

        LoadoutKind KindOfTab => Kinds[Math.Clamp(GearPanel.SelectedIndex, 0, Kinds.Length - 1)];

        public void OnDesignChanged()
        {
            NameEntry.Text = Editor.Design?.Name ?? "";
            TeamTable.ScrollToTop();
            FillGear();
            LayoutCards();
        }

        public void Edit(TroopDesign design) => Replace(null, design);

        void LetGo()
        {
            DraggedSwatch = -1;
            HeldItem = null;
        }

        void Replace(Troop body, TroopDesign design)
        {
            void Start()
            {
                if (design != null ? Editor.Edit(design) : Editor.NewDesign(body))
                    OnDesignChanged();
            }
            LetGo();
            if (Editor.Changed && Editor.IsValid)
            {
                MakeMessageBox(this, OpenSave, Start, GameText.TroopDesignUnsavedReplace,
                               Localizer.Token(GameText.Save), Localizer.Token(GameText.DiscardTroopDesign));
                return;
            }
            Start();
        }

        void OnBodyClicked(ArmoryBodyItem item)
        {
            if (item.Body == null || item.Body == Editor.Body)
                return;
            GameAudio.AcceptClick();
            Replace(item.Body, null);
        }

        void OnGearDoubleClicked(ArmoryItem item)
        {
            HeldItem = null;
            if (item.UID == null)
                return;
            if (GearPanel.SelectedIndex == BuildingsTab)
            {
                bool fits = Player.CanArmBuildings(item.Weapon);
                if (fits)
                    for (int slot = 0; slot < PendingPicks.Length; ++slot)
                        PendingPicks[slot] = item.Weapon.UID;
                Placed(fits);
                return;
            }
            Placed(Editor.PutAll(KindOfTab, item.UID));
        }

        void OnGearDragged(ArmoryItem item, DragEvent evt, bool outside)
        {
            if (evt == DragEvent.Begin && item?.IsHeader != true)
                HeldItem = null;
            if (evt != DragEvent.End || !outside || item?.UID == null)
                return;
            PutItemAt(item, Input.CursorPosition);
        }

        bool PutItemAt(ArmoryItem item, Vector2 pos)
        {
            BuildingSlotItem slot = SlotPanel?.List.VisibleItemAt(pos);
            if (slot != null)
            {
                if (item.Weapon != null)
                    SetBuildingSlot(slot.Slot, item.UID);
                else
                    Placed(false);
                return true;
            }
            for (int f = 0; f < Editor.Figures; ++f)
            {
                if (!CardShown(f))
                    continue;
                for (int k = 0; k < Kinds.Length; ++k)
                {
                    for (int s = 0; s < SlotsOf(k); ++s)
                    {
                        if (SlotRect(f, k, s).HitTest(pos))
                        {
                            Placed(Editor.Put(Kinds[k], f, item.UID, s));
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        bool HandleHeldGear(InputState input)
        {
            if (input.RightMouseClick)
            {
                HeldItem = null;
                return true;
            }
            return input.LeftMouseClick && PutItemAt(HeldItem, input.CursorPosition);
        }

        void Placed(bool done)
        {
            if (done)
                GameAudio.AcceptClick();
            else
                GameAudio.NegativeClick();
        }

        void OpenSave()
        {
            LetGo();
            if (!Editor.IsValid)
            {
                GameAudio.NegativeClick();
                return;
            }
            ScreenManager.AddScreen(new ArmorySaveScreen(this));
        }

        void OpenLoad()
        {
            LetGo();
            ScreenManager.AddScreen(new ArmoryLoadScreen(this));
        }

        TroopDesign RefitTarget
        {
            get
            {
                if (Editor.Design == null || Editor.Changed || !Editor.CanBuild
                    || !ResourceManager.GetTroopDesign(Editor.Design.Name, out TroopDesign saved) || saved.IsCreature)
                    return null;
                return saved;
            }
        }

        void OpenRefit()
        {
            LetGo();
            TroopDesign target = RefitTarget;
            if (target == null)
            {
                GameAudio.NegativeClick();
                return;
            }
            ScreenManager.AddScreen(new ArmoryRefitScreen(this, target));
        }

        internal UIButton RefitButtonForTesting => RefitButton;

        internal bool DraggingSwatchForTesting => DraggedSwatch >= 0;

        public override bool HandleInput(InputState input)
        {
            if (DraggedSwatch >= 0)
            {
                if (input.LeftMouseUp)
                {
                    int swatch = DraggedSwatch;
                    DraggedSwatch = -1;
                    int figure = CardAt(input.CursorPosition);
                    if (figure >= 0)
                        Placed(Editor.SetColor(figure, SwatchColor(swatch)));
                }
                return true;
            }
            if (HeldItem != null && HandleHeldGear(input))
                return true;
            if (base.HandleInput(input))
                return true;
            if (EmpireUI != null && EmpireUI.HandleInput(input, this))
                return true;
            if (Editor.Design == null)
                return false;

            if (CardsScroll && HandleCardScroll(input))
                return true;

            for (int i = 0; i < SwatchRects.Count; ++i)
            {
                if (!SwatchRects[i].HitTest(input.CursorPosition))
                    continue;
                ToolTip.CreateTooltip(SwatchTip(i));
                if (input.LeftMouseDoubleClick)
                {
                    Placed(Editor.SetAllColors(SwatchColor(i)));
                    return true;
                }
                if (input.LeftMouseClick)
                {
                    HeldItem = null;
                    DraggedSwatch = i;
                    return true;
                }
            }

            HoveredSlotGear = null;
            HoveredSlotPiece = null;
            for (int f = 0; f < Editor.Figures; ++f)
            {
                if (!CardShown(f))
                    continue;
                for (int k = 0; k < Kinds.Length; ++k)
                {
                    for (int s = 0; s < SlotsOf(k); ++s)
                    {
                        if (!SlotRect(f, k, s).HitTest(input.CursorPosition))
                            continue;
                        if (Kinds[k] == LoadoutKind.Weapons)
                            HoveredSlotGear = ResourceManager.GetGroundWeaponOrNull(Editor.ItemOf(LoadoutKind.Weapons, f, s));
                        else
                            HoveredSlotPiece = ResourceManager.GetGroundGearOrNull(Editor.ItemOf(Kinds[k], f, s));
                        if (input.RightMouseClick)
                        {
                            Placed(Editor.Remove(Kinds[k], f, s));
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        bool HandleCardScroll(InputState input)
        {
            Vector2 at = input.CursorPosition;
            if (CardsArea.HitTest(at) && !TeamTableFrame.HitTest(at) && (input.ScrollIn || input.ScrollOut))
            {
                ScrollCards(input.ScrollIn ? -1 : 1);
                return true;
            }
            if (input.LeftMouseClick && ScrollBarRect.HitTest(at) && !ScrollThumbRect.HitTest(at))
            {
                ScrollCards(at.Y < ScrollThumbRect.Y ? -ShownLines : ShownLines);
                return true;
            }
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            batch.FillRectangle(new RectF(0, 0, ScreenWidth, ScreenHeight), new Color(12, 16, 24));
            if (NameEntry != null)
                batch.FillRectangle(NameBox, NameBoxFill);
            if (Editor.Design != null)
                DrawCards(batch, elapsed.CurrentGameTime);
            base.Draw(batch, elapsed);
            if (Editor.Design != null)
            {
                DrawHeader(batch);
                DrawStats(batch);
                DrawSwatches(batch);
                DrawGearStats(batch);
                DrawExecuteNote(batch);
            }
            EmpireUI?.Draw(batch);
            DrawHeldGear(batch);
            batch.SafeEnd();
        }

        void DrawHeader(SpriteBatch batch)
        {
            batch.DrawString(Fonts.Arial14Bold, HeaderText(), CardsArea.X, CardsArea.Y - 22, Colors.Cream);
        }

        internal string HeaderText()
        {
            Troop body = Editor.Body;
            string name = body.IsAirborne ? string.Format(Localizer.Token(GameText.TroopAirborneName), body.Name) : body.Name;
            if (!body.IsVehicle)
                return string.Format(Localizer.Token(GameText.TroopSquadFireteams), name, Editor.Units, Editor.Figures);
            if (Editor.WeaponSlots == 1 && Editor.GearSlots == 1)
                return string.Format(Localizer.Token(GameText.TroopSquadVehicles), name, Editor.Units);
            return string.Format(Localizer.Token(GameText.TroopSquadSlots), name, Editor.Units, Editor.WeaponSlots, Editor.GearSlots);
        }

        int SoldiersOf(int figure)
        {
            int first = figure * Editor.TeamSize;
            int last = figure == Editor.Figures - 1 ? Editor.Units : first + Editor.TeamSize;
            return Math.Max(last - first, 0);
        }

        void DrawCards(SpriteBatch batch, float clock)
        {
            GameText label = Editor.Body.IsVehicle ? GameText.TroopVehicleNumber : GameText.TroopTeamNumber;
            for (int f = 0; f < Editor.Figures; ++f)
            {
                if (!CardShown(f))
                    continue;
                RectF card = CardRect(f);
                batch.FillRectangle(card, new Color(22, 28, 24));
                batch.DrawRectangle(card, new Color(60, 70, 80));
                DrawSoldiers(batch, new RectF(card.X + 6, card.Y + 6, card.W - 12, PictureHeight), SoldiersOf(f), f, clock);
                string name = string.Format(Localizer.Token(label), f + 1);
                batch.DrawString(Fonts.Arial12Bold, name, card.CenterX - Fonts.Arial12Bold.TextWidth(name) / 2f, card.Y + PictureHeight + 10, Colors.Cream);
                for (int k = 0; k < Kinds.Length; ++k)
                    for (int s = 0; s < SlotsOf(k); ++s)
                        DrawSlot(batch, f, k, s);
            }
            if (CardsScroll)
            {
                batch.FillRectangle(ScrollBarRect, new Color(22, 28, 36));
                batch.FillRectangle(ScrollThumbRect, new Color(90, 105, 130));
            }
            DrawTeamTableHead(batch);
            batch.DrawString(Fonts.Arial10, Hint, CardsArea.X, TeamTableFrame.Bottom + 8, Color.Gray);
        }

        static float TeamColumnWidth(float rowWidth, int columns) => rowWidth / (columns + 1);

        void DrawTeamTableHead(SpriteBatch batch)
        {
            batch.FillRectangle(TeamTableFrame, new Color(22, 28, 24));
            batch.DrawRectangle(TeamTableFrame, new Color(60, 70, 80));
            float x = TeamTableFrame.X + ScrollListBase.PaddingLeft;
            float width = TeamColumnWidth(TeamTableFrame.W - ScrollListBase.PaddingLeft - ScrollListBase.PaddingRight, TeamColumns.Length);
            for (int c = 0; c < TeamColumns.Length; ++c)
            {
                string head = Localizer.Token(TeamColumns[c]);
                float center = x + (c + 1.5f) * width;
                batch.DrawString(Fonts.Arial12Bold, head, center - Fonts.Arial12Bold.TextWidth(head) / 2f, TeamTableFrame.Y + 5f, Color.LightGray);
            }
        }

        internal void DrawTeamRow(SpriteBatch batch, in RectF row, int figure)
        {
            TroopDesignEditor.TeamStats s = Editor.StatsOf(figure);
            float width = TeamColumnWidth(row.W, TeamColumns.Length);
            float y = row.CenterY - Fonts.Arial12.LineSpacing / 2f;
            float x = row.X;
            void Cell(string text, Color color)
            {
                batch.DrawString(Fonts.Arial12, text, x + width / 2f - Fonts.Arial12.TextWidth(text) / 2f, y, color);
                x += width;
            }
            GameText name = Editor.Body.IsVehicle ? GameText.TroopVehicleNumber : GameText.TroopTeamNumber;
            Cell(string.Format(Localizer.Token(name), figure + 1), Colors.Cream);
            Cell(s.DamagePerSecond.String(2), Color.White);
            Cell(RangeText(s), Color.White);
            Cell(s.Speed.String(2), TeamCannotMove(s) ? Color.IndianRed : Color.White);
            Cell(s.Armor.String(2), Color.White);
            Cell(s.Shield.String(1), Color.White);
            Cell(s.Healing.String(2), Color.White);
            Cell(s.Cost.String(1), Color.White);
        }

        void DrawSoldiers(SpriteBatch batch, in RectF area, int count, int figure, float clock)
        {
            Troop squad = Editor.Squad;
            if (squad == null || count <= 0)
                return;
            SubTexture frame = squad.UnitFrame(ParentUniverse.UState, clock * 0.6f % 1f);
            Color? color = Editor.Design?.PaintColor(Player, figure);
            SubTexture paint = color != null ? squad.PaintOf(ParentUniverse.UState, frame) : null;
            float cell = area.W / count;
            float fit = Math.Min(1f, Math.Min(cell / frame.Width, area.H / frame.Height));
            float w = frame.Width * fit;
            float h = frame.Height * fit;
            Rectangle sub = frame.Rect;
            for (int i = 0; i < count; ++i)
            {
                var at = new XnaVector2(area.X + i * cell + (cell - w) / 2f, area.Y + (area.H - h) / 2f);
                batch.Draw(frame.Texture, at, new XnaRect(sub.X, sub.Y, sub.Width, sub.Height), Color.White, 0f,
                           XnaVector2.Zero, fit, SpriteEffects.None, 0f);
                if (paint != null)
                    batch.Draw(paint.Texture, at, new XnaRect(0, 0, paint.Width, paint.Height), color.Value, 0f,
                               XnaVector2.Zero, fit, SpriteEffects.None, 0f);
            }
        }

        static string ItemName(string uid)
        {
            if (ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w))
                return WeaponTemplate.GroundDisplayName(w);
            return ResourceManager.GetGroundGear(uid, out GroundGear piece) ? piece.DisplayName : uid;
        }

        public const string EquipmentSizeText = "(2x2)";

        public static SubTexture PictureOf(GroundGear piece) => piece?.PictureTexture;

        static readonly Color SlotFill = new(18, 24, 36);
        static readonly Color SlotEdge = new(80, 90, 110);
        static readonly Color PictureFill = new(14, 18, 28);
        static readonly Color TakesHeldEdge = new(80, 210, 100);

        void DrawSlot(SpriteBatch batch, int figure, int kind, int slot)
        {
            RectF rect = SlotRect(figure, kind, slot);
            string item = Editor.ItemOf(Kinds[kind], figure, slot);
            batch.FillRectangle(rect, SlotFill);
            batch.DrawRectangle(rect, SlotEdge);
            if (TakesHeldItem(kind))
            {
                batch.FillRectangle(rect, TakesHeldEdge.Alpha(0.12f));
                batch.DrawRectangle(rect, TakesHeldEdge, 2f);
            }
            string title = Localizer.Token(KindTitles[kind]);
            batch.DrawString(Fonts.Arial10, title, rect.X + 6, rect.Y + 3, Color.Gray);
            if (SlotsOf(kind) > 1)
                batch.DrawString(Fonts.Arial10, SlotNumbers[slot], rect.X + 9 + Fonts.Arial10.TextWidth(title), rect.Y + 3, Color.Gray);
            RectF box = PictureRect(figure, kind, slot);
            batch.FillRectangle(box, PictureFill);
            batch.DrawRectangle(box, SlotEdge);
            SubTexture picture = Kinds[kind] == LoadoutKind.Weapons ? PictureOf(ResourceManager.GetGroundWeaponOrNull(item))
                                                                    : PictureOf(ResourceManager.GetGroundGearOrNull(item));
            if (picture != null)
                DrawPicture(batch, picture, box, Color.White);
            if (picture != null || item == null)
                return;
            string[] lines = WrappedName(ItemName(item), box.W - 4f);
            int shown = Math.Min(lines.Length, Math.Max(1, (int)(box.H / Fonts.Arial10.LineSpacing)));
            float y = box.CenterY - shown * Fonts.Arial10.LineSpacing / 2f;
            for (int i = 0; i < shown; ++i)
                batch.DrawString(Fonts.Arial10, lines[i], box.CenterX - Fonts.Arial10.TextWidth(lines[i]) / 2f,
                                 y + i * Fonts.Arial10.LineSpacing, Color.White);
        }

        bool TakesHeldItem(int kind)
        {
            ArmoryItem held = HeldItem;
            if (held == null || held.UID == null)
                return false;
            if (held.Weapon != null)
                return Kinds[kind] == LoadoutKind.Weapons && Editor.Fits(LoadoutKind.Weapons, held.UID);
            LoadoutKind slot = held.Piece?.Slot == GearSlot.Armor ? LoadoutKind.Armor : LoadoutKind.Gear;
            return Kinds[kind] == slot && Editor.Fits(slot, held.UID);
        }

        internal bool SlotsLitForTesting(LoadoutKind kind) => TakesHeldItem((int)kind);

        string[] WrappedName(string name, float width)
        {
            var key = (name, (int)width);
            if (!WrappedNames.TryGetValue(key, out string[] lines))
            {
                lines = Fonts.Arial10.ParseText(name, width).Split('\n');
                WrappedNames[key] = lines;
            }
            return lines;
        }

        void DrawHeldGear(SpriteBatch batch)
        {
            Vector2 at = Input.CursorPosition;
            if (HeldItem == null || GearPanel.Rect.HitTest(at))
                return;
            Vector2 size = HeldItem.PictureSize;
            var box = new RectF(at.X - size.X / 2f, at.Y - size.Y / 2f, size.X, size.Y);
            SubTexture picture = HeldItem.Picture;
            if (picture != null)
            {
                DrawPicture(batch, picture, box, Color.White);
                return;
            }
            batch.FillRectangle(box, new Color(70, 110, 170).Alpha(0.45f));
            batch.DrawRectangle(box, new Color(170, 210, 255));
            string name = HeldItem.DisplayName;
            batch.DrawString(Fonts.Arial12Bold, name, box.CenterX - Fonts.Arial12Bold.TextWidth(name) / 2f, box.CenterY - 20f, Color.White);
        }

        void DrawStats(SpriteBatch batch)
        {
            Troop squad = Editor.Squad;
            if (squad == null)
                return;
            float y = StatsRect.Y + 34;
            void Row(GameText label, string value, Color color)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), StatsRect.X + 12, y, Color.LightGray);
                float w = Fonts.Arial12Bold.TextWidth(value);
                batch.DrawString(Fonts.Arial12Bold, value, StatsRect.Right - 12 - w, y, color);
                y += 22;
            }
            Row(GameText.Strength, squad.Strength.String(1), Color.White);
            Row(GameText.TroopDamagePerSecond, squad.GroundDamagePerSecond(Player).String(1), Color.White);
            Row(GameText.TroopUnits, string.Format(Localizer.Token(GameText.TroopUnitsOfHP), squad.TotalUnits, squad.UnitMaxHP.String(0)), Color.White);
            Row(GameText.TroopArmor, squad.AverageArmor(livingOnly: false).String(2), Color.White);
            Row(GameText.ItemShieldPower, (squad.TotalShields(livingOnly: false) / Math.Max(squad.TotalUnits, 1)).String(1), Color.White);
            Row(GameText.ItemSquadHealing, string.Format(Localizer.Token(GameText.ItemHpPerSecond), squad.SquadHealRate(livingOnly: false).String(2)), Color.White);
            Row(GameText.Speed, SpeedRange(squad), Editor.CannotMove ? Color.IndianRed : Color.White);
            Row(GameText.ProductionCost, Editor.Cost.String(1), Color.White);
            string split = string.Format(Localizer.Token(GameText.TroopCostOfBodyAndLoadout), Editor.BodyCost.String(1), Editor.LoadoutCost.String(1));
            batch.DrawString(Fonts.Arial10, split, StatsRect.Right - 12 - Fonts.Arial10.TextWidth(split), y - 4, Color.Gray);
            y += 12;
            if (!Editor.CanBuild)
                batch.DrawString(Fonts.Arial10, Localizer.Token(Editor.CannotMove ? GameText.TroopDesignCannotMove : GameText.TroopDesignNeedsResearch),
                                 StatsRect.X + 12, y + 4, Color.IndianRed);
        }

        void DrawGearStats(SpriteBatch batch)
        {
            if (HoveredGear != null)
                DrawWeaponStats(batch, HoveredGear, GearPanel?.SelectedIndex == BuildingsTab);
            else if (HoveredPiece != null)
                DrawPieceStats(batch, HoveredPiece);
            else if (HoveredSlotGear != null)
                DrawWeaponStats(batch, HoveredSlotGear, forBuilding: false);
            else if (HoveredSlotPiece != null)
                DrawPieceStats(batch, HoveredSlotPiece);
        }

        void DrawPieceStats(SpriteBatch batch, GroundGear piece)
        {
            float textX = GearStatsRect.X + 12;
            float top = GearStatsRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, piece.DisplayName, textX, top, Colors.Cream);
            bool vehicle = piece.GroundMount == GroundMount.Vehicle;
            GameText fits = piece.Slot == GearSlot.Equipment ? vehicle ? GameText.ItemVehicleGear : GameText.ItemInfantryGear
                                                             : vehicle ? GameText.ItemVehicleArmor : GameText.ItemInfantryArmor;
            batch.DrawString(Fonts.Arial10, Localizer.Token(fits), textX, top + 20, Color.Gray);

            float y = top + 44;
            void Row(GameText label, string value)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), GearStatsRect.X + 12, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, GearStatsRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, Color.White);
                y += 22;
            }
            PieceStatRows(piece, Row);
        }

        internal void PieceStatRows(GroundGear piece, Action<GameText, string> row)
        {
            if (piece.Armor > 0f)
                row(GameText.ItemArmorAdded, piece.Armor.String(2));
            if (piece.GroundSpeed != 0f)
                row(GameText.ItemSpeed, SignedSpeed(piece.GroundSpeed));
            if (piece.ShieldPowerMax > 0f)
            {
                row(GameText.ItemShieldPower, piece.ShieldPowerMax.String(1));
                row(GameText.ItemShieldRecharge, string.Format(Localizer.Token(GameText.ItemPerSecond), piece.ShieldRechargeRate.String(1)));
                row(GameText.ItemShieldPause, string.Format(Localizer.Token(GameText.ItemSeconds), piece.ShieldRechargeDelay.String(1)));
                if (piece.ShieldRechargeCombatRate > 0f)
                    row(GameText.ItemShieldCombatRecharge, string.Format(Localizer.Token(GameText.ItemPerSecond), piece.ShieldRechargeCombatRate.String(1)));
            }
            if (piece.HealPerSecond > 0f)
                row(GameText.ItemHeals, string.Format(Localizer.Token(GameText.ItemHpPerSecond), piece.HealPerSecond.String(2)));
            if (piece.HitChanceBonus > 0f)
                row(GameText.ItemHitChance, $"+{(piece.HitChanceBonus * 100f).String(0)}%");
            if (piece.Stabilized)
                row(GameText.ItemSteadyFire, Localizer.Token(GameText.Yes));
            row(GameText.ProductionCost, string.Format(Localizer.Token(GameText.ItemCostPerUnit), Editor.ActualPieceCost(piece).String(1)));
        }

        internal static string SignedSpeed(float speed) => speed > 0f ? "+" + speed.String(2) : speed.String(2);

        internal static string SpeedRange(Troop squad)
        {
            string slowest = squad.SlowestSpeed.String(2);
            string fastest = squad.FastestSpeed.String(2);
            return slowest == fastest ? slowest : $"{slowest}-{fastest}";
        }

        void DrawWeaponStats(SpriteBatch batch, IWeaponTemplate w, bool forBuilding)
        {
            float textX = GearStatsRect.X + 12;
            float top = GearStatsRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, WeaponTemplate.GroundDisplayName(w), textX, top, Colors.Cream);
            GameText fits = w.GroundMount == GroundMount.Vehicle ? GameText.ItemVehicleWeapon : GameText.ItemInfantryWeapon;
            batch.DrawString(Fonts.Arial10, Localizer.Token(fits), textX, top + 20, Color.Gray);

            float y = top + 44;
            void Row(GameText label, string value, Color color)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), GearStatsRect.X + 12, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, GearStatsRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, color);
                y += 22;
            }
            WeaponStatRows(w, Row, forBuilding);
        }

        internal void WeaponStatRows(IWeaponTemplate w, Action<GameText, string, Color> row, bool forBuilding = false)
        {
            Color plain = Color.White;
            float piercing = GroundFight.ArmorPiercingOf(w, Player);
            GameText aim = w.GroundTarget switch
            {
                GroundTarget.Units => GameText.ItemAimTroops,
                GroundTarget.Buildings => GameText.ItemAimBuildings,
                _ => GameText.ItemAimEither,
            };
            row(w.IsBeam ? GameText.ItemBeamDamage : GameText.ItemDamagePerShot, w.DamageAmount.String(2), plain);
            row(GameText.ItemArmorPiercing, piercing.String(2), piercing > w.GroundArmorPiercing ? Color.Gold : plain);
            if (w.IsBeam)
                row(GameText.ItemBeamTime, string.Format(Localizer.Token(GameText.ItemSeconds), w.BeamDuration.String(2)), plain);
            else
                row(GameText.ItemShotsPerFiring, WeaponTemplate.GroundShotsPerFiring(w).ToString(), plain);
            row(GameText.ItemFiresEvery, string.Format(Localizer.Token(GameText.ItemSeconds), WeaponTemplate.GroundFiringCycle(w).String(2)), plain);
            row(GameText.ItemEffectiveRange, w.GroundEffectiveRange.String(), plain);
            row(GameText.ItemMaxRange, w.GroundMaxRange.String(), plain);
            row(GameText.ItemHitChance, $"{w.HitChance.String(0)}%", plain);
            row(GameText.ItemAimsAt, Localizer.Token(aim), plain);
            if (w.Tag_Guided && !forBuilding)
                row(GameText.ItemGuided, Localizer.Token(GameText.Yes), plain);
            if (w.GroundMaxRange < GroundFight.LeastAirborneReach && Editor.Body?.IsAirborne != true)
                row(GameText.ItemHitsAirborne, Localizer.Token(GameText.No), plain);
            if (w.GroundSpeed != 0f && !forBuilding)
                row(GameText.ItemSpeed, SignedSpeed(w.GroundSpeed), plain);
            row(GameText.TroopDamagePerSecond, WeaponTemplate.GroundDamagePerSecondWithTechs(w, Player.data).String(2), plain);
            row(GameText.ProductionCost, string.Format(Localizer.Token(GameText.ItemCostPerUnit), Editor.ActualItemCost(w).String(1)), plain);
        }

        void DrawSwatches(SpriteBatch batch)
        {
            for (int i = 0; i < SwatchRects.Count; ++i)
            {
                DrawSwatch(batch, SwatchRects[i], i);
            }
            if (DraggedSwatch >= 0)
            {
                Vector2 at = Input.CursorPosition;
                DrawSwatch(batch, new RectF(at.X - 10f, at.Y - 10f, 20f, 20f), DraggedSwatch);
            }
        }

        void DrawSwatch(SpriteBatch batch, in RectF r, int i)
        {
            if (i == 0)
            {
                batch.DrawRectangle(r, OriginalSwatch);
                return;
            }
            batch.FillRectangle(r, SwatchFill(i));
            batch.DrawRectangle(r, Color.Black);
        }

        internal RectF SwatchRectForTesting(int i) => SwatchRects[i];
        internal RectF CardRectForTesting(int figure) => CardRect(figure);

        public override void Update(float fixedDeltaTime)
        {
            if (NameEntry != null)
                UpdateNameLook();
            if (RefitButton != null)
                RefitButton.Enabled = RefitTarget != null;
            base.Update(fixedDeltaTime);
        }

        void UpdateNameLook()
        {
            Color color = Editor.Changed ? Color.OrangeRed : Color.White;
            NameEntry.Color = color;
            NameEntry.HoverColor = color;
            NameEntry.Font = Fonts.Arial20Bold.TextWidth(NameEntry.Text) <= NameBox.W - 5f ? Fonts.Arial20Bold : Fonts.Arial12Bold;
        }

        internal RectF NameBoxForTesting => NameBox;
        internal UITextEntry NameEntryForTesting => NameEntry;

        void DrawExecuteNote(SpriteBatch batch)
        {
            if (SlotPanel == null)
                return;
            batch.DrawString(Fonts.Arial10, ExecuteNote, ExecuteNoteRect.X, ExecuteNoteRect.Y, BuildingPicksPending ? Color.Gold : Color.Gray);
        }

        public void ExitToMenu(string launches)
        {
            ScreenToLaunch = launches;
            ExitScreen();
        }

        public override void ExitScreen()
        {
            LetGo();
            if (Editor.Changed && Editor.IsValid)
            {
                ExitMessageBox(this, SaveInsteadOfLeaving, LeaveAfterDesign, GameText.YouHaveUnsavedChangesSave);
                return;
            }
            LeaveAfterDesign();
        }

        void LeaveAfterDesign()
        {
            if (BuildingPicksPending)
            {
                MakeMessageBox(this, ExecuteAndLeave, Leave, GameText.BuildingWeaponsNotExecuted,
                               Localizer.Token(GameText.ExecuteBuildingWeapons), Localizer.Token(GameText.DiscardTroopDesign));
                return;
            }
            Leave();
        }

        void ExecuteAndLeave()
        {
            Player.SetBuildingWeaponPicks(PendingPicks);
            Leave();
        }

        void SaveInsteadOfLeaving()
        {
            ScreenToLaunch = null;
            OpenSave();
        }

        void Leave()
        {
            string launch = ScreenToLaunch;
            ScreenToLaunch = null;
            HandPauseTo(launch != null ? EmpireUI?.Open(launch) : null);
            base.ExitScreen();
        }

        internal void HandPauseTo(GameScreen next) => next?.TakePauseFrom(this);
    }
}
