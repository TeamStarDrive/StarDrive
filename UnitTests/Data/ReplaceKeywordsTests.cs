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

    static string[] EncounterFiles() => Directory.GetFiles("Content/Encounter Dialogs", "*.xml", SearchOption.AllDirectories);

    static Dictionary<string, LangToken> GameTextTokens()
        => YamlParser.DeserializeArray<LangToken>(new FileInfo("Content/GameText.yaml")).ToDictionary(t => t.NameId);

    static LangToken Translation(string file, XElement element, Dictionary<string, LangToken> tokens)
    {
        if ((string)element.Element("LocalizedText") is not { Length: > 0 } id)
            return null;
        Assert.IsTrue(tokens.TryGetValue(id, out LangToken t), $"{file}: GameText.yaml has no {id}, so the encounter shows the id");
        return t;
    }

    static IEnumerable<string> MessageTexts(string file, XElement message, Dictionary<string, LangToken> tokens)
    {
        if ((string)message.Element("Text") is string text)
            yield return text;
        if (Translation(file, message, tokens) is { } t)
            foreach (string s in new[] { t.ENG, t.RUS, t.SPA, t.UKR, t.GER, t.PTB, t.POL })
                if (!string.IsNullOrEmpty(s))
                    yield return s;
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
        Dictionary<string, LangToken> tokens = GameTextTokens();
        AssertNoKeywordLeft(EncounterFiles()
            .SelectMany(file => XDocument.Load(file).Descendants("Message")
                .SelectMany(m => MessageTexts(file, m, tokens)).Select(text => (file, text))),
            new[] { "SING", "PLURAL", "TARSYS", "TAREMP", "ADJ1", "ADJ2", "MONEY" });
    }

    [TestMethod]
    public void EveryEncounterReplyNamesATextGameTextHas()
    {
        Dictionary<string, LangToken> tokens = GameTextTokens();
        foreach (string file in EncounterFiles())
            foreach (XElement response in XDocument.Load(file).Descendants("Response"))
                Translation(file, response, tokens);
    }
}
