using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game.GameScreens.Armory
{
    public sealed class ArmoryBodyItem : ScrollListItem<ArmoryBodyItem>
    {
        readonly ArmoryScreen Screen;
        public readonly Troop Body;

        public ArmoryBodyItem(ArmoryScreen screen, string header) : base(header)
        {
            Screen = screen;
        }

        public ArmoryBodyItem(ArmoryScreen screen, Troop body)
        {
            Screen = screen;
            Body = body;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (Body == null)
                return;
            bool current = Body == Screen.Editor.Body;
            if (current)
                batch.FillRectangle(RectF, new Color(60, 90, 140).Alpha(0.35f));
            int h = (int)Height;
            batch.Draw(Body.IconTexture, new RectF(X + 2, Y + 4, h - 8, h - 8), Color.White);
            batch.DrawString(Fonts.Arial12Bold, Body.Name, X + h + 4, Y + 6, current ? Color.White : Colors.Cream);
            string units = string.Format(Localizer.Token(GameText.TroopUnitsCount), Body.SquadSize);
            batch.DrawString(Fonts.Arial8Bold, units, X + h + 6, Y + 22, Color.Gray);
        }
    }

    public sealed class ArmoryItem : ScrollListItem<ArmoryItem>
    {
        readonly ArmoryScreen Screen;
        public readonly IWeaponTemplate Weapon;
        readonly string Note;

        public ArmoryItem(ArmoryScreen screen, IWeaponTemplate weapon)
        {
            Screen = screen;
            Weapon = weapon;
        }

        public ArmoryItem(ArmoryScreen screen, string note)
        {
            Screen = screen;
            Note = note;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (Weapon == null)
            {
                batch.DrawString(Fonts.Arial10, Note, X + 6, Y + 12, Color.Gray);
                return;
            }

            bool carried = Screen.Highlights(Weapon);
            if (carried)
                batch.FillRectangle(RectF, new Color(60, 90, 140).Alpha(0.35f));

            var picture = new RectF(X + 4, Y + 5, 30, 30);
            batch.FillRectangle(picture, new Color(18, 24, 36));
            batch.DrawRectangle(picture, new Color(80, 90, 110));

            float textX = picture.Right + 6;
            batch.DrawString(Fonts.Arial12Bold, WeaponTemplate.GroundDisplayName(Weapon), textX, Y + 4, carried ? Color.White : Colors.Cream);
            float damage = Weapon.DamageAmount * WeaponTemplate.GroundShotsPerFiring(Weapon);
            string stats = string.Format(Localizer.Token(GameText.ItemWeaponStats), damage.String(1),
                WeaponTemplate.GroundFiringCycle(Weapon).String(2), WeaponTemplate.GroundRangeText(Weapon), Weapon.GroundCost.String(1));
            batch.DrawString(Fonts.Arial8Bold, stats, textX + 2, Y + 22, Color.Gray);
        }
    }

    public sealed class BuildingSlotItem : ScrollListItem<BuildingSlotItem>
    {
        readonly ArmoryScreen Screen;
        public readonly int Slot;

        public BuildingSlotItem(ArmoryScreen screen, int slot)
        {
            Screen = screen;
            Slot = slot;
        }

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
                return true;
            if (!Hovered)
                return false;
            ToolTip.CreateTooltip(string.Format(Localizer.Token(GameText.BuildingWeaponSlotTip), Slot + 1));
            if (input.RightMouseClick)
            {
                Screen.SetBuildingSlot(Slot, null);
                return true;
            }
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            string title = string.Format(Localizer.Token(GameText.BuildingWeaponSlot), Slot + 1);
            batch.DrawString(Fonts.Arial10, title, X + 6, Y + 8, Color.Gray);
            IWeaponTemplate picked = Screen.PendingBuildingWeapon(Slot);
            IWeaponTemplate shown = picked ?? Screen.Player.AutomaticBuildingWeapon(Slot);
            if (shown != ShownWeapon || picked == null != ShownAutomatic || Width != ShownWidth)
            {
                ShownWeapon = shown;
                ShownAutomatic = picked == null;
                ShownWidth = Width;
                ShownName = picked != null ? WeaponTemplate.GroundDisplayName(picked)
                     : shown != null ? string.Format(Localizer.Token(GameText.BuildingWeaponAutomatic), WeaponTemplate.GroundDisplayName(shown))
                     : Localizer.Token(GameText.Automatic);
                ShownFont = Fonts.Arial12Bold.TextWidth(ShownName) <= Width - 80f ? Fonts.Arial12Bold : Fonts.Arial10;
            }
            Color color = Screen.IsSlotChanged(Slot) ? Color.Gold : picked != null ? Color.White : Colors.Cream;
            batch.DrawString(ShownFont, ShownName, X + 56, Y + (ShownFont == Fonts.Arial10 ? 8 : 6), color);
        }

        IWeaponTemplate ShownWeapon;
        bool ShownAutomatic;
        float ShownWidth;
        string ShownName;
        Graphics.Font ShownFont;
    }
}
