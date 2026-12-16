using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public sealed class TroopInfoUIElement : UIElementContainer
    {
        readonly UniverseScreen Universe;
        readonly Rectangle LeftRect;
        readonly Rectangle DefenseRect;
        readonly Rectangle DpsRect;
        readonly Rectangle ArmorRect;
        readonly Rectangle ShieldRect;
        readonly Rectangle UnitsRect;
        readonly Rectangle WeaponRect;
        Rectangle ItemDisplayRect;
        DanButton LaunchTroop;
        readonly Selector Sel;
        readonly UITextBox DescriptionBox;
        readonly Array<TippedItem> ToolTipItems = new Array<TippedItem>();

        public PlanetGridSquare Tile { get; private set; }
        public bool ShowsBuilding { get; private set; }
        internal Troop DescribedTroop { get; private set; }
        bool TroopChosen;

        public TroopInfoUIElement(Rectangle r, ScreenManager sm, UniverseScreen screen)
        {
            Universe          = screen;
            Sel               = new Selector(r, Color.Black);
            LeftRect          = new Rectangle(r.X, r.Y + 44, 200, r.Height - 44);
            DefenseRect       = new Rectangle(LeftRect.X + 12, LeftRect.Y + 18, 22, 22);
            DpsRect           = new Rectangle(LeftRect.X + 12, DefenseRect.Y + 22 + 5, 16, 16);
            ArmorRect         = new Rectangle(LeftRect.X + 12, DpsRect.Y + 16 + 5, 16, 16);
            ShieldRect        = new Rectangle(LeftRect.X + 12, ArmorRect.Y + 16 + 5, 16, 16);
            UnitsRect         = new Rectangle(LeftRect.X + 12, ShieldRect.Y + 16 + 5, 16, 16);
            WeaponRect        = new Rectangle(LeftRect.X + 12, UnitsRect.Y + 16 + 5, 16, 16);
            DefenseRect.X    -= 3;
            ItemDisplayRect   = new Rectangle(LeftRect.X + 85, LeftRect.Y + 5, 128, 128);
            var desRect = new RectF(WeaponRect.X, WeaponRect.Y + 21, LeftRect.Width + 8, 198);
            DescriptionBox = Add(new UITextBox(desRect));

            ToolTipItems.Add(new(DefenseRect, GameText.TroopStrengthTip));
            ToolTipItems.Add(new(DpsRect, GameText.TroopDamagePerSecondTip));
            ToolTipItems.Add(new(ArmorRect, GameText.TroopArmorTip));
            ToolTipItems.Add(new(ShieldRect, GameText.TroopShieldTip));
            ToolTipItems.Add(new(UnitsRect, GameText.TroopUnitsTip));
            ToolTipItems.Add(new(WeaponRect, GameText.TroopWeaponTip));
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed) // refactored by  Fat Bastard Aug 6, 2018
        {
            if (Tile == null)
                return;
            Troop troopToDraw = RefreshShown();
            if (Tile.NothingOnTile)
                return;

            //MathHelper.SmoothStep(0f, 1f, TransitionPosition);
            batch.FillRectangle(Sel.Rect, Color.Black);

            var slant = new Header(new Rectangle(Sel.Rect.X, Sel.Rect.Y, Sel.Rect.Width, 41), "");
            var body = new Body(new Rectangle(slant.leftRect.X, Sel.Rect.Y + 44, Sel.Rect.Width, Sel.Rect.Height - 44));
            Color color = Color.White;
            body.Draw(batch, elapsed);
            batch.Draw(ResourceManager.Texture("UI/icon_shield"), DefenseRect, color);
            batch.Draw(ResourceManager.Texture("Ground_UI/Ground_Attack"), DpsRect, color);
            batch.Draw(ResourceManager.Texture("Ground_UI/attack_hard"), ArmorRect, color);
            batch.Draw(ResourceManager.Texture("UI/icon_offense"), WeaponRect, color);
            bool showTroops = Tile.TroopsAreOnTile && !(ShowsBuilding && Tile.BuildingOnTile);
            if (showTroops)
            {
                batch.Draw(ResourceManager.Texture("UI/icon_troop"), UnitsRect, color);
                batch.Draw(ResourceManager.Texture("Buildings/icon_pshield_small_48x48"), ShieldRect, color);
            }

            if (showTroops) // draw troop_stats
            {
                DrawTroopStats(batch, troopToDraw, slant, Universe.Input.CursorPosition, color);
            }
            else // draw building stats
            {
                LaunchTroop = null;
                if (Tile.Building.Strength < Tile.Building.StrengthMax)
                    DrawInfoData(batch, DefenseRect, Tile.Building.Strength + "/" + Tile.Building.StrengthMax.String(1), color, 2, 11);
                else
                    DrawInfoData(batch, DefenseRect, Tile.Building.StrengthMax.String(1), color, 2, 11);

                slant.text = Tile.Building.TranslatedName.Text;
                Empire owner = Tile.P.Owner;
                DrawInfoData(batch, DpsRect, Tile.Building.GroundDamagePerSecond(owner).String(2), color, 5, 8);
                DrawInfoData(batch, ArmorRect, Tile.Building.ActualGroundArmor.String(2), color, 5, 8);
                DrawInfoData(batch, WeaponRect, Tile.Building.GroundWeaponNames(owner), color, 5, 8);
                ItemDisplayRect = new Rectangle(LeftRect.X + 85 + 16, LeftRect.Y + 5 + 16, 64, 64);
                batch.Draw(ResourceManager.Texture(string.Concat("Buildings/icon_", Tile.Building.Icon, "_64x64")), ItemDisplayRect, color);
            }

            slant.Draw(batch, elapsed);
            base.Draw(batch, elapsed);
        }

        void DrawTroopStats(SpriteBatch batch, Troop troop, Header slant, Vector2 mousePos, Color color)
        {
            if (troop == null)
                return;

            if (troop.IsWounded)
                DrawInfoData(batch, DefenseRect, troop.Strength.String(1) + "/" + troop.ActualStrengthMax.String(1), color, 2, 11);
            else
                DrawInfoData(batch, DefenseRect, troop.ActualStrengthMax.String(1), color, 2, 11);

            DrawInfoData(batch, DpsRect, troop.GroundDamagePerSecond(troop.Loyalty).String(2), color, 5, 8);
            DrawInfoData(batch, ArmorRect, troop.AverageArmor(livingOnly: false).String(2), color, 5, 8);
            DrawInfoData(batch, ShieldRect, ShieldText(troop), color, 5, 8);
            DrawInfoData(batch, UnitsRect, troop.LivingUnits + "/" + troop.TotalUnits, color, 5, 8);
            DrawInfoData(batch, WeaponRect, troop.WeaponNames(), color, 5, 8);
            ItemDisplayRect = new Rectangle(LeftRect.X + 85 + 16, LeftRect.Y + 5 + 16, 64, 64);
            DrawLaunchButton(batch, troop, slant);
            DrawLevelStars(batch, troop.Level, mousePos);
            slant.text = troop.Name;
        }

        public static string ShieldText(Troop troop)
        {
            Array<TroopUnit> units = troop.Units;
            int living = 0;
            float most = 0f, left = 0f;
            for (int i = 0; units != null && i < units.Count; ++i)
            {
                TroopUnit unit = units[i];
                if (!unit.Alive)
                    continue;
                ++living;
                if (troop.ShieldLeftOf(unit, out float unitLeft, out float unitMost))
                {
                    most += unitMost;
                    left += unitLeft;
                }
            }
            if (living == 0)
                return "0";
            most /= living;
            left /= living;
            return left < most - 0.05f ? left.String(1) + "/" + most.String(1) : most.String(1);
        }

        void DrawInfoData(SpriteBatch batch, Rectangle rect, string data, Color color, int xOffSet, int yOffSet)
        {
            Graphics.Font font = Fonts.Arial12;
            Vector2 pos = new Vector2((rect.X + rect.Width + xOffSet), (rect.Y + yOffSet - font.LineSpacing / 2));
            batch.DrawString(font, data, pos, color);
        }

        void DrawLaunchButton(SpriteBatch batch, Troop troop, Header slant)
        {
            troop.Draw(Universe.UState, batch, ItemDisplayRect);
            if (troop.Loyalty != Universe.Player)
                LaunchTroop = null;
            else
            {
                string buttonText = troop.LandedThisTurn && troop.HostPlanet != null && !troop.InGroundFight
                                  ? $" ({troop.HostPlanet.Troops.WholeSecondsToNextTurn})" : "";
                LaunchTroop = new DanButton(new Vector2(slant.leftRect.X + 5, Sel.Bottom + 15), 
                                            Localizer.Token(GameText.Launch)+buttonText);
                LaunchTroop.DrawBlue(batch);
            }
        }

        void DrawLevelStars(SpriteBatch batch, int level, Vector2 mousePos)
        {
            if (level <= 0)
                return;

            Color color;
            switch (level)
            {
                default: color = Color.White; break;
                case 3:
                case 4:
                case 5:  color = Color.SandyBrown; break;
                case 6:
                case 7:
                case 9:  color = Color.DodgerBlue; break;
                case 10: color = Color.Gold;  break;
            }

            var starIcon = ResourceManager.Texture("UI/icon_star");
            for (int i = 0; i < level; i++)
            {
                var star = new Rectangle(LeftRect.X + LeftRect.Width - 20 - 12 * i, LeftRect.Y + 12, 12, 11);
                if (star.HitTest(mousePos))
                    ToolTip.CreateTooltip(GameText.IndicatesThisTroopsExperienceLevel);

                batch.Draw(starIcon, star, color);
            }
        }

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;

            foreach (TippedItem ti in ToolTipItems)
            {
                if (ti.Rect.HitTest(input.CursorPosition))
                    ToolTip.CreateTooltip(ti.Tooltip);
            }

            // currently selected troop Launch
            if (LaunchTroop != null && LaunchTroop.r.HitTest(input.CursorPosition))
            {
                ToolTip.CreateTooltip(GameText.LaunchThisTroopIntoOrbit);
                if (LaunchTroop.HandleInput(input))
                {
                    if (Universe.workersPanel is CombatScreen cs && cs.TryLaunchTroopFromActiveTile())
                        GameAudio.TroopTakeOff();
                    else
                        GameAudio.NegativeClick();
                    return true;
                }
            }

            Troop[] troops = Tile.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop != null)
                    troop.Hovered = troop.ClickRect.HitTest(input.CursorPosition);
            }
            return false;
        }

        public void SetTileUnderCursor(PlanetGridSquare pgs, Troop troopUnderCursor)
        {
            if (troopUnderCursor == null && Tile == pgs)
                TroopChosen = false;
            SetTile(pgs, troopUnderCursor);
        }

        public void SetTile(PlanetGridSquare pgs, Troop troop = null)
        {
            if (Tile == pgs && (troop == null || (troop == DescribedTroop && TroopChosen)))
                return;

            Tile = pgs;
            ShowsBuilding = false;
            Visible = Tile != null;
            if (Tile == null)
                return;

            DescribedTroop = troop ?? Tile.TryGetFirstTroop();
            TroopChosen = troop != null;
            UpdateDescription();
        }

        internal Troop RefreshShown()
        {
            if (ShowsBuilding && !Tile.BuildingOnTile)
            {
                ShowsBuilding = false;
                UpdateDescription();
            }
            if (ShowsBuilding)
                return null;
            if (!Tile.TroopsAreOnTile)
            {
                if (DescribedTroop != null)
                {
                    DescribedTroop = null;
                    TroopChosen = false;
                    UpdateDescription();
                }
                return null;
            }

            Troop shown = TroopToDraw();
            if (shown != null && shown != DescribedTroop)
            {
                DescribedTroop = shown;
                UpdateDescription();
            }
            return shown;
        }

        Troop TroopToDraw()
        {
            if (TroopChosen && DescribedTroop != null && Tile.TroopsHere.ContainsRef(DescribedTroop))
                return DescribedTroop;

            TroopChosen = false;
            Troop players = null, first = null;
            Troop[] troops = Tile.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop == null)
                    continue;
                if (troop.Hovered)
                    return troop;
                if (troop.Loyalty == Universe.Player)
                    players ??= troop;
                first ??= troop;
            }
            return players ?? first;
        }

        public void ShowBuilding(bool show)
        {
            show &= Tile is { BuildingOnTile: true };
            if (show == ShowsBuilding)
                return;

            ShowsBuilding = show;
            UpdateDescription();
        }

        void UpdateDescription()
        {
            DescriptionBox.Clear();
            if (!ShowsBuilding && DescribedTroop != null)
                DescriptionBox.AddLines(DescribedTroop.Description, Fonts.Arial12, Color.White);
            else if (Tile.BuildingOnTile)
                DescriptionBox.AddLines(Tile.Building.DescriptionText.Text, Fonts.Arial12, Color.White);
        }
    }
}
