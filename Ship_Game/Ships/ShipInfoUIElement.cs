using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.AI.CombatTactics.UI;
using Ship_Game.Audio;
using Ship_Game.Commands.Goals;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.PathFinder;

namespace Ship_Game.Ships
{
    public sealed class ShipInfoUIElement : UIElement
    {
        public ShipStanceButtons OrdersButtons;
        private readonly Array<TippedItem> ToolTipItems = new Array<TippedItem>();
        public Array<OrdersButton> Orders = new Array<OrdersButton>();

        private readonly UniverseScreen Universe;
        Empire Player => Universe.Player;
        Ship Ship;
        CombatState LastStanceSeen;
        bool OrdersWhileWorking;
        private readonly Selector Sel;
        public Rectangle LeftRect;
        public Rectangle RightRect;
        public Rectangle Housing;
        public Rectangle ShipInfoRect;
        public ToggleButton GridButton;
        Rectangle Power;
        Rectangle Shields;
        Rectangle Ordnance;
        Rectangle ConstructionRect;
        Rectangle MiningRect;
        readonly ProgressBar PBar;
        readonly ProgressBar SBar;
        readonly ProgressBar OBar;
        readonly ProgressBar ConstructionBar;
        readonly ProgressBar MiningBar;
        readonly ProgressBar SalvageHoldBar;
        readonly Rectangle SalvageDerelictRect;
        readonly ProgressBar SalvageDerelictBar;
        readonly ProgressBar SalvageRecoveryBar;
        UITextEntry ShipNameArea;
        private readonly SlidingElement SlidingElement;
        private readonly Rectangle DefenseRect;
        private readonly Rectangle TroopRect;
        private readonly Rectangle FlagRect;  //fbedard
        private bool CanRename   = true;
        private bool ShowModules = true;
        bool ShowIntruders = true;
        private Vector2 StatusArea;

        internal static readonly Color IntrudersRed = new(220, 50, 40), IntrudersGreen = new(90, 200, 90), IntrudersNeutral = new(200, 200, 200);
        static readonly Color IntrudersFrame = new(70, 75, 85), IntrudersSteel = new(110, 150, 190);

        public ShipInfoUIElement(Rectangle r, ScreenManager sm, UniverseScreen universe)
        {
            Universe = universe;
            ScreenManager = sm;
            ElementRect = r;
            FlagRect = new Rectangle(r.X + 365, r.Y + 71, 18, 18);
            Sel = new Selector(r, Color.Black);
            TransitionOnTime = TimeSpan.FromSeconds(0.25);
            TransitionOffTime = TimeSpan.FromSeconds(0.25);
            SlidingElement = new SlidingElement(new Rectangle(r.X - 100, r.Y + r.Height - 140, 530, 130));
            Housing = r;
            LeftRect = new Rectangle(r.X, r.Y + 44, 180, r.Height - 44);
            RightRect = new Rectangle(LeftRect.X + LeftRect.Width, LeftRect.Y, 220, LeftRect.Height);
            int spacing = 2;
            ShipNameArea = new UITextEntry(Housing.X + 41, Housing.Y + 65, 200, Fonts.Arial14Bold, "");
            ShipNameArea.OnTextChanged = (text) =>
            {
                if (Ship != null)
                    Ship.VanityName = text;
            };
            ShipNameArea.Color = tColor;
            
            Power = new Rectangle(Housing.X + 187, Housing.Y + 110, 20, 20);
            PBar = new ProgressBar(Power.X + Power.Width + 15, Power.Y, 150, 18) { color = "green" };
            ToolTipItems.Add(new TippedItem(Power, GameText.IndicatesThisShipsCurrentPower));

            Shields = new Rectangle(Housing.X + 187, Housing.Y + 110 + 20 + spacing, 20, 20);
            SBar = new ProgressBar(Shields.X + Shields.Width + 15, Shields.Y, 150, 18) { color = "blue" };
            ToolTipItems.Add(new TippedItem(Shields, GameText.IndicatesTheTotalPowerOf));

            Ordnance = new Rectangle(Housing.X + 187, Housing.Y + 110 + 20 + spacing + 20 + spacing, 20, 20);
            OBar = new ProgressBar(Ordnance.X + Ordnance.Width + 15, Ordnance.Y, 150, 18);
            ToolTipItems.Add(new TippedItem(Ordnance, GameText.IndicatesThisShipsCurrentStores));

            ConstructionRect = new Rectangle(Housing.X + 187, Housing.Y + 110 + 20 + spacing*3 + 40, 20, 20);
            ConstructionBar = new ProgressBar(ConstructionRect.X + ConstructionRect.Width + 15, ConstructionRect.Y, 150, 18) { color = "yellow" };

            MiningRect = ConstructionRect;
            MiningBar = new ProgressBar(MiningRect.X + MiningRect.Width + 15, MiningRect.Y, 150, 18) { color = "red" };

            // a salvage platform's load in the miner's row, brown as the colony screen's stored production, and its derelict's production left or its recovery's progress in the row below
            SalvageHoldBar = new ProgressBar(MiningRect.X + MiningRect.Width + 15, MiningRect.Y, 150, 18) { color = "brown" };
            SalvageDerelictRect = new Rectangle(MiningRect.X, MiningRect.Y + MiningRect.Height + spacing, 20, 20);
            SalvageDerelictBar = new ProgressBar(SalvageDerelictRect.X + SalvageDerelictRect.Width + 15, SalvageDerelictRect.Y, 150, 18) { color = "red" };
            SalvageRecoveryBar = DerelictSalvageButton.RecoveryBar(SalvageDerelictBar.pBar);

            DefenseRect = new Rectangle(Housing.X + 13, Housing.Y + 112, 22, 22);
            ToolTipItems.Add(new TippedItem(DefenseRect, GameText.IndicatesThisShipsCurrentDefense));
            
            TroopRect = new Rectangle(Housing.X + 13, Housing.Y + 137, 22, 22);
            ToolTipItems.Add(new TippedItem(TroopRect, GameText.IndicatesTheNumberOfTroops));

            ShipInfoRect = new Rectangle(Housing.X + 60, Housing.Y + 110, 115, 115);
            Vector2 gridRect = new Vector2(Housing.X + 16, Universe.ScreenHeight - 45);
            GridButton = new ToggleButton(gridRect, ToggleButtonStyle.Grid, "SelectionBox/icon_grid")
            {
                IsToggled = true
            };

            float startX = OBar.pBar.X - 15;
            var ordersBarPos = new Vector2(startX, (Ordnance.Y + Ordnance.Height + spacing + 3));

            OrdersButtons = new ShipStanceButtons(universe, ordersBarPos);
        }

        // the strength tab's size, its reach under the panel's right edge and its overlap with the drawer's top
        const int StrengthTabWidth = 144, StrengthTabHeight = 36, StrengthTabUnder = 24, StrengthTabOnDrawer = 6;
        // the drawer frame's left, middle and right slices, its border and body heights, and where its top border ends
        static readonly int[] TabSliceX = { 0, 230, 470 }, TabSliceW = { 16, StrengthTabWidth - 16 - 27, 27 };
        const int FrameBorder = 10, FrameBody = 110, DrawerTopEnd = 493;

        int OrderColumns;

        int DrawerOut(int columns) => (int)(columns * 55 * (1f - TransitionPosition)) + (SlidingElement.Open ? 20 - columns : 0);

        // out from under the panel's right edge as the drawer opens, all the way back under as it closes; none for a ship of no strength
        bool StrengthTab(Ship s, int columns, out Rectangle tab)
        {
            tab = default;
            if (!SlidingElement.Open && TransitionPosition >= 1f || s.GetStrength() <= 0f)
                return false;
            int slide = (int)(Math.Max(columns * 55, StrengthTabWidth - StrengthTabUnder) * TransitionPosition);
            tab = new Rectangle(Housing.Right - StrengthTabUnder - slide, SlidingElement.Housing.Y - StrengthTabHeight + StrengthTabOnDrawer,
                                StrengthTabWidth, StrengthTabHeight);
            return true;
        }

        // the ship's strength in its empire's color, on a tab running on into the drawer and closed by a bottom border past the drawer's end; drawn before the drawer and the panel, which cover its ends
        void DrawStrengthTab(SpriteBatch batch, Ship s, int columns, int drawerOut)
        {
            if (!StrengthTab(s, columns, out Rectangle tab))
                return;
            SubTexture frame = ResourceManager.Texture("SelectionBox/unitselmenu_tab");
            int drawerEnd = SlidingElement.Housing.X + drawerOut + DrawerTopEnd;
            for (int c = 0, dx = tab.X; c < 3; dx += TabSliceW[c], ++c)
            {
                int onDrawer = Math.Clamp(drawerEnd - dx, 0, TabSliceW[c]);
                DrawTabSlice(batch, frame, c, dx, 0, onDrawer, tab.Y, closed: false);
                DrawTabSlice(batch, frame, c, dx, onDrawer, TabSliceW[c] - onDrawer, tab.Y, closed: true);
            }
            string text = string.Format(Localizer.Token(GameText.ShipStrengthShort), s.GetStrength().GetNumberString(compact: true));
            // from just past the panel's edge, so a long number has room, in the middle of the dark above the drawer, its digits a pixel above their line's middle
            float bodyMiddle = tab.Y + (FrameBorder + StrengthTabHeight - StrengthTabOnDrawer) / 2f;
            float textY = bodyMiddle - Fonts.Arial12Bold.MeasureString(text).Y / 2f + 1f;
            batch.DrawString(Fonts.Arial12Bold, text, new Vector2(tab.X + StrengthTabUnder + 8, (int)textY), s.Loyalty.EmpireColor);
        }

        // closed, the slice's body ends in the frame's bottom border, in line with the drawer's top border
        void DrawTabSlice(SpriteBatch batch, SubTexture frame, int c, int dx, int from, int width, int y, bool closed)
        {
            if (width <= 0)
                return;
            int srcX = frame.X + TabSliceX[c] + from, x = dx + from;
            int bodyH = StrengthTabHeight - FrameBorder - (closed ? StrengthTabOnDrawer : 0);
            int srcBodyH = FrameBody * bodyH / (StrengthTabHeight - FrameBorder);
            batch.Draw(frame.Texture, new Rectangle(x, y, width, FrameBorder), new Rectangle(srcX, frame.Y, width, FrameBorder), Color.White);
            batch.Draw(frame.Texture, new Rectangle(x, y + FrameBorder, width, bodyH), new Rectangle(srcX, frame.Y + FrameBorder, width, srcBodyH), Color.White);
            if (closed)
                batch.Draw(frame.Texture, new Rectangle(x, y + FrameBorder + bodyH, width, FrameBorder),
                           new Rectangle(srcX, frame.Y + FrameBorder + FrameBody, width, FrameBorder), Color.White);
        }

        void DrawOrderButtons(SpriteBatch batch, float transitionOffset)
        {
            foreach (OrdersButton ob in Orders)
            {
                Rectangle r = ob.ClickRect;
                r.X -= (int)(transitionOffset * 300f);
                ob.Draw(batch, ScreenManager.input.CursorPosition, r);
            }
        }
        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            Ship s = Ship;
            if (Universe.SelectedShip == null || s?.ShipData == null)
                return;  //fbedard

            float transitionOffset = 0f.SmoothStep(1f, TransitionPosition);
            int columns = OrderColumns, drawerOut = DrawerOut(columns);
            DrawStrengthTab(batch, s, columns, drawerOut);
            SlidingElement.Draw(ScreenManager, drawerOut);

            DrawOrderButtons(batch, transitionOffset);
            batch.Draw(ResourceManager.Texture("SelectionBox/unitselmenu_main"), Housing, Color.White);
            bool boarded = s.TroopsAreBoardingShip;
            if (!boarded)
                ShowIntruders = true;
            GridButton.IsToggled = boarded ? !ShowIntruders : ShowModules;
            if (GridButtonShown)
                GridButton.Draw(batch, elapsed);

            Vector2 namePos       = new(Housing.X + 30, Housing.Y + 63);
            Vector2 shipSuperName = new(Housing.X + 30, Housing.Y + 79);
            ShipNameArea.SetPos(namePos);
            ShipNameArea.Draw(batch, elapsed);

            //Added by McShooterz:
            string longName = s.Name + " - " + Localizer.GetRole(s.DesignRole, s.Loyalty);
            if (s.ShipData.ShipCategory != ShipCategory.Unclassified)
                longName += " - "+s.ShipData.ShipCategory;

            batch.DrawString(Fonts.Visitor10, longName, shipSuperName, Color.Orange);

            var shipStatus = new Vector2(Sel.Rect.X + Sel.Rect.Width - 168, Housing.Y + 64).ToFloored();
            SalvageDerelict salvage = s.IsSalvagePlatform ? SalvageDerelict.OfPlatform(s) : null;
            string status = s.IsSalvagePlatform ? SalvageStatus(s, salvage) : ShipListScreenItem.GetStatusText(s);
            string text = Fonts.TahomaBold9.ParseText(status, 120);
            batch.DrawString(Fonts.TahomaBold9, text, shipStatus, tColor);

            if (ShowsIntruders)
                DrawIntruders(batch, s);
            else
                s.RenderOverlay(batch, ShipInfoRect, (ShowModules || boarded) && s.Loyalty.CanBeScannedByPlayer);
            batch.Draw(ResourceManager.Texture("Modules/NuclearReactorMedium"), Power, Color.White);
            batch.Draw(ResourceManager.Texture("Modules/Shield_1KW"), Shields, Color.White);
            batch.Draw(ResourceManager.Texture("Modules/Ordnance"), Ordnance, Color.White);

            PBar.Max      = s.PowerStoreMax;
            PBar.Progress = s.PowerCurrent;
            SBar.Max      = s.ShieldMax;
            SBar.Progress = s.ShieldPower;
            OBar.Max      = s.OrdinanceMax;
            OBar.Progress = s.Ordinance;
            PBar.Draw(batch);
            SBar.Draw(batch);
            OBar.Draw(batch);
            batch.Draw(ResourceManager.Texture("UI/icon_shield"), DefenseRect, Color.White);
            var defPos = new Vector2(DefenseRect.X + DefenseRect.Width + 2, DefenseRect.Y + 11 - Fonts.Arial12Bold.LineSpacing / 2);
            float totalBoardingDefense = s.CurrentMechanicalBoardingDefense + s.TroopBoardingDefense;
            batch.DrawString(Fonts.Arial12Bold, totalBoardingDefense.String(0), defPos, Color.White);
            batch.Draw(ResourceManager.Texture("UI/icon_troop_shipUI"), TroopRect, Color.White);
            DrawTroopStatus(s);
            OrdersButtons.Draw(batch, elapsed);
            //fbedard: Display race icon
            batch.Draw(ResourceManager.Flag(s.Loyalty), FlagRect, s.Loyalty.EmpireColor);

            Vector2 mousePos = Universe.Input.CursorPosition;

            //Added by McShooterz: new experience level display
            var star     = new Rectangle(TroopRect.X, TroopRect.Y + 23, 22, 22);
            var levelPos = new Vector2(star.X + star.Width + 2, star.Y + 11 - Fonts.Arial12Bold.LineSpacing / 2);
            batch.Draw(ResourceManager.Texture("UI/icon_experience_shipUI"), star, Color.White);
            batch.DrawString(Fonts.Arial12Bold, s.Level.ToString(), levelPos, Color.White);
            if (star.HitTest(mousePos))
                ToolTip.CreateTooltip(GameText.IndicatesAShipsExperienceLevel2);

            //Added by McShooterz: kills display
            star       = new Rectangle(star.X, star.Y + 19, 22, 22);
            levelPos   = new Vector2(star.X + star.Width + 2, star.Y + 11 - Fonts.Arial12Bold.LineSpacing / 2);
            StatusArea = new Vector2(Housing.X + 175, Housing.Y + 15);
            batch.Draw(ResourceManager.Texture("UI/icon_kills_shipUI"), star, Color.White);
            batch.DrawString(Fonts.Arial12Bold, s.Kills.ToString(), levelPos, Color.White);
            int numStatus = 0;

            // FB - limit data display to non player ships
            if (HelperFunctions.DataVisibleToPlayer(s.Loyalty))
            {
                DrawConstructionStatus(batch, mousePos);
                DrawMiningStatus(batch, mousePos);
                DrawSalvageStatus(batch, mousePos, salvage);
                DrawCarrierStatus(mousePos, s);
                DrawResupplyReason(batch, s);
                DrawRadiationDamageWarning(s);
                DrawPack(batch, mousePos, s, ref numStatus);
                DrawFTL(batch, mousePos, s, ref numStatus);
                DrawInhibited(batch, mousePos, s, ref numStatus);
                DrawEmp(batch, mousePos, s, ref numStatus);
            }
            DrawCargoUsed(batch, mousePos, s, ref numStatus);
            DrawRefundLoad(batch, mousePos, s, ref numStatus);
            if (HelperFunctions.DataVisibleToPlayer(s.Loyalty))
                DrawStructuralIntegrity(batch, mousePos, s, ref numStatus); // last, as its repair rate runs on to the right
        }

        void DrawIconWithTooltip(SpriteBatch batch, SubTexture icon, Func<string> tooltip, Vector2 mousePos, Color color, int numStatus)
        {
            var rect = new Rectangle((int)StatusArea.X + numStatus * 53, (int)StatusArea.Y, 48, 32);
            batch.Draw(icon, rect, color);
            if (rect.HitTest(mousePos)) ToolTip.CreateTooltip(tooltip());
        }

        void DrawIconWithTooltip(SpriteBatch batch, SubTexture icon, in LocalizedText tooltip, Vector2 mousePos, Color color, int numStatus)
        {
            var rect = new Rectangle((int)StatusArea.X + numStatus * 53, (int)StatusArea.Y, 48, 32);
            batch.Draw(icon, rect, color);
            if (rect.HitTest(mousePos)) ToolTip.CreateTooltip(tooltip);
        }

        void DrawPack(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            SubTexture iconPack = ResourceManager.Texture("StatusIcons/icon_pack");

            if (!ship.Loyalty.HavePackMentality)
                return;

            var packRect = new Rectangle((int)StatusArea.X, (int)StatusArea.Y, 48, 32);
            batch.Draw(iconPack, packRect, Color.White);
            var textPos          = new Vector2(packRect.X + 26, packRect.Y + 15);
            float damageModifier = ship.PackDamageModifier * 100f;
            batch.DrawString(Fonts.Arial12, damageModifier.ToString("0")+"%", textPos, Color.White);
            if (packRect.HitTest(mousePos))
                ToolTip.CreateTooltip(GameText.IndicatesThisShipsCurrentBonus);

            numStatus++;
        }

        void DrawFTL(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            SubTexture iconBoosted = ResourceManager.Texture("StatusIcons/icon_boosted");
            if (ship.FTLModifier < 1f && !ship.Inhibited)
            {
                DrawIconWithTooltip(batch, iconBoosted,
                    () => $"{Localizer.Token(GameText.FtlSpeedReducedInThis)}{1f-ship.FTLModifier:P0}\n\nEngine State: {ship.WarpState}",
                    mousePos, Color.PaleVioletRed, numStatus);
            }

            if (ship.FTLModifier >= 1f && !ship.Inhibited && ship.engineState == Ship.MoveState.Warp)
            {
                DrawIconWithTooltip(batch, iconBoosted,
                    () => $"{Localizer.Token(GameText.FtlSpeedIncreasedInThis)}{ship.FTLModifier-1f:P0}\n\nEngine State: FTL",
                    mousePos, Color.LightGreen, numStatus);
            }
            numStatus++;
        }

        void DrawEmp(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            if (!ship.EMPDisabled)
                return;

            SubTexture iconDisabled = ResourceManager.Texture("StatusIcons/icon_disabled");
            DrawIconWithTooltip(batch, iconDisabled, GameText.EmpOverloadShipIsDisabled, mousePos,
                Color.White, numStatus);

            var textPos    = new Vector2((int)StatusArea.X + 25 + numStatus * 53, (int)StatusArea.Y);
            float empState = ship.EMPDamage / ship.EmpTolerance;
            batch.DrawString(Fonts.Arial12, empState.String(1), textPos, Color.White);
            numStatus++;
        }

        void DrawStructuralIntegrity(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            // shown with I-slot damage, and with any damage while the ship repairs; one being dismantled never repairs
            bool repairs = ship.CanRepair && !ship.Dismantling;
            if (ship.InternalSlotsHealthPercent > 0.999f && (ship.HealthPercent > 0.999f || !repairs))
                return;

            SubTexture iconStructure = ResourceManager.Texture("StatusIcons/icon_structure");
            DrawIconWithTooltip(batch, iconStructure, GameText.StructuralIntegrityOfTheShip, mousePos,
                Color.White, numStatus);

            var textPos = new Vector2((int)StatusArea.X + 33 + numStatus * 53, (int)StatusArea.Y + 15);
            int integrity = (int)(ship.InternalSlotsHealthPercent * 100);
            string integrityText = $"{integrity}%";
            if (repairs) // a ship fighting, just hit or being dismantled gets no repair, so it shows no rate
            {
                float repairPerSec = ship.CurrentRepairPerSecond;
                float timeUntilRepaired = (ship.HealthMax - ship.Health) / repairPerSec;
                integrityText += $" +{(int)repairPerSec}/s {timeUntilRepaired.TimeString()}";
            }
            batch.DrawString(Fonts.Arial12, integrityText, textPos, Color.White);
            numStatus++;
        }

        void DrawInhibited(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            if (!ship.Inhibited)
                return;

            SubTexture icon;
            GameText text;

            switch (ship.InhibitionSource)
            {
                case Ship.InhibitionType.GlobalEvent:
                    {
                        icon = ResourceManager.Texture("StatusIcons/icon_flux");
                        text = GameText.IndicatesThatThisShipCannot4;
                        break;
                    }
                case Ship.InhibitionType.GravityWell:
                    {
                        icon = ResourceManager.Texture("StatusIcons/icon_gravwell");
                        text = GameText.IndicatesThatThisShipCannot4;
                        DrawInhibitWarning(batch, numStatus, mousePos, ship);
                        break;
                    }
                case Ship.InhibitionType.EnemyShip:
                    {
                        icon = ResourceManager.Texture("StatusIcons/icon_inhibited");
                        text = GameText.IndicatesThatThisShipCannot3;
                        break;
                    }
                default:
                    return;
            }

            DrawIconWithTooltip(batch, icon, text, mousePos, Color.White, numStatus);
            numStatus++;
        }

        void DrawInhibitWarning(SpriteBatch batch, int numStatus, Vector2 mousePos, Ship ship)
        {
            if (Universe.UState.P.DisableInhibitionWarning || Universe.ShowingFTLOverlay)
                return;

            string text = "Inhibited";
            Graphics.Font font = Fonts.Arial20Bold;
            RectF rect = new(StatusArea.X + numStatus * 53, StatusArea.Y - 24, font.MeasureString(text));

            batch.DrawString(font, text, rect.Pos, Universe.CurrentFlashColorRed);
            if (rect.HitTest(mousePos))
                ToolTip.CreateTooltip(GameText.ThisShipIsInhibitedAnd);

            Planet p = ship.System?.IdentifyGravityWell(ship);
            if (p != null)
                Universe.DrawCircleProjected(p.Position, p.GravityWellRadius, Universe.CurrentFlashColorRed);
        }

        void DrawCargoUsed(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            if (ship.CargoSpaceUsed.AlmostZero()) 
                return;

            foreach (Cargo cargo in ship.EnumLoadedCargo())
                DrawGood(batch, mousePos, cargo.CargoId, cargo.Amount, ref numStatus);
        }

        // a builder carrying a refund shows its load as a freighter's production
        void DrawRefundLoad(SpriteBatch batch, Vector2 mousePos, Ship ship, ref int numStatus)
        {
            if (ship.AI.OrderQueue.TryPeekFirst(out ShipAI.ShipGoal order) && order.Goal is DeliverRefund { Load: > 0f } delivery)
                DrawGood(batch, mousePos, "Production", delivery.Load, ref numStatus);
        }

        void DrawGood(SpriteBatch batch, Vector2 mousePos, string cargoId, float amount, ref int numStatus)
        {
            SubTexture texture = ResourceManager.Texture("Goods/" + cargoId);
            var goodRect = new Rectangle((int)StatusArea.X + numStatus * 53, (int)StatusArea.Y, 32, 32);
            batch.Draw(texture, goodRect, Color.White);

            var textPos = new Vector2(goodRect.X + 32, goodRect.Y + 16 - Fonts.Arial12.LineSpacing / 2);
            batch.DrawString(Fonts.Arial12, amount.ToString("0"), textPos, Color.White);

            if (goodRect.HitTest(mousePos))
            {
                Good good = ResourceManager.TransportableGoods.Find(g => g.UID == cargoId);
                if (good != null)
                    ToolTip.CreateTooltip($"{new LocalizedText(good.NameIndex).Text}\n\n{new LocalizedText(good.DescriptionIndex).Text}",
                                          codexUid: Codex.CodexHooks.Find(new LocalizedText(good.DescriptionIndex)));
            }
            numStatus++;
        }

        void DrawResupplyReason(SpriteBatch batch, Ship ship)
        {
            string text = "";
            Color color = Color.Red;
            if (ship.ScuttleTimer > 0)
                text = $"Ship will be Scuttled in {(int)ship.ScuttleTimer} seconds";
            else
                switch (ship.Supply.Resupply())
                {
                    case ResupplyReason.NotNeeded:
                        if (ship.HealthPercent < ShipResupply.RepairDoneThreshold && (ship.AI.State == AIState.Resupply || ship.AI.State == AIState.ResupplyEscort))
                        {
                            text = $"Repairing Ship by Resupply ({(int)(ship.HealthPercent * 100)}%)";
                        }
                        else if (ship.CanRepair && ship.HealthPercent < 1f)
                        {
                            Planet repairPlanet = ship.RepairPlanet;
                            text = repairPlanet != null
                                ? $"Repairing at {repairPlanet.Name} ({(int)(ship.HealthPercent * 100)}%)"
                                : $"Self Repairing Ship ({(int)(ship.HealthPercent * 100)}%)";
                            color = Color.Yellow;
                        }
                        else
                        {
                            return;
                        }
                        break;
                    case ResupplyReason.LowOrdnanceNonCombat:
                    case ResupplyReason.RequestResupplyForOrbital when ship.OrdnancePercent < ShipResupply.OrdnanceThresholdCombat:
                    case ResupplyReason.LowOrdnanceCombatOrDepleted: text = "Ammo Reserves Critical";           break;
                    case ResupplyReason.NoCommand:                   text = "No Command, Cannot Attack";        break;
                    case ResupplyReason.FighterReactorsDamaged:      text = "Reactors Damaged";                 break;
                    case ResupplyReason.LowHealth:                   text = "Structural Integrity Compromised"; break;
                    case ResupplyReason.LowTroops:
                        text = "Need Troops";
                        int numTroopRebasing = ship.NumTroopsRebasingHere;
                        if (numTroopRebasing > 0)
                            text += " (" + numTroopRebasing + " on route)";
                        break;
                }
            var supplyTextPos = new Vector2(Housing.X + 175, Housing.Y + 5);
            batch.DrawString(Fonts.Arial12, text, supplyTextPos, color);
        }

        void DrawRadiationDamageWarning(Ship ship)
        {
            if (ship.System == null || !ship.System.ShipWithinRadiationRadius(ship) || ship.IsImmuneToStarRadiation)
                return;

            var radiationTextPos = new Vector2(Housing.X + 50, Housing.Y - Fonts.Arial12.LineSpacing);
            string text = "Ship is taking radiation damage from a nearby star!";
            ScreenManager.SpriteBatch.DrawString(Fonts.Arial12Bold, text, radiationTextPos, Color.Red);
        }

        void DrawTroopStatus(Ship s) // Expanded by Fat Bastard
        {
            var troopPos     = new Vector2(TroopRect.X + TroopRect.Width + 2, TroopRect.Y + 11 - Fonts.Arial12Bold.LineSpacing / 2);
            int playerTroops = s.NumPlayerTroopsOnShip;
            int enemyTroops  = s.NumAiTroopsOnShip;
            int allTroops    = playerTroops + enemyTroops;
            if (s.TroopsAreBoardingShip)
            {
                IntrudersColors(s.BoardersEmpire, s.Loyalty, out Color boardersColor, out Color defendersColor);
                DrawHorizontalValues(s.BoarderSquads, boardersColor, ref troopPos, withSlash: false);
                DrawHorizontalValues(s.TroopCount, defendersColor, ref troopPos);
            }
            else
            {
                Color statusColor = s.Loyalty == Player ? Color.LightGreen : Color.Red;
                DrawHorizontalValues(allTroops, statusColor, ref troopPos, withSlash: false);
            }

            DrawHorizontalValues(s.TroopCapacity, Color.White, ref troopPos);
            if (s.Carrier.HasActiveTroopBays)
                DrawHorizontalValues(s.Carrier.AvailableAssaultShuttles, Color.CadetBlue, ref troopPos);
        }

        internal void DrawIntruders(SpriteBatch batch, Ship s)
        {
            var area = new Rectangle(ShipInfoRect.X + 20, ShipInfoRect.Y, ShipInfoRect.Width - 13, ShipInfoRect.Height);
            float boarders = s.BoardersStrength, crew = s.CrewStrength;
            float defenses = s.CurrentMechanicalBoardingDefense;
            IntrudersColors(s.BoardersEmpire, s.Loyalty, out Color boardersColor, out Color defendersColor);

            IntrudersTitle ??= Localizer.Token(GameText.Intruders).ToUpper();
            var font = Fonts.Arial12Bold;
            batch.DrawString(font, IntrudersTitle, new Vector2(area.X + (int)((area.Width - font.MeasureString(IntrudersTitle).X) / 2), area.Y + 2), boardersColor);
            batch.DrawString(font, boarders.String(0), new Vector2(area.X, area.Y + IntrudersTotalsY), boardersColor);
            DrawRightAligned(batch, font, (defenses + crew).String(0), area.Right, area.Y + IntrudersTotalsY, defendersColor);
            DrawTugOfWar(batch, new Rectangle(area.X, area.Y + IntrudersBarY, area.Width, 16), boarders, defenses, crew, boardersColor, defendersColor);

            float max = s.BoardingDefenseMax;
            bool any = max > 0f;
            float standing = any ? (defenses / max).Clamped(0f, 1f) : 0f;
            var small = Fonts.Arial8Bold;
            Color label = any ? Color.LightGray : Color.Gray;
            int lowRight = ShipInfoRect.Right - 2;
            batch.DrawString(small, Localizer.Token(GameText.IntrudersDefenses), new Vector2(area.X, area.Y + IntrudersDefensesY), label);
            if (any)
                DrawRightAligned(batch, small, (standing * 100f).String(0) + "%", lowRight, area.Y + IntrudersDefensesY, label);
            var bar = new Rectangle(area.X, area.Y + IntrudersDefensesY + 14, lowRight - area.X, 9);
            batch.FillRectangle(bar, IntrudersFrame);
            batch.FillRectangle(new Rectangle(bar.X + 1, bar.Y + 1, (int)((bar.Width - 2) * standing), bar.Height - 2), IntrudersSteel);

            if (new Rectangle(area.X, area.Y, ShipInfoRect.Right - area.X, area.Height).HitTest(Universe.Input.CursorPosition))
                ToolTip.CreateTooltip(GameText.IntrudersTip);
        }

        // below the troop count's row, which runs on to the right with its numbers; the defenses' bar clear of the hangar count
        internal const int IntrudersTotalsY = 48, IntrudersBarY = 64, IntrudersDefensesY = 86;
        string IntrudersTitle;

        bool GridButtonShown => Ship != null && (Ship.Loyalty.CanBeScannedByPlayer || Ship.TroopsAreBoardingShip);

        static void DrawRightAligned(SpriteBatch batch, Graphics.Font font, string text, int right, int y, Color color)
            => batch.DrawString(font, text, new Vector2(right - (int)font.MeasureString(text).X, y), color);

        static void DrawTugOfWar(SpriteBatch batch, Rectangle bar, float boarders, float defenses, float crew, Color boardersColor, Color defendersColor)
        {
            batch.FillRectangle(bar, IntrudersFrame);
            float total = boarders + defenses + crew;
            if (!(total > 0f))
                return;
            var inner = new Rectangle(bar.X + 1, bar.Y + 1, bar.Width - 2, bar.Height - 2);
            int boardersWidth = (int)(inner.Width * boarders / total);
            int defensesWidth = (int)(inner.Width * defenses / total);
            batch.FillRectangle(new Rectangle(inner.X, inner.Y, boardersWidth, inner.Height), boardersColor);
            var shaded = new Rectangle(inner.X + boardersWidth, inner.Y, defensesWidth, inner.Height);
            batch.FillRectangle(shaded, Shade(defendersColor, 0.45f));
            for (int x = shaded.X; x < shaded.Right; x += 4)
                batch.FillRectangle(new Rectangle(x, shaded.Y, Math.Min(2, shaded.Right - x), shaded.Height), Shade(defendersColor, 0.7f));
            batch.FillRectangle(new Rectangle(shaded.Right, inner.Y, inner.Right - shaded.Right, inner.Height), defendersColor);
            batch.FillRectangle(new Rectangle(inner.X + boardersWidth - 1, bar.Y - 2, 2, bar.Height + 4), Color.White);
        }

        static Color Shade(Color c, float f) => new((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

        bool OnPlayersSide(Empire e) => e != null && (e == Player || e.IsAlliedWith(Player));

        internal void IntrudersColors(Empire boarders, Empire owner, out Color boardersColor, out Color defendersColor)
        {
            bool boardersOurs = OnPlayersSide(boarders);
            boardersColor = boardersOurs ? IntrudersGreen : IntrudersRed;
            defendersColor = OnPlayersSide(owner) ? IntrudersGreen : boardersOurs ? IntrudersRed : IntrudersNeutral;
        }

        internal bool ShowsIntruders => Ship is { TroopsAreBoardingShip: true } && ShowIntruders;

        void DrawConstructionStatus(SpriteBatch batch,Vector2 mousePos)
        {
            if (Ship.IsConstructing)
            {
                ConstructionBar.Max = Ship.Construction.ConstructionNeeded;
                ConstructionBar.Progress = Ship.Construction.ConstructionAdded;
                ConstructionBar.Draw(batch);
                batch.Draw(ResourceManager.Texture("NewUI/icon_production"), ConstructionRect, Color.White);
                if (ConstructionRect.HitTest(mousePos))
                    ToolTip.CreateTooltip(GameText.ConstructionProgressTip);
            }
        }


        void DrawMiningStatus(SpriteBatch batch, Vector2 mousePos)
        {
            if (Ship.IsMiningShip)
            {
                Mineable mining = Ship.Mothership?.GetTether()?.Mining;
                if (mining != null) 
                {
                    string cargoId = mining.CargoId;
                    MiningBar.Max = Ship.CargoSpaceMax;
                    MiningBar.Progress = Ship.GetOtherCargo(cargoId);
                    MiningBar.Draw(batch);
                    batch.Draw(mining.ExoticResourceIcon, MiningRect, Color.White);
                    if (MiningRect.HitTest(mousePos))
                        ToolTip.CreateTooltip(mining.TranslatedResourceName);
                }
            }
        }

        // its load out of its hold, and the production left in its derelict or, the player's alone, the progress of its recovery while it works there
        void DrawSalvageStatus(SpriteBatch batch, Vector2 mousePos, SalvageDerelict salvage)
        {
            if (!Ship.IsSalvagePlatform)
                return;

            SubTexture production = ResourceManager.Texture("NewUI/icon_production");
            SalvageHoldBar.Progress = Ship.GetProduction();
            SalvageHoldBar.Max = SalvageHoldBar.Progress + Ship.CargoRoom;
            SalvageHoldBar.Draw(batch);
            batch.Draw(production, MiningRect, Color.White);
            if (MiningRect.HitTest(mousePos) || SalvageHoldBar.pBar.HitTest(mousePos))
                ToolTip.CreateTooltip(GameText.SalvageHoldTip);

            if (salvage is not { Finished: false, Derelict: { Stripped: false } d })
                return;
            if (salvage.Recovering)
            {
                if (!salvage.Owner.isPlayer) // another empire's shows no bar, its break-in unshown, as in the derelicts window
                    return;
                DerelictSalvageButton.DrawRecovery(batch, SalvageDerelictRect, SalvageRecoveryBar, salvage.Owner, d, salvage);
                if (SalvageDerelictRect.HitTest(mousePos) || SalvageRecoveryBar.pBar.HitTest(mousePos))
                    DerelictSalvageButton.RecoveryTooltip(salvage.Owner, d, salvage);
                return;
            }
            SalvageDerelictBar.Max = d.Production;
            SalvageDerelictBar.Progress = d.ProductionLeft;
            SalvageDerelictBar.Draw(batch);
            batch.Draw(production, SalvageDerelictRect, Color.White);
            if (SalvageDerelictRect.HitTest(mousePos) || SalvageDerelictBar.pBar.HitTest(mousePos))
                ToolTip.CreateTooltip(GameText.DerelictProductionTip);
        }

        // a salvage platform takes no orders: it strips its derelict, sends the salvage ship its load, waiting while the ship is away or full, and takes itself apart once its work is over
        internal static string SalvageStatus(Ship platform, SalvageDerelict salvage)
        {
            if (salvage == null)
                return ShipListScreenItem.GetStatusText(platform);
            if (salvage.Dismantling)
                return Localizer.Token(GameText.PlatformDismantling);
            if (salvage.LoadWaitsForShip(platform, out bool shipFull))
                return Localizer.Token(shipFull ? GameText.SalvageShipHoldFull : GameText.WaitingForSalvageShip);
            if (salvage.Finished)
                return Localizer.Token(salvage.RecoverySucceeded ? GameText.PlatformShipRecovered : GameText.SalvageFinished);
            if (SalvageDerelict.HoldFull(platform))
                return Localizer.Token(GameText.SalvageHoldFull);
            if (salvage.BreakingIn && salvage.Owner.isPlayer) // a rival's reads Recovering throughout, as in the derelicts window
                return string.Format(Localizer.Token(GameText.DerelictBreakingIn), salvage.BreakInTurnsLeft);
            if (salvage.Derelict is { Stripped: false } d)
                return string.Format(Localizer.Token(salvage.Recovering ? GameText.RecoveringDerelict : GameText.SalvagingDerelict), d.Design.Name);
            return ShipListScreenItem.GetStatusText(platform);
        }

        void DrawCarrierStatus(Vector2 mousePos, Ship ship)  // Added by Fat Bastard - display hangar status
        {
            if (ship.Carrier.AllFighterHangars?.Length > 0)
            {
                CarrierBays.HangarInfo currentHangarStatus = ship.Carrier.GrossHangarStatus;
                var hangarRect = new Rectangle(Housing.X + 180, Housing.Y + 210, 26, 20);
                if (hangarRect.HitTest(mousePos))
                    ToolTip.CreateTooltip(GameText.ThisShowsTheHangarStatus);

                var hangarTextPos = new Vector2(hangarRect.X + hangarRect.Width + 4, hangarRect.Y + 9 - Fonts.Arial12Bold.LineSpacing / 2);
                ScreenManager.SpriteBatch.Draw(ResourceManager.Texture("UI/icon_hangar"), hangarRect, Color.White);
                DrawHorizontalValues(currentHangarStatus.Launched, Color.Green, ref hangarTextPos, withSlash: false);
                DrawHorizontalValues(currentHangarStatus.ReadyToLaunch, Color.White, ref hangarTextPos);
                DrawHorizontalValues(currentHangarStatus.Refitting, Color.Red, ref hangarTextPos);
            }
        }

        void DrawHorizontalValues(int value, Color color, ref Vector2 textVector, bool withSlash = true)
        {
            if (withSlash)
            {
                ScreenManager.SpriteBatch.DrawString(Fonts.Arial12Bold, "/", textVector, Color.White);
                textVector.X += "/".Length * 4 + 1;
            }
            string text = value.ToString();
            ScreenManager.SpriteBatch.DrawString(Fonts.Arial12Bold, text, textVector, color);
            textVector.X += text.Length * 7;
        }

        public bool IsHandlingNameInput => ShipNameArea.HandlingInput;

        public override bool HandleInput(InputState input)
        {
            if (Universe.SelectedShip == null || Universe.LookingAtPlanet)
            {
                ShipNameArea.StopInput();
                return false;
            }

            if (SlidingElement.HandleInput(input))
            {
                State = SlidingElement.Open ? ElementState.TransitionOn : ElementState.TransitionOff;
                return true;
            }

            if (ShipNameArea.HandleInput(input))
                return true;

            bool boarded = Ship is { TroopsAreBoardingShip: true };
            if (GridButtonShown && GridButton.Rect.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(boarded ? GameText.IntrudersGridTip : GameText.ToggleTheModuleGridOverlay);

            if (GridButtonShown && GridButton.HandleInput(input))
            {
                if (input.LeftMouseClick)
                {
                    GameAudio.AcceptClick();
                    if (boarded)
                        ShowIntruders = !ShowIntruders;
                    else
                        ShowModules = !ShowModules;
                    GridButton.IsToggled = boarded ? !ShowIntruders : ShowModules;
                }
                return true;
            }
            
            Ship s = Ship;
            if (s == null)
                return false;
            
            if (FlagRect.HitTest(input.CursorPosition))
            {
                ToolTip.CreateTooltip(s.Loyalty.Name);
            }

            if (input.LeftMouseDoubleClick && ShipInfoRect.HitTest(input.CursorPosition))
            {
                // TODO: should not modify UniverseScreen state directly
                Universe.ViewingShip = false;
                Universe.AdjustCamTimer = 0.5f;
                Universe.CamDestination.X = s.Position.X;
                Universe.CamDestination.Y = s.Position.Y;
                if (Universe.viewState < UniverseScreen.UnivScreenState.SystemView)
                    Universe.CamDestination.Z = Universe.GetZfromScreenState(UniverseScreen.UnivScreenState.SystemView);
            }
            if (OrdersButtons.HandleInput(input))
                return true;
            foreach (TippedItem tippedItem in ToolTipItems)
            {
                if (tippedItem.Rect.HitTest(input.CursorPosition))
                    ToolTip.CreateTooltip(tippedItem.Tooltip);
            }

            if (ElementRect.HitTest(input.CursorPosition))
                return true;
            if (StrengthTab(s, OrderColumns, out Rectangle strengthTab) && strengthTab.HitTest(input.CursorPosition))
                return true;

            if (State == ElementState.Open)
            {
                foreach (OrdersButton ordersButton in Orders)
                {
                    if (ordersButton.HandleInput(input))
                        return true;
                }
                if (SlidingElement.ButtonHousing.HitTest(input.CursorPosition))
                    return true;
            }
            return false;
        }

        public override void Update(UpdateTimes elapsed)
        {
            base.Update(elapsed);

            // Resync the stance buttons only when the ship's CombatState actually changes, to
            // avoid the per-frame Array<Ship>/LINQ churn in ResetButtons (and the 1-frame revert
            // of a just-clicked button while its deferred sim-thread apply is still in flight).
            if (Ship?.AI != null && Ship.AI.CombatState != LastStanceSeen)
            {
                LastStanceSeen = Ship.AI.CombatState;
                OrdersButtons.ResetButtons(Ship);
            }
            if (Ship != null && Ship.WorksForSalvage != OrdersWhileWorking)
                SetOrders(Ship); // a salvage ship that starts or stops work loses or gets back its order buttons
        }

        public void SetShip(Ship s)
        {
            if (Ship == s || s == null)
                return;

            Ship = s;
            ShowIntruders = true;
            CanRename = s.Loyalty == Player;
            ShipNameArea.Enabled = CanRename;
            ShipNameArea.Reset(s.ShipName);
            SetOrders(s);
        }

        void SetOrders(Ship s)
        {
            Orders.Clear();
            OrderColumns = 0;
            OrdersButtons.ResetButtons(s);
            LastStanceSeen = s.AI?.CombatState ?? LastStanceSeen;
            OrdersWhileWorking = s.WorksForSalvage;
            if (s.Loyalty != Player)
                return;

            if (s.IsSalvagePlatform || OrdersWhileWorking || s.DeliversRefund || s.AI.OrderQueue.TryPeekLast(out var goal) && goal.Plan == ShipAI.Plan.DeployStructure)
                return;

            if (s.ShipData.Role > RoleName.station && !s.IsConstructor)
            {
                OrdersButton resupply = new(s, OrderType.OrderResupply, GameText.OrdersSelectedShipOrShips)
                {
                    ValueToModify = new(() => s.DoingResupply, x => s.DoingResupply = x)
                };
                Orders.Add(resupply);
            }

            if (s.CanExplore)
            {
                var exp = new OrdersButton(s, OrderType.Explore, GameText.OrdersThisShipToExplore)
                {
                    ValueToModify = new(() => s.DoingExplore, x => s.DoingExplore = x)
                };
                Orders.Add(exp);
            }

            if (s.IsFreighter)
            {
                var ao = new OrdersButton(s, OrderType.DefineAO, GameText.AllowsYouToCustomizeAn)
                {
                    ValueToModify = new(() => Universe.DefiningAO, x => {
                        Universe.DefiningAO = x;
                        Universe.AORect = Rectangle.Empty;
                    })
                };
                Orders.Add(ao);
                var tradeFood = new OrdersButton(s, OrderType.TradeFood, GameText.ManualTradeOrdersThisFreighter2)
                {
                    ValueToModify = new(() => s.TransportingFood),
                };
                Orders.Add(tradeFood);
                var tradeProduction = new OrdersButton(s, OrderType.TradeProduction, GameText.ManualTradeOrdersThisFreighter3)
                {
                    ValueToModify = new(() => s.TransportingProduction)
                };
                Orders.Add(tradeProduction);
                var transportColonists = new OrdersButton(s, OrderType.TransportColonists, GameText.ManualTradeOrdersThisFreighter)
                {
                    ValueToModify = new(() => s.TransportingColonists)
                };
                Orders.Add(transportColonists);
                var allowInterEmpireTrade = new OrdersButton(s, OrderType.AllowInterTrade, GameText.ManualTradeAllowSelectedFreighters)
                {
                    ValueToModify = new(() => s.AllowInterEmpireTrade)
                };
                Orders.Add(allowInterEmpireTrade);
                var tradeRoutes = new OrdersButton(s, OrderType.DefineTradeRoutes, GameText.ChooseAListOfPlanets)
                {
                    ValueToModify = new(() => Universe.DefiningTradeRoutes, x => { Universe.DefiningTradeRoutes = x; })
                };
                Orders.Add(tradeRoutes);
            }
            if (s.Carrier.HasTroopBays)
            {
                var launch = new OrdersButton(s, OrderType.TroopToggle, GameText.TogglesWhetherThisShipsAssault)
                {
                    ValueToModify = new(() => s.Carrier.TroopsOut, x => {
                        s.Carrier.TroopsOut = !s.Carrier.TroopsOut;
                    }),
                };
                Orders.Add(launch);

                var allowBoarding = new OrdersButton(s, OrderType.AllowBoarding, GameText.AllowBoardingTip)
                {
                    ValueToModify = new(() => s.Carrier.AllowBoardShip, x => s.Carrier.SetAllowBoarding(x))
                };
                Orders.Add(allowBoarding);

                var sendTroops = new OrdersButton(s, OrderType.SendTroops, GameText.SendTroopsToThisShip)
                {
                    ValueToModify = new(() => s.Carrier.SendTroopsToShip)
                };
                Orders.Add(sendTroops);
            }

            if (s.Carrier.HasFighterBays)
            {
                var ob = new OrdersButton(s, OrderType.FighterToggle, GameText.WhenActiveAllAvailableFighters)
                {
                    ValueToModify = new(() => s.Carrier.FightersOut, x =>
                    {
                        s.Carrier.FightersOut = !s.Carrier.FightersOut;
                    })
                };
                Orders.Add(ob);
            }

            if (s.ShipData.Role != RoleName.station && (s.Carrier.HasTroopBays || s.Carrier.HasFighterBays))
            {
                var ob2 = new OrdersButton(s, OrderType.FighterRecall, GameText.ClickToToggleWhetherThis)
                {
                    ValueToModify = new(() => s.Carrier.RecallFightersBeforeFTL, x =>
                        {
                            s.Carrier.SetRecallFightersBeforeFTL(x);
                            s.ManualHangarOverride = !x;
                        }
                    )
                };
                Orders.Add(ob2);
            }

            if (s.CanBeScrapped)
            {
                if (!s.IsConstructor && !s.IsSubspaceProjector && !s.Dismantling)
                {
                    var rf = new OrdersButton(s, OrderType.Refit, GameText.OrderShipRefit)
                    {
                        ValueToModify = new(() => s.DoingRefit, x => s.DoingRefit = x),
                    };
                    Orders.Add(rf);
                }
                var sc = new OrdersButton(s, OrderType.Scrap, DismantleOrbital.DismantledInPlace(s) ? GameText.DismantleOrbitalTip : GameText.OrderShipBackToThe)
                {
                    ValueToModify = new(() => s.DoingScrap, x => s.DoingScrap = x),
                };
                Orders.Add(sc);
            }

            OrderColumns = OrdersButton.LayOut(Orders, ElementRect.X + ElementRect.Width + 2, SlidingElement.Housing.Y + 15);
        }
    }
}
