using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.Graphics;
using Ship_Game.UI;

namespace Ship_Game
{
    public sealed class ToolTip
    {
        // minimum hover time until tip is shown
        const float TipShowTimePoint = 0.35f;

        // this provides a sort of grace period before the tip can be shown again
        const float TipReappearTimeDelay = 1.0f;

        // how much time after disappearing should we reset the tooltip completely?
        // (we forget about the reappear delay)
        const float TipResetTimeDelay = 3.0f;

        // minimum time a tip is shown, this includes fadeIn/stay/fadeOut
        const float TipTime = 1f;

        // how fast a tip fades in/out
        const float TipFadeInOutTime = 0.35f;

        public static float DefaultWidth => UIScale.LayoutHeight >= 1440 ? 300 : 200; // like GetTipFont: the layout's size, not the screen's

        static readonly Array<TipItem> ActiveTips = new();
        static TipItem LastHovered;

        internal static bool SuppressNewTips { get; set; }

        public static void ShipYardArcTip()
            => CreateTooltip(GlobalStats.AltArcControl ? GameText.ArcDragTipAltControl : GameText.ArcDragTip);

        public static void PlanetLandingSpotsTip(string locationText, int spots)
            => CreateTooltip($"{locationText}\n{spots} Landing Spots");

        // Allows a tool tip which floats regardless of hovering on the position
        public static void CreateFloatingText(in LocalizedText tip, string hotKey, Vector2? position, float lifeTime) 
            => CreateTooltip(tip, hotKey, position, lifeTime);

        static Font GetTipFont => UIScale.LayoutHeight >= 1440 ? Fonts.Arial14Bold : Fonts.Arial12Bold;

        /// <summary>
        /// Sets the currently active Tooltip
        /// </summary>
        /// <param name="tip">Tooltip text</param>
        /// <param name="hotKey">Hotkey text</param>
        /// <param name="position">Position hint, otherwise cursor will be used</param>
        /// <param name="minShowTime">Minimum time to show this Tooltip, regardless of being hovered</param>
        /// <param name="maxWidth">Maximum width for the tooltip</param>
        /// <param name="codexUid">Codex UID override; normally left null so the tip is looked up in CodexHooks.yaml by its token. When set, the tooltip shows a "Press F1 for details" hint and F1 deep-links to that entry.</param>
        public static void CreateTooltip(in LocalizedText tip, string hotKey, Vector2? position,
                                         float minShowTime = 0, float maxWidth = 0, string codexUid = null)
        {
            if (SuppressNewTips)
                return;

            string rawText = tip.Text;
            if (rawText.IsEmpty())
            {
                Log.Error($"Invalid Tooltip: tip.Id={tip.Id} tip.Text={tip.Text}");
                return;
            }

            codexUid ??= Codex.CodexHooks.Find(tip);

            TipItem tipItem = ActiveTips.Find(t => t.RawText == rawText);
            if (tipItem != null)
            {
                tipItem.HoveredThisFrame = true;
                // Update the codex hook on every hover frame — the hovered
                // UI element decides the current target, not the cached tip.
                tipItem.CodexUid = codexUid;
                LastHovered = tipItem;
                return;
            }

            if (maxWidth == 0)
                maxWidth = DefaultWidth;

            // tips are drawn at the UI Scale and placed in screen pixels
            float uiScale = UIScale.ForScreens;
            var font = GetTipFont.Scaled(uiScale);
            tipItem = new(minShowTime, font);
            ActiveTips.Add(tipItem);
            LastHovered = tipItem;

            tipItem.RawText = rawText;
            tipItem.Text = font.ParseText(rawText, maxWidth * uiScale);
            tipItem.HotKey = hotKey;
            tipItem.CodexUid = codexUid;

            Vector2 size = font.MeasureString(tipItem.Text);
            if (hotKey.NotEmpty()) // Reserve space for HotKey as well:
                size.Y += font.LineSpacing * 2;
            if (codexUid != null) // Reserve space for the codex hint line.
                size.Y += font.LineSpacing;

            Vector2 pos = UIScale.ToScreen(position ?? GameBase.ScreenManager.input.CursorPosition);
            var tipRect = new Rectangle((int)(pos.X  + 10*uiScale), (int)(pos.Y  + 10*uiScale),
                                        (int)(size.X + 20*uiScale), (int)(size.Y + 10*uiScale));

            if (tipRect.X + tipRect.Width > GameBase.ScreenWidth)
                tipRect.X -= (int)(tipRect.Width + 10*uiScale);

            while (tipRect.Y + tipRect.Height > GameBase.ScreenHeight)
                tipRect.Y -= 1;

            tipItem.Rect = tipRect;
        }

        public static void CreateTooltip(in LocalizedText tip, string hotKey, float maxWidth = 0, string codexUid = null)
            => CreateTooltip(tip, hotKey, null, maxWidth: maxWidth, codexUid: codexUid);
        public static void CreateTooltip(in LocalizedText tip, float maxWidth = 0, string codexUid = null)
            => CreateTooltip(tip, "", null, maxWidth: maxWidth, codexUid: codexUid);

        public static string GetActiveCodexUid()
        {
            TipItem last = LastHovered;
            if (last != null && (last.HoveredThisFrame || last.HoveredLastFrame) && last.CodexUid != null)
                return last.CodexUid;
            foreach (TipItem t in ActiveTips)
                if ((t.HoveredThisFrame || t.HoveredLastFrame) && t.CodexUid != null)
                    return t.CodexUid;
            return null;
        }
        
        public static int ActiveTipCount => ActiveTips.Count;

        // Clears the current tooltip (if any)
        public static void Clear()
        {
            ActiveTips.Clear();
            LastHovered = null;
        }

        class TipItem
        {
            public string RawText;
            public string Text;
            public string HotKey;
            public string CodexUid;
            public Rectangle Rect;
            public bool HoveredThisFrame = true;
            public bool HoveredLastFrame;
            float MinShowTime; // Let the tip show regardless of being hovered on
            readonly Font TipFont;

            float LifeTime;
            bool Visible;

            public TipItem(float minShowTime, Font tipFont)
            {
                MinShowTime = minShowTime;
                TipFont = tipFont;
            }

            // @return FALSE: tip died, TRUE: tip is OK
            public bool Update(float deltaTime)
            {
                bool hovered = HoveredThisFrame;
                HoveredLastFrame = hovered;
                if (MinShowTime <= 0f) HoveredThisFrame = false;
                MinShowTime -= deltaTime;

                // if tip is hovered, we increase its lifetime
                // when not hovered, we decrease the lifetime
                LifeTime += (hovered ? deltaTime : -deltaTime);
                LifeTime = Math.Min(LifeTime, TipTime);

                const float TipReappearTimePoint = TipShowTimePoint - TipReappearTimeDelay;
                const float TipResetTimePoint = TipReappearTimePoint - TipResetTimeDelay;
                if (LifeTime <= TipResetTimePoint)
                    return false; // tip died

                // if tooltip goes invisible,
                // set the lifetime so that the tip reappears at least with TipReappearTimeDelay
                if (Visible && LifeTime <= 0)
                {
                    Visible = false;
                    LifeTime = TipReappearTimePoint;
                    return true;
                }
                
                // when tooltip starts reappearing, make sure tip reappears with TipReappearTimeDelay
                if (hovered)
                {
                    LifeTime = Math.Max(LifeTime, TipReappearTimePoint);
                }

                if (!Visible && LifeTime > TipShowTimePoint) // tip can be shown
                {
                    LifeTime = 0.01f; // fix the lifetime so we get correct fade-in
                    Visible = true;
                }
                return true;
            }

            public void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                if (!Visible)
                    return;

                float alpha = (255 * LifeTime / TipFadeInOutTime).Clamped(0, 255);
                var textPos = new Vector2(Rect.X + 10*TipFont.PixelScale, Rect.Y + 5*TipFont.PixelScale);
                var sel = new Selector(Rect, new Color(Color.Black, (byte)alpha),  alpha);
                sel.Draw(batch, elapsed);

                var textColor = new Color((byte)102, (byte)178, (byte)255, (byte)alpha).Premultiplied();
                if (HotKey.NotEmpty())
                {
                    string title = Localizer.Token(GameText.Hotkey) + ": ";

                    batch.DrawString(TipFont, title, textPos, Color.White);

                    Vector2 hotKey = textPos;
                    hotKey.X += TipFont.MeasureString(title).X;

                    batch.DrawString(TipFont, HotKey, hotKey, new Color(Color.Gold, (byte)alpha).Premultiplied());
                    textPos.Y += TipFont.LineSpacing * 2;
                }

                batch.DrawString(TipFont, Text, textPos, textColor);

                if (CodexUid != null)
                {
                    Vector2 textSize = TipFont.MeasureString(Text);
                    var hintPos = textPos;
                    hintPos.Y += textSize.Y + 2;
                    batch.DrawString(TipFont, Localizer.Token("CodexPressF1ForDetails"),
                        hintPos, new Color(Color.Gold, (byte)alpha).Premultiplied());
                }
            }
        }

        public static void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            TipItem[] tips = ActiveTips.ToArray();
            if (tips.Length == 0)
                return;
            
            batch.SafeBegin();
            foreach (TipItem tipItem in tips)
            {
                if (tipItem.Update(elapsed.RealTime.Seconds))
                {
                    tipItem.Draw(batch, elapsed);
                }
                else // tip died
                {
                    ActiveTips.Remove(tipItem);
                    if (LastHovered == tipItem)
                        LastHovered = null;
                }
            }
            batch.SafeEnd();
        }
    }
}
