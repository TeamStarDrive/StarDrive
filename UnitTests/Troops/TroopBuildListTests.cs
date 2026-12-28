using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// The colony build list's Troops tab (3058, 3096, 3103 B) groups the designs an empire can build under a header per
/// body, infantry before vehicles, each header naming how many designs it holds. Under it come the body's best loadout,
/// the player's default design (tagged), the premade design and the player's other designs by name; an AI empire lists
/// only its best loadout and the premade design, and a creature only its own. A row shows its design's loadout in short,
/// cut to fit the row, and its price, and builds that design, the best loadout by its body alone. The player marks a
/// premade design or one of his own obsolete (3052 A, 3095): an obsolete design leaves the list unless Show obsolete
/// is checked, a premade one is kept per empire in the save, the player's own in its file, where it also stops being
/// the default. The best loadout cannot be marked. Hovering a row or a queued squad shows that design's squad.
/// </summary>
[TestClass]
public class TroopBuildListTests : StarDriveTest
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Rifle = "TEST_ListRifle";
    const string Launcher = "TEST_ListLauncher";
    const string Cannon = "TEST_ListCannon";
    readonly string Folder;
    readonly Planet Homeworld;

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public TroopBuildListTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
        CreateUniverseAndPlayerEmpire();
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        Universe.pInfoUI ??= new PlanetInfoUIElement(new SDGraphics.Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopBuildList_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, GroundMount.Infantry, GroundTarget.Units);
        AddWeapon(Launcher, GroundMount.Infantry, GroundTarget.Buildings);
        AddWeapon(Cannon, GroundMount.Vehicle, GroundTarget.Any);
        foreach (string uid in new[] { Rifle, Launcher, Cannon })
        {
            Player.UnlockEmpireGroundWeapon(uid);
            Enemy.UnlockEmpireGroundWeapon(uid);
        }
        GlobalStats.TakingInput = false;
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        Game.Tick();
        var screens = Game.Manager.Screens;
        for (int i = screens.Count - 1; i >= 0; --i)
            Game.Manager.RemoveScreen(screens[i]);
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        foreach (string uid in new[] { Rifle, Launcher, Cannon })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static string[] RaceDesigns(Empire empire, string body)
        => ResourceManager.TroopDesigns.Where(d => d.IsAIDesign && d.Troop == body && empire.IsTroopDesignUnlocked(d))
                          .Select(d => d.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    static void AddWeapon(string uid, GroundMount mount, GroundTarget aim)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = 100f, GroundDamageHard = 100f, HitChance = 50f, FireDelay = 1f,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = mount, GroundTarget = aim,
        });
    }

    static TroopDesign Marines(string name, bool isDefault = false, string weapons = Rifle)
    {
        var design = TroopDesign.Parse(name, $"Version=4\nName={name}\nTroop=Space Marine\nWeapons={weapons}\n");
        design.IsDefault = isDefault;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(design), $"setup: {name} is saved");
        ResourceManager.GetTroopDesign(name, out TroopDesign saved);
        return saved;
    }

    static string[] Names(Array<TroopDesign> designs) => designs.Select(d => d.Name).ToArray();

    static TroopDesign Design(string name)
    {
        Assert.IsTrue(ResourceManager.GetTroopDesign(name, out TroopDesign design), $"the design {name}");
        return design;
    }

    [TestMethod]
    public void TheBestLoadoutComesFirstThenTheDefaultThePremadeDesignAndTheRestByName()
    {
        Marines("TEST_Zulu");
        Marines("TEST_Alpha");
        Marines("TEST_Mike", isDefault: true);
        Marines("TEST_Locked", weapons: "Polaron Rifle");
        Enemy.UnlockEmpireTroop("Space Marine");
        TroopDesign best = Player.AutomaticTroopDesign("Space Marine");
        Assert.IsTrue(best.IsAutomatic, "setup: the Space Marine has a best loadout");

        CollectionAssert.AreEqual(new[] { best.Name, "TEST_Mike", "Space Marine" }.Concat(RaceDesigns(Player, "Space Marine"))
                                                                                 .Concat(new[] { "TEST_Alpha", "TEST_Zulu" }).ToArray(),
                                  Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: false)),
                                  "a design the empire cannot build yet is left out");
        CollectionAssert.AreEqual(new[] { Enemy.AutomaticTroopDesign("Space Marine").Name, "Space Marine" }.Concat(RaceDesigns(Enemy, "Space Marine")).ToArray(),
                                  Names(Enemy.BuildListTroopDesigns("Space Marine", withObsolete: false)),
                                  "an AI empire lists no player designs");
        Assert.AreEqual(0, Player.BuildListTroopDesigns("Spider Tank", withObsolete: true).Count, "nor a body the empire cannot build");
    }

    [TestMethod]
    public void ACreatureListsOnlyItsOwnDesignWhichCannotBeMarkedObsoleteNorTheBestLoadout()
    {
        Player.UnlockEmpireTroop("Wyvern");
        TroopDesign wyvern = ResourceManager.PremadeTroopDesign("Wyvern");
        CollectionAssert.AreEqual(new[] { "Wyvern" }, Names(Player.BuildListTroopDesigns("Wyvern", withObsolete: true)));
        Assert.IsFalse(Player.CanMarkObsolete(wyvern), "the creature's only design");
        Player.SetObsolete(wyvern, true);
        Assert.IsFalse(Player.IsObsolete(wyvern));

        TroopDesign best = Player.AutomaticTroopDesign("Space Marine");
        Assert.IsFalse(Player.CanMarkObsolete(best), "the best loadout");
        Player.SetObsolete(best, true);
        Assert.IsFalse(Player.IsObsolete(best));
        Assert.IsTrue(Player.CanMarkObsolete(ResourceManager.PremadeTroopDesign("Space Marine")), "a premade design beside a best loadout");
    }

    [TestMethod]
    public void AnObsoletePremadeDesignLeavesTheListUnlessObsoleteOnesAreShownAndIsKeptPerEmpireInTheSave()
    {
        TroopDesign premade = ResourceManager.PremadeTroopDesign("Space Marine");
        Array<string> before = Player.ObsoletePremadeTroopDesigns;
        Player.SetObsolete(premade, true);
        Assert.IsTrue(Player.IsObsolete(premade));
        Assert.IsTrue(before.Count == 0 && before != Player.ObsoletePremadeTroopDesigns,
                      "the marks are replaced whole, so a save reading them meanwhile never sees a list being changed");
        Assert.IsFalse(Enemy.IsObsolete(premade), "another empire keeps its own list");
        CollectionAssert.DoesNotContain(Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: false)), "Space Marine");
        CollectionAssert.Contains(Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: true)), "Space Marine");

        UState.StarDate = 1001f;
        SavedGame save = Universe.Save("UnitTest.TroopBuildList", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Assert.IsTrue(loaded.UState.Player.IsObsolete(premade), "the mark is saved with the game");

        Player.SetObsolete(premade, false);
        Assert.IsFalse(Player.IsObsolete(premade), "and can be taken back");
        CollectionAssert.Contains(Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: false)), "Space Marine");
    }

    [TestMethod]
    public void MarkingAPlayerDesignObsoleteWritesItsFileAndEndsItsDefault()
    {
        TroopDesign mine = Marines("TEST_Old", isDefault: true);
        Assert.AreSame(mine, Player.TroopDesignFor("Space Marine"), "setup: the default");

        Player.SetObsolete(mine, true);
        TroopDesign marked = Design("TEST_Old");
        Assert.IsTrue(marked.Obsolete && !marked.IsDefault, "obsolete and no longer the default");
        TroopDesign onDisk = TroopDesign.Parse(marked.Source);
        Assert.IsTrue(onDisk.Obsolete && !onDisk.IsDefault, "in its file too");
        Assert.IsTrue(Player.IsObsolete(marked));
        Assert.AreSame(Player.AutomaticTroopDesign("Space Marine"), Player.TroopDesignFor("Space Marine"), "colonies build the best loadout instead");
        CollectionAssert.DoesNotContain(Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: false)), "TEST_Old");
        CollectionAssert.Contains(Names(Player.BuildListTroopDesigns("Space Marine", withObsolete: true)), "TEST_Old");

        Player.SetObsolete(marked, false);
        TroopDesign back = Design("TEST_Old");
        Assert.IsTrue(!back.Obsolete && !TroopDesign.Parse(back.Source).Obsolete, "brought back, in its file as well");
        Assert.IsFalse(back.IsDefault, "but not as the default");
    }

    [TestMethod]
    public void TheArmorySavesADesignWithoutItsMarkAsTheDefaultOrUnderANewName()
    {
        TroopDesign old = Marines("TEST_Old");
        Player.SetObsolete(old, true);
        var editor = new TroopDesignEditor(Player);

        Assert.IsTrue(editor.Edit(Design("TEST_Old")) && editor.Save(), "setup: saved again as it was");
        Assert.IsTrue(Design("TEST_Old").Obsolete, "saved as itself, it stays obsolete");

        Assert.IsTrue(editor.Edit(Design("TEST_Old")));
        editor.SetName("TEST_Copy");
        Assert.IsTrue(editor.Save());
        Assert.IsFalse(Design("TEST_Copy").Obsolete, "a copy under a new name starts listed");
        Assert.IsTrue(Design("TEST_Old").Obsolete);

        Assert.IsTrue(editor.Edit(Design("TEST_Old")));
        editor.SetDefault(true);
        Assert.IsTrue(editor.Save());
        Assert.IsFalse(Design("TEST_Old").Obsolete || TroopDesign.Parse(Design("TEST_Old").Source).Obsolete, "the default is never obsolete");
        Assert.AreSame(Design("TEST_Old"), Player.TroopDesignFor("Space Marine"), "and colonies build it");
    }

    [TestMethod]
    public void AnObsoleteDefaultInAFileDoesNotPushOutTheRealOne()
    {
        Directory.CreateDirectory(Folder);
        new TroopDesign { Name = "TEST_A", Troop = "Space Marine", Weapons = new[] { Rifle }, IsDefault = true, Obsolete = true }
            .Save(new FileInfo(Path.Combine(Folder, "TEST_A.troop")));
        new TroopDesign { Name = "TEST_B", Troop = "Space Marine", Weapons = new[] { Rifle }, IsDefault = true }
            .Save(new FileInfo(Path.Combine(Folder, "TEST_B.troop")));
        ResourceManager.LoadPlayerTroopDesigns();
        Assert.IsTrue(Design("TEST_B").IsDefault, "the one read after it stays the default");
        Assert.AreSame(Design("TEST_B"), Player.TroopDesignFor("Space Marine"));
        Assert.IsFalse(Design("TEST_A").IsDefault, "an obsolete design is read without its Default");
        Player.SetObsolete(Design("TEST_A"), false);
        Assert.IsFalse(Design("TEST_A").IsDefault, "so bringing it back does not make two defaults");
    }

    [TestMethod]
    public void AnObsoleteDefaultIsNotBuilt()
    {
        var both = new TroopDesign
        {
            Name = "TEST_Both", Troop = "Space Marine", Weapons = new[] { Rifle }, IsPlayerDesign = true, IsDefault = true, Obsolete = true,
        };
        ResourceManager.AddTroopDesignForTesting(both);
        Assert.AreSame(Player.AutomaticTroopDesign("Space Marine"), Player.TroopDesignFor("Space Marine"));
    }

    [TestMethod]
    public void ARowSumsUpItsLoadoutByWeapon()
    {
        string rifle = WeaponTemplate.GroundDisplayName(ResourceManager.GetGroundWeaponOrNull(Rifle));
        string launcher = WeaponTemplate.GroundDisplayName(ResourceManager.GetGroundWeaponOrNull(Launcher));
        string cannon = WeaponTemplate.GroundDisplayName(ResourceManager.GetGroundWeaponOrNull(Cannon));
        var squad = new TroopDesign { Weapons = new[] { Rifle, Launcher, Rifle, Rifle, Rifle } };
        Assert.AreEqual($"4 {rifle} teams, 1 {launcher} team", squad.LoadoutSummary(5, vehicles: false));
        var tanks = new TroopDesign { Weapons = new[] { Cannon } };
        Assert.AreEqual($"4 vehicles with {cannon}", tanks.LoadoutSummary(4, vehicles: true), "the last entry repeats");
        var mixed = new TroopDesign { Weapons = new[] { Cannon, "", Cannon, Cannon } };
        Assert.AreEqual($"3 vehicles with {cannon}, 1 vehicle with {Localizer.Token(GameText.TroopSlotEmpty)}",
                        mixed.LoadoutSummary(4, vehicles: true));
    }

    [TestMethod]
    public void ALoadoutLongerThanItsRowIsCutToFitItWithDots()
    {
        ColonyScreen screen = TroopsTab();
        BuildableListItem row = Rows(List(screen).AllEntries[0]).First(r => r.TroopDesign != null);
        string full = (string)typeof(BuildableListItem).GetField("TroopLoadout", Private).GetValue(row);
        Assert.IsTrue(full.Length > 10, "setup: a loadout line");
        float TextWidth() => (float)typeof(BuildableListItem).GetProperty("TextWidth", Private).GetValue(row);

        row.Width = 2000f;
        Assert.AreEqual(full, row.TroopLoadoutShown, "a line with room shows whole");
        row.Width = 0f;
        float iconAndPrice = -TextWidth();
        row.Width = iconAndPrice + Fonts.Arial8Bold.TextWidth(full) / 2f;
        string cut = row.TroopLoadoutShown;
        StringAssert.EndsWith(cut, "...", "a longer one is cut and ends in dots");
        Assert.IsTrue(Fonts.Arial8Bold.TextWidth(cut) <= TextWidth() - 8f, "so it never runs into the price");
        StringAssert.StartsWith(full, cut.Substring(0, cut.Length - 3), "keeping its start");
    }

    ColonyScreen TroopsTab()
    {
        Assert.IsTrue(Homeworld.CanBuildInfantry, "setup: the homeworld trains troops");
        var screen = new ColonyScreen(Universe, Homeworld, Universe.EmpireUI);
        var tabs = (SubmenuScrollList<BuildableListItem>)typeof(ColonyScreen).GetField("BuildableTabs", Private).GetValue(screen);
        tabs.SelectedIndex = tabs.Tabs.FirstIndexOf(t => t.Title == Localizer.Token(GameText.Troops));
        Refresh(screen);
        return screen;
    }

    static void Refresh(ColonyScreen screen)
        => typeof(ColonyScreen).GetMethod("UpdateBuildAndConstructLists", Private).Invoke(screen, new object[] { 0f });

    static ScrollList<BuildableListItem> List(ColonyScreen screen)
        => (ScrollList<BuildableListItem>)typeof(ColonyScreen).GetField("BuildableList", Private).GetValue(screen);

    static BuildableListItem[] Rows(BuildableListItem header)
    {
        var rows = new Array<ScrollListItemBase>();
        header.GetFlattenedVisibleExpandedEntries(rows);
        return rows.Skip(1).Cast<BuildableListItem>().ToArray();
    }

    [TestMethod]
    public void TheTroopsTabGroupsTheDesignsUnderAHeaderPerBodyInfantryFirst()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        Player.UnlockEmpireTroop("Ancient Assault Drone");
        Marines("TEST_Mine", isDefault: true);
        ColonyScreen screen = TroopsTab();

        BuildableListItem[] headers = List(screen).AllEntries.ToArray();
        CollectionAssert.AreEqual(new[] { "Space Marine", "Ancient Assault Drone", "Spider Tank" }, headers.Select(h => h.TroopBody).ToArray());
        Assert.AreEqual("Space Marine", headers[0].HeaderText, "a header names its body alone, with no count of its designs");
        Assert.AreEqual("Spider Tank", headers[2].HeaderText);
        Assert.IsTrue(headers.All(h => h.Expanded), "every header starts open");

        BuildableListItem[] rows = Rows(headers[0]);
        CollectionAssert.AreEqual(new[] { Player.AutomaticTroopDesign("Space Marine"), Design("TEST_Mine"),
                                          ResourceManager.PremadeTroopDesign("Space Marine") }
                                      .Concat(RaceDesigns(Player, "Space Marine").Select(Design)).ToArray(),
                                  rows.Select(r => r.TroopDesign).ToArray());
        Assert.IsTrue(rows.All(r => r.Troop.Design == r.TroopDesign.Name && r.Troop.Loyalty == Player), "each row's squad is made from its design");
    }

    [TestMethod]
    public void AClosedHeaderStaysClosedWhenTheListChanges()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        ColonyScreen screen = TroopsTab();
        List(screen).AllEntries[1].Expand(false);
        Refresh(screen);

        Marines("TEST_New");
        Refresh(screen);
        BuildableListItem[] headers = List(screen).AllEntries.ToArray();
        Assert.IsTrue(Rows(headers[0]).Any(r => r.TroopDesign.Name == "TEST_New"), "the list was made again");
        Assert.IsTrue(headers[0].Expanded);
        Assert.IsFalse(headers[1].Expanded, "the tank's header stays closed");
    }

    [TestMethod]
    public void ARowBuildsItsDesignAndTheBestLoadoutByItsBody()
    {
        Marines("TEST_Mine");
        ColonyScreen screen = TroopsTab();
        BuildableListItem[] rows = Rows(List(screen).AllEntries[0]);
        Homeworld.Construction.ClearQueue();
        foreach (BuildableListItem row in rows)
            row.BuildIt();

        QueueItem[] queue = Homeworld.ConstructionQueueSnapshot;
        CollectionAssert.AreEquivalent(new[] { null, "Space Marine", "TEST_Mine" }.Concat(RaceDesigns(Player, "Space Marine")).ToArray(),
                                       queue.Select(q => q.TroopDesignName).ToArray());
        foreach (BuildableListItem row in rows)
        {
            QueueItem item = queue.Single(q => q.TroopDesignName == (row.TroopDesign.IsAutomatic ? null : row.TroopDesign.Name));
            Assert.AreEqual(Player.TroopDesignActualCost(row.TroopDesign), item.Cost, 0.001f, "at its design's price");
        }
    }

    [TestMethod]
    public void ADesignThatWouldLeaveATeamStandingIsListedInRedAndBuildsNothing()
    {
        const string anvil = "TEST_ListAnvil";
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = anvil, Name = anvil, GroundDamageSoft = 1f, GroundDamageHard = 1f, HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = 20f,
            GroundMaxRange = 40f, GroundMount = GroundMount.Infantry, GroundSpeed = -100f,
        });
        try
        {
            Player.UnlockEmpireGroundWeapon(anvil);
            TroopDesign stuck = Marines("TEST_Stuck", isDefault: true, weapons: anvil);
            Assert.AreSame(Player.AutomaticTroopDesign("Space Marine"), Player.TroopDesignFor("Space Marine"),
                           "the default the player marked cannot be built, so squads are built to the best loadout (3248)");

            ColonyScreen screen = TroopsTab();
            BuildableListItem[] rows = Rows(List(screen).AllEntries[0]);
            BuildableListItem row = rows.SingleOrDefault(r => r.TroopDesign == stuck);
            Assert.IsNotNull(row, "the colony still lists it");
            Assert.IsTrue(row.CannotMove, "with its name in red");
            Assert.IsFalse(rows.Any(r => r != row && r.CannotMove), "and only it");

            Homeworld.Construction.ClearQueue();
            row.BuildIt();
            Assert.AreEqual(0, Homeworld.ConstructionQueueSnapshot.Length, "a click on it builds nothing");
            rows.First(r => r.TroopDesign.IsAutomatic).BuildIt();
            Assert.AreEqual(1, Homeworld.ConstructionQueueSnapshot.Length, "setup: another row builds");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting(anvil);
        }
    }

    static ScrollListItemBase.Element[] Buttons(BuildableListItem row)
        => ((Array<ScrollListItemBase.Element>)typeof(ScrollListItemBase).GetField("DynamicElements", Private).GetValue(row)).ToArray();

    static ScrollListItemBase.Element ObsoleteButton(BuildableListItem row)
        => Buttons(row).SingleOrDefault(b => b.Tooltip.Text == Localizer.Token(GameText.TroopDesignObsoleteTip));

    [TestMethod]
    public void ThePlayersPremadeAndOwnRowsHaveAnObsoleteButtonThatMarksAndBringsBack()
    {
        Marines("TEST_Mine");
        ColonyScreen screen = TroopsTab();
        BuildableListItem[] rows = Rows(List(screen).AllEntries[0]);
        Assert.IsNull(ObsoleteButton(rows[0]), "not on the best loadout");
        Assert.IsTrue(rows.Skip(1).All(r => ObsoleteButton(r) != null), "on the premade design and the player's own");

        BuildableListItem premade = rows.Single(r => r.TroopDesign.IsPremade);
        ObsoleteButton(premade).OnClick();
        Assert.IsFalse(Player.IsObsolete(premade.TroopDesign), "the mark is made on the sim thread");
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(Player.IsObsolete(premade.TroopDesign));
        ObsoleteButton(premade).OnClick();
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Player.IsObsolete(premade.TroopDesign), "a second click brings it back");

        Enemy.UnlockEmpireTroop("Space Marine");
        Planet theirs = AddHomeWorldToEmpire(new Vector2(-200_000), Enemy);
        var their = new ColonyScreen(Universe, theirs, Universe.EmpireUI);
        var tabs = (SubmenuScrollList<BuildableListItem>)typeof(ColonyScreen).GetField("BuildableTabs", Private).GetValue(their);
        tabs.SelectedIndex = tabs.Tabs.FirstIndexOf(t => t.Title == Localizer.Token(GameText.Troops));
        Refresh(their);
        BuildableListItem[] theirRows = List(their).AllEntries.SelectMany(Rows).ToArray();
        Assert.IsTrue(theirRows.Length > 0 && theirRows.All(r => ObsoleteButton(r) == null), "not on another empire's colony");
    }

    [TestMethod]
    public void AnObsoleteRowLeavesTheTabUntilShowObsoleteIsChecked()
    {
        ColonyScreen screen = TroopsTab();
        var show = (UICheckBox)typeof(ColonyScreen).GetField("ShowObsoleteTroops", Private).GetValue(screen);
        Assert.IsTrue(show.Visible, "the box shows on the Troops tab");
        BuildableListItem premade = Rows(List(screen).AllEntries[0]).Single(r => r.TroopDesign.IsPremade);
        Player.SetObsolete(premade.TroopDesign, true);
        Refresh(screen);
        Assert.IsFalse(Rows(List(screen).AllEntries[0]).Any(r => r.TroopDesign.IsPremade));

        UState.P.ShowObsoleteTroopDesigns = true;
        try
        {
            Assert.IsTrue(show.Checked, "the box shows the setting");
            Refresh(screen);
            Assert.IsTrue(Rows(List(screen).AllEntries[0]).Any(r => r.TroopDesign.IsPremade));
            var tabs = (SubmenuScrollList<BuildableListItem>)typeof(ColonyScreen).GetField("BuildableTabs", Private).GetValue(screen);
            tabs.SelectedIndex = tabs.Tabs.FirstIndexOf(t => t.Title == Localizer.Token(GameText.Buildings));
            Assert.IsFalse(show.Visible, "and only there");
        }
        finally
        {
            UState.P.ShowObsoleteTroopDesigns = false;
        }
    }

    [TestMethod]
    public void HoveringARowOrAQueuedSquadShowsItsDesignsSquad()
    {
        TroopDesign mine = Marines("TEST_Mine", weapons: Launcher);
        ColonyScreen screen = TroopsTab();
        BuildableListItem row = Rows(List(screen).AllEntries[0]).Single(r => r.TroopDesign == mine);
        Assert.IsNull(List(screen).AllEntries[0].HoveredRow(), "setup: nothing hovered yet");
        typeof(ScrollListItemBase).GetProperty("Hovered").SetValue(row, true);
        Assert.AreSame(row, List(screen).AllEntries[0].HoveredRow(), "a row under its header");
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = List(screen).Center;
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
            object detail = typeof(ColonyScreen).GetMethod("GetHoveredDetailItem", Private).Invoke(screen, new object[] { Universe.Input });
            Assert.AreSame(row.Troop, detail, "the panel beside the list shows that row's squad");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
        }
        List(screen).AllEntries[0].Expand(false);
        Assert.IsNull(List(screen).AllEntries[0].HoveredRow(), "not while its header is closed");

        Homeworld.Construction.ClearQueue();
        Homeworld.Construction.Enqueue(mine, mine.Name, QueueItemType.Troop);
        Refresh(screen);
        var queue = (ScrollList<ConstructionQueueScrollListItem>)typeof(ColonyScreen).GetField("ConstructionQueue", Private).GetValue(screen);
        ConstructionQueueScrollListItem queued = queue.AllEntries.Single();
        typeof(ScrollListItemBase).GetProperty("Hovered").SetValue(queued, true);
        mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = queue.Center;
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
            MethodInfo detail = typeof(ColonyScreen).GetMethod("GetHoveredDetailItem", Private);
            var squad = (Troop)detail.Invoke(screen, new object[] { Universe.Input });
            Assert.AreEqual("TEST_Mine", squad.Design, "a queued squad shows the design it was queued with");
            Assert.IsTrue(squad.Units.All(u => u.Weapon == Launcher), "with its design's weapons");
            Assert.AreSame(squad, detail.Invoke(screen, new object[] { Universe.Input }), "made once while it is hovered");
            Marines("TEST_Mine", weapons: Rifle);
            var changed = (Troop)detail.Invoke(screen, new object[] { Universe.Input });
            Assert.IsTrue(changed.Units.All(u => u.Weapon == Rifle), "and again when its design changes");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));
        }
    }
}
