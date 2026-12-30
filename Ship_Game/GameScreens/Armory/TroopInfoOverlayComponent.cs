using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Gameplay;
using Ship_Game.Universe;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.GameScreens.Armory
{
    // a troop design's picture, stats and equipment beside a list, as ShipInfoOverlayComponent shows a ship's (4061)
    public sealed class TroopInfoOverlayComponent : UIElementV2
    {
        const float IconSide = 20f;
        readonly GameScreen Screen;
        readonly UniverseState Universe;
        readonly TroopPicture Pictures;
        readonly bool LowRes;
        readonly Func<Empire> OwnerOf;
        Empire Owner => OwnerOf?.Invoke() ?? Universe.Player;

        readonly struct Line
        {
            public readonly string Label;
            public readonly string Value;
            public readonly Color Color;
            public readonly string Icon;

            public Line(string label, string value, Color color, string icon = null)
            {
                Label = label;
                Value = value;
                Color = color;
                Icon = icon;
            }
        }

        TroopDesign Shown;
        Empire ShownFor;
        Troop Sample;
        Color? Paint;
        string Title;
        string Subtitle;
        string TitleShown;
        string SubtitleShown;
        readonly Array<Line> Lines = new();
        readonly Array<(int Count, string Weapons, string Gear)> Teams = new();
        string[] TeamWeapons = Empty<string>.Array;
        string[] TeamGear = Empty<string>.Array;
        float[] TeamGearX = Empty<float>.Array;
        Graphics.Font TitleFont;
        Graphics.Font Font;
        float PictureSide;
        float LabelWidth;
        float EquipmentTop;
        Menu2 Frame;

        // owner: the empire the designs are rated and costed for, the player's when left out (4070)
        public TroopInfoOverlayComponent(GameScreen screen, UniverseState universe, Func<Empire> owner = null)
        {
            Visible = false;
            Screen = screen;
            Universe = universe;
            OwnerOf = owner;
            LowRes = screen.LowRes;
            Pictures = universe.Screen.TroopPictures;
        }

        float SizeOf() => Math.Max(LowRes ? 272 : 340, (Screen.ScreenWidth * 0.16f).RoundTo10());

        public void ShowToLeftOf(Vector2 leftOf, TroopDesign design)
        {
            Visible = design != null && Prepare(design);
            if (!Visible)
                return;
            float size = SizeOf();
            Layout(size);
            Place(new Vector2(leftOf.X - Width - size * 0.1f, leftOf.Y - size / 4f));
        }

        // for a list at the screen's left edge, as the Troop Doctrine's (4062)
        public void ShowToRightOf(Vector2 rightOf, TroopDesign design)
        {
            Visible = design != null && Prepare(design);
            if (!Visible)
                return;
            float size = SizeOf();
            Layout(size);
            Place(new Vector2(rightOf.X + size * 0.1f, rightOf.Y - size / 4f));
        }

        void Place(Vector2 at)
        {
            at = at.RoundTo10();
            float x = Math.Clamp(at.X, 0f, Math.Max(0f, Screen.ScreenWidth - Width));
            float y = Math.Clamp(at.Y, 0f, Math.Max(0f, Screen.ScreenHeight - Height));
            Pos = new Vector2(x, y);
        }

        bool Prepare(TroopDesign design)
        {
            Empire owner = Owner;
            if (design == Shown && owner == ShownFor && Sample != null)
                return true;
            if (!ResourceManager.TryCreateTroop(design, owner, out Troop sample))
                return false;
            Shown = design;
            ShownFor = owner;
            Sample = sample;
            Paint = design.PaintColor(owner);
            string body = sample.DisplayNameEmpire(owner);
            Title = design.IsAutomatic ? Localizer.Token(GameText.TroopBestLoadoutRow) : design.IsPremade ? body : design.Name;
            Subtitle = design.IsPlayerDesign ? $"{body}, {Localizer.Token(GameText.TroopDesignYours)}"
                     : design.IsAutomatic ? body
                     : $"{body}, {Localizer.Token(GameText.TroopDesignPremade)}";

            Lines.Clear();
            Lines.Add(new(Localizer.Token(GameText.Strength), sample.StrDisplay, Color.Orange, "UI/icon_troop"));
            Lines.Add(new(Localizer.Token(GameText.GroundDpsSoftHard), sample.GroundDamagePerSecondText(owner, 1), Color.OrangeRed, "UI/icon_offense"));
            Lines.Add(new(Localizer.Token(GameText.TroopUnits),
                          string.Format(Localizer.Token(GameText.TroopUnitsOfHP), sample.TotalUnits, sample.UnitMaxHP.String(0)),
                          Color.CadetBlue, "UI/icon_shield"));
            Lines.Add(new(Localizer.Token(GameText.TroopArmor), sample.AverageArmor(livingOnly: false).String(1), Color.LightBlue));
            float resist = sample.AverageResist(livingOnly: false);
            if (resist > 0f)
                Lines.Add(new(Localizer.Token(GameText.ItemAPResist), resist.String(1), Color.LightBlue));
            float shield = sample.TotalShields(livingOnly: false) / Math.Max(sample.TotalUnits, 1);
            if (shield > 0f)
                Lines.Add(new(Localizer.Token(GameText.ItemShieldPower), shield.String(1), Color.AliceBlue));
            float heal = sample.SquadHealRate(livingOnly: false);
            if (heal > 0f)
                Lines.Add(new(Localizer.Token(GameText.ItemSquadHealing), string.Format(Localizer.Token(GameText.ItemHpPerSecond), heal.String(2)),
                              Color.Goldenrod));
            Lines.Add(new(Localizer.Token(GameText.Speed), ArmoryScreen.SpeedRange(sample),
                          ResourceManager.TroopDesignCannotMove(design) ? Color.IndianRed : Color.LightGreen));
            if (RangeOf(design, sample) is { } range)
                Lines.Add(new(Localizer.Token(GameText.Range), range, Color.LightGreen));
            Lines.Add(new(Localizer.Token(GameText.ProductionCost), owner.TroopDesignActualCost(design).String(1), Color.Khaki));

            Teams.Clear();
            for (int f = 0; f < sample.Figures; ++f)
            {
                string weapons = Names(f, sample.WeaponSlotCount, weapon: true, design);
                string gear = Names(f, sample.GearSlotCount, weapon: false, design);
                int same = -1;
                for (int i = 0; i < Teams.Count; ++i)
                    if (Teams[i].Weapons == weapons && Teams[i].Gear == gear)
                        same = i;
                if (same >= 0)
                    Teams[same] = (Teams[same].Count + 1, weapons, gear);
                else
                    Teams.Add((1, weapons, gear));
            }
            return true;
        }

        static string Names(int figure, int slots, bool weapon, TroopDesign design)
        {
            string names = "";
            for (int s = 0; s < slots; ++s)
            {
                string name = null;
                if (weapon && ResourceManager.GetGroundWeapon(design.WeaponAt(figure, s), out IWeaponTemplate w))
                    name = WeaponTemplate.GroundDisplayName(w);
                else if (!weapon && ResourceManager.GetGroundGear(design.GearAt(figure, s), out GroundGear piece))
                    name = piece.DisplayName;
                if (name != null)
                    names = names.Length == 0 ? name : names + ", " + name;
            }
            return names;
        }

        static string RangeOf(TroopDesign design, Troop sample)
        {
            float shortest = float.MaxValue, longest = 0f;
            for (int f = 0; f < sample.Figures; ++f)
            {
                for (int s = 0; s < sample.WeaponSlotCount; ++s)
                {
                    if (!ResourceManager.GetGroundWeapon(design.WeaponAt(f, s), out IWeaponTemplate w))
                        continue;
                    shortest = Math.Min(shortest, w.GroundMaxRange);
                    longest = Math.Max(longest, w.GroundMaxRange);
                }
            }
            if (longest <= 0f)
                return null;
            string low = shortest.String(0), high = longest.String(0);
            return low == high ? high : $"{low}-{high}";
        }

        void Layout(float size)
        {
            TitleFont = LowRes ? Fonts.Arial12Bold : Fonts.Arial14Bold;
            Font = LowRes ? Fonts.Arial8Bold : Fonts.Arial11Bold;
            PictureSide = (size * 0.5f).RoundTo10();
            float width = (size * 1.5f).RoundTo10();
            float textWidth = width - PictureSide - 59f;
            TitleShown = TitleFont.FitText(Title, textWidth);
            SubtitleShown = Font.FitText(Subtitle, textWidth);

            LabelWidth = 0f;
            for (int i = 0; i < Lines.Count; ++i)
                LabelWidth = Math.Max(LabelWidth, Font.TextWidth(Lines[i].Label) + (Lines[i].Icon != null ? IconSide + 2f : 0f));
            float lineStep = Math.Max(Font.LineSpacing + 2, IconSide);
            float textBottom = 22f + TitleFont.LineSpacing + 2 + Font.LineSpacing + 10 + Lines.Count * lineStep;
            EquipmentTop = Math.Max(textBottom, 28f + PictureSide) + 12f;

            float teamWidth = width - 50f;
            TeamWeapons = new string[Teams.Count];
            TeamGear = new string[Teams.Count];
            TeamGearX = new float[Teams.Count];
            for (int i = 0; i < Teams.Count; ++i)
            {
                string weapons = $"{Teams[i].Count}x  {Teams[i].Weapons}";
                TeamWeapons[i] = Font.FitText(weapons, teamWidth);
                TeamGearX[i] = Font.TextWidth(TeamWeapons[i]) + 12f;
                TeamGear[i] = Teams[i].Gear.Length > 0 && TeamGearX[i] < teamWidth ? Font.FitText(Teams[i].Gear, teamWidth - TeamGearX[i]) : "";
            }
            float height = EquipmentTop + Teams.Count * (Font.LineSpacing + 2) + 18f;
            Size = new Vector2(width, height);
        }

        public override bool HandleInput(InputState input)
        {
            return Visible && Rect.HitTest(input.CursorPosition);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            if (!Visible || Sample == null)
                return;
            if (Frame == null || Frame.Menu != Rect)
                Frame = new Menu2(Rect, Color.Black); // an opaque frame (4062)
            Frame.Draw(batch, elapsed);

            var picture = new RectF(Right - PictureSide - 24f, Y + 28f, PictureSide, PictureSide);
            RectF figure = picture.Bevel(-4f);
            if (!Sample.IsVehicle) // a soldier in half the box (4062)
                figure = new RectF(figure.CenterX - figure.W / 4f, figure.CenterY - figure.H / 4f, figure.W / 2f, figure.H / 2f);
            Pictures.Draw(batch, Sample, figure, 0f, Paint, Color.White);

            float x = X + 25f;
            float y = Y + 22f;
            batch.DrawString(TitleFont, TitleShown, x, y, Color.White);
            y += TitleFont.LineSpacing + 2;
            batch.DrawString(Font, SubtitleShown, x, y, Color.Gray);
            y += Font.LineSpacing + 10;

            float lineStep = Math.Max(Font.LineSpacing + 2, IconSide);
            for (int i = 0; i < Lines.Count; ++i)
            {
                Line line = Lines[i];
                float labelX = x;
                if (line.Icon != null)
                {
                    batch.Draw(ResourceManager.Texture(line.Icon), new RectF(x, y, IconSide, IconSide), Color.White);
                    labelX += IconSide + 2f;
                }
                float textY = y + (lineStep - Font.LineSpacing) / 2f;
                batch.DrawString(Font, line.Label, labelX, textY, line.Color);
                batch.DrawString(Font, line.Value, x + LabelWidth + 10f, textY, line.Color);
                y += lineStep;
            }

            float top = Y + EquipmentTop;
            batch.DrawLine(new Vector2(x, top - 6f), new Vector2(Right - 25f, top - 6f), new Color(80, 90, 110));
            for (int i = 0; i < TeamWeapons.Length; ++i)
            {
                batch.DrawString(Font, TeamWeapons[i], x, top, Colors.Cream);
                if (TeamGear[i].Length > 0)
                    batch.DrawString(Font, TeamGear[i], x + TeamGearX[i], top, Color.Gray);
                top += Font.LineSpacing + 2;
            }
        }
    }
}
