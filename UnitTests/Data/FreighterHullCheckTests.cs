using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;

namespace UnitTests.Data;

/// <summary>
/// The load check that each race can build a freighter counts a freighter's hull only when a tech unlocks it for that race,
/// as the game unlocks hulls: for any race, for all races, or for that race alone.
/// </summary>
[TestClass]
public class FreighterHullCheckTests
{
    static readonly HashSet<string> FreighterHulls = new() { "Misc/HaulerSmall" };

    static Technology Unlocks(string hull, string shipType)
        => new() { UID = "Test", HullsUnlocked = new() { new Technology.UnlockedHull { Name = hull, ShipType = shipType } } };

    [TestMethod]
    public void AFreighterHullUnlockedOnlyForOtherRacesDoesNotCount()
    {
        Technology[] techs = { Unlocks("Misc/HaulerSmall", "Terran"), Unlocks("Misc/HaulerSmall", "Klingon") };
        Assert.IsFalse(ResourceManager.CanUnlockAnyHull("Species8472", techs, FreighterHulls));
    }

    [TestMethod]
    public void AFreighterHullUnlockedForTheRaceForAllRacesOrForAnyRaceCounts()
    {
        Assert.IsTrue(ResourceManager.CanUnlockAnyHull("Species8472", new[] { Unlocks("Misc/HaulerSmall", "Species8472") }, FreighterHulls), "for that race");
        Assert.IsTrue(ResourceManager.CanUnlockAnyHull("Species8472", new[] { Unlocks("Misc/HaulerSmall", "ALL") }, FreighterHulls), "for all races");
        Assert.IsTrue(ResourceManager.CanUnlockAnyHull("Species8472", new[] { Unlocks("Misc/HaulerSmall", null) }, FreighterHulls), "with no race named");
    }

    [TestMethod]
    public void AHullNoFreighterUsesDoesNotCount()
    {
        Technology[] techs = { Unlocks("Species8472/S8472_Frigate", "Species8472") };
        Assert.IsFalse(ResourceManager.CanUnlockAnyHull("Species8472", techs, FreighterHulls));
    }
}
