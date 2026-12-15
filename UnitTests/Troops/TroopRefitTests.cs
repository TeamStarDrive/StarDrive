using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A squad refits to another design from the Armory (3126): the popup lists the empire's squads that can take the shown
/// design, infantry for an infantry design and vehicles for a vehicle one, by troop type and design (3136 B), and
/// ticking marks them (3137). A marked squad on a colony that trains squads with no enemy troops on it (3131 A, 3134 B)
/// leaves its tile for the colony's queue at once, ahead of the other items, as a ship refit does (3128 B), at the price
/// difference plus a tenth of the new price, the old price counting half for another body (3127 A, 3141). Done, it comes
/// back with its level at full strength in the new gear, launching to rebase with no free tile (3140); cancelled, it
/// comes back as it was (3138); a lost colony loses it (3139).
/// </summary>
[TestClass]
public class TroopRefitTests : StarDriveTest
{
    const string Rifle = "TEST_RefitRifle";
    const string Plasma = "TEST_RefitPlasma";
    const string Cannon = "TEST_RefitCannon";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly string Folder;
    readonly Planet Homeworld;
    readonly TroopDesign Rifles;
    readonly TroopDesign Plasmas;

    public TroopRefitTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopRefit_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, GroundMount.Infantry, cost: 1f);
        AddWeapon(Plasma, GroundMount.Infantry, cost: 6f);
        AddWeapon(Cannon, GroundMount.Vehicle, cost: 4f);
        foreach (string uid in new[] { Rifle, Plasma, Cannon })
            Player.UnlockEmpireGroundWeapon(uid);
        Rifles = Marines("TEST_Rifles", Rifle);
        Plasmas = Marines("TEST_Plasmas", Plasma);
        Assert.IsTrue(Homeworld.CanBuildInfantry, "setup: the homeworld trains squads");
        Assert.IsTrue(Player.CanBuildTroopDesign(Plasmas), "setup: the player can build the new design");
        Assert.IsTrue(Player.TroopDesignActualCost(Plasmas) > Player.TroopDesignActualCost(Rifles), "setup: the new design costs more");
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Game.Tick();
        var screens = Game.Manager.Screens;
        for (int i = screens.Count - 1; i >= 0; --i)
            Game.Manager.RemoveScreen(screens[i]);
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        foreach (string uid in new[] { Rifle, Plasma, Cannon })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, GroundMount mount, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 100f, HitChance = 50f, FireDelay = 1f, GroundCost = cost,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = mount, GroundTarget = GroundTarget.Any,
        });
    }

    static TroopDesign Marines(string name, string weapon, string body = "Space Marine")
    {
        var design = TroopDesign.Parse(name, $"Version=4\nName={name}\nTroop={body}\nWeapons={weapon}\n");
        Assert.IsTrue(ResourceManager.SaveTroopDesign(design), $"setup: {name} is saved");
        ResourceManager.GetTroopDesign(name, out TroopDesign saved);
        return saved;
    }

    Troop Squad(TroopDesign design, Planet planet, int level = 0)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: the squad");
        squad.Level = level;
        PlanetGridSquare tile = planet.TilesList.First(t => t.CanLandOn(Player));
        planet.AddTroop(squad, tile);
        Assert.AreSame(planet, squad.HostPlanet, "setup: the squad stands on the planet");
        return squad;
    }

    Planet NoBarracks()
    {
        Planet planet = AddHomeWorldToEmpire(new Vector2(400_000), Player);
        foreach (Building b in planet.Buildings.ToArray())
            if (b.AllowInfantry)
                planet.ScrapBuilding(b);
        Assert.IsFalse(planet.CanBuildInfantry, "setup: a colony that cannot train squads");
        return planet;
    }

    static bool OnTiles(Planet planet, Troop squad) => planet.TilesList.Any(t => t.TroopsHere.ContainsRef(squad));

    QueueItem RefitItem(Planet planet) => planet.ConstructionQueue.FirstOrDefault(q => q.RefitTroop != null);

    void FinishQueue(Planet planet)
    {
        UState.Debug = true;
        for (int i = 0; i < 10 && planet.ConstructionQueue.Count > 0; ++i)
            planet.Construction.RushProduction(0, 100_000, rushButton: true);
        UState.Debug = false;
    }

    void Refit(params Troop[] squads)
    {
        Player.SetRefitMarks(squads, Empty<Troop>.Array, Plasmas.Name);
        Player.StartMarkedRefits();
    }

    [TestMethod]
    public void TheRefitCostIsThePriceDifferencePlusATenthOfTheNewPriceWithTheOldPriceHalvedForAnotherBody()
    {
        Troop squad = Squad(Rifles, Homeworld);
        float newCost = Player.TroopDesignActualCost(Plasmas);
        float oldCost = squad.ActualCost(Player);
        AssertEqual(0.001f, newCost - oldCost + newCost * 0.1f, Player.TroopRefitCost(squad, Plasmas), "a dearer design of the same body");

        Troop dear = Squad(Plasmas, Homeworld);
        AssertEqual(0.001f, Player.TroopDesignActualCost(Rifles) * 0.1f, Player.TroopRefitCost(dear, Rifles),
                    "a cheaper design costs only the tenth of its price");

        Assert.IsTrue(ResourceManager.TryCreateTroop("Kulrathi Swordsbear", Player, out Troop bear), "setup: another infantry body");
        float bearCost = bear.ActualCost(Player);
        Assert.IsTrue(newCost - bearCost * 0.5f > 0f && bearCost > 0f, "setup: the difference stays above zero");
        AssertEqual(0.001f, newCost - bearCost * 0.5f + newCost * 0.1f, Player.TroopRefitCost(bear, Plasmas),
                    "the old price counts half for another body");
    }

    [TestMethod]
    public void InfantryRefitsToInfantryAndVehiclesToVehiclesButNeverToTheGearTheyWear()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Assert.IsTrue(Empire.CanRefitTo(squad, Plasmas), "another design of the body");
        Assert.IsTrue(ResourceManager.TryCreateTroop("Kulrathi Swordsbear", Player, out Troop bear));
        Assert.IsTrue(Empire.CanRefitTo(bear, Plasmas), "another infantry body");
        Assert.IsTrue(ResourceManager.TryCreateTroop("Spider Tank", Player, out Troop tank));
        Assert.IsFalse(Empire.CanRefitTo(tank, Plasmas), "a vehicle to an infantry design");
        TroopDesign tanks = Marines("TEST_Tanks", Cannon, body: "Spider Tank");
        Assert.IsTrue(Empire.CanRefitTo(tank, tanks), "a vehicle to a vehicle design");
        Assert.IsFalse(Empire.CanRefitTo(squad, tanks), "infantry to a vehicle design");
        Assert.IsFalse(Empire.CanRefitTo(squad, Rifles), "a squad already wearing the design");
        Troop twin = Squad(Marines("TEST_Twin", Plasma), Homeworld);
        Assert.IsTrue(Empire.CanRefitTo(twin, Plasmas), "the same gear under another design, which may wear other colors");
        squad.Units[0].Weapon = Plasma;
        Assert.IsTrue(Empire.CanRefitTo(squad, Rifles), "a squad with gear its design no longer has");
        Assert.IsTrue(ResourceManager.TryCreateTroop("Wyvern", Player, out Troop wyvern));
        Assert.IsFalse(Empire.CanRefitTo(wyvern, Plasmas), "a creature never refits");
    }

    [TestMethod]
    public void AMarkedSquadOnATrainingColonyLeavesItsTileForTheFrontOfTheQueueAtItsRefitCost()
    {
        Homeworld.Construction.Enqueue(Rifles, Rifles.Name, QueueItemType.Troop);
        Homeworld.ConstructionQueue[0].Cost = 1_000_000f;
        Homeworld.ProdHere = 0f;
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        float cost = Player.TroopRefitCost(squad, Plasmas);

        Refit(squad);

        Assert.IsFalse(OnTiles(Homeworld, squad), "the squad left its tile");
        Assert.IsNull(squad.HostPlanet);
        QueueItem item = Homeworld.ConstructionQueue[0];
        Assert.AreSame(squad, item.RefitTroop, "its refit leads the queue");
        Assert.IsTrue(item.isTroop && item.IsRefit);
        AssertEqual(Plasmas.Name, item.TroopDesignName);
        AssertEqual((int)cost, (int)item.ActualCost, "at the refit cost");
        AssertEqual(string.Format(Localizer.Token(GameText.TroopRefitQueued), Plasmas.Name), item.DisplayText);
    }

    [TestMethod]
    public void ADoneRefitComesBackInTheNewGearWithItsLevelAtFullStrength()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 4);
        squad.DamageTroop(1f, Homeworld, null, out bool dead);
        Assert.IsTrue(!dead && squad.IsWounded, "setup: a wounded squad");
        Refit(squad);

        FinishQueue(Homeworld);

        Assert.IsNull(RefitItem(Homeworld), "the refit is done");
        Troop refit = Homeworld.Troops.GetTroopsOf(Player).Single();
        Assert.AreNotSame(squad, refit);
        AssertEqual(Plasmas.Name, refit.Design);
        Assert.IsTrue(refit.Units.All(u => u.Weapon == Plasma), "in the new gear");
        AssertEqual(4, refit.Level, "with its level");
        Assert.IsFalse(refit.IsWounded, "at full strength");
        Assert.IsNull(refit.RefitTo, "with no mark left");
    }

    [TestMethod]
    public void ARefitToAnotherBodyComesBackAsThatBody()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop("Kulrathi Swordsbear", Player, out Troop bear));
        bear.Level = 2;
        Homeworld.AddTroop(bear, Homeworld.TilesList.First(t => t.CanLandOn(Player)));
        Refit(bear);

        FinishQueue(Homeworld);

        Troop refit = Homeworld.Troops.GetTroopsOf(Player).Single();
        AssertEqual("Space Marine", refit.Name, "the design's body");
        AssertEqual(2, refit.Level);
    }

    [TestMethod]
    public void CancellingARefitPutsTheSquadBackAsItWasAndClearsItsMark()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        Refit(squad);
        QueueItem item = RefitItem(Homeworld);

        Homeworld.Construction.Cancel(item);

        Assert.IsTrue(OnTiles(Homeworld, squad), "the squad is back on a tile");
        Assert.AreSame(Homeworld, squad.HostPlanet);
        AssertEqual(Rifles.Name, squad.Design, "as it was");
        Assert.IsTrue(squad.Units.All(u => u.Weapon == Rifle));
        AssertEqual(3, squad.Level);
        Assert.IsNull(squad.RefitTo, "its mark is cleared");
        Assert.IsNull(RefitItem(Homeworld));
    }

    [TestMethod]
    public void ARefitThatCannotBeFinishedPutsTheSquadBack()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        Refit(squad);
        RefitItem(Homeworld).TroopType = "TEST_NoSuchBody";

        FinishQueue(Homeworld);

        Assert.IsNull(RefitItem(Homeworld));
        Assert.IsTrue(OnTiles(Homeworld, squad), "the squad is back");
        Assert.IsTrue(squad.Design == Rifles.Name && squad.Level == 3 && squad.RefitTo == null, "as it was, unmarked");
    }

    [TestMethod]
    public void ASquadThatChangesSidesLosesItsMark()
    {
        Planet outpost = NoBarracks();
        Troop squad = Squad(Rifles, outpost);
        Player.SetRefitMarks(new[] { squad }, Empty<Troop>.Array, Plasmas.Name);
        Assert.AreEqual(Plasmas.Name, squad.RefitTo, "setup: marked");

        squad.ChangeLoyalty(Enemy);

        Assert.IsNull(squad.RefitTo, "its new owner does not refit it to the player's design");
    }

    [TestMethod]
    public void ARefitCancelledAfterItsColonyPassedWithItsQueueComesBackToTheNewOwner()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Refit(squad);
        Homeworld.SetOwner(Enemy);

        Homeworld.Construction.Cancel(RefitItem(Homeworld));

        Assert.IsTrue(OnTiles(Homeworld, squad), "the squad is back on the colony");
        Assert.AreSame(Enemy, squad.Loyalty, "on its new owner's side, as an absorbed empire's squads are");
    }

    [TestMethod]
    public void SquadsOnAColonyWithEnemyTroopsOrOneThatCannotTrainSquadsKeepTheirMarkAndRefitLater()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop("Space Marine", Enemy, out Troop invader));
        Homeworld.AddTroop(invader, Homeworld.TilesList.First(t => t.CanLandOn(Enemy) && t.NoTroopsOnTile));
        Planet outpost = NoBarracks();
        Troop far = Squad(Rifles, outpost);

        Refit(squad, far);

        Assert.IsTrue(OnTiles(Homeworld, squad) && OnTiles(outpost, far), "neither leaves its tile");
        Assert.IsNull(RefitItem(Homeworld));
        Assert.IsNull(RefitItem(outpost));
        AssertEqual(Plasmas.Name, squad.RefitTo, "the marks stay");
        AssertEqual(Plasmas.Name, far.RefitTo);

        Homeworld.Troops.TryRemoveTroop(null, invader);
        Player.StartMarkedRefits();
        Assert.AreSame(squad, RefitItem(Homeworld)?.RefitTroop, "it refits once the enemy is gone");
    }

    [TestMethod]
    public void TheEmpiresTurnStartsTheRefitsOfMarkedSquads()
    {
        AddDummyPlanetToEmpire(new Vector2(-400_000), Enemy);
        Troop squad = Squad(Rifles, Homeworld);
        Player.SetRefitMarks(new[] { squad }, Empty<Troop>.Array, Plasmas.Name);
        Assert.IsTrue(OnTiles(Homeworld, squad), "setup: marked, not yet refitting");

        Assert.IsTrue(Player.Update(UState, new FixedSimTime(UState.P.TurnTimer + 1f)), "setup: the empire's turn ran");

        Assert.IsFalse(OnTiles(Homeworld, squad), "the marked squad left its tile");
        bool refitting = RefitItem(Homeworld)?.RefitTroop == squad;
        bool done = Homeworld.Troops.GetTroopsOf(Player).Any(t => t.Design == Plasmas.Name);
        Assert.IsTrue(refitting || done, "for its refit");
    }

    [TestMethod]
    public void ALostColonyLosesTheSquadsRefittingInItsQueue()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Refit(squad);
        Assert.IsNotNull(RefitItem(Homeworld), "setup: refitting");

        Homeworld.ChangeOwnerByInvasion(Enemy, Homeworld.Level);

        Assert.IsNull(RefitItem(Homeworld));
        Assert.IsFalse(OnTiles(Homeworld, squad), "the squad is not put back");
        Assert.IsNull(squad.HostPlanet);
        UState.Objects.UpdateLists();
        Assert.IsFalse(Player.OwnedShips.Any(s => s.GetOurTroops().ContainsRef(squad)), "nor launched");
    }

    [TestMethod]
    public void AColonyGivenAwayLaunchesItsRefittingSquadsAsTheyWere()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        Refit(squad);
        var gift = new Offer();
        gift.ColoniesOffered.Add(Homeworld.Name);

        Enemy.AI.AcceptOffer(new Offer(), gift, Enemy, Player, Offer.Attitude.Respectful, 1f);

        Assert.AreSame(Enemy, Homeworld.Owner, "setup: the colony was given");
        Assert.IsNull(RefitItem(Homeworld));
        UState.Objects.UpdateLists();
        Assert.IsTrue(Player.OwnedShips.Any(s => s.GetOurTroops().ContainsRef(squad)), "the squad launched");
        Assert.IsTrue(squad.Design == Rifles.Name && squad.Level == 3 && squad.RefitTo == null, "unrefitted, its mark cleared");
    }

    [TestMethod]
    public void ARefitGoesOnWhenEnemiesFillTheColonyAndLaunchesToRebaseWithNoFreeTile()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 2);
        Refit(squad);
        foreach (PlanetGridSquare tile in Homeworld.TilesList.Where(t => !t.CombatBuildingOnTile))
        {
            if (tile.TroopsHere.Count == 0)
                Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Player), tile);
            if (tile.TroopsHere.Count < tile.MaxAllowedTroops)
                Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), tile);
        }
        Assert.AreEqual(0, Homeworld.GetFreeTiles(Player), "setup: no tile left for the squad");

        FinishQueue(Homeworld);

        UState.Objects.UpdateLists();
        Troop launched = Player.OwnedShips.SelectMany(s => s.GetOurTroops()).Single();
        AssertEqual(Plasmas.Name, launched.Design, "the refit squad, in its new gear");
        AssertEqual(2, launched.Level);
    }

    [TestMethod]
    public void AMarkAndASquadRefittingInTheQueueAreSaved()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        Refit(squad);
        Planet outpost = NoBarracks();
        Troop far = Squad(Rifles, outpost);
        Player.SetRefitMarks(new[] { far }, Empty<Troop>.Array, Plasmas.Name);
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.TroopRefit", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet home = loaded.UState.GetPlanet(Homeworld.Id);
        QueueItem item = home.ConstructionQueue.Single(q => q.RefitTroop != null);
        AssertEqual(3, item.RefitTroop.Level, "the refitting squad");
        AssertEqual(Rifles.Name, item.RefitTroop.Design);
        Assert.IsFalse(home.Troops.GetTroopsOf(loaded.UState.Player).Any(), "off its tile");
        AssertEqual(Plasmas.Name, loaded.UState.GetPlanet(outpost.Id).Troops.GetTroopsOf(loaded.UState.Player).Single().RefitTo, "the mark");
    }

    [TestMethod]
    public void TheRefitPopupGroupsSquadsByTypeAndDesignCountsNowAndLaterAndMarksTheTickedOnes()
    {
        Troop a = Squad(Rifles, Homeworld);
        Troop b = Squad(Rifles, Homeworld);
        Planet outpost = NoBarracks();
        Troop far = Squad(Rifles, outpost);
        Troop premade = Squad(ResourceManager.PremadeTroopDesign("Space Marine"), Homeworld);
        Squad(Plasmas, Homeworld);
        Troop older = Squad(Plasmas, Homeworld);
        foreach (TroopUnit unit in older.Units)
            unit.Weapon = Rifle;
        Assert.IsTrue(ResourceManager.TryCreateTroop("Spider Tank", Player, out Troop tank));
        Homeworld.AddTroop(tank, Homeworld.TilesList.First(t => t.CanLandOn(Player)));
        Ship transport = SpawnShip(Carrier, Player, new Vector2(600_000));
        transport.KillAllTroops();
        Assert.IsTrue(ResourceManager.TryCreateTroop(Rifles, Player, out Troop aboard));
        aboard.LandOnShip(transport);
        UState.Objects.UpdateLists();

        var armory = new ArmoryScreen(Universe, null);
        try
        {
            var popup = new ArmoryRefitScreen(armory, Plasmas);
            popup.LoadContent();
            var rows = popup.RowsForTesting;

            CollectionAssert.AreEqual(new[] { "Space Marine", "Space Marine", "TEST_Plasmas, earlier gear", "TEST_Rifles" },
                                      rows.Select(r => r.ShownName).ToArray(),
                                      "one type, its designs by name; the squad on the design and the vehicle are left out");
            ArmoryRefitScreen.RefitRow type = rows[0];
            ArmoryRefitScreen.RefitRow rifles = rows[3];
            Assert.IsTrue(type.IsType && !rifles.IsType);
            AssertEqual(6, type.Squads.Count);
            AssertEqual(4, type.Now);
            AssertEqual(2, type.Later);
            AssertEqual(4, rifles.Squads.Count);
            AssertEqual(2, rifles.Now, "on the homeworld");
            AssertEqual(2, rifles.Later, "on a colony that cannot train squads, and aboard a ship");
            Assert.IsFalse(rows.Any(r => r.Ticked), "nothing marked yet");

            popup.ToggleForTesting(rows[1]);
            popup.ToggleForTesting(rows[2]);
            Assert.IsFalse(type.Ticked, "a type is ticked when all its designs are");
            popup.ToggleForTesting(rifles);
            Assert.IsTrue(type.Ticked, "and then it is");
            popup.ToggleForTesting(rows[1]);
            popup.ToggleForTesting(rows[2]);
            popup.TotalsForTesting(out int now, out int later, out float cost);
            AssertEqual(2, now);
            AssertEqual(2, later);
            AssertEqual(0.01f, Player.TroopRefitCost(a, Plasmas) + Player.TroopRefitCost(b, Plasmas), cost, "the cost of refitting now");
            AssertEqual(string.Format(Localizer.Token(GameText.RefitTotals), 2, 2, cost.String(0)), popup.TotalsTextForTesting,
                        "the totals line follows the ticks");

            popup.ToggleForTesting(type);
            Assert.IsTrue(rows.All(r => r.Ticked), "ticking the type ticks all its designs");
            popup.ToggleForTesting(type);
            Assert.IsFalse(rows.Any(r => r.Ticked));
            popup.ToggleForTesting(rifles);

            popup.RefitForTesting();
            Universe.InvokePendingSimThreadActions();

            Assert.IsTrue(!OnTiles(Homeworld, a) && !OnTiles(Homeworld, b), "the ticked squads that can refit now leave");
            AssertEqual(2, Homeworld.ConstructionQueue.Count(q => q.RefitTroop != null));
            Assert.IsTrue(OnTiles(outpost, far) && far.RefitTo == Plasmas.Name, "the one that must wait keeps its mark");
            Assert.IsTrue(transport.GetOurTroops().ContainsRef(aboard) && aboard.RefitTo == Plasmas.Name, "as does the one aboard a ship");
            Assert.IsTrue(OnTiles(Homeworld, premade) && premade.RefitTo == null, "the unticked are left alone");

            var again = new ArmoryRefitScreen(armory, Plasmas);
            again.LoadContent();
            ArmoryRefitScreen.RefitRow waiting = again.RowsForTesting.Single(r => r.ShownName == "TEST_Rifles");
            Assert.IsTrue(waiting.Ticked, "marked squads show ticked");
            again.ToggleForTesting(waiting);
            again.RefitForTesting();
            Universe.InvokePendingSimThreadActions();
            Assert.IsNull(far.RefitTo, "and unticking them clears their marks");
        }
        finally
        {
            armory.Dispose();
        }
    }

    [TestMethod]
    public void ThePopupsButtonsSitApartInsideItAndALongDesignNameStopsBeforeTheSquadsColumn()
    {
        TroopDesign longName = Marines("TEST_A Very Long Design Name For Marines With Rifles And More", Rifle);
        Squad(longName, Homeworld);
        var armory = new ArmoryScreen(Universe, null);
        try
        {
            var popup = new ArmoryRefitScreen(armory, Plasmas);
            popup.LoadContent();
            var refit = popup.RefitButtonForTesting.Rect;
            var cancel = popup.CancelButtonForTesting.Rect;
            Assert.IsTrue(refit.Right <= cancel.X, "Refit ends before Cancel starts");
            Assert.IsTrue(refit.X >= popup.Rect.X && cancel.Right <= popup.Rect.Right && cancel.Bottom <= popup.Rect.Bottom, "both inside the popup");

            ArmoryRefitScreen.RefitRow row = popup.RowsForTesting.Single(r => r.ShownName == longName.Name);
            Assert.AreNotEqual(longName.Name, row.ShownForTesting, "setup: the name is cut");
            Assert.IsTrue(row.TextXForTesting + Fonts.Arial12.TextWidth(row.ShownForTesting) <= popup.ColumnXForTesting(0),
                          "the cut name ends before the Squads column");
        }
        finally
        {
            armory.Dispose();
        }
    }

    [TestMethod]
    public void TheArmorysRefitButtonIsOffUntilTheDesignIsSavedAndBuildable()
    {
        bool paused = UState.Paused;
        var armory = new ArmoryScreen(Universe, null);
        try
        {
            armory.LoadContent();
            armory.Edit(Plasmas);
            armory.Update(1 / 60f);
            Assert.IsTrue(armory.RefitButtonForTesting.Enabled, "a saved design the player can build");

            armory.Edit(Marines("TEST_Locked", "Polaron Rifle"));
            Assert.IsTrue(armory.Editor.Design.Name == "TEST_Locked" && !armory.Editor.Changed && !armory.Editor.CanBuild,
                          "setup: a saved design the player cannot build yet");
            armory.Update(1 / 60f);
            Assert.IsFalse(armory.RefitButtonForTesting.Enabled, "a design the player cannot build yet");

            armory.Edit(Plasmas);
            armory.Editor.Put(LoadoutKind.Weapons, 0, Rifle);
            Assert.IsTrue(armory.Editor.Changed && armory.Editor.CanBuild, "setup: a buildable design with changes");
            armory.Update(1 / 60f);
            Assert.IsFalse(armory.RefitButtonForTesting.Enabled, "with changes not saved");
        }
        finally
        {
            armory.Dispose();
            UState.Paused = paused;
        }
    }
}
