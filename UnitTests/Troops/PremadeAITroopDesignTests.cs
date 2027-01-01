using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A GroundUnitsDesigns folder, in Content and in a mod's Content, holds premade designs for the AI (3188). Each loads
/// as a design of its own, its name reserved as a premade design's is, and can be built only once every weapon and piece
/// in it is unlocked, unlike a body's premade design. For each body an AI empire builds the strongest of them it can
/// build, unless its automatic design rates the settings' AutomaticTroopDesignGain above it, 50% in vanilla (3776), and
/// trains and refits its squads in that choice, each in its choice of when the squad is done. The player keeps the
/// automatic design for a body with no default, and sees the premade AI designs in the build list, the Armory and the
/// shipyard's troop choices once they can be built, and can mark them obsolete (3189). Vanilla's races have theirs in
/// the game's content (3763-3765, 3774, 3913), every soldier and airborne team at half its body's speed or more (3891, 4057).
/// </summary>
[TestClass]
public class PremadeAITroopDesignTests : StarDriveTest
{
    const string Meh = "TEST_AIDMeh";
    const string Odd = "TEST_AIDOdd";
    const string Weak = "TEST_AIDWeak";
    const string Better = "TEST_AIDBetter";
    const string Strong = "TEST_AIDStrong";
    const string Super = "TEST_AIDSuper";
    const string Rockets = "TEST_AIDRockets";
    const string Lancers = "TEST_AIDLancers";
    const string Broken = "TEST_AIDBroken";
    const string Feeble = "TEST_AIDFeeble";
    const string Feebles = "TEST_AIDFeebles";
    const string Marine = "Space Marine";
    const string MarineBasic = "Space Marine Basic";
    readonly string Folder;
    readonly Planet Home;

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public PremadeAITroopDesignTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
        CreateUniverseAndPlayerEmpire();
        AddWeapon(Meh, 7f);
        AddWeapon(Odd, 8.5f);
        AddWeapon(Weak, 10f);
        AddWeapon(Better, 11f);
        AddWeapon(Strong, 20f);
        AddWeapon(Super, 80f);
        Home = AddHomeWorldToEmpire(new Vector2(-400_000), Enemy);
        Enemy.UnlockEmpireTroop(Marine);
        Enemy.SetHeavyTeamsForTesting(0);
        Player.SetHeavyTeamsForTesting(0);
        Folder = Path.Combine(Path.GetTempPath(), "SD_GroundUnitsDesigns_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        Write(Rockets, $"Weapons={Odd}\nObsolete=true\nDefault=true\n");
        Write(Lancers, $"Weapons={Strong}\n");
        Write(Broken, "Weapons=No Such Gun\n");
        Write(MarineBasic, $"Weapons={Weak}\n");
        ResourceManager.LoadAITroopDesigns(new DirectoryInfo(Folder).GetFiles("*.troop"));
        Assert.IsNull(FieldSetup.ArmorWornBy(Enemy.AutomaticTroopDesign(Marine), 0), "setup: the AI has no armor, which would change every rating here");
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        foreach (string name in new[] { Rockets, Lancers, Broken, Feebles, "TEST_AIDMine", "TEST_AIDResearch", "TEST_AIDTwin", "test_AIDTwin" })
            ResourceManager.RemoveTroopDesignForTesting(name);
        foreach (string uid in new[] { Meh, Odd, Weak, Better, Strong, Super, Feeble })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
    }

    static void AddWeapon(string uid, float damage)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 50f, FireDelay = 1f, GroundCost = 2f,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Units,
        });
    }

    void Write(string name, string lines)
        => File.WriteAllText(Path.Combine(Folder, name + ".troop"), $"Version=4\nName={name}\nTroop={Marine}\n{lines}");

    static TroopDesign Design(string name) => ResourceManager.GetTroopDesign(name, out TroopDesign design) ? design : null;

    void Unlock(Empire empire, params string[] weapons)
    {
        foreach (string uid in weapons)
            empire.UnlockEmpireGroundWeapon(uid);
    }

    [TestMethod]
    public void AFactionTrainsTheBodysPremadeDesign()
    {
        CreateAMinorFaction("Corsairs");
        Assert.IsTrue(Faction.IsFaction, "setup: a faction");
        Faction.UnlockEmpireTroop(Marine);
        Unlock(Faction, Strong);
        TroopDesign premade = ResourceManager.PremadeTroopDesign(Marine);
        Assert.AreNotSame(premade, Faction.AutomaticTroopDesign(Marine), "setup: its unlocks make a design of their own");
        Assert.AreSame(premade, Faction.TroopDesignFor(Marine), "the body's premade design, not one from its unlocks");
        Assert.AreSame(premade, Faction.QueuedTroopDesign(Marine, null), "also for a squad in its queue");
    }

    [TestMethod]
    public void TheAIPlansATroopAtThePriceOfTheDesignItBuilds()
    {
        Unlock(Enemy, Super);
        Troop body = ResourceManager.GetTroopTemplate(Marine);
        Assert.AreNotEqual(body.ActualCost(Enemy), Enemy.TroopDesignActualCost(Enemy.TroopDesignFor(Marine)),
                           "setup: the design it builds costs other than the body alone");
        Home.Construction.Enqueue(body, QueueItemType.Troop);
        AssertEqual(0.001f, Home.ConstructionQueue.Last().Cost, Enemy.TroopBuildCost(body), "the price it plans with is the price it pays");
    }

    [TestMethod]
    public void APremadeAIDesignLoadsAsItsOwnKindWithItsNameReservedAndNeedsItsWeaponsUnlocked()
    {
        TroopDesign rockets = Design(Rockets);
        Assert.IsTrue(rockets is { IsAIDesign: true, IsPremade: false, IsPlayerDesign: false }, "a premade design for the AI (3188)");
        Assert.IsFalse(rockets.Obsolete || rockets.IsDefault, "the player's flags mean nothing in it");
        Assert.AreEqual("Basic Rifle", Design(MarineBasic).WeaponOf(0), "a body's premade design keeps its name");
        Assert.IsNull(Design(Broken), "a design naming a weapon that does not exist is left out");
        Assert.IsFalse(ResourceManager.IsUsableTroopDesignName(Rockets), "the player cannot save a design by its name");
        string twins = Path.Combine(Folder, "twins");
        Directory.CreateDirectory(twins);
        File.WriteAllText(Path.Combine(twins, "TEST_AIDTwinA.troop"), $"Version=4\nName=TEST_AIDTwin\nTroop={Marine}\nWeapons={Odd}\n");
        File.WriteAllText(Path.Combine(twins, "TEST_AIDTwinB.troop"), $"Version=4\nName=test_AIDTwin\nTroop={Marine}\nWeapons={Weak}\n");
        ResourceManager.LoadAITroopDesigns(new DirectoryInfo(twins).GetFiles("*.troop").OrderBy(f => f.Name, StringComparer.Ordinal).ToArray());
        AssertEqual(Weak, Design("test_AIDTwin").WeaponOf(0), "a later file's design of the same name, in any case, replaces an earlier one's");
        Assert.IsNull(Design("TEST_AIDTwin"), "which is gone");

        Assert.IsFalse(Enemy.CanBuildTroopDesign(rockets), "it cannot be built before its weapon is unlocked");
        Unlock(Enemy, Odd);
        Assert.IsTrue(Enemy.CanBuildTroopDesign(rockets), "and can after");

        var editor = new TroopDesignEditor(Player);
        Assert.IsTrue(editor.Edit(rockets), "setup: the player opens it in the Armory");
        Assert.IsTrue(!editor.Design.IsAIDesign && editor.Design.Name != Rockets, "a copy of their own, under a new name");

        ResourceManager.PlayerTroopDesignsFolderForTesting = Path.Combine(Folder, "saved");
        Directory.CreateDirectory(ResourceManager.PlayerTroopDesignsFolderForTesting);
        File.WriteAllText(Path.Combine(ResourceManager.PlayerTroopDesignsFolderForTesting, "mine.troop"),
                          $"Version=4\nName={Rockets}\nTroop={Marine}\nWeapons={Weak}\n");
        ResourceManager.LoadPlayerTroopDesigns();
        Assert.IsTrue(Design(Rockets) is { IsAIDesign: true } && Design(Rockets).WeaponOf(0) == Odd,
                      "a player's file of that name is left out");
        TroopDesign copy = rockets.Clone();
        copy.Name = "TEST_AIDMine";
        Assert.IsTrue(ResourceManager.SaveTroopDesign(copy), "setup: a copy saved");
        Assert.IsTrue(Design("TEST_AIDMine") is { IsPlayerDesign: true, IsAIDesign: false }, "is the player's");
    }

    [TestMethod]
    public void EachRaceDesignInTheGamesContentLoadsForTheAI()
    {
        FileInfo[] files = ResourceManager.GatherFilesUnified(ResourceManager.AITroopDesignsFolder, "troop", alwaysUnify: true);
        Assert.IsTrue(files.Length > 0, "setup: the races' designs");
        foreach (FileInfo file in files)
        {
            TroopDesign read = TroopDesign.Parse(file);
            Assert.AreEqual(Path.GetFileNameWithoutExtension(file.Name), read.Name, "a design's file is named after it");
            Assert.IsTrue(Design(read.Name) is { IsAIDesign: true }, $"{read.Name} loads as a premade AI design");
        }
    }

    [TestMethod]
    public void EachRaceSoldierAndAirborneDesignInTheGamesContentKeepsEveryTeamAtHalfItsBodysSpeed()
    {
        FileInfo[] files = ResourceManager.GatherFilesUnified(ResourceManager.AITroopDesignsFolder, "troop", alwaysUnify: true);
        int soldiers = 0, airborne = 0;
        foreach (FileInfo file in files)
        {
            TroopDesign design = TroopDesign.Parse(file);
            Troop body = ResourceManager.GetTroopTemplate(design.Troop);
            if (!Empire.KeepsLeastSpeed(body))
                continue;
            if (body.IsAirborne)
                ++airborne;
            else
                ++soldiers;
            Assert.IsFalse(ResourceManager.TroopDesignSlowerThan(design, body.UnitSpeed * Empire.LeastSpeedShare),
                           $"{design.Name} keeps every team at half its body's speed or more, as the automatic design does (3886, 3891, 4057)");
        }
        Assert.IsTrue(soldiers > 0, "setup: the races' soldier designs");
        Assert.IsTrue(airborne > 0, "setup: the races' airborne designs");
    }

    [TestMethod]
    public void WithAutomaticDesignsOffEveryEmpireBuildsItsStrongestRaceDesignThePlayerToo()
    {
        Empire.AutomaticTroopDesignsOn = false;
        Unlock(Enemy, Strong, Super);
        Unlock(Player, Odd, Strong, Super);
        Assert.AreSame(Design(Lancers), Enemy.TroopDesignFor(Marine), "the AI's strongest race design, though an automatic design would carry the far stronger weapon (3920)");
        Assert.AreSame(Design(Lancers), Player.TroopDesignFor(Marine), "the player's too, while it has no default design");
        Assert.AreSame(Design(Lancers), Player.QueuedTroopDesign(Marine, null), "also for a squad queued by its body alone");
        Assert.IsFalse(Player.BuildListTroopDesigns(Marine, withObsolete: true).Any(d => d.IsAutomatic), "and the build list has no best loadout");
        Player.SetObsolete(Design(Lancers), true);
        TroopDesign next = Player.TroopDesignFor(Marine);
        Assert.IsTrue(next != Design(Lancers) && next.IsAIDesign && !Player.IsObsolete(next),
                      "a race design the player marked obsolete is passed over for the next");
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.IsAIDesign && d.Troop == Marine).ToArray())
            Player.SetObsolete(design, true);
        Assert.AreSame(Design(MarineBasic), Player.TroopDesignFor(Marine), "with none left, the body's premade design");
        Assert.AreSame(Design(MarineBasic), Player.BuildListTroopDesigns(Marine, withObsolete: false)[0], "which heads the build list");
        Assert.IsFalse(Player.CanMarkObsolete(Design(MarineBasic)), "and, being the fallback, cannot be marked obsolete");
    }

    [TestMethod]
    public void TheAIBuildsTheStrongestPremadeDesignItCanUntilItsAutomaticDesignRatesTheSettingsGainAbove()
    {
        float gain = GlobalStats.Defaults.AutomaticTroopDesignGain;
        try
        {
            GlobalStats.Defaults.AutomaticTroopDesignGain = 50f;
            Enemy.GroundWeaponBonusesChanged();
            Unlock(Enemy, Odd, Weak);
            Assert.AreSame(Design(Rockets), Enemy.TroopDesignFor(Marine), "a premade design while the automatic one is only a little stronger (3188)");
            Unlock(Enemy, Better);
            Assert.AreSame(Design(Rockets), Enemy.TroopDesignFor(Marine), "still under the gain the settings ask, 50% in vanilla (3776)");
            Unlock(Enemy, Strong);
            Assert.AreSame(Design(Lancers), Enemy.TroopDesignFor(Marine), "the strongest premade design it can build");
            Unlock(Enemy, Super);
            TroopDesign automatic = Enemy.TroopDesignFor(Marine);
            Assert.IsTrue(automatic.IsAutomatic && automatic.WeaponOf(0) == Super, "its automatic design once that rates the gain above it");
            GlobalStats.Defaults.AutomaticTroopDesignGain = 1000f;
            Enemy.GroundWeaponBonusesChanged();
            Assert.AreSame(Design(Lancers), Enemy.TroopDesignFor(Marine), "a mod asking a greater gain keeps the premade design");
        }
        finally
        {
            GlobalStats.Defaults.AutomaticTroopDesignGain = gain;
        }
    }

    [TestMethod]
    public void TheAIWeighsTheBodysBasicDesignWithItsOwnDesigns()
    {
        Empire.AutomaticTroopDesignsOn = false;
        AddWeapon(Feeble, 0.5f);
        string folder = Path.Combine(Folder, "feeble");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, Feebles + ".troop"), $"Version=4\nName={Feebles}\nTroop={Marine}\nWeapons={Feeble}\n");
        ResourceManager.LoadAITroopDesigns(new DirectoryInfo(folder).GetFiles("*.troop"));
        Unlock(Enemy, Feeble);
        TroopDesign[] buildable = ResourceManager.TroopDesigns.Where(d => d.IsAIDesign && d.Troop == Marine && Enemy.CanBuildTroopDesign(d)).ToArray();
        CollectionAssert.AreEqual(new[] { Design(Feebles) }, buildable, "setup: its one design for the body it can build is a feeble one");
        Assert.AreSame(Design(MarineBasic), Enemy.TroopDesignFor(Marine),
                       "it builds the body's basic design, stronger, which is no longer among its own designs (4105)");
    }

    [TestMethod]
    public void AnAISquadIsBuiltInTheAIsChoiceOfWhenItIsDone()
    {
        Unlock(Enemy, Odd, Weak);
        Assert.IsTrue(ResourceManager.GetTroopTemplate(Marine, out Troop body), "setup: the body");
        Home.Construction.Enqueue(body, QueueItemType.Troop);
        QueueItem item = Home.ConstructionQueue.Last();
        Assert.AreSame(Design(Rockets), Enemy.QueuedTroopDesign(Marine, item.TroopDesignName), "a squad done now comes in the premade design");
        Unlock(Enemy, Strong, Super);
        Assert.IsTrue(Enemy.QueuedTroopDesign(Marine, item.TroopDesignName).IsAutomatic, "one done after the AI moved on, in its choice of then");
        Assert.IsTrue(Enemy.QueuedTroopDesign(Marine, Rockets).IsAutomatic, "so is a refit queued to the premade design, never paid twice");
    }

    [TestMethod]
    public void AnAISquadRefitsToThePremadeDesign()
    {
        Unlock(Enemy, Odd, Weak);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Design(MarineBasic), Enemy, out Troop squad), "setup: a squad with Basic Rifles");
        Home.AddTroop(squad);
        Enemy.StartMarkedRefits();
        QueueItem refit = Home.ConstructionQueue.Single(q => q.RefitTroop == squad);
        AssertEqual(Rockets, refit.TroopDesignName, "it leaves for a refit to the premade design, priced by it");

        UState.Debug = true;
        for (int i = 0; i < 10 && Home.ConstructionQueue.Count > 0; ++i)
            Home.Construction.RushProduction(0, 100_000, rushButton: true);
        UState.Debug = false;
        Troop back = Home.Troops.GetTroopsOf(Enemy).Single();
        Assert.IsTrue(back.Wears(Design(Rockets)) && back.Units.All(u => u.Weapon == Odd), "it comes back in the premade design");
    }

    [TestMethod]
    public void AnAISquadRefitsOnlyWhenThePremadeDesignWouldMakeItAQuarterStronger()
    {
        Unlock(Enemy, Meh, Odd, Weak);
        TroopDesign mehs = TroopDesign.Parse("x", $"Version=4\nName=TEST_AIDMehs\nTroop={Marine}\nWeapons={Meh}\n");
        Assert.IsTrue(ResourceManager.TryCreateTroop(mehs, Enemy, out Troop squad), "setup: a squad with weaker rifles");
        Home.AddTroop(squad);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(squad.RefitTo == null && !Home.ConstructionQueue.Any(q => q.RefitTroop == squad),
                      "the premade design would make it less than a quarter stronger, too little, though the automatic one would make it more");
    }

    [TestMethod]
    public void ThePlayerSeesAPremadeAIDesignOnceItCanBeBuiltAndCanMarkItObsolete()
    {
        TroopDesign rockets = Design(Rockets);
        Unlock(Player, Weak);
        Assert.IsTrue(Player.TroopDesignFor(Marine).IsAutomatic, "the player's squads keep the automatic design");
        Assert.IsFalse(Player.BuildListTroopDesigns(Marine, withObsolete: true).Contains(rockets), "not listed before it can be built");
        Assert.IsFalse(ArmoryLoadScreen.Shows(rockets, Player), "nor in the Armory");
        Assert.IsFalse(TroopChoiceScrollList.Offers(rockets, Player, vehicles: false), "nor offered for a ship's troops");
        Assert.IsFalse(ArmorySaveScreen.ListsAsSimilar(rockets, Marine, Player, "test_aid"), "nor among the save dialog's similar names");
        Assert.IsTrue(ArmoryLoadScreen.Shows(Design(MarineBasic), Player), "the Armory lists a body's premade design as before");
        TroopDesign research = TroopDesign.Parse("x", $"Version=4\nName=TEST_AIDResearch\nTroop={Marine}\nWeapons={Super}\n");
        research.IsPlayerDesign = true;
        Assert.IsTrue(ArmoryLoadScreen.Shows(research, Player), "and the player's own designs that need research");

        Unlock(Player, Odd);
        Assert.IsTrue(Player.BuildListTroopDesigns(Marine, withObsolete: false).Contains(rockets), "the build list has it once it can (3189)");
        Assert.IsTrue(ArmoryLoadScreen.Shows(rockets, Player), "and the Armory");
        Assert.IsTrue(TroopChoiceScrollList.Offers(rockets, Player, vehicles: false), "and the shipyard");
        Assert.IsTrue(ArmorySaveScreen.ListsAsSimilar(rockets, Marine, Player, "test_aid"), "and the save dialog");
        Assert.IsTrue(Player.TroopDesignFor(Marine).IsAutomatic, "still not the player's own pick");
        Assert.IsTrue(Player.QueuedTroopDesign(Marine, null).IsAutomatic, "nor what a squad queued by its body alone gets");
        Assert.AreSame(rockets, Player.QueuedTroopDesign(Marine, Rockets), "one the player queues by name is built in it");

        Assert.IsTrue(Player.CanMarkObsolete(rockets), "the player can mark it obsolete");
        Player.SetObsolete(rockets, true);
        Assert.IsTrue(Player.IsObsolete(rockets));
        Assert.IsFalse(Player.BuildListTroopDesigns(Marine, withObsolete: false).Contains(rockets), "it leaves the build list");
        Assert.IsTrue(Player.BuildListTroopDesigns(Marine, withObsolete: true).Contains(rockets), "unless obsolete designs are shown");
        Assert.IsFalse(TroopChoiceScrollList.Offers(rockets, Player, vehicles: false), "and the shipyard's choices");
    }
}
