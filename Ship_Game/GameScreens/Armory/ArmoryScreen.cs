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

        const float Top = ArmoryFrame.Top;
        const float SideWidth = ArmoryFrame.SideWidth;
        const float CardGap = 12f;
        const float PicturesTop = 26f;
        const float PictureHeight = 104f;
        const float SeparatorSpace = 7f;
        const float PicturesLineTop = PicturesTop + PictureHeight + SeparatorSpace;
        const float SlotsTop = PicturesLineTop + SeparatorSpace;
        const float SlotGap = 8f;
        const float BoxGap = 8f;
        const float StatRow = 17f;
        const int StatLines = 5;
        const float StatColumnGap = 24f;
        internal const int Separators = 4;
        internal static readonly Color SeparatorColor = new(60, 70, 80);
        internal static readonly Color CardFill = new(22, 28, 24);
        const float MostVehicleUpscale = 2f;
        const float ScrollBarWidth = 10f;
        const float LeastCardScale = 0.3f;
        public const int CardsPerLine = 5;
        readonly Map<(string, int), string[]> WrappedNames = new();
        readonly Map<string, Rectangle> VehicleAreas = new();
        readonly Map<string, bool> LargeFramesOf = new();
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
        readonly Array<UIButton> TeamButtons = new();
        readonly Array<UICheckBox> TeamChecks = new();
        readonly Array<Submenu> CardFrames = new();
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
        ArmoryItem HeldItem;
        Planet ColonyAfterLeaving;
        Array<UIButton> PageTabs;
        GameScreen PageScreen;
        GameScreen LeftPage;
        internal string[] BuildingDraft;
        internal TroopDoctrine DoctrineDraft;
        volatile bool DoctrineExecuting;
        TroopDoctrine DoctrineBeingExecuted;
        int BuildingOrdersPending;

        static readonly LoadoutKind[] Kinds = { LoadoutKind.Weapons, LoadoutKind.Gear };
        static readonly GameText[] KindTitles = { GameText.TroopWeapon, GameText.ArmoryGear };
        const int WeaponSlotsPerLine = 3;
        const int GearSlotsPerLine = 4;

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
            PageTabs = ArmoryFrame.AddTo(this, ArmoryPage.TroopDesigns, ShowPage);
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
        }

        void CreateGUI()
        {
            float bottom = ArmoryFrame.Bottom(this);
            var gearRect = new RectF(ArmoryFrame.Margin, Top, SideWidth, (bottom - Top) * 0.5f);
            GearStatsRect = new RectF(ArmoryFrame.Margin, gearRect.Bottom + 10, SideWidth, bottom - gearRect.Bottom - 10);
            Add(new Submenu(GearStatsRect, GameText.ArmoryActiveItem)).SetBackground(Colors.TransparentBlackFill);

            float rightX = ArmoryFrame.RightX(this);
            var bodiesRect = new RectF(rightX, Top, SideWidth, (bottom - Top) * 0.3f);
            var bodies = Add(new SubmenuScrollList<ArmoryBodyItem>(bodiesRect, GameText.TroopBodies, 40));
            bodies.SetBackground(Colors.TransparentBlackFill);
            BodyList = bodies.List;
            BodyList.EnableItemHighlight = true;
            BodyList.OnClick = OnBodyClicked;
            FillBodies();

            ColorRect = new RectF(rightX, bodiesRect.Bottom + 10, SideWidth, 120);
            Add(new Submenu(ColorRect, GameText.SquadColor)).SetBackground(Colors.TransparentBlackFill);
            LayoutSwatches();
            Checkbox(new Vector2(ColorRect.X + 12, ColorRect.Y + 84), () => Editor.Design?.IsDefault == true,
                     b => Editor.SetDefault(b), GameText.DefaultForAutomaticBuilds, GameText.DefaultForAutomaticBuildsTip);
            StatsRect = new RectF(rightX, ColorRect.Bottom + 10, SideWidth, 266);
            Add(new Submenu(StatsRect, GameText.TroopSquad)).SetBackground(Colors.TransparentBlackFill);

            float midX = ArmoryFrame.MiddleX;
            float midWidth = ArmoryFrame.MiddleWidth(this);
            NameBox = new RectF(ScreenWidth / 2f - 105f, ScreenHeight - 50f, 210f, 25f);
            NameEntry = Add(new UITextEntry(NameBox.X + 3, NameBox.Y, NameBox.W - 6, NameBox.H, Fonts.Arial20Bold, ""));
            NameEntry.Text = Editor.Design?.Name ?? "";
            NameEntry.OnTextChanged = text => Editor.SetName(text);
            UpdateNameLook();

            CardsArea = new RectF(midX, Top + 50, midWidth, bottom - Top - 50);
            LayoutCards();

            GearPanel = Add(new SubmenuScrollList<ArmoryItem>(gearRect,
                new LocalizedText[] { GameText.ArmoryTabWeapons, GameText.ArmoryTabGear }, 40));
            GearPanel.SetBackground(Colors.TransparentBlackFill);
            GearPanel.List.EnableItemHighlight = true;
            GearPanel.List.OnClick = item =>
            {
                if (!item.IsHeader)
                    HeldItem = item.UID != null ? item : null;
            };
            GearPanel.List.OnDoubleClick = OnGearDoubleClicked;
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
        }

        internal ArmoryPage Page => PageScreen switch
        {
            BuildingWeaponsScreen => ArmoryPage.BuildingWeapons,
            TroopDoctrineScreen => ArmoryPage.TroopDoctrine,
            _ => ArmoryPage.TroopDesigns,
        };

        internal void ShowPage(ArmoryPage page)
        {
            LetGo();
            if (page == Page)
                return;
            KeepPageDraft();
            CloseLeftPage();
            GameScreen left = PageScreen;
            PageScreen = page switch
            {
                ArmoryPage.BuildingWeapons => new BuildingWeaponsScreen(this),
                ArmoryPage.TroopDoctrine => new TroopDoctrineScreen(this),
                _ => null,
            };
            if (PageScreen == null)
            {
                ClosePageScreen(left);
                return;
            }
            if (left != null)
            {
                LeftPage = left;
                PageScreen.RunOnNextFrame(CloseLeftPage);
            }
            ScreenManager.AddScreenAndLoadContent(PageScreen);
        }

        void KeepPageDraft()
        {
            if (PageScreen is BuildingWeaponsScreen buildings)
                buildings.KeepDraft();
            else if (PageScreen is TroopDoctrineScreen doctrine)
                doctrine.KeepDraft();
        }

        void ClosePage()
        {
            KeepPageDraft();
            ClosePageScreen(PageScreen);
            PageScreen = null;
            CloseLeftPage();
        }

        void CloseLeftPage()
        {
            ClosePageScreen(LeftPage);
            LeftPage = null;
        }

        static void ClosePageScreen(GameScreen page)
        {
            if (page is BuildingWeaponsScreen buildings)
                buildings.Close();
            else if (page is TroopDoctrineScreen doctrine)
                doctrine.Close();
        }

        internal bool ExecutingDoctrine => DoctrineExecuting;

        internal TroopDoctrine DoctrineNow => DoctrineExecuting ? Player.Filled(DoctrineBeingExecuted) : Player.CurrentDoctrine();

        internal bool OrderingBuildingSwitch => System.Threading.Volatile.Read(ref BuildingOrdersPending) > 0;

        internal void QueueBuildingOrder(Action<Empire> order)
        {
            Empire player = Player;
            System.Threading.Interlocked.Increment(ref BuildingOrdersPending);
            ParentUniverse.RunOnSimThread(() =>
            {
                try
                {
                    order(player);
                }
                finally
                {
                    System.Threading.Interlocked.Decrement(ref BuildingOrdersPending);
                }
            });
        }

        internal void ExecuteDoctrine(TroopDoctrine doctrine)
        {
            Empire player = Player;
            TroopDoctrine executed = doctrine.Clone();
            DoctrineBeingExecuted = executed;
            DoctrineExecuting = true;
            ParentUniverse.RunOnSimThread(() =>
            {
                try
                {
                    player.ExecuteDoctrine(executed);
                    player.StartMarkedRefits();
                }
                finally
                {
                    DoctrineExecuting = false;
                }
            });
        }

        internal void LeaveToColony(Planet p)
        {
            ColonyAfterLeaving = p;
            ExitScreen();
        }

        internal bool Highlights(string uid) => Editor.Design?.Uses(uid) == true;

        internal ScrollList<ArmoryBodyItem> BodyListForTesting => BodyList;
        internal UIButton PageTabForTesting(ArmoryPage page) => PageTabs[(int)page];
        internal GameScreen PageScreenForTesting => PageScreen;
        internal Array<Submenu.Tab> GearTabsForTesting => GearPanel.Tabs;
        internal void SelectGearTabForTesting(int tab)
        {
            GearPanel.SelectedIndex = tab;
            FillGear();
        }
        internal ScrollList<ArmoryItem> GearListForTesting => GearPanel.List;
        internal IReadOnlyList<ArmoryItem> ListedGearForTesting => ListedGear;
        internal RectF SlotRectForTesting(int figure, LoadoutKind kind, int slot = 0) => SlotRect(figure, (int)kind, slot);
        internal string EmptySlotTitleForTesting(int figure, LoadoutKind kind, int slot = 0) => EmptySlotTitle(figure, (int)kind, slot);
        internal Submenu CardFrameForTesting(int figure) => CardFrames[figure];
        internal RectF SoldiersRectForTesting(int figure) => SoldiersRect(CardRect(figure));
        internal RectF TeamStatsRectForTesting(int figure) => TeamStatsRect(figure);
        internal RectF StatsRectForTesting => StatsRect;
        internal RectF ColorRectForTesting => ColorRect;
        internal bool CardShownForTesting(int figure) => CardShown(figure);
        internal bool CardsScrollForTesting => CardsScroll;
        internal float CardScaleForTesting => CardScale;
        internal RectF CardsAreaForTesting => CardsArea;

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

        public static string PieceCategory(GroundGear piece) => piece.Group switch
        {
            GroundGear.ArmorGroup => Localizer.Token(GameText.ArmoryCategoryArmor),
            GroundGear.ShieldGroup => Localizer.Token(GameText.ArmoryCategoryShields),
            GroundGear.HealingGroup => Localizer.Token(GameText.ArmoryCategoryKits),
            { Length: > 0 } group => group,
            _ => Localizer.Token(GameText.ArmoryCategoryOther),
        };

        internal static int CompareCategories(string a, string b)
        {
            int byRank = CategoryRank(a).CompareTo(CategoryRank(b));
            return byRank != 0 ? byRank : string.CompareOrdinal(a, b);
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
            categories.Sort(CompareCategories);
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
                    Array<GroundGear> pieces = Editor.PiecesFor();
                    if (pieces.Count == 0)
                        GearPanel.List.AddItem(new ArmoryItem(this, Localizer.Token(GameText.NoTroopGearYet)));
                    var listedPieces = new Array<(string, ArmoryItem)>();
                    for (int i = 0; i < pieces.Count; ++i)
                        listedPieces.Add((PieceCategory(pieces[i]), new ArmoryItem(this, pieces[i])));
                    AddGearCategories(listedPieces);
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

        bool SwatchChosen(int i) => Editor.Design != null && Editor.Design.SquadColor == SwatchColor(i);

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
            float available = CardsArea.H;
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

        public static Vector2 PictureSize(IWeaponTemplate w) => (w.GroundMount & GroundMount.Infantry) == 0 ? VehicleWeaponPicture : InfantryWeaponPicture;

        public static string PictureSizeText(IWeaponTemplate w) => (w.GroundMount & GroundMount.Infantry) == 0 ? "(3x3)" : "(3x2)";

        public static string GroundKindsText(GroundMount kinds)
        {
            if (kinds == GroundMount.Any)
                return Localizer.Token(GameText.GroundKindAll);
            string text = (kinds & GroundMount.Infantry) != 0 ? Localizer.Token(GameText.GroundKindSoldiers) : "";
            if ((kinds & GroundMount.GroundVehicle) != 0)
                text += (text.Length > 0 ? ", " : "") + Localizer.Token(GameText.GroundKindGroundVehicles);
            if ((kinds & GroundMount.Airborne) != 0)
                text += (text.Length > 0 ? ", " : "") + Localizer.Token(GameText.GroundKindAirborne);
            return text.Length > 0 ? text : Localizer.Token(GameText.GroundKindNothing);
        }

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
        int SlotsPerLine(int kind) => Kinds[kind] == LoadoutKind.Gear ? GearSlotsPerLine : WeaponSlotsPerLine;
        int SlotLines(int kind) => (SlotsOf(kind) + SlotsPerLine(kind) - 1) / SlotsPerLine(kind);
        int BoxesInLine(int kind) => Math.Min(SlotsOf(kind), SlotsPerLine(kind));
        float BoxWidth(int kind) => (CardWidth - 16f - (BoxesInLine(kind) - 1) * BoxGap) / BoxesInLine(kind);
        float PictureFit(int kind) => Math.Min(1f, BoxWidth(kind) / SlotPictureSize(kind).X) * CardScale;
        float PictureWidthOf(int kind) => SlotPictureSize(kind).X * PictureFit(kind);
        float PictureHeightOf(int kind) => SlotPictureSize(kind).Y * PictureFit(kind);
        float SlotHeightOf(int kind) => SlotLines(kind) * PictureHeightOf(kind) + (SlotLines(kind) - 1) * BoxGap;

        float SlotTop(int kind)
        {
            float top = SlotsTop;
            for (int k = 0; k < kind; ++k)
                top += SlotHeightOf(k) + SlotGap;
            return top;
        }

        float SlotsLineTop => SlotTop(Kinds.Length) - SlotGap + SeparatorSpace;
        float StatsTop => SlotsLineTop + SeparatorSpace;
        float StatsLineTop => StatsTop + StatLines * StatRow + 3f;
        float ChecksTop => StatsLineTop + SeparatorSpace + 1f;
        float ButtonsTop => ChecksTop + 26f;

        static RectF SoldiersRect(in RectF card) => new(card.X + 6, card.Y + PicturesTop, card.W - 12, PictureHeight);

        RectF TeamStatsRect(int figure)
        {
            RectF card = CardRect(figure);
            return new RectF(card.X + 10, card.Y + StatsTop, card.W - 20, StatLines * StatRow);
        }

        static string RangeText(in TroopDesignEditor.TeamStats s) => s.Weapon != null ? WeaponTemplate.GroundRangeText(s.Weapon) : "-";

        bool TeamCannotMove(in TroopDesignEditor.TeamStats s) => !(s.Speed > 0f) && Editor.Body?.UnitSpeed > 0f;

        RectF SlotRect(int figure, int kind, int slot = 0)
        {
            RectF card = CardRect(figure);
            float w = PictureWidthOf(kind);
            float h = PictureHeightOf(kind);
            int perLine = SlotsPerLine(kind);
            int line = slot / perLine;
            int inLine = Math.Min(perLine, SlotsOf(kind) - line * perLine);
            float lineWidth = inLine * w + (inLine - 1) * BoxGap;
            float x = card.CenterX - lineWidth / 2f + slot % perLine * (w + BoxGap);
            return new RectF(x, card.Y + SlotTop(kind) + line * (h + BoxGap), w, h);
        }

        void LayoutCards()
        {
            for (int i = 0; i < TeamButtons.Count; ++i)
                TeamButtons[i].RemoveFromParent();
            TeamButtons.Clear();
            for (int i = 0; i < TeamChecks.Count; ++i)
                TeamChecks[i].RemoveFromParent();
            TeamChecks.Clear();
            CardFrames.Clear();
            WrappedNames.Clear();
            MeasureCards();
            bool vehicles = Editor.Body?.IsVehicle == true;
            GameText label = vehicles ? GameText.TroopVehicleNumber : GameText.TroopTeamNumber;
            for (int f = 0; f < Editor.Figures; ++f)
            {
                if (!CardShown(f))
                {
                    CardFrames.Add(null);
                    continue;
                }
                int figure = f;
                RectF card = CardRect(f);
                var frame = new Submenu(card, string.Format(Localizer.Token(label), f + 1));
                frame.SetBackground(CardFill);
                CardFrames.Add(frame);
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
        }

        LoadoutKind KindOfTab => Kinds[Math.Clamp(GearPanel.SelectedIndex, 0, Kinds.Length - 1)];

        public void OnDesignChanged()
        {
            NameEntry.Text = Editor.Design?.Name ?? "";
            FillGear();
            LayoutCards();
        }

        public void Edit(TroopDesign design) => Replace(null, design);

        void LetGo()
        {
            HeldItem = null;
            if (PageScreen is BuildingWeaponsScreen buildings)
                buildings.LetGo();
            else if (PageScreen is TroopDoctrineScreen doctrine)
                doctrine.LetGo();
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
            Placed(Editor.PutAll(KindOfTab, item.UID));
        }

        bool PutItemAt(ArmoryItem item, Vector2 pos)
        {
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

        internal bool SwatchChosenForTesting(int i) => SwatchChosen(i);

        public override bool HandleInput(InputState input)
        {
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
                if (input.LeftMouseClick)
                {
                    HeldItem = null;
                    Placed(Editor.SetColor(SwatchColor(i)));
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
            if (CardsArea.HitTest(at) && (input.ScrollIn || input.ScrollOut))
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
                DrawCards(batch, elapsed);
            base.Draw(batch, elapsed);
            if (Editor.Design != null)
            {
                DrawStats(batch);
                DrawSwatches(batch);
                DrawGearStats(batch);
            }
            EmpireUI?.Draw(batch);
            DrawHeldGear(batch);
            batch.SafeEnd();
        }

        int SoldiersOf(int figure)
        {
            int first = figure * Editor.TeamSize;
            int last = figure == Editor.Figures - 1 ? Editor.Units : first + Editor.TeamSize;
            return Math.Max(last - first, 0);
        }

        void DrawCards(SpriteBatch batch, DrawTimes elapsed)
        {
            for (int f = 0; f < CardFrames.Count; ++f)
            {
                Submenu frame = CardFrames[f];
                if (frame == null)
                    continue;
                frame.Draw(batch, elapsed);
                DrawSoldiers(batch, SoldiersRect(CardRect(f)), SoldiersOf(f), elapsed.CurrentGameTime);
                for (int k = 0; k < Kinds.Length; ++k)
                    for (int s = 0; s < SlotsOf(k); ++s)
                        DrawSlot(batch, f, k, s);
                DrawTeamStats(batch, f);
                for (int i = 0; i < Separators; ++i)
                    batch.FillRectangle(Separator(f, i), SeparatorColor);
            }
            if (CardsScroll)
            {
                batch.FillRectangle(ScrollBarRect, new Color(22, 28, 36));
                batch.FillRectangle(ScrollThumbRect, new Color(90, 105, 130));
            }
        }

        internal RectF Separator(int figure, int index)
        {
            if (index == Separators - 1)
            {
                RectF stats = TeamStatsRect(figure);
                return new RectF(stats.CenterX, stats.Y, 1f, stats.H - 2f);
            }
            RectF card = CardRect(figure);
            float top = index == 0 ? PicturesLineTop : index == 1 ? SlotsLineTop : StatsLineTop;
            return new RectF(card.X + 10f, card.Y + top, card.W - 20f, 1f);
        }

        internal void DrawCardsForTesting(SpriteBatch batch) => DrawCards(batch, new DrawTimes());

        void DrawTeamStats(SpriteBatch batch, int figure)
        {
            RectF area = TeamStatsRect(figure);
            int index = 0;
            TeamStatRows(figure, (label, value, color) =>
            {
                RectF cell = TeamStatCell(area, index++);
                string name = Localizer.Token(label);
                bool roomy = Fonts.Arial12.TextWidth(name) + Fonts.Arial12Bold.TextWidth(value) + 6f <= cell.W;
                Graphics.Font nameFont = roomy ? Fonts.Arial12 : Fonts.Arial10;
                Graphics.Font valueFont = roomy ? Fonts.Arial12Bold : Fonts.Arial10;
                batch.DrawString(nameFont, name, cell.X, cell.Y, Color.LightGray);
                batch.DrawString(valueFont, value, cell.Right - valueFont.TextWidth(value), cell.Y, color);
            });
        }

        internal static RectF TeamStatCell(in RectF area, int index)
        {
            float half = (area.W - StatColumnGap) / 2f;
            return new RectF(area.X + index / StatLines * (half + StatColumnGap), area.Y + index % StatLines * StatRow, half, StatRow);
        }

        internal void TeamStatRows(int figure, Action<GameText, string, Color> row)
        {
            TroopDesignEditor.TeamStats s = Editor.StatsOf(figure);
            row(GameText.ItemHitChance, s.Weapon != null ? $"{s.HitChance.String(0)}%" : "-", Color.White);
            row(GameText.GroundDpsSoftHard, WeaponTemplate.SoftHardText(s.SoftDamagePerSecond, s.HardDamagePerSecond, 2), Color.White);
            row(GameText.Range, RangeText(s), Color.White);
            row(GameText.Speed, s.Speed.String(2), TeamCannotMove(s) ? Color.IndianRed : Color.White);
            row(GameText.Cost, s.Cost.String(1), Color.White);
            row(GameText.TroopArmor, s.Armor.ToString(), Color.White);
            row(GameText.ItemAPResist, s.Resist.ToString(), Color.White);
            row(GameText.ItemShieldPower, s.Shield.String(1), Color.White);
            row(GameText.TroopHealsColumn, s.Healing.String(2), Color.White);
        }

        void DrawSoldiers(SpriteBatch batch, in RectF area, int count, float clock)
        {
            Troop squad = Editor.Squad;
            if (squad == null || count <= 0)
                return;
            float share = clock * 0.6f % 1f;
            Color? color = Editor.Design?.PaintColor(Player);
            if (squad.IsVehicle)
            {
                DrawVehicle(batch, squad, area, share, color);
                return;
            }
            SubTexture frame = squad.UnitFrame(ParentUniverse.UState, share);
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

        internal readonly struct VehicleLook
        {
            public readonly SubTexture Frame;
            public readonly SubTexture Paint;
            public readonly Rectangle Solid;
            public readonly Rectangle Source;
            public readonly RectF Drawn;

            public VehicleLook(SubTexture frame, SubTexture paint, in Rectangle solid, in RectF drawn)
            {
                Frame = frame;
                Paint = paint;
                Solid = solid;
                Source = new Rectangle(frame.Rect.X + solid.X, frame.Rect.Y + solid.Y, solid.Width, solid.Height);
                Drawn = drawn;
            }
        }

        internal VehicleLook LookOfVehicle(Troop squad, in RectF area, float share, Color? color)
        {
            bool isLarge = HasLargeFrames(squad);
            string large = isLarge ? squad.LargeFramePath(share) : null;
            SubTexture frame;
            SubTexture paint;
            if (isLarge)
            {
                frame = ResourceManager.TextureOrNull(large);
                paint = color != null ? squad.PicturePaint(large) : null;
            }
            else
            {
                frame = squad.UnitFrame(ParentUniverse.UState, share);
                paint = color != null ? squad.PaintOf(ParentUniverse.UState, frame) : null;
            }
            Rectangle solid = VehicleArea(squad, isLarge, frame);
            float fit = Math.Min(isLarge ? 1f : MostVehicleUpscale, Math.Min(area.W / solid.Width, area.H / solid.Height));
            float w = solid.Width * fit;
            float h = solid.Height * fit;
            return new VehicleLook(frame, paint, solid, new RectF(area.CenterX - w / 2f, area.CenterY - h / 2f, w, h));
        }

        void DrawVehicle(SpriteBatch batch, Troop squad, in RectF area, float share, Color? color)
        {
            VehicleLook look = LookOfVehicle(squad, area, share, color);
            Rectangle source = look.Source;
            Rectangle solid = look.Solid;
            var drawn = new XnaRect((int)look.Drawn.X, (int)look.Drawn.Y, (int)look.Drawn.W, (int)look.Drawn.H);
            batch.Draw(look.Frame.Texture, drawn, new XnaRect(source.X, source.Y, source.Width, source.Height), Color.White);
            if (look.Paint != null)
                batch.Draw(look.Paint.Texture, drawn, new XnaRect(solid.X, solid.Y, solid.Width, solid.Height), color.Value);
        }

        bool HasLargeFrames(Troop squad)
        {
            if (LargeFramesOf.TryGetValue(squad.Name, out bool has))
                return has;
            int frames = Math.Max(squad.num_idle_frames, 1);
            has = squad.LargeFramePath(0f) != null;
            for (int i = 0; has && i < frames; ++i)
                has = ResourceManager.TextureOrNull(squad.LargeFramePath((i + 0.5f) / frames)) != null;
            LargeFramesOf[squad.Name] = has;
            return has;
        }

        Rectangle VehicleArea(Troop squad, bool large, SubTexture shown)
        {
            string key = large ? squad.Name + "/Large" : squad.Name;
            if (VehicleAreas.TryGetValue(key, out Rectangle known))
                return known;
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1, width = 0, height = 0;
            int frames = Math.Max(squad.num_idle_frames, 1);
            for (int i = 0; i < frames; ++i)
            {
                float share = (i + 0.5f) / frames;
                string picture = large ? "Textures/" + squad.LargeFramePath(share) : squad.FramePath(squad.UnitFrame(ParentUniverse.UState, share));
                Color[] pixels = TroopPaint.LoadPixels(picture, out width, out height);
                if (pixels == null)
                    continue;
                for (int y = 0; y < height; ++y)
                {
                    for (int x = 0; x < width; ++x)
                    {
                        if (pixels[y * width + x].A <= 16)
                            continue;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                }
            }
            if (right < 0)
            {
                known = new Rectangle(0, 0, shown.Width, shown.Height);
            }
            else
            {
                known = new Rectangle(left, top, right - left + 1, bottom - top + 1);
            }
            VehicleAreas[key] = known;
            return known;
        }

        static string ItemName(string uid)
        {
            if (ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w))
                return WeaponTemplate.GroundDisplayName(w);
            return ResourceManager.GetGroundGear(uid, out GroundGear piece) ? piece.DisplayName : uid;
        }

        public const string EquipmentSizeText = "(2x2)";

        public static SubTexture PictureOf(GroundGear piece) => piece?.PictureTexture;

        static readonly Color SlotEdge = new(80, 90, 110);
        static readonly Color PictureFill = new(14, 18, 28);
        static readonly Color TakesHeldEdge = new(80, 210, 100);

        string EmptySlotTitle(int figure, int kind, int slot)
        {
            if (Editor.ItemOf(Kinds[kind], figure, slot) != null)
                return null;
            return Localizer.Token(KindTitles[kind]);
        }

        bool SlotHoverLit(int kind, in RectF box) => TakesHeldItem(kind) && box.HitTest(Input.CursorPosition);

        internal bool SlotHoverLitForTesting(int figure, LoadoutKind kind, int slot)
            => SlotHoverLit((int)kind, SlotRect(figure, (int)kind, slot));

        void DrawSlot(SpriteBatch batch, int figure, int kind, int slot)
        {
            RectF box = SlotRect(figure, kind, slot);
            string item = Editor.ItemOf(Kinds[kind], figure, slot);
            batch.FillRectangle(box, PictureFill);
            batch.DrawRectangle(box, SlotEdge);
            if (TakesHeldItem(kind))
            {
                batch.FillRectangle(box, TakesHeldEdge.Alpha(0.12f));
                batch.DrawRectangle(box, SlotHoverLit(kind, box) ? Color.White : TakesHeldEdge, 2f);
            }
            string title = EmptySlotTitle(figure, kind, slot);
            if (title != null)
            {
                Graphics.Font font = SlotTitleFont(title, box.W);
                batch.DrawString(font, title, box.CenterX - font.TextWidth(title) / 2f, box.CenterY - font.LineSpacing / 2f, Color.Gray);
                return;
            }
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

        internal static Graphics.Font SlotTitleFont(string title, float boxWidth)
            => Fonts.Arial12Bold.TextWidth(title) <= boxWidth - 4f ? Fonts.Arial12Bold : Fonts.Arial8Bold;

        bool TakesHeldItem(int kind)
        {
            ArmoryItem held = HeldItem;
            if (held == null || held.UID == null)
                return false;
            if (held.Weapon != null)
                return Kinds[kind] == LoadoutKind.Weapons && Editor.Fits(LoadoutKind.Weapons, held.UID);
            return Kinds[kind] == LoadoutKind.Gear && Editor.Fits(LoadoutKind.Gear, held.UID);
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
            Row(GameText.GroundDpsSoftHard, squad.GroundDamagePerSecondText(Player, 1), Color.White);
            Row(GameText.TroopUnits, string.Format(Localizer.Token(GameText.TroopUnitsOfHP), squad.TotalUnits, squad.UnitMaxHP.String(0)), Color.White);
            Row(GameText.TroopArmor, squad.AverageArmor(livingOnly: false).String(1), Color.White);
            Row(GameText.ItemAPResist, squad.AverageResist(livingOnly: false).String(1), Color.White);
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
                DrawWeaponStats(batch, HoveredGear);
            else if (HoveredPiece != null)
                DrawPieceStats(batch, HoveredPiece);
            else if (HoveredSlotGear != null)
                DrawWeaponStats(batch, HoveredSlotGear);
            else if (HoveredSlotPiece != null)
                DrawPieceStats(batch, HoveredSlotPiece);
        }

        void DrawPieceStats(SpriteBatch batch, GroundGear piece)
        {
            float textX = GearStatsRect.X + 12;
            float top = GearStatsRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, piece.DisplayName, textX, top, Colors.Cream);
            bool vehicle = (piece.GroundMount & GroundMount.Infantry) == 0;
            GameText fits = piece.Group != GroundGear.ArmorGroup ? vehicle ? GameText.ItemVehicleGear : GameText.ItemInfantryGear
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
            row(GameText.ItemMountsOn, GroundKindsText(piece.GroundMount));
            if (piece.Armor > 0)
                row(GameText.ItemArmorAdded, piece.Armor.ToString());
            if (piece.APResist > 0)
                row(GameText.ItemAPResist, piece.APResist.ToString());
            float pieceSpeed = piece.SpeedOn(Editor.Body?.IsAirborne == true);
            if (pieceSpeed != 0f)
                row(GameText.ItemSpeed, SignedSpeed(pieceSpeed));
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

        void DrawWeaponStats(SpriteBatch batch, IWeaponTemplate w)
        {
            float textX = GearStatsRect.X + 12;
            float top = GearStatsRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, WeaponTemplate.GroundDisplayName(w), textX, top, Colors.Cream);
            GameText fits = (w.GroundMount & GroundMount.Infantry) == 0 ? GameText.ItemVehicleWeapon : GameText.ItemInfantryWeapon;
            batch.DrawString(Fonts.Arial10, Localizer.Token(fits), textX, top + 20, Color.Gray);

            float y = top + 44;
            int rows = 0;
            WeaponStatRows(w, (_, _, _) => ++rows);
            float step = WeaponRowStep(rows, GearStatsRect.Bottom - y);
            void Row(GameText label, string value, Color color)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), GearStatsRect.X + 12, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, GearStatsRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, color);
                y += step;
            }
            WeaponStatRows(w, Row);
        }

        public const float WeaponRowHeight = 22f;

        public static float WeaponRowStep(int rows, float room)
            => rows > 0 ? Math.Min(WeaponRowHeight, room / rows) : WeaponRowHeight;

        internal void WeaponStatRows(IWeaponTemplate w, Action<GameText, string, Color> row)
            => WeaponStatRows(w, Player, row, forBuilding: false, Editor.Body?.IsAirborne == true, Editor.ActualItemCost(w));

        internal static void WeaponStatRows(IWeaponTemplate w, Empire player, Action<GameText, string, Color> row, bool forBuilding,
                                            bool airborne = false, float cost = 0f)
        {
            Color plain = Color.White;
            int piercing = GroundFight.ArmorPiercingOf(w, player);
            GameText aim = w.GroundTarget switch
            {
                GroundTarget.Units => GameText.ItemAimTroops,
                GroundTarget.Buildings => GameText.ItemAimBuildings,
                _ => GameText.ItemAimEither,
            };
            row(w.IsBeam ? GameText.ItemBeamDamage : GameText.ItemDamagePerShot, WeaponTemplate.GroundDamageText(w), plain);
            row(GameText.ItemArmorPiercing, piercing.ToString(), piercing > w.GroundArmorPiercing ? Color.Gold : plain);
            float shieldPen = Math.Min(GroundFight.ShieldPenChanceOf(w, player), 100f);
            if (shieldPen > 0f)
                row(GameText.ItemShieldPen, $"{shieldPen.String(0)}%", shieldPen > w.ShieldPenChance ? Color.Gold : plain);
            if (w.IsBeam)
                row(GameText.ItemBeamTime, string.Format(Localizer.Token(GameText.ItemSeconds), w.BeamDuration.String(2)), plain);
            else
                row(GameText.ItemShotsPerFiring, WeaponTemplate.GroundShotsPerFiring(w).ToString(), plain);
            row(GameText.ItemFiresEvery, string.Format(Localizer.Token(GameText.ItemSeconds), WeaponTemplate.GroundFiringCycle(w).String(2)), plain);
            row(GameText.ItemEffectiveRange, w.GroundEffectiveRange.String(), plain);
            row(GameText.ItemMaxRange, w.GroundMaxRange.String(), plain);
            if (GroundFight.Bursts(w))
            {
                float radius = GroundFight.BurstRadiusOf(w, player);
                row(GameText.ItemExplosionRadius, radius.String(), radius > w.ExplosionRadius ? Color.Gold : plain);
            }
            row(GameText.ItemHitChance, $"{w.HitChance.String(0)}%", plain);
            row(GameText.ItemAimsAt, Localizer.Token(aim), plain);
            if (w.Tag_Guided && !forBuilding)
                row(GameText.ItemGuided, Localizer.Token(GameText.Yes), plain);
            if (!forBuilding)
                row(GameText.ItemMountsOn, GroundKindsText(w.GroundMount), plain);
            row(GameText.ItemHits, GroundKindsText(GroundFight.HitsFrom(w, airborne)), plain);
            float carrierSpeed = WeaponTemplate.GroundSpeedOn(w, airborne);
            if (carrierSpeed != 0f && !forBuilding)
                row(GameText.ItemSpeed, SignedSpeed(carrierSpeed), plain);
            row(GameText.GroundDpsSoftHard, WeaponTemplate.SoftHardText(WeaponTemplate.GroundDamagePerSecondWithTechs(w, player.data, hard: false),
                                                                        WeaponTemplate.GroundDamagePerSecondWithTechs(w, player.data, hard: true), 2), plain);
            if (!forBuilding)
                row(GameText.ProductionCost, string.Format(Localizer.Token(GameText.ItemCostPerUnit), cost.String(1)), plain);
        }

        void DrawSwatches(SpriteBatch batch)
        {
            for (int i = 0; i < SwatchRects.Count; ++i)
            {
                DrawSwatch(batch, SwatchRects[i], i);
                if (SwatchChosen(i))
                    batch.DrawRectangle(new RectF(SwatchRects[i].X - 2f, SwatchRects[i].Y - 2f, 24f, 24f), Colors.Cream, 2f);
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

        void SaveInsteadOfLeaving()
        {
            ScreenToLaunch = null;
            ColonyAfterLeaving = null;
            ShowPage(ArmoryPage.TroopDesigns);
            OpenSave();
        }

        bool BuildingDraftUnexecuted => BuildingDraft != null && BuildingWeaponsScreen.Unexecuted(Player, BuildingDraft);
        bool DoctrineDraftUnexecuted => DoctrineDraft != null && !DoctrineDraft.SameAs(DoctrineNow);

        void LeaveAfterDesign()
        {
            KeepPageDraft();
            bool buildings = BuildingDraftUnexecuted;
            bool doctrine = DoctrineDraftUnexecuted;
            if (!buildings && !doctrine)
            {
                Leave();
                return;
            }
            GameText question = buildings && doctrine ? GameText.ArmoryChangesNotExecuted
                              : buildings ? GameText.BuildingWeaponsNotExecuted : GameText.DoctrineNotExecuted;
            MakeMessageBox(this, ExecuteAndLeave, Leave, question,
                           Localizer.Token(GameText.ExecuteBuildingWeapons), Localizer.Token(GameText.DiscardTroopDesign));
        }

        void ExecuteAndLeave()
        {
            if (BuildingDraftUnexecuted)
            {
                string[] draft = BuildingDraft;
                QueueBuildingOrder(player => player.OrderBuildingSwitch(draft));
            }
            if (DoctrineDraftUnexecuted)
                ExecuteDoctrine(DoctrineDraft);
            Leave();
        }

        void Leave()
        {
            ClosePage();
            BuildingDraft = null;
            DoctrineDraft = null;
            string launch = ScreenToLaunch;
            ScreenToLaunch = null;
            Planet colony = ColonyAfterLeaving;
            ColonyAfterLeaving = null;
            HandPauseTo(launch != null ? EmpireUI?.Open(launch) : null);
            base.ExitScreen();
            if (colony != null)
                ParentUniverse.SnapViewColony(colony, combatView: false, stayOnPlanet: true);
        }

        internal void HandPauseTo(GameScreen next) => next?.TakePauseFrom(this);
    }
}
