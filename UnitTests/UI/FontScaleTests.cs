using System.IO;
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
        string[] texts = { "New Game", "Research 1,234", "Mm Ww Ii ll 0.5%", "THE QUICK BROWN FOX", "a" };
        foreach (Font font in AllFonts)
            foreach (float scale in Ship_Game.UI.UIScale.Scales.Where(s => s > 1f))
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
        var report = new System.Text.StringBuilder();
        bool missing = false;
        foreach (Font font in AllFonts)
        {
            var have = new System.Collections.Generic.HashSet<char>(font.XnaFont.Characters);
            // Liberation Mono, which draws Consolas18's UI Scale bakes, has no ȷ or ‖
            if (font.Name == "consolas18")
                have.ExceptWith("ȷ‖");
            var inked = font.XnaFont.GetGlyphs();
            foreach (float scale in Ship_Game.UI.UIScale.Scales.Where(s => s > 1f))
            {
                var bake = font.Scaled(scale).XnaFont.GetGlyphs();
                string lost = new(have.Where(c => !bake.ContainsKey(c)).OrderBy(c => c).ToArray());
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

    const string Letters = "ñáéíóúü¿¡äöüßÄÖÜãõçâêôÃÕÇąćęłńóśźżĄĆĘŁŃŚŹŻжщыэюяЖЩЫЭЮЯєіїґЄІЇҐ–—‘’“”„";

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

    internal static Font[] AllFonts => typeof(Fonts).GetProperties(BindingFlags.Public | BindingFlags.Static)
        .Select(p => p.GetValue(null)).OfType<Font>().Distinct().ToArray();

    [TestMethod]
    public void RussianAndUkrainianArial10AndArial11BoldAreSpacedOut()
    {
        Language before = GlobalStats.Language;
        try
        {
            foreach (Language slavic in new[] { Language.Russian, Language.Ukrainian })
            {
                Fonts.LoadFonts(ResourceManager.RootContent, slavic);
                AssertEqual(1f, Fonts.Visitor10.XnaFont.Spacing, "Visitor10 is drawn from Arial10, spaced out");
                AssertEqual(1f, Fonts.Arial10.XnaFont.Spacing, $"{slavic}: Arial10 too");
                AssertEqual(1f, Fonts.Arial11Bold.XnaFont.Spacing, $"{slavic}: and Arial11Bold, drawn from Arial10");
                AssertEqual(2f, Fonts.Arial10.Scaled(2f).XnaFont.Spacing, "at 2x the spacing is 2x");
                Assert.AreNotSame(Fonts.Arial10.XnaFont, Fonts.Visitor10.XnaFont, "each has its own copy of the atlas");
            }
            Fonts.LoadFonts(ResourceManager.RootContent, Language.Spanish);
            AssertEqual(0f, Fonts.Arial10.XnaFont.Spacing, "other languages are not spaced out");
            AssertEqual(0f, Fonts.Arial11Bold.XnaFont.Spacing);
            Fonts.LoadFonts(ResourceManager.RootContent, Language.English);
            AssertEqual(0f, Fonts.Arial10.XnaFont.Spacing, "nor after switching back from Russian");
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
    public void AFontLooksForItsBiggerBakesWhenItFirstNeedsThem()
    {
        string root = Directory.CreateTempSubdirectory("StarDriveFonts").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Fonts"));
            string InFonts(string name) => Path.Combine(root, "Fonts", name);
            File.Copy(Path.Combine(ResourceManager.RootContent.RootDirectory, "Fonts", "Arial12Bold.xnb"), InFonts("Arial12Bold.xnb"));
            using var content = new Ship_Game.Data.GameContentManager(GameBase.Base.Content.ServiceProvider, "FontScaleTests", root);
            var font = new Font(content, "Arial12Bold", "Arial12Bold");
            File.Copy(Path.Combine(ResourceManager.RootContent.RootDirectory, "Fonts", "Arial12Bold_2x.xnb"), InFonts("Arial12Bold_2x.xnb"));
            Assert.AreNotSame(font.XnaFont, font.Scaled(2).XnaFont, "a bake that was not there when the font loaded is used");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void AFontWhoseOwnAtlasIsUnloadedCanStillBeAskedForABiggerScale()
    {
        string root = Directory.CreateTempSubdirectory("StarDriveFonts").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Fonts"));
            File.Copy(Path.Combine(ResourceManager.RootContent.RootDirectory, "Fonts", "Arial12Bold.xnb"), Path.Combine(root, "Fonts", "Arial12Bold.xnb"));
            using var content = new Ship_Game.Data.GameContentManager(GameBase.Base.Content.ServiceProvider, "FontScaleTests", root);
            var font = new Font(content, "Arial12Bold", "Arial12Bold");
            content.Unload();
            Assert.IsNotNull(font.Scaled(2), "a font with no bake, whose 1x atlas is unloaded");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void WithUIScaleOnTheChosenScalesFontsLoadWithTheFontsAndOtherScalesAreUnloaded()
    {
        var before = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        FieldInfo scaled = typeof(Font).GetField("ScaledFonts", BindingFlags.Instance | BindingFlags.NonPublic);
        try
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = (true, 2f);
            Game.SetVirtualScreen(3840, 2160);
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            Font[] steps = (Font[])scaled.GetValue(Fonts.Arial12Bold);
            Assert.IsNotNull(steps[8], "the 2x font is loaded before anything is drawn");
            Microsoft.Xna.Framework.Graphics.Texture2D twoTimes = steps[8].XnaFont.Texture;
            Assert.AreNotSame(Fonts.Arial12Bold.XnaFont.Texture, twoTimes, "setup: Arial12Bold has a 2x atlas");

            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = (true, 1.5f);
            Fonts.UseScale(1.5f);
            Assert.IsTrue(twoTimes.IsDisposed, "the 2x atlas is unloaded");
            Assert.IsNull(steps[8]);
            Assert.IsNotNull(steps[6], "and the 1.5x font loaded");
            Assert.IsFalse(Fonts.Arial12Bold.Scaled(2f).XnaFont.Texture.IsDisposed, "a 2x font asked for later is loaded again");

            Font held = Fonts.Arial12Bold;
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            Assert.IsFalse(held.Scaled(2f).XnaFont.Texture.IsDisposed, "a screen still holding a font from before a language change draws from a loaded atlas");
        }
        finally
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = before;
            Game.RestoreScreen();
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
        }
    }

    [TestMethod]
    public void AFontHeldThroughTwoLanguageChangesOrAScaleChangeStillDraws()
    {
        var before = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        try
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = (true, 2f);
            Game.SetVirtualScreen(3840, 2160);
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            Font held = Fonts.Arial12Bold;
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            _ = held.Scaled(2f);
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            Assert.IsFalse(held.Scaled(2f).XnaFont.Texture.IsDisposed, "after two language changes");

            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
            _ = held.Scaled(2f);
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = (true, 1.5f);
            Fonts.UseScale(1.5f);
            Assert.IsFalse(held.Scaled(2f).XnaFont.Texture.IsDisposed, "after a language change and a scale change");
        }
        finally
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = before;
            Game.RestoreScreen();
            Fonts.LoadFonts(ResourceManager.RootContent, GlobalStats.Language);
        }
    }

    [TestMethod]
    public void TheLoadingScreensFontLoadsItsScaleBeforeItIsDrawn()
    {
        var before = (GlobalStats.EnableUIScale, GlobalStats.UIScale);
        try
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = (true, 2f);
            Game.SetVirtualScreen(3840, 2160);
            typeof(GameLoadingScreen).GetMethod("LoadStatusFont", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            var font = (Font)typeof(GameLoadingScreen).GetField("StatusFont", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Font[] steps = (Font[])typeof(Font).GetField("ScaledFonts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(font);
            Assert.IsNotNull(steps[8], "the 2x atlas is loaded with the screen");
        }
        finally
        {
            (GlobalStats.EnableUIScale, GlobalStats.UIScale) = before;
            Game.RestoreScreen();
        }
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
