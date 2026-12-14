using System;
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
    public sealed class ArmoryScreen : GameScreen
    {
        public readonly UniverseScreen ParentUniverse;
        public readonly EmpireUIOverlay EmpireUI;
        public readonly TroopDesignEditor Editor;
        public Empire Player => ParentUniverse.Player;
        string ScreenToLaunch;

        const float Top = 100f;
        const float SideWidth = 320f;
        const float SlotWidth = 270f;
        const float SlotHeight = 46f;

        ScrollList<ArmoryBodyItem> BodyList;
        SubmenuScrollList<ArmoryItem> GearPanel;
        ArmorySquadView SquadView;
        UITextEntry NameEntry;
        RectF StatsRect;
        RectF ColorRect;
        RectF GearStatsRect;
        IWeaponTemplate HoveredGear;
        RectF SlotsRect;
        readonly Array<RectF> SwatchRects = new();
        readonly Array<RectF> SlotRects = new();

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
            GearPanel = Add(new SubmenuScrollList<ArmoryItem>(gearRect,
                new LocalizedText[] { GameText.ArmoryWeapons, GameText.TroopArmor, GameText.ArmoryGear }, 40));
            GearPanel.SetBackground(Colors.TransparentBlackFill);
            GearPanel.List.EnableItemHighlight = true;
            GearPanel.List.OnClick = OnGearClicked;
            GearPanel.List.OnHovered = item => HoveredGear = item?.Weapon;
            GearPanel.OnTabChange = _ => FillGear();
            GearPanel.SelectedIndex = 0;
            FillGear();
            GearStatsRect = new RectF(5, gearRect.Bottom + 10, SideWidth, bottom - gearRect.Bottom - 10);
            Add(new Submenu(GearStatsRect, GameText.ItemStats)).SetBackground(Colors.TransparentBlackFill);

            float rightX = ScreenWidth - SideWidth - 5;
            var bodiesRect = new RectF(rightX, Top, SideWidth, (bottom - Top) * 0.34f);
            var bodies = Add(new SubmenuScrollList<ArmoryBodyItem>(bodiesRect, GameText.TroopBodies, 40));
            bodies.SetBackground(Colors.TransparentBlackFill);
            BodyList = bodies.List;
            BodyList.EnableItemHighlight = true;
            BodyList.OnClick = OnBodyClicked;
            FillBodies();

            StatsRect = new RectF(rightX, bodiesRect.Bottom + 10, SideWidth, 200);
            Add(new Submenu(StatsRect, GameText.TroopSquad)).SetBackground(Colors.TransparentBlackFill);
            ColorRect = new RectF(rightX, StatsRect.Bottom + 10, SideWidth, 120);
            Add(new Submenu(ColorRect, GameText.SquadColor)).SetBackground(Colors.TransparentBlackFill);
            LayoutSwatches();
            Checkbox(new Vector2(ColorRect.X + 12, ColorRect.Y + 84), () => Editor.Design?.IsDefault == true,
                     b => Editor.SetDefault(b), GameText.DefaultForAutomaticBuilds, GameText.DefaultForAutomaticBuildsTip);

            float midX = SideWidth + 15;
            float midWidth = ScreenWidth - 2 * (SideWidth + 15);
            NameEntry = Add(new UITextEntry(midX, Top - 6, 420, Fonts.Arial20Bold, ""));
            NameEntry.Text = Editor.Design?.Name ?? "";
            NameEntry.Color = Colors.Cream;
            NameEntry.OnTextChanged = text => Editor.SetName(text);

            var viewRect = new RectF(midX, Top + 50, midWidth, (bottom - Top) * 0.5f);
            SquadView = Add(new ArmorySquadView(this, viewRect));

            SlotsRect = new RectF(midX, viewRect.Bottom + 10, midWidth, 2 * SlotHeight + 40);
            LayoutSlots();
            float buttonsY = SlotsRect.Bottom + 8;
            UIButton copy = ButtonMedium(midX, buttonsY, GameText.CopyToAllUnits, b => Editor.CopyToAllUnits());
            copy.Tooltip = GameText.CopyToAllUnitsTip;
            UIButton clear = ButtonMedium(midX + copy.Width + 16, buttonsY, GameText.ClearTroopUnit, b =>
            {
                Editor.ClearUnit();
                FillGear();
            });
            clear.Tooltip = GameText.ClearTroopUnitTip;

            UIList bottomRight = AddList(new Vector2(ScreenWidth - 250f, ScreenHeight - 50f));
            bottomRight.LayoutStyle = ListLayoutStyle.ResizeList;
            bottomRight.Direction = new Vector2(-1, 0);
            bottomRight.Padding = new Vector2(16f, 2f);
            UIButton save = bottomRight.Add(ButtonStyle.Medium, GameText.SaveAs, click: b => OpenSave());
            save.Hotkey = InputBindings.FromString("Ctrl+S");
            bottomRight.Add(ButtonStyle.Medium, GameText.Load, click: b => OpenLoad());
            bottomRight.Add(ButtonStyle.Medium, GameText.NewTroopDesign, click: b => Replace(Editor.Body, null)).Tooltip = GameText.NewTroopDesignTip;

            CloseButton(ScreenWidth - 27, 75);
        }

        internal ScrollList<ArmoryBodyItem> BodyListForTesting => BodyList;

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

        void FillGear()
        {
            GearPanel.List.Reset();
            HoveredGear = null;
            if (Editor.Design == null)
                return;
            switch (GearPanel.SelectedIndex)
            {
                case 1:
                    GearPanel.List.AddItem(new ArmoryItem(this, Localizer.Token(GameText.NoTroopArmorYet)));
                    break;
                case 2:
                    GearPanel.List.AddItem(new ArmoryItem(this, Localizer.Token(GameText.NoTroopGearYet)));
                    break;
                default:
                    Array<IWeaponTemplate> weapons = Editor.WeaponsFor(Editor.SelectedMount);
                    for (int i = 0; i < weapons.Count; ++i)
                        GearPanel.List.AddItem(new ArmoryItem(this, weapons[i]));
                    break;
            }
        }

        void LayoutSwatches()
        {
            SwatchRects.Clear();
            float x = ColorRect.X + 12;
            float y = ColorRect.Y + 40;
            for (int i = 0; i <= FixedColors.Length; ++i)
                SwatchRects.Add(new RectF(x + i * 25, y, 20, 20));
        }

        Color? SwatchColor(int i) => i == 0 ? null : FixedColors[i - 1];
        Color SwatchFill(int i) => i == 0 ? Player.EmpireColor : FixedColors[i - 1];

        void LayoutSlots()
        {
            SlotRects.Clear();
            int mounts = Editor.Mounts;
            float width = Math.Min(SlotWidth, (SlotsRect.W - 10 * (mounts - 1)) / Math.Max(mounts, 1));
            for (int m = 0; m < mounts; ++m)
                SlotRects.Add(new RectF(SlotsRect.X + m * (width + 10), SlotsRect.Y + 26, width, SlotHeight));
        }

        RectF ArmorRect => new(SlotsRect.X, SlotsRect.Y + 32 + SlotHeight, SlotWidth, SlotHeight);
        RectF EquipmentRect => new(SlotsRect.X + SlotWidth + 10, SlotsRect.Y + 32 + SlotHeight, SlotWidth, SlotHeight);

        public void OnDesignChanged()
        {
            NameEntry.Text = Editor.Design?.Name ?? "";
            LayoutSlots();
            FillGear();
        }

        public void Edit(TroopDesign design) => Replace(null, design);

        void Replace(Troop body, TroopDesign design)
        {
            void Start()
            {
                if (design != null ? Editor.Edit(design) : Editor.NewDesign(body))
                    OnDesignChanged();
            }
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

        void OnGearClicked(ArmoryItem item)
        {
            if (item.Weapon == null)
                return;
            if (Editor.Put(item.Weapon))
                GameAudio.AcceptClick();
            else
                GameAudio.NegativeClick();
        }

        public void SelectUnit(int unit)
        {
            Editor.SelectUnit(unit);
            FillGear();
        }

        void OpenSave()
        {
            if (!Editor.IsValid)
            {
                GameAudio.NegativeClick();
                return;
            }
            ScreenManager.AddScreen(new ArmorySaveScreen(this));
        }

        void OpenLoad() => ScreenManager.AddScreen(new ArmoryLoadScreen(this));

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            if (EmpireUI != null && EmpireUI.HandleInput(input, this))
                return true;
            if (Editor.Design == null)
                return false;

            for (int i = 0; i < SwatchRects.Count; ++i)
            {
                if (!SwatchRects[i].HitTest(input.CursorPosition))
                    continue;
                ToolTip.CreateTooltip(i == 0 ? GameText.SquadColorEmpireTip : GameText.SquadColorTip);
                if (input.LeftMouseClick)
                {
                    GameAudio.AcceptClick();
                    Editor.SetColor(SwatchColor(i));
                    return true;
                }
            }

            for (int m = 0; m < SlotRects.Count; ++m)
            {
                if (!SlotRects[m].HitTest(input.CursorPosition))
                    continue;
                if (input.LeftMouseClick)
                {
                    GameAudio.AcceptClick();
                    Editor.SelectMount(m);
                    FillGear();
                    return true;
                }
                if (input.RightMouseClick && Editor.ClearMount(m))
                {
                    GameAudio.AcceptClick();
                    FillGear();
                    return true;
                }
            }
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            batch.FillRectangle(new RectF(0, 0, ScreenWidth, ScreenHeight), new Color(12, 16, 24));
            base.Draw(batch, elapsed);
            if (Editor.Design != null)
            {
                DrawHeader(batch);
                DrawSlots(batch);
                DrawStats(batch);
                DrawSwatches(batch);
                DrawGearStats(batch);
            }
            EmpireUI?.Draw(batch);
            batch.SafeEnd();
        }

        void DrawHeader(SpriteBatch batch)
        {
            string header = Editor.Mounts == 1
                ? string.Format(Localizer.Token(GameText.TroopSquadOneMount), Editor.Body.Name, Editor.Units)
                : string.Format(Localizer.Token(GameText.TroopSquadMounts), Editor.Body.Name, Editor.Units, Editor.Mounts);
            batch.DrawString(Fonts.Arial14Bold, header, SquadView.X, SquadView.Y - 22, Colors.Cream);
        }

        void DrawSlots(SpriteBatch batch)
        {
            string unit = string.Format(Localizer.Token(GameText.TroopUnitNumber), Editor.SelectedUnit + 1);
            batch.DrawString(Fonts.Arial14Bold, unit, SlotsRect.X, SlotsRect.Y, Colors.Cream);

            string[] weapons = Editor.WeaponsOfSelectedUnit;
            for (int m = 0; m < SlotRects.Count; ++m)
            {
                string label = Editor.Mounts == 1 ? Localizer.Token(GameText.TroopWeapon)
                                                   : string.Format(Localizer.Token(GameText.TroopWeaponMountSlot), m + 1);
                string weapon = m < weapons.Length ? weapons[m] : null;
                string value = weapon != null ? WeaponName(weapon) : Localizer.Token(GameText.TroopSlotEmpty);
                DrawSlot(batch, SlotRects[m], label, value, selected: m == Editor.SelectedMount, filled: weapon != null);
            }
            DrawSlot(batch, ArmorRect, Localizer.Token(GameText.TroopArmor), Localizer.Token(GameText.TroopSlotEmpty), false, false);
            DrawSlot(batch, EquipmentRect, Localizer.Token(GameText.ArmoryGear), Localizer.Token(GameText.TroopSlotEmpty), false, false);

            batch.DrawString(Fonts.Arial10, Localizer.Token(GameText.ArmoryHint), SlotsRect.X, SlotsRect.Bottom + 44, Color.Gray);
        }

        static string WeaponName(string uid)
            => ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w) ? WeaponTemplate.GroundDisplayName(w) : uid;

        static void DrawSlot(SpriteBatch batch, in RectF rect, string label, string value, bool selected, bool filled)
        {
            batch.FillRectangle(rect, new Color(18, 24, 36));
            batch.DrawRectangle(rect, selected ? Color.Gold : new Color(80, 90, 110), selected ? 2f : 1f);
            batch.DrawString(Fonts.Arial10, label, rect.X + 8, rect.Y + 5, Color.Gray);
            batch.DrawString(Fonts.Arial12Bold, value, rect.X + 8, rect.Y + 22, filled ? Color.White : Color.DimGray);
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
            Row(GameText.TroopArmor, squad.UnitArmor.String(2), Color.White);
            Row(GameText.Speed, squad.UnitSpeed.String(1), Color.White);
            Row(GameText.ProductionCost, Editor.Cost.String(1), Color.White);
            string split = string.Format(Localizer.Token(GameText.TroopCostOfBodyAndLoadout), Editor.BodyCost.String(1), Editor.LoadoutCost.String(1));
            batch.DrawString(Fonts.Arial10, split, StatsRect.Right - 12 - Fonts.Arial10.TextWidth(split), y - 4, Color.Gray);
            y += 12;
            if (!Editor.CanBuild)
                batch.DrawString(Fonts.Arial10, Localizer.Token(GameText.TroopDesignNeedsResearch), StatsRect.X + 12, y + 4, Color.IndianRed);
        }

        IWeaponTemplate ShownGear()
        {
            if (HoveredGear != null)
                return HoveredGear;
            string[] weapons = Editor.WeaponsOfSelectedUnit;
            int mount = Editor.SelectedMount;
            return mount < weapons.Length ? ResourceManager.GetGroundWeaponOrNull(weapons[mount]) : null;
        }

        void DrawGearStats(SpriteBatch batch)
        {
            IWeaponTemplate w = ShownGear();
            if (w == null)
                return;

            float textX = GearStatsRect.X + 12;
            float top = GearStatsRect.Y + 36;
            batch.DrawString(Fonts.Arial12Bold, WeaponTemplate.GroundDisplayName(w), textX, top, Colors.Cream);
            GameText fits = w.GroundMount switch
            {
                GroundMount.Infantry => GameText.ItemInfantryWeapon,
                GroundMount.Vehicle => GameText.ItemVehicleWeapon,
                _ => GameText.ItemAnyWeapon,
            };
            batch.DrawString(Fonts.Arial10, Localizer.Token(fits), textX, top + 20, Color.Gray);

            float y = top + 44;
            void Row(GameText label, string value)
            {
                batch.DrawString(Fonts.Arial12, Localizer.Token(label), GearStatsRect.X + 12, y, Color.LightGray);
                batch.DrawString(Fonts.Arial12Bold, value, GearStatsRect.Right - 12 - Fonts.Arial12Bold.TextWidth(value), y, Color.White);
                y += 22;
            }
            GameText aim = w.GroundTarget switch
            {
                GroundTarget.Units => GameText.ItemAimTroops,
                GroundTarget.Buildings => GameText.ItemAimBuildings,
                _ => GameText.ItemAimEither,
            };
            Row(GameText.ItemDamagePerShot, w.DamageAmount.String(2));
            Row(GameText.ItemShotsPerFiring, WeaponTemplate.GroundShotsPerFiring(w).ToString());
            Row(GameText.ItemFiresEvery, string.Format(Localizer.Token(GameText.ItemSeconds), WeaponTemplate.GroundFiringCycle(w).String(2)));
            Row(GameText.Range, w.BaseRange.String(0));
            Row(GameText.ItemHitChance, $"{w.HitChance.String(0)}%");
            Row(GameText.ItemAimsAt, Localizer.Token(aim));
            Row(GameText.TroopDamagePerSecond, WeaponTemplate.GroundDamagePerSecondWithTechs(w, Player.data).String(2));
            Row(GameText.ProductionCost, string.Format(Localizer.Token(GameText.ItemCostPerUnit), Editor.ActualItemCost(w).String(1)));
        }

        void DrawSwatches(SpriteBatch batch)
        {
            for (int i = 0; i < SwatchRects.Count; ++i)
            {
                RectF r = SwatchRects[i];
                batch.FillRectangle(r, SwatchFill(i));
                bool picked = Editor.Design.Color == SwatchColor(i);
                batch.DrawRectangle(picked ? r.Bevel(2) : r, picked ? Color.White : Color.Black, picked ? 2f : 1f);
            }
        }

        public void ExitToMenu(string launches)
        {
            ScreenToLaunch = launches;
            ExitScreen();
        }

        public override void ExitScreen()
        {
            if (Editor.Changed && Editor.IsValid)
            {
                ExitMessageBox(this, SaveInsteadOfLeaving, Leave, GameText.YouHaveUnsavedChangesSave);
                return;
            }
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
