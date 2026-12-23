using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics.Input;
using Ship_Game;
using Rectangle = SDGraphics.Rectangle;

namespace UnitTests.UI
{
    [TestClass]
    public class TestFloatSlider : UIScaleTestBase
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
            LoadAllGameData();
            var screen = new SliderScreen();
            var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 232, 40), "test", 0f, 1f, 0.5f);
            slider.Width += 200 - BarWidth(slider);
            slider.PerformLayout();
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
                MockInput.SetMouse(200, 126); // the knob, at 50% of a slider 200 wide starting at x=100
                MockInput.LeftMouse = ButtonState.Pressed;
                Game.Tick();
                Game.Tick();
                MockInput.SetMouse(240, 126);
                Game.Tick();
                MockInput.SetMouse(260, 126);
                Game.Tick();

                AssertEqual(0.001f, 0.8f, slider.RelativeValue, "setup: the drag must have moved the slider");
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

        static int BarWidth(FloatSlider slider) => Get<Rectangle>(slider, "SliderRect").Width;

        [TestMethod]
        [DataRow(270)]
        [DataRow(100)]
        public void AFullSlidersValueIsClearOfItsKnobAndInsideItsWidth(int width)
        {
            LoadAllGameData();
            var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, width, 50), "Volume", 0f, 1f, 1f);
            Assert.AreEqual("100%", slider.StyledValue);
            int left = Get<int>(slider, "ValueTextLeft");
            float right = left + Fonts.Arial12Bold.TextWidth(slider.StyledValue);
            int knobRight = Get<int>(slider, "KnobRightmostEdge");
            Assert.IsTrue(left >= knobRight + 2, $"the value at {left} touches the knob, which ends at {knobRight}");
            Assert.IsTrue(right <= slider.Right, $"the value ends at {right}, past the slider's right edge at {slider.Right}");
        }

        [TestMethod]
        public void SlidersOfOneWidthHaveBarsOfOneLength()
        {
            LoadAllGameData();
            var r = new Rectangle(100, 100, 288, 50);
            int percent = BarWidth(new FloatSlider(SliderStyle.Percent, r, "Volume", 0f, 1f, 0.5f));
            AssertEqual(percent, BarWidth(new FloatSlider(SliderStyle.Decimal, r, "Icon Sizes", 1, 30, 6)));
            AssertEqual(percent, BarWidth(new FloatSlider(SliderStyle.Decimal, r, "Gravity Well Radius", 0, 8000, 8000)));
            AssertEqual(percent, BarWidth(new FloatSlider(SliderStyle.Decimal1, r, "Fertility", 0, 3, 1)));
            Assert.IsTrue(BarWidth(new FloatSlider(SliderStyle.Decimal, r, "Huge", 0, 1_000_000, 0)) < percent,
                          "a slider whose values are wider than 100% leaves them more room");
        }

        [TestMethod]
        public void TheValuesRoomFollowsAZeroTextOrMaximumSetAfterTheSliderIsMade()
        {
            LoadAllGameData();
            var r = new Rectangle(100, 100, 288, 50);
            var slider = new FloatSlider(SliderStyle.Decimal, r, "Treasury Goal", 0, 10, 5);
            int narrow = BarWidth(slider);

            slider.ZeroString = "A zero text far wider than any number";
            slider.PerformLayout();
            Assert.IsTrue(BarWidth(slider) < narrow, "a zero text leaves itself room");

            var widest = new FloatSlider(SliderStyle.Decimal, r, "Treasury Goal", 0, 10, 5);
            float value = 5;
            widest.HandleInput(Game.Manager.input, ref value, 400_000);
            Assert.IsTrue(BarWidth(widest) < narrow, "so does a maximum raised while it is shown");
        }
    }
}
