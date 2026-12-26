using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.MainMenu;
using Ship_Game.UI;
using Font = Ship_Game.Graphics.Font;

namespace UnitTests.UI;

[TestClass]
public class RaceDesignLayoutTests : UIScaleTestBase
{
    void OnRaceDesign(int w, int h, Action<RaceDesignScreen> test)
    {
        LoadAllGameData();
        OnScreen(w, h, 1, () => test(Open(new RaceDesignScreen(new MainMenuScreen()))));
    }

    static Array<TraitEntry> Traits(RaceDesignScreen race) => Get<Array<TraitEntry>>(race, "AllTraits");
    static ScrollList<UITextBox.TextBoxItem> Description(RaceDesignScreen race) => Get<UITextBox>(race, "DescriptionTextList").ItemsList;

    [TestMethod]
    [DataRow(1280, 720)]
    [DataRow(1920, 1080)]
    public void EveryTraitsLongestDescriptionFitsItsRow(int w, int h)
    {
        OnRaceDesign(w, h, race =>
        {
            Array<TraitEntry> all = Traits(race);
            var tabs = Get<Submenu>(race, "Traits");
            var list = Get<ScrollList<TraitsListItem>>(race, "TraitsList");
            int rows = 0;
            for (int tab = 0; tab < tabs.NumTabs; ++tab)
            {
                tabs.SelectedIndex = tab;
                list.PerformLayout();
                float width = list.AllEntries[0].Width;
                Assert.IsTrue(width > 100, "setup: the rows are not laid out");
                foreach (TraitsListItem row in list.AllEntries)
                {
                    ++rows;
                    TraitEntry trait = row.Trait;
                    trait.Selected = false;
                    trait.ExcludedBy = new(all.Where(t => t.Trait.Excludes.Contains(trait.Trait.TraitName)).Select(t => t.Trait.LocalizedName.Text));
                    AssertFits(row, width);
                    trait.ExcludedBy = new();
                    Call<object>(race, "set_TotalPointsUsed", -100);
                    AssertFits(row, width);
                }
            }
            Assert.IsTrue(rows > 20, $"setup: only {rows} traits");
        });

        void AssertFits(TraitsListItem row, float width)
        {
            Font title = Get<Font>(row, "TitleFont"), descr = Get<Font>(row, "DescrFont");
            string text = descr.ParseText(Call<string>(row, "GetDescrption"), width - 40);
            float needed = title.LineSpacing + text.Split('\n').Length * descr.LineSpacing;
            Assert.IsTrue(needed <= row.ItemHeight, $"{row.Trait.Trait.LocalizedName.Text} needs {needed} of its {row.ItemHeight} row: {text}");
        }
    }

    [TestMethod]
    [DataRow(1280, 720)]
    [DataRow(1920, 1080)]
    [DataRow(2560, 1440)]
    public void TheNegativeTraitsColumnClearsTheLongestPositiveTrait(int w, int h)
    {
        OnRaceDesign(w, h, race =>
        {
            Array<TraitEntry> all = Traits(race);
            foreach (TraitEntry t in all)
                t.Selected = false;
            TraitEntry longest = all.Filter(t => t.Trait.Cost >= 0).FindMax(t => t.Trait.LocalizedName.Text.Length);
            TraitEntry negative = all.First(t => t.Trait.Cost < 0);
            longest.Selected = negative.Selected = true;
            Call<object>(race, "DoRaceDescription");

            UIElementV2[] rows = Description(race).AllEntries.Select(item => Get<UIElementV2>(item, "Elem"))
                                                             .Where(e => e?.GetType().Name == "SummaryRow").ToArray();
            UIElementV2 row = rows.Single(r => Get<string>(r, "LeftText").Contains(longest.Trait.LocalizedName.Text));
            StringAssert.Contains(Get<string>(row, "RightText"), negative.Trait.LocalizedName.Text);
            float gap = Get<float>(row, "NegativeX") - Get<Font>(row, "Font").TextWidth(Get<string>(row, "LeftText"));
            Assert.IsTrue(gap >= 15, $"{Get<string>(row, "LeftText")} ends {gap} from the negative traits");
        });
    }

    [TestMethod]
    public void TheDescriptionScrollsToTheSelectedTraitsUnderIt()
    {
        OnRaceDesign(1280, 720, race =>
        {
            foreach (TraitEntry t in Traits(race))
                t.Selected = true;
            Call<object>(race, "DoRaceDescription");
            ScrollList<UITextBox.TextBoxItem> list = Description(race);
            list.Update(0f);
            int positive = Traits(race).Count(t => t.Trait.Cost >= 0);
            Assert.IsTrue(list.NumEntries > positive, $"{list.NumEntries} rows for {positive} positive traits");
            Assert.IsTrue(Get<bool>(list, "ShouldDrawScrollBar"));

            foreach (string side in new[] { "LeftText", "RightText" })
            {
                int[] costs = list.AllEntries.Select(item => Get<UIElementV2>(item, "Elem")).Where(e => e?.GetType().Name == "SummaryRow")
                    .Select(e => Get<string>(e, side)).Where(s => s.StartsWith('(')).Select(s => int.Parse(s.Substring(1, s.IndexOf(')') - 1))).ToArray();
                Assert.IsTrue(costs.Length > 5, $"setup: {costs.Length} traits in {side}");
                CollectionAssert.AreEqual(costs.OrderByDescending(c => c).ToArray(), costs, "the traits are not from the highest cost to the lowest");
            }
        });
    }

    [TestMethod]
    [DataRow(1280, 720)]
    [DataRow(1707, 960)]
    public void ThePanelsLeaveRoomForTheButtonsUnderThem(int w, int h)
    {
        OnRaceDesign(w, h, race =>
        {
            for (int i = 0; i < 40; ++i)
                race.Update(0.1f);
            var traits = Get<Submenu>(race, "Traits");
            UIButton[] bottom = AllElements(race).OfType<UIButton>().Where(b => b.Visible && b.Y > h / 2f).ToArray();
            Assert.IsTrue(bottom.Length >= 5, $"setup: {bottom.Length} buttons under the panels");
            foreach (UIButton button in bottom)
            {
                Assert.IsTrue(button.Bottom <= h && button.Right <= w, $"{button.Text.Text} is off the screen at {button.Rect}");
                foreach (UIButton other in bottom)
                    Assert.IsTrue(other == button || !button.RectF.Overlaps(other.RectF), $"{button.Text.Text} covers {other.Text.Text}");
            }
            Assert.IsTrue(traits.Bottom <= h - 40, $"the traits end at {traits.Bottom}, over the bottom row of buttons");
        });
    }
}
