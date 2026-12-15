using System;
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
        const float PictureSide = 30f;
        readonly ArmoryScreen Screen;
        public readonly IWeaponTemplate Weapon;
        public readonly GroundGear Piece;
        readonly string Note;

        public ArmoryItem(ArmoryScreen screen, IWeaponTemplate weapon)
        {
            Screen = screen;
            Weapon = weapon;
        }

        public ArmoryItem(ArmoryScreen screen, GroundGear piece)
        {
            Screen = screen;
            Piece = piece;
            PieceStats = ArmoryScreen.PieceStats(piece);
        }

        readonly string PieceStats;

        public string UID => Weapon?.UID ?? Piece?.UID;

        public string DisplayName => Weapon != null ? WeaponTemplate.GroundDisplayName(Weapon) : Piece?.DisplayName;

        public Vector2 PictureSize => Weapon != null ? ArmoryScreen.PictureSize(Weapon) : ArmoryScreen.EquipmentPicture;

        public SubTexture Picture => Weapon != null ? ArmoryScreen.PictureOf(Weapon) : ArmoryScreen.PictureOf(Piece);

        public ArmoryItem(ArmoryScreen screen, string note)
        {
            Screen = screen;
            Note = note;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (UID == null)
            {
                batch.DrawString(Fonts.Arial10, Note, X + 6, Y + 12, Color.Gray);
                return;
            }

            bool carried = Screen.Highlights(UID);
            if (carried)
                batch.FillRectangle(RectF, new Color(60, 90, 140).Alpha(0.35f));

            Vector2 size = PictureSize;
            float fit = Math.Min(PictureSide / size.X, PictureSide / size.Y);
            var picture = new RectF(X + 4 + (PictureSide - size.X * fit) / 2f, Y + 5 + (PictureSide - size.Y * fit) / 2f,
                                    size.X * fit, size.Y * fit);
            batch.FillRectangle(picture, new Color(18, 24, 36));
            batch.DrawRectangle(picture, new Color(80, 90, 110));
            SubTexture art = Picture;
            if (art != null)
                ArmoryScreen.DrawPicture(batch, art, picture, Color.White);

            float textX = X + 4 + PictureSide + 6;
            string name = DisplayName;
            batch.DrawString(Fonts.Arial12Bold, name, textX, Y + 4, carried ? Color.White : Colors.Cream);
            string sizeText = Weapon != null ? ArmoryScreen.PictureSizeText(Weapon) : ArmoryScreen.EquipmentSizeText;
            batch.DrawString(Fonts.Arial10, sizeText, textX + Fonts.Arial12Bold.TextWidth(name) + 6, Y + 6, Color.Gray);
            if (Piece != null)
            {
                batch.DrawString(Fonts.Arial8Bold, PieceStats, textX + 2, Y + 22, Color.Gray);
                return;
            }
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
