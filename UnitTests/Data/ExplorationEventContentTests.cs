using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTests.Data;

[TestClass]
public class ExplorationEventContentTests
{
    static readonly string[] ShipLists = { "FriendlyShipsToSpawn", "PirateShipsToSpawn", "RemnantShipsToSpawn" };

    static string DesignName(string file)
        => File.ReadLines(file).FirstOrDefault(line => line.StartsWith("Name="))?.Substring("Name=".Length).Trim();

    [TestMethod]
    public void EveryShipAnExplorationEventSpawnsIsADesignOfTheGame()
    {
        string[] designs = Directory.GetFiles("Content/ShipDesigns", "*.design", SearchOption.AllDirectories)
            .Select(DesignName)
            .ToArray();

        string[] missing = Directory.GetFiles("Content/Exploration Events", "*.xml")
            .SelectMany(file => XDocument.Load(file).Descendants()
                .Where(list => ShipLists.Contains(list.Name.LocalName))
                .SelectMany(list => list.Elements("string"))
                .Select(ship => ship.Value.Trim())
                .Where(ship => !designs.Contains(ship))
                .Select(ship => $"{Path.GetFileName(file)}: {ship}"))
            .Distinct()
            .ToArray();

        Assert.AreEqual(0, missing.Length, "these ships are never spawned:\n" + string.Join("\n", missing));
    }
}
