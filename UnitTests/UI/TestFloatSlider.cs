using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.UI;
using Rectangle = SDGraphics.Rectangle;

namespace UnitTests.UI
{
    [TestClass]
    public class TestFloatSlider : StarDriveTest
    {
        class SliderScreen : GameScreen
        {
            public SliderScreen()
                : base(null, new Rectangle(0, 0, GameBase.ScreenWidth, GameBase.ScreenHeight), toPause: null)
            {
            }
        }

        [TestMethod]
        public void AStepDragFiresOnChangeOncePerStep()
        {
            var screen = new SliderScreen();
            var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 232, 40), "test", 0f, 1f, 0.5f);
            screen.Add(slider);
            int calls = 0, repeats = 0;
            float last = slider.RelativeValue;
            slider.OnChange = s =>
            {
                ++calls;
                if (s.RelativeValue == last)
                    ++repeats;
                last = s.RelativeValue;
            };

            Game.Manager.AddScreenAndLoadContent(screen);
            try
            {
                // the bar leaves room at the slider's right for its value ("100%"), so it is narrower than 232
                Rectangle bar = slider.SliderRect;
                int At(float value) => bar.X + (int)System.Math.Round(bar.Width * value);
                MockInput.SetMouse(At(0.5f), 126); // the knob, at 50%
                MockInput.LeftMouse = ButtonState.Pressed;
                Game.Tick();
                Game.Tick();
                MockInput.SetMouse(At(0.7f), 126);
                Game.Tick();
                MockInput.SetMouse(At(0.8f), 126);
                Game.Tick();

                AssertEqual(0.011f, 0.8f, slider.RelativeValue, "setup: the drag must have moved the slider");
                Assert.AreEqual(2, calls, "one OnChange per step of the drag");
                Assert.AreEqual(0, repeats, "no OnChange repeats a value it already reported");
            }
            finally
            {
                MockInput.LeftMouse = ButtonState.Released;
                Game.Tick();
                Game.Manager.RemoveScreen(screen);
            }
        }
        // the "100%" a slider at its right end draws
        UIScale.TextDraw DrawFullSliderValue(FloatSlider slider)
        {
            LoadAllGameData();
            var texts = new SDUtils.Array<UIScale.TextDraw>();
            UIScale.OnTextDrawn = t => texts.Add(t);
            try
            {
                var batch = Game.Manager.SpriteBatch;
                batch.SafeBegin();
                slider.Draw(batch, new DrawTimes());
                batch.SafeEnd();
            }
            finally
            {
                UIScale.OnTextDrawn = null;
            }
            UIScale.TextDraw value = texts.Find(t => t.Text == "100%");
            Assert.IsNotNull(value, "no 100% drawn: " + string.Join(", ", texts.Select(t => t.Text)));
            return value;
        }

        // the knob is centered on the slider's end, half of it past it; the value after it
        [TestMethod]
        public void ASlidersValueIsClearOfTheKnobAtTheRightEnd()
        {
            var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 270, 50), "Volume", 0f, 1f, 1f);
            UIScale.TextDraw value = DrawFullSliderValue(slider);
            Assert.IsTrue(value.Rect.X >= slider.KnobRightmostEdge + 2,
                          $"\"100%\" at {value.Rect.X} touches the knob, which ends at {slider.KnobRightmostEdge}");
        }

        // sliders of one width stacked in a column (Options, Rule Options, Blueprints) end their bars together,
        // whether they show "100%", "8000" or "1"
        [TestMethod]
        public void SlidersOfOneWidthHaveBarsOfOneLength()
        {
            LoadAllGameData(); // the value's room is measured in its font
            var r = new Rectangle(100, 100, 288, 50);
            int percent = new FloatSlider(SliderStyle.Percent, r, "Volume", 0f, 1f, 0.5f).SliderRect.Width;
            AssertEqual(percent, new FloatSlider(SliderStyle.Decimal, r, "Icon Sizes", 1, 30, 6).SliderRect.Width);
            AssertEqual(percent, new FloatSlider(SliderStyle.Decimal, r, "Gravity Well Radius", 0, 8000, 8000).SliderRect.Width);
            AssertEqual(percent, new FloatSlider(SliderStyle.Decimal1, r, "Fertility", 0, 3, 1).SliderRect.Width);
            Assert.IsTrue(new FloatSlider(SliderStyle.Decimal, r, "Huge", 0, 1_000_000, 0).SliderRect.Width < percent,
                          "a slider whose values are wider than 100% leaves them more room");
        }

        // the budget screen's tax and treasury sliders are 100 wide, in a panel that ends just past them
        [TestMethod]
        public void ASlidersValueStaysInsideItsWidth()
        {
            var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 100, 32), "Tax Rate", 0f, 1f, 1f);
            UIScale.TextDraw value = DrawFullSliderValue(slider);
            Assert.IsTrue(value.Rect.Right <= slider.Right,
                          $"\"100%\" ends at {value.Rect.Right}, past the slider's right edge at {slider.Right}");
            Assert.IsTrue(value.Rect.X >= slider.KnobRightmostEdge + 2, "and it stays clear of the knob");
        }
    }
}
