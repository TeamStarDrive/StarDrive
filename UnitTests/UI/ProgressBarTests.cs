using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.UI;

namespace UnitTests.UI;

[TestClass]
public class ProgressBarTests : StarDriveTest
{
    // the loading screens' bar: 300 wide, its "N/100" in the middle whatever N is
    [TestMethod]
    public void CenteredTextStaysInTheMiddleOfTheBar()
    {
        LoadAllGameData();
        var bar = new Rectangle(810, 1055, 300, 25);
        foreach (float progress in new[] { 0f, 57f, 100f })
        {
            var texts = new Array<UIScale.TextDraw>();
            UIScale.OnTextDrawn = t => texts.Add(t);
            try
            {
                var batch = Game.Manager.SpriteBatch;
                batch.SafeBegin();
                new ProgressBar(bar) { Max = 100f, Progress = progress, CenterText = true }.Draw(batch);
                batch.SafeEnd();
            }
            finally
            {
                UIScale.OnTextDrawn = null;
            }

            AssertEqual(1, texts.Count);
            AssertEqual($"{(int)progress}/100", texts[0].Text);
            float textCenter = texts[0].Rect.X + texts[0].Rect.W / 2f;
            Assert.AreEqual(bar.CenterX(), textCenter, 1f, $"\"{texts[0].Text}\" is centered in the bar");
        }
    }

    // a slider at its right end: the knob is centered on the slider's end, half of it past it; the value after it
    [TestMethod]
    public void ASlidersValueIsClearOfTheKnobAtTheRightEnd()
    {
        LoadAllGameData();
        var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 270, 50), "Volume", 0f, 1f, 1f);
        var texts = new Array<UIScale.TextDraw>();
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
        Assert.IsTrue(value.Rect.X >= slider.KnobRightmostEdge + 2,
                      $"\"100%\" at {value.Rect.X} touches the knob, which ends at {slider.KnobRightmostEdge}");
    }
    // the value stays inside the slider's own width, so it does not run onto the border of the panel holding it:
    // the budget screen's tax and treasury sliders are 100 wide, in a panel that ends just past them
    [TestMethod]
    public void ASlidersValueStaysInsideItsWidth()
    {
        LoadAllGameData();
        var slider = new FloatSlider(SliderStyle.Percent, new Rectangle(100, 100, 100, 32), "Tax Rate", 0f, 1f, 1f);
        var texts = new Array<UIScale.TextDraw>();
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
        Assert.IsTrue(value.Rect.Right <= slider.Right,
                      $"\"100%\" ends at {value.Rect.Right}, past the slider's right edge at {slider.Right}");
        Assert.IsTrue(value.Rect.X >= slider.KnobRightmostEdge + 2, "and it stays clear of the knob");
    }
}
