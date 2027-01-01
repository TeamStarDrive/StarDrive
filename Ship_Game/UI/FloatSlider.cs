using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Graphics;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public enum SliderStyle
    {
        Decimal, // example: 42000
        Percent, // example: 51%
        Decimal1 // example: 0.5
    }

    public sealed class FloatSlider : UIElementV2
    {
        Rectangle SliderRect; // colored slider
        Rectangle KnobRect;   // knob area used to move the slider value

        int KnobRightmostEdge => SliderRect.Right + (SliderKnob?.Width ?? 0) - (SliderKnob?.Width ?? 0) / 2;
        int ValueTextLeft => KnobRightmostEdge + 4;
        public LocalizedText Text;
        public LocalizedText Tip;
        public LocalizedText ZeroString; // Display this string if the value is 0
        public LocalizedText MinString; // Display this string at the least value, before ZeroString

        public Action<FloatSlider> OnChange;

        bool Hover, Dragging;
        float Min, Max, Value;
        public SliderStyle Style = SliderStyle.Decimal;

        // If Step != 0, then AbsoluteValue can only change in increments of this value
        public float Step = 0;
        public float Range => Max-Min;

        float GetAbsValue(float relValue)
        {
            return Min + relValue * Range;
        }

        public float AbsoluteValue
        {
            get => GetAbsValue(RelativeValue);
            set
            {
                RelativeValue = (value.Clamped(Min, Max) - Min) / Range;
                RequiresLayout = true;
                UpdateSliderRect();
            }
        }

        public float RelativeValue
        {
            get => Value;
            set
            {
                Value = value.Clamped(0f, 1f);
                RequiresLayout = true;
                UpdateSliderRect();
                OnChange?.Invoke(this);
            }
        }

        public override string ToString() => $"{TypeName} {ElementDescr} r:{Value} a:{AbsoluteValue} [{Min}..{Max}] {Text}";

        static readonly Color TextColor   = Colors.Cream;
        static readonly Color HoverColor  = new Color(164, 154, 133);
        static readonly Color NormalColor = new Color(72, 61, 38);

        static int ContentId;
        static SubTexture SliderKnob;
        static SubTexture SliderKnobHover;
        static SubTexture SliderMinute;
        static SubTexture SliderMinuteHover;
        static SubTexture SliderGradient;   // background gradient for the slider

        public FloatSlider(Rectangle r, LocalizedText text, float min = 0f, float max = 10000f, float value = 5000f)
            : base(r)
        {
            if (SliderKnob == null || ContentId != ResourceManager.ContentId)
            {
                ContentId = ResourceManager.ContentId;
                SliderKnob        = ResourceManager.Texture("NewUI/slider_crosshair");
                SliderKnobHover   = ResourceManager.Texture("NewUI/slider_crosshair_hover");
                SliderMinute      = ResourceManager.Texture("NewUI/slider_minute");
                SliderMinuteHover = ResourceManager.Texture("NewUI/slider_minute_hover");
                SliderGradient    = ResourceManager.Texture("NewUI/slider_grd_green");
            }

            Text  = text;
            Min   = min;
            Max   = max;
            Value = (value.Clamped(Min, Max) - Min) / Range;
            UpdateSliderRect();
        }

        public FloatSlider(SliderStyle style, Rectangle r, LocalizedText text, float min, float max, float value)
            : this(r, text, min, max, value)
        {
            Style = style;
            SetStyle(style);
        }

        public FloatSlider(SliderStyle style, Vector2 size, LocalizedText text, float min, float max, float value)
            : this(new Rectangle(0, 0,(int)size.X, (int)size.Y), text, min, max, value)
        {
            Style = style;
            SetStyle(style);
        }

        public FloatSlider(SliderStyle style, float w, float h, LocalizedText text, float min, float max, float value)
        {
            if (SliderKnob == null || ContentId != ResourceManager.ContentId)
            {
                ContentId = ResourceManager.ContentId;
                SliderKnob        = ResourceManager.Texture("NewUI/slider_crosshair");
                SliderKnobHover   = ResourceManager.Texture("NewUI/slider_crosshair_hover");
                SliderMinute      = ResourceManager.Texture("NewUI/slider_minute");
                SliderMinuteHover = ResourceManager.Texture("NewUI/slider_minute_hover");
                SliderGradient    = ResourceManager.Texture("NewUI/slider_grd_green");
            }

            Size = new Vector2(w, h);
            Text  = text;
            Min   = min;
            Max   = max;
            Value = (value.Clamped(Min, Max) - Min) / Range;
            SetStyle(style);
            UpdateSliderRect();
        }

        void SetStyle(SliderStyle style)
        {
            Style = style;
            Step = style == SliderStyle.Percent ? 0.01f : 0f;
            UpdateSliderRect();
        }

        int TextRoom = -1;
        (Font, SliderStyle, float, float, LocalizedText, LocalizedText) TextRoomFor;

        int ValueTextRoom
        {
            get
            {
                if (Fonts.Arial12Bold == null)
                    return 32;
                var key = (Fonts.Arial12Bold, Style, Min, Max, ZeroString, MinString);
                if (TextRoom < 0 || !key.Equals(TextRoomFor))
                {
                    TextRoom = MeasureValueTextRoom();
                    TextRoomFor = key;
                }
                return TextRoom;
            }
        }

        int MeasureValueTextRoom()
        {
            int knobHalf = (SliderKnob?.Width ?? 0) - (SliderKnob?.Width ?? 0) / 2;
            float widest = Math.Max(Fonts.Arial12Bold.TextWidth("100%"),
                           Math.Max(Fonts.Arial12Bold.TextWidth(Styled(Min)), Fonts.Arial12Bold.TextWidth(Styled(Max))));
            if (ZeroString.IsValid)
                widest = Math.Max(widest, Fonts.Arial12Bold.TextWidth(ZeroString.Text));
            if (MinString.IsValid)
                widest = Math.Max(widest, Fonts.Arial12Bold.TextWidth(MinString.Text));
            return Math.Max(32, knobHalf + 4 + (int)Math.Ceiling(widest) + 2);
        }

        void UpdateSliderRect()
        {
            SliderRect = new Rectangle((int)Pos.X, (int)Pos.Y + (int)Height/2 + 3, (int)Width - ValueTextRoom, 6);
            KnobRect = new Rectangle(SliderRect.X + (int)(SliderRect.Width * Value), 
                                     SliderRect.Y + SliderRect.Height / 2 - SliderKnob.Height / 2, 
                                     SliderKnob.Width, SliderKnob.Height);
        }

        public override void PerformLayout()
        {
            if (!Visible)
                return;

            base.PerformLayout();
            UpdateSliderRect();
        }

        public string StyledValue
        {
            get
            {
                if (MinString.IsValid && AbsoluteValue <= Min + Math.Max(Step, 0.0001f) / 2f)
                    return MinString.Text;
                if (ZeroString.IsValid && (Style == SliderStyle.Percent ? AbsoluteValue * 100f : AbsoluteValue) < 1f)
                    return ZeroString.Text;
                return Styled(AbsoluteValue);
            }
        }

        string Styled(float absValue)
        {
            switch (Style)
            {
                case SliderStyle.Decimal:  return ((int)Math.Round(absValue)).ToString();
                case SliderStyle.Decimal1: return absValue.String(1);
                case SliderStyle.Percent:  return (absValue * 100f).ToString("0") + "%";
                default:                   return (Range == 0 ? 0f : (absValue - Min) / Range).String(2);
            }
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            if (!Visible)
                return;

            batch.DrawString(Fonts.Arial12Bold, Text, Pos, TextColor);

            var gradient = new Rectangle(SliderRect.X, SliderRect.Y, (int)(RelativeValue * SliderRect.Width), 6);
            batch.Draw(SliderGradient, gradient, Color.White);
            batch.DrawRectangle(SliderRect, Hover ? HoverColor : NormalColor);

            var tickPos = new Vector2(SliderRect.X, SliderRect.Bottom + 1);
            for (int i = 0; i < 11; i++)
            {
                tickPos.X = SliderRect.X + (int)(((SliderRect.Width-1) / 10f)*i); // @note Yeah, cast is important
                batch.Draw(Hover ? SliderMinuteHover : SliderMinute, tickPos, Color.White);
            }

            Rectangle knobRect = KnobRect;
            knobRect.X -= knobRect.Width / 2;
            batch.Draw(Hover ? SliderKnobHover : SliderKnob, knobRect, Color.White);

            var textPos = new Vector2(ValueTextLeft, SliderRect.Y + SliderRect.Height / 2 - Fonts.Arial12Bold.LineSpacing / 2);
            batch.DrawString(Fonts.Arial12Bold, StyledValue, textPos, Colors.Cream);

            if (Hover)
            {
                if (Tip.IsValid)
                {
                    ToolTip.CreateTooltip(Tip, "", new Vector2(Right, CenterY));
                }
            }
        }

        public bool HandleInput(InputState input, ref float currentValue, float dynamicMaxValue)
        {
            Max = Math.Min(500000f, dynamicMaxValue);
           
            if (!Rect.HitTest(input.CursorPosition) || !input.LeftMouseHeld())
            {
                AbsoluteValue = currentValue;
                return false;
            }
            HandleInput(input);
            currentValue = AbsoluteValue;
            return true;
        }

        public override bool HandleInput(InputState input)
        {
            Hover = Rect.HitTest(input.CursorPosition);

            Rectangle clickCursor = KnobRect;
            clickCursor.X -= KnobRect.Width / 2;

            if (clickCursor.HitTest(input.CursorPosition) && input.LeftMouseHeldDown)
                Dragging = true;

            if (Dragging)
            {
                KnobRect.X = (int)input.CursorPosition.X;
                if (KnobRect.X > SliderRect.Right)  KnobRect.X = SliderRect.Right;
                else if (KnobRect.X < SliderRect.X) KnobRect.X = SliderRect.X;

                if (input.LeftMouseReleased)
                    Dragging = false;

                float newRelPos = 1f - (SliderRect.Right - KnobRect.X) / (float)SliderRect.Width;
                if (Step != 0)
                {
                    float oldAbsVal = AbsoluteValue;
                    float newAbsVal = GetAbsValue(newRelPos);
                    float diff = newAbsVal - oldAbsVal;
                    int steps = (int)Math.Round(diff / Step);
                    if (steps != 0)
                    {
                        AbsoluteValue = (float)Math.Round((oldAbsVal + steps*Step)*100) / 100;
                    }
                }
                else
                {
                    RelativeValue = newRelPos;
                }
            }
            return Dragging;
        }

    }
}