using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    public sealed class GroundBattleView
    {
        public const float LeastSeconds = 60f;
        const float LegendLine = 18f;
        const float AxisLabels = 16f;

        static readonly Color Back = new(0, 0, 0, 150);
        static readonly Color GridLine = new Color(255, 255, 255, 28).Premultiplied();
        static readonly Color Frame = new(120, 100, 70);
        static readonly Color Title = new(255, 215, 120);
        static readonly Color Label = new(200, 200, 200);

        readonly struct LegendRow
        {
            public readonly string Text;
            public readonly Color Color;
            public LegendRow(string text, Color color) { Text = text; Color = color; }
        }

        static Graphics.Font LegendFont => Fonts.Arial11Bold;

        GroundFightRecord.Snapshot PreparedFor;
        float PreparedWidth;
        LegendRow[] Defenders = Array.Empty<LegendRow>();
        LegendRow[] Attackers = Array.Empty<LegendRow>();
        string Clock;
        string BannerText;
        string[] TimeLabels = Array.Empty<string>();
        float StrengthMax, HPMax, UnitsMax;
        string StrengthMaxText = "", HPMaxText = "", UnitsMaxText = "";
        public float Span { get; private set; }
        public RectF StrengthArea { get; private set; }
        public RectF HPArea { get; private set; }
        public string Banner => BannerText;

        public static Color EmpireColor(Empire e) => new(e.EmpireColor.R, e.EmpireColor.G, e.EmpireColor.B, (byte)255);

        public static Color BuildingColor(Empire owner)
        {
            Color c = owner != null ? EmpireColor(owner) : Color.Gray;
            return new(c.R / 2, c.G / 2, c.B / 2, 255);
        }

        public static string ClockText(float seconds)
        {
            int s = (int)seconds;
            return $"{s / 60}:{s % 60:00}";
        }

        static readonly float[] NiceSteps = { 1f, 2f, 5f, 10f };
        static readonly float[] TimeSteps = { 10f, 15f, 30f, 60f, 120f, 300f, 600f, 1200f, 1800f, 3600f };

        public static float NiceMax(float value)
        {
            if (value <= 0f)
                return 1f;
            float magnitude = (float)Math.Pow(10, Math.Floor(Math.Log10(value)));
            for (int i = 0; i < NiceSteps.Length; ++i)
                if (value <= NiceSteps[i] * magnitude)
                    return NiceSteps[i] * magnitude;
            return 10f * magnitude;
        }

        public static float TimeStep(float span)
        {
            for (int i = 0; i < TimeSteps.Length; ++i)
                if (span / TimeSteps[i] <= 5f)
                    return TimeSteps[i];
            return 7200f;
        }

        static string FitName(string format, string name, int squads, int units, int strength, float width)
        {
            Graphics.Font font = LegendFont;
            string text = string.Format(format, name, squads, units, strength);
            for (int keep = name.Length - 1; keep > 0 && font.TextWidth(text) > width; --keep)
                text = string.Format(format, name.Substring(0, keep).TrimEnd() + "...", squads, units, strength);
            return text;
        }

        void Prepare(GroundFightRecord.Snapshot shown, Planet planet, float textWidth)
        {
            PreparedFor = shown;
            PreparedWidth = textWidth;
            GroundFightSample last = shown.Last;
            var defenders = new Array<LegendRow>();
            var attackers = new Array<LegendRow>();
            string format = Localizer.Token(GameText.EmpireFightLegend);
            for (int i = 0; i < shown.Empires.Length && i < last.Empires.Length; ++i)
            {
                Empire e = shown.Empires[i];
                EmpireFightSample s = last.Empires[i];
                string text = FitName(format, e.Name, s.Squads, s.Units, (int)s.Strength, textWidth);
                (s.Defends ? defenders : attackers).Add(new(text, EmpireColor(e)));
            }

            bool anyBuildings = false;
            StrengthMax = HPMax = UnitsMax = 0f;
            for (int i = 0; i < shown.Count; ++i)
            {
                GroundFightSample s = shown.Samples[i];
                anyBuildings |= s.Buildings > 0;
                StrengthMax = Math.Max(StrengthMax, Math.Max(s.DefenderStrength + s.BuildingStrength, s.AttackerStrength));
                for (int e = 0; e < s.Empires.Length; ++e)
                {
                    HPMax = Math.Max(HPMax, s.Empires[e].HP);
                    UnitsMax = Math.Max(UnitsMax, s.Empires[e].Units);
                }
            }
            if (anyBuildings)
                defenders.Add(new(string.Format(Localizer.Token(GameText.BuildingsFightLegend), last.Buildings, (int)last.BuildingStrength),
                                  BuildingColor(planet.Owner)));

            Defenders = defenders.ToArray();
            Attackers = attackers.ToArray();
            StrengthMax = NiceMax(StrengthMax);
            HPMax = NiceMax(HPMax);
            UnitsMax = NiceMax(UnitsMax);
            StrengthMaxText = ((int)StrengthMax).ToString();
            HPMaxText = ((int)HPMax).ToString();
            UnitsMaxText = ((int)UnitsMax).ToString();
            Span = Math.Max(LeastSeconds, shown.Seconds);
            float step = TimeStep(Span);
            TimeLabels = new string[(int)(Span / step) + 1];
            for (int i = 0; i < TimeLabels.Length; ++i)
                TimeLabels[i] = ClockText(i * step);
            Clock = string.Format(Localizer.Token(shown.Ended ? GameText.FightOverAfter : GameText.FightingFor), ClockText(shown.Seconds));
            BannerText = !shown.Ended ? null : Localizer.Token(last.AttackerSquads == 0 ? GameText.FightDefended : GameText.FightOver);
        }

        public void Draw(SpriteBatch batch, in RectF area, Planet planet)
        {
            GroundFightRecord.Snapshot shown = planet.Troops.Field.Record?.Shown;
            if (shown == null)
                return;
            float x = area.X + 8f, w = area.W - 16f, y = area.Y + 6f;
            float column = w / 2f;
            if (shown != PreparedFor || column - 24f != PreparedWidth)
                Prepare(shown, planet, column - 24f);

            if (BannerText != null)
            {
                var banner = new RectF(x, y, w, 24f);
                Empire ownerEmpire = planet.Owner;
                batch.FillRectangle(banner, BuildingColor(ownerEmpire).Alpha(0.8f));
                batch.DrawRectangle(banner, ownerEmpire != null ? EmpireColor(ownerEmpire) : Color.Gray);
                Graphics.Font big = Fonts.Arial14Bold;
                batch.DrawString(big, BannerText, new Vector2(banner.CenterX - big.TextWidth(BannerText) / 2f, banner.Y + 3f), Color.White);
                y += 30f;
            }

            Graphics.Font font = LegendFont;
            for (int i = 0; i < Defenders.Length; ++i)
                DrawLegendRow(batch, font, x, y + i * LegendLine, Defenders[i]);
            for (int i = 0; i < Attackers.Length; ++i)
                DrawLegendRow(batch, font, x + column, y + i * LegendLine, Attackers[i]);
            y += Math.Max(Defenders.Length, Attackers.Length) * LegendLine + 4f;

            float bottom = area.Bottom - AxisLabels - 4f;
            float h = bottom - y;
            var strength = new RectF(x, y, w, h * 0.6f);
            StrengthArea = strength;
            DrawStrength(batch, strength, shown, planet);
            float half = (w - 8f) / 2f;
            var hp = new RectF(x, strength.Bottom + 8f, half, bottom - strength.Bottom - 8f);
            var units = new RectF(x + half + 8f, hp.Y, half, hp.H);
            HPArea = hp;
            DrawLines(batch, hp, shown, Localizer.Token(GameText.FightGraphHP), HPMax, HPMaxText, units: false);
            DrawLines(batch, units, shown, Localizer.Token(GameText.FightGraphUnits), UnitsMax, UnitsMaxText, units: true);
            DrawTimeAxis(batch, hp);
            DrawTimeAxis(batch, units);
        }

        static void DrawLegendRow(SpriteBatch batch, Graphics.Font font, float x, float y, in LegendRow row)
        {
            batch.FillRectangle(new RectF(x, y + 5f, 14f, 4f), row.Color);
            batch.DrawString(font, row.Text, new Vector2(x + 20f, y), Label);
        }

        static void DrawFrame(SpriteBatch batch, in RectF r, string title, string top)
        {
            batch.FillRectangle(r, Back);
            for (int i = 1; i < 4; ++i)
                batch.DrawLine(new Vector2(r.X, r.Y + r.H * i / 4f), new Vector2(r.Right, r.Y + r.H * i / 4f), GridLine);
            batch.DrawRectangle(r, Frame);
            batch.DrawString(Fonts.Arial11Bold, title, new Vector2(r.X + 6f, r.Y + 3f), Title);
            batch.DrawString(Fonts.Arial10, top, new Vector2(r.Right - 4f - Fonts.Arial10.TextWidth(top), r.Y + 3f), Label);
        }

        float TimeX(in RectF r, float time) => r.X + r.W * Math.Min(time, Span) / Span;

        void DrawStrength(SpriteBatch batch, in RectF r, GroundFightRecord.Snapshot shown, Planet planet)
        {
            DrawFrame(batch, r, Localizer.Token(GameText.Strength), StrengthMaxText);
            batch.DrawString(LegendFont, Clock, new Vector2(r.CenterX - LegendFont.TextWidth(Clock) / 2f, r.Y + 3f), Title);
            float mid = r.Y + r.H / 2f;
            float scale = (r.H / 2f - 4f) / StrengthMax;
            Color buildings = BuildingColor(planet.Owner);
            for (int i = 0; i < shown.Count; ++i)
            {
                GroundFightSample s = shown.Samples[i];
                float x0 = TimeX(r, s.Time);
                if (x0 >= r.Right - 1f)
                    continue;
                float end = i + 1 < shown.Count ? shown.Samples[i + 1].Time
                          : Math.Max(shown.Seconds, s.Time + GroundFightRecord.FirstInterval);
                float x1 = TimeX(r, end);
                float cw = Math.Max(1f, x1 - x0);
                float up = mid, down = mid;
                for (int e = 0; e < s.Empires.Length && e < shown.Empires.Length; ++e)
                {
                    float bar = s.Empires[e].Strength * scale;
                    if (bar <= 0f)
                        continue;
                    Color color = EmpireColor(shown.Empires[e]);
                    if (s.Empires[e].Defends)
                    {
                        up -= bar;
                        batch.FillRectangle(new RectF(x0, up, cw, bar), color);
                    }
                    else
                    {
                        batch.FillRectangle(new RectF(x0, down, cw, bar), color);
                        down += bar;
                    }
                }
                float b = s.BuildingStrength * scale;
                if (b > 0f)
                    batch.FillRectangle(new RectF(x0, up - b, cw, b), buildings);
            }
            batch.DrawLine(new Vector2(r.X, mid), new Vector2(r.Right, mid), Color.White);
        }

        void DrawLines(SpriteBatch batch, in RectF r, GroundFightRecord.Snapshot shown, string title, float max, string maxText, bool units)
        {
            DrawFrame(batch, r, title, maxText);
            float scale = (r.H - 20f) / max;
            for (int e = 0; e < shown.Empires.Length; ++e)
            {
                Color color = EmpireColor(shown.Empires[e]);
                for (int i = 1; i < shown.Count; ++i)
                {
                    GroundFightSample a = shown.Samples[i - 1], b = shown.Samples[i];
                    if (e >= a.Empires.Length || e >= b.Empires.Length)
                        continue;
                    float va = units ? a.Empires[e].Units : a.Empires[e].HP;
                    float vb = units ? b.Empires[e].Units : b.Empires[e].HP;
                    var p0 = new Vector2(TimeX(r, a.Time), r.Bottom - 2f - va * scale);
                    var p1 = new Vector2(TimeX(r, b.Time), r.Bottom - 2f - vb * scale);
                    if (units)
                    {
                        var corner = new Vector2(p1.X, p0.Y);
                        batch.DrawLine(p0, corner, color, 2f);
                        batch.DrawLine(corner, p1, color, 2f);
                    }
                    else
                    {
                        batch.DrawLine(p0, p1, color, 2f);
                    }
                }
            }
        }

        void DrawTimeAxis(SpriteBatch batch, in RectF r)
        {
            float step = TimeStep(Span);
            for (int i = 0; i < TimeLabels.Length; ++i)
            {
                string label = TimeLabels[i];
                float width = Fonts.Arial10.TextWidth(label);
                float lx = Math.Max(r.X, Math.Min(TimeX(r, i * step) - width / 2f, r.Right - width));
                batch.DrawString(Fonts.Arial10, label, new Vector2(lx, r.Bottom + 2f), Label);
            }
        }
    }
}
