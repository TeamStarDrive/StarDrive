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
        const float SlotHeight = 44f;

        ScrollList<ArmoryBodyItem> BodyList;
        SubmenuScrollList<ArmoryItem> GearPanel;
        ArmorySquadView SquadView;
        UITextEntry NameEntry;
        RectF StatsRect;
        RectF ColorRect;
        RectF GearStatsRect;
        IWeaponTemplate HoveredGear;
        IWeaponTemplate HoveredSlotGear;
        float HintY;
        readonly Array<RectF> SwatchRects = new();
        readonly RectF[] ColumnRects = new RectF[3];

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

            var viewRect = new RectF(midX, Top + 50, midWidth, 150f);
            SquadView = Add(new ArmorySquadView(this, viewRect));

            float columnsTop = viewRect.Bottom + 12;
            float columnWidth = (midWidth - 30f) / 3f;
            float shareTop = columnsTop + 24 + TroopDesign.MaxPieces * (SlotHeight + 6) + 4;
            float shareHeight = Math.Clamp(bottom - 30 - shareTop, 120f, 280f);
            for (int c = 0; c < Kinds.Length; ++c)
            {
                ColumnRects[c] = new RectF(midX + c * (columnWidth + 15f), columnsTop, columnWidth, shareTop + shareHeight - columnsTop);
                Add(new ArmoryShareControl(Editor, Kinds[c], new RectF(ColumnRects[c].X, shareTop, columnWidth, shareHeight)));
            }
            HintY = shareTop + shareHeight + 4;

            GearPanel = Add(new SubmenuScrollList<ArmoryItem>(gearRect,
                new LocalizedText[] { GameText.ArmoryWeapons, GameText.TroopArmor, GameText.ArmoryGear }, 40));
            GearPanel.SetBackground(Colors.TransparentBlackFill);
            GearPanel.List.EnableItemHighlight = true;
            GearPanel.List.OnDoubleClick = OnGearDoubleClicked;
            GearPanel.List.OnDragOut = OnGearDragged;
            GearPanel.List.OnHovered = item => HoveredGear = item?.Weapon;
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

            CloseButton(ScreenWidth - 27, 75);
        }

        internal ScrollList<ArmoryBodyItem> BodyListForTesting => BodyList;
        internal ScrollList<ArmoryItem> GearListForTesting => GearPanel.List;
        internal RectF SlotRectForTesting(int column, int slot) => SlotRect(column, slot);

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
                    Array<IWeaponTemplate> weapons = Editor.WeaponsFor();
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

        RectF SlotRect(int column, int slot)
            => new(ColumnRects[column].X, ColumnRects[column].Y + 24 + slot * (SlotHeight + 6), ColumnRects[column].W, SlotHeight);

        LoadoutKind KindOfTab => Kinds[Math.Clamp(GearPanel.SelectedIndex, 0, Kinds.Length - 1)];

        public void OnDesignChanged()
        {
            NameEntry.Text = Editor.Design?.Name ?? "";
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

        void OnGearDoubleClicked(ArmoryItem item)
        {
            if (item.Weapon == null)
                return;
            Placed(Editor.Add(KindOfTab, item.Weapon.UID));
        }

        void OnGearDragged(ArmoryItem item, DragEvent evt, bool outside)
        {
            if (evt != DragEvent.End || !outside || item?.Weapon == null)
                return;
            for (int c = 0; c < Kinds.Length; ++c)
            {
                for (int s = 0; s < TroopDesign.MaxPieces; ++s)
                {
                    if (SlotRect(c, s).HitTest(Input.CursorPosition))
                    {
                        Placed(Editor.Put(Kinds[c], s, item.Weapon.UID));
                        return;
                    }
                }
            }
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

            HoveredSlotGear = null;
            for (int c = 0; c < Kinds.Length; ++c)
            {
                LoadoutShare[] pieces = Editor.Pieces(Kinds[c]);
                for (int s = 0; s < TroopDesign.MaxPieces; ++s)
                {
                    if (!SlotRect(c, s).HitTest(input.CursorPosition))
                        continue;
                    if (s < pieces.Length)
                        HoveredSlotGear = ResourceManager.GetGroundWeaponOrNull(pieces[s].Item);
                    if (input.RightMouseClick)
                    {
                        Placed(Editor.Remove(Kinds[c], s));
                        return true;
                    }
                }
            }
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            batch.FillRectangle(new RectF(0, 0, ScreenWidth, ScreenHeight), new Color(12, 16, 24));
            if (Editor.Design != null)
                DrawColumns(batch);
            base.Draw(batch, elapsed);
            if (Editor.Design != null)
            {
                DrawHeader(batch);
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

        void DrawColumns(SpriteBatch batch)
        {
            for (int c = 0; c < Kinds.Length; ++c)
            {
                RectF column = ColumnRects[c];
                batch.DrawString(Fonts.Arial14Bold, Localizer.Token(KindTitles[c]), column.X, column.Y, Colors.Cream);
                LoadoutShare[] pieces = Editor.Pieces(Kinds[c]);
                for (int s = 0; s < TroopDesign.MaxPieces; ++s)
                {
                    bool filled = s < pieces.Length;
                    DrawSlot(batch, SlotRect(c, s), filled ? WeaponName(pieces[s].Item) : Localizer.Token(GameText.TroopSlotEmpty),
                             s, filled ? pieces[s].Percent : 0);
                }
            }
            batch.DrawString(Fonts.Arial10, Localizer.Token(GameText.ArmoryHint), ColumnRects[0].X, HintY, Color.Gray);
        }

        static string WeaponName(string uid)
            => ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w) ? WeaponTemplate.GroundDisplayName(w) : uid;

        static void DrawSlot(SpriteBatch batch, in RectF rect, string name, int slot, int percent)
        {
            batch.FillRectangle(rect, new Color(18, 24, 36));
            batch.DrawRectangle(rect, new Color(80, 90, 110));
            var picture = new RectF(rect.X + 4, rect.Y + 7, 30, 30);
            batch.DrawRectangle(picture, new Color(80, 90, 110));
            bool filled = percent > 0;
            batch.DrawString(Fonts.Arial12Bold, name, picture.Right + 8, rect.Y + (filled ? 9 : 14), filled ? Color.White : Color.DimGray);
            if (!filled)
                return;
            string share = $"{percent}%";
            batch.DrawString(Fonts.Arial12Bold, share, rect.Right - 8 - Fonts.Arial12Bold.TextWidth(share), rect.Y + 9, ArmoryShareControl.ShareColors[slot]);
            ArmoryShareControl.DrawShareBar(batch, new RectF(picture.Right + 7, rect.Y + 30, rect.Right - 8 - picture.Right - 7, 5), slot, percent);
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

        IWeaponTemplate ShownGear() => HoveredGear ?? HoveredSlotGear;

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
