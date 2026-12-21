using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Graphics;

namespace UnitTests.UI;

[TestClass]
public class FontScaleTests : StarDriveTest
{
    const string Text = "New Game";

    [TestMethod]
    public void ScaleOneIsTheFontItself()
    {
        Assert.AreSame(Fonts.Arial12Bold, Fonts.Arial12Bold.Scaled(1));
        Assert.AreSame(Fonts.Arial12Bold, Fonts.Arial12Bold.Scaled(0), "no smaller than 1x");
    }

    [TestMethod]
    public void DoubleSizeDrawsFromTheTwoTimesAtlas()
    {
        Font font = Fonts.Arial12Bold;
        Font big = font.Scaled(2);

        Assert.AreNotSame(font.XnaFont, big.XnaFont, "Arial12Bold has a _2x atlas, so 2x text is drawn from it");
        Assert.IsTrue(big.DrawScale > 0.8f && big.DrawScale <= 1.1f, $"the 2x atlas is drawn at its own size, was {big.DrawScale}");
        AssertEqual(2, big.PixelScale);
        AssertEqual(font.LineSpacing * 2, big.LineSpacing);

        // the 2x atlas's own measure is corrected, so 2x text lays out exactly like twice the base font
        float ratio = big.MeasureString(Text).X / font.MeasureString(Text).X;
        Assert.IsTrue(ratio > 1.95f && ratio < 2.05f, $"2x text is twice as wide, was {ratio}");
    }

    [TestMethod]
    public void TripleSizeDrawsFromTheThreeTimesAtlas()
    {
        Font font = Fonts.Arial12Bold;
        Font big = font.Scaled(3);

        Assert.AreNotSame(font.Scaled(2).XnaFont, big.XnaFont, "Arial12Bold has a _3x atlas, so 3x text is not a stretched 2x atlas");
        Assert.IsTrue(big.DrawScale > 0.8f && big.DrawScale <= 1.05f, $"the 3x atlas is drawn at its own size, was {big.DrawScale}");
        float ratio = big.MeasureString(Text).X / font.MeasureString(Text).X;
        Assert.IsTrue(ratio > 2.95f && ratio < 3.05f, $"3x text is three times as wide, was {ratio}");
    }

    [TestMethod]
    public void EverySharperAtlasLaysTextOutExactlyAsItsBaseFontDoes()
    {
        // each 2x/3x bake is its own rendering, its letters not all in proportion to the 1x font's; laid out
        // by the 1x font's measurements, right-aligned or centered text would otherwise drift at 2x and 3x
        string[] texts = { "New Game", "Research 1,234", "Mm Ww Ii ll 0.5%", "THE QUICK BROWN FOX", "a" };
        foreach (Font font in AllFonts)
            foreach (float scale in new[] { 1.5f, 2f, 3f })
            {
                Font big = font.Scaled(scale);
                Assert.AreNotSame(font.XnaFont, big.XnaFont, $"{font.Name} has a {scale}x atlas");
                Assert.AreEqual(1f, big.DrawScale, $"{font.Name} at {scale}x is drawn from another scale's atlas");
                foreach (string text in texts)
                {
                    float want = font.MeasureString(text).X * scale;
                    float got = big.MeasureString(text).X;
                    Assert.IsTrue(System.Math.Abs(got - want) < 1f, $"{font.Name} at {scale}x: '{text}' is {got} wide, the 1x layout is {want}");
                }
            }
    }

    [TestMethod]
    public void EverySharperAtlasHasEveryCharacterItsBaseFontHas()
    {
        // a translation that draws at 1x must draw at 2x and 3x too: a letter missing from a bake would show as its
        // default character only at the bigger scales
        var report = new System.Text.StringBuilder();
        bool missing = false;
        foreach (Font font in AllFonts)
        {
            var have = new System.Collections.Generic.HashSet<char>(font.XnaFont.Characters);
            var inked = font.XnaFont.GetGlyphs();
            foreach (float scale in new[] { 1.5f, 2f, 3f })
            {
                var bake = font.Scaled(scale).XnaFont.GetGlyphs();
                string lost = new(have.Where(c => !bake.ContainsKey(c)).OrderBy(c => c).ToArray());
                // a letter of the translations that the 1x font draws, the bake must draw too, not as blank space
                string blank = new(Letters.Where(c => inked.TryGetValue(c, out var g) && g.BoundsInTexture.Width > 1
                    && bake.TryGetValue(c, out var b) && b.BoundsInTexture.Width <= 1 && b.BoundsInTexture.Height <= 1).ToArray());
                if (lost.Length > 0 || blank.Length > 0)
                {
                    missing = true;
                    report.AppendLine($"{font.Name} {scale}x is missing {lost.Length} of the 1x font's characters: {Ranges(lost)}"
                                    + $", draws nothing for [{blank}]");
                }
            }
        }
        System.Console.WriteLine(report);
        Assert.IsFalse(missing, report.ToString());
    }

    // letters of the game's translations beyond ASCII: Spanish, German, Portuguese, Polish, Russian, Ukrainian
    const string Letters = "ñáéíóúü¿¡äöüßÄÖÜãõçâêôÃÕÇąćęłńóśźżĄĆĘŁŃŚŹŻжщыэюяЖЩЫЭЮЯєіїґЄІЇҐ–—‘’“”„";

    // "U+0100-U+017F U+2013" for a sorted run of characters
    static string Ranges(string sorted)
    {
        var parts = new System.Collections.Generic.List<string>();
        for (int i = 0; i < sorted.Length;)
        {
            int j = i;
            while (j + 1 < sorted.Length && sorted[j + 1] == sorted[j] + 1) ++j;
            parts.Add(i == j ? $"U+{(int)sorted[i]:X4}" : $"U+{(int)sorted[i]:X4}-U+{(int)sorted[j]:X4}");
            i = j + 1;
        }
        return string.Join(" ", parts);
    }

    // every font the game loads
    internal static Font[] AllFonts => typeof(Fonts).GetProperties(BindingFlags.Public | BindingFlags.Static)
        .Select(p => p.GetValue(null)).OfType<Font>().Distinct().ToArray();

    [TestMethod]
    public void AMonospacedFontLeavesTheFontItSharesAnAtlasWithAlone()
    {
        Language before = GlobalStats.Language;
        try
        {
            Fonts.LoadFonts(ResourceManager.RootContent, Language.English);
            float width = Fonts.Arial10.MeasureString(Text).X;
            Fonts.LoadFonts(ResourceManager.RootContent, Language.Russian);
            AssertEqual(1f, Fonts.Visitor10.XnaFont.Spacing, "Visitor10 is drawn from Arial10, spaced out");
            AssertEqual(0f, Fonts.Arial10.XnaFont.Spacing);
            AssertEqual(width, Fonts.Arial10.MeasureString(Text).X);
        }
        finally
        {
            Fonts.LoadFonts(ResourceManager.RootContent, before);
        }
    }

    [TestMethod]
    public void ABiggerAtlasIsLoadedTheFirstTimeItsScaleIsUsed()
    {
        using var content = new Ship_Game.Data.GameContentManager(GameBase.Base.Content.ServiceProvider, "FontScaleTests");
        var font = new Font(content, "Arial12Bold", "Arial12Bold");
        StringAssert.Contains(content.ToString(), "Assets:1 ", "only the 1x atlas");
        font.Scaled(1);
        StringAssert.Contains(content.ToString(), "Assets:1 ");
        font.Scaled(2);
        font.Scaled(2);
        StringAssert.Contains(content.ToString(), "Assets:2 ");
        font.AtlasFor(1.5f, out _, out _);
        StringAssert.Contains(content.ToString(), "Assets:3 ");
    }

    [TestMethod]
    public void ScalesAreRelativeToTheBaseFontAndCached()
    {
        Font font = Fonts.Arial12Bold;
        Assert.AreSame(font.Scaled(2), font.Scaled(2), "variants are made once");
        Assert.AreSame(font.Scaled(2), font.Scaled(3).Scaled(2), "a scaled font scales from its base, not from itself");
        Assert.AreSame(font, font.Scaled(2).Scaled(1));
    }
}
