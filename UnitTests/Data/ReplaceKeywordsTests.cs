using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Data.Yaml;

namespace UnitTests.Data;

[TestClass]
public class ReplaceKeywordsTests
{
    static readonly Regex Word = new(@"[\p{L}\p{N}_]+");

    static string Value(string keyword) => keyword switch
    {
        "SING" => "Human",
        "TARSYS" => "Sol",
        "EMPTY" => "",
        _ => null,
    };

    // a keyword the replacement left, or one written into a word with lowercase letters, shows as written
    static bool KeywordLeft(string text, string[] keywords)
        => Word.Matches(Localizer.ReplaceKeywords(text, k => keywords.Contains(k) ? "" : null))
               .Any(w => keywords.Contains(w.Value) || (w.Value.Any(char.IsLower) && keywords.Any(w.Value.Contains)));

    static void AssertNoKeywordLeft(IEnumerable<(string File, string Text)> texts, string[] keywords)
    {
        string[] left = texts.Where(t => KeywordLeft(t.Text, keywords)).Select(t => $"{t.File}: {t.Text}").ToArray();
        Assert.AreEqual(0, left.Length, "these keywords would show as written:\n" + string.Join("\n", left));
    }

    static IEnumerable<string> MessageTexts(XElement message, Dictionary<string, LangToken> tokens)
    {
        if ((string)message.Element("Text") is string text)
            yield return text;
        if ((string)message.Element("LocalizedText") is { Length: > 0 } id)
        {
            Assert.IsTrue(tokens.TryGetValue(id, out LangToken t), $"GameText.yaml has no {id}, so the encounter shows the id");
            foreach (string s in new[] { t.ENG, t.RUS, t.SPA, t.UKR, t.GER, t.PTB, t.POL })
                if (!string.IsNullOrEmpty(s))
                    yield return s;
        }
    }

    [TestMethod]
    public void KeywordsTakeTheirValueWhateverTouchesThem()
    {
        Assert.AreEqual("Hello Human, the Sol-System (Human) \"Sol\": Human's\nHuman!",
            Localizer.ReplaceKeywords("Hello SING, the TARSYS-System (SING) \"TARSYS\": SING's\nSING!", Value));
    }

    [TestMethod]
    public void WordsThatOnlyBeginWithAKeywordStay()
    {
        const string text = "SINGLE SING2 SING_X Singer sing PLURAL";
        Assert.AreEqual(text, Localizer.ReplaceKeywords(text, Value));
    }

    [TestMethod]
    public void SpacingAndEmptyValuesStayAsWritten()
    {
        Assert.AreEqual("  Human  and .", Localizer.ReplaceKeywords("  SING  and EMPTY.", Value));
    }

    [TestMethod]
    public void EveryKeywordInTheDiplomacyDialogsIsReplaced()
    {
        AssertNoKeywordLeft(Directory.GetFiles("Content/DiplomacyDialogs", "*.xml", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Descendants()
                .Where(e => !e.HasElements && e.Name != "DialogType" && e.Name != "Name")
                .Select(e => (file, e.Value))),
            new[] { "SING", "PLURAL", "TARSYS", "TAREMP", "TECH_DEMAND" });
    }

    [TestMethod]
    public void EveryKeywordInTheEncountersIsReplaced()
    {
        Dictionary<string, LangToken> tokens = YamlParser.DeserializeArray<LangToken>(new FileInfo("Content/GameText.yaml"))
            .ToDictionary(t => t.NameId);
        AssertNoKeywordLeft(Directory.GetFiles("Content/Encounter Dialogs", "*.xml", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Descendants("Message")
                .SelectMany(m => MessageTexts(m, tokens)).Select(text => (file, text))),
            new[] { "SING", "PLURAL", "TARSYS", "TAREMP", "ADJ1", "ADJ2", "MONEY" });
    }
}
