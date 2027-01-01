using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Commands.Goals;
using Ship_Game.Fleets;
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
/// leaves the colony for its queue at once, ahead of the other items, as a ship refit does (3128 B), at the price
/// difference plus a tenth of the new price, the old price counting half for another body (3127 A, 3141). Done, it comes
/// back with its level at full strength in the new gear, launching to rebase with no room (3140); cancelled, it
/// comes back as it was (3138); a lost colony loses it (3139).
/// </summary>
[TestClass]
public class TroopRefitTests : StarDriveTest
{
    const string Rifle = "TEST_RefitRifle";
    const string Plasma = "TEST_RefitPlasma";
    const string Cannon = "TEST_RefitCannon";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Draug = "Draug Asteroid Base";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly string Folder;
    readonly Planet Homeworld;
    readonly TroopDesign Rifles;
    readonly TroopDesign Plasmas;

    public TroopRefitTests()
    {
        LoadStarterShips(Carrier, "Human Troop", "Assault Shuttle", Draug);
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
            UID = uid, Name = uid, GroundDamageSoft = 100f, GroundDamageHard = 100f, HitChance = 50f, FireDelay = 1f, GroundCost = cost,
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
        planet.AddTroop(squad);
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

    static bool OnPlanet(Planet planet, Troop squad) => planet.Troops.Contains(squad);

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

        Assert.IsFalse(OnPlanet(Homeworld, squad), "the squad left the colony");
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
        squad.DamageTroop(1f, Homeworld, out bool dead);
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
        Homeworld.AddTroop(bear);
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

        Assert.IsTrue(OnPlanet(Homeworld, squad), "the squad is back on the colony");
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
        Assert.IsTrue(OnPlanet(Homeworld, squad), "the squad is back");
        Assert.IsTrue(squad.Design == Rifles.Name && squad.Level == 3 && squad.RefitTo == null, "as it was, unmarked");
    }

    [TestMethod]
    public void ASquadThatChangesSidesLosesItsMark()
    {
        Planet outpost = NoBarracks();
        Troop squad = Squad(Rifles, outpost);
        Player.SetRefitMarks(new[] { squad }, Empty<Troop>.Array, Plasmas.Name);
        squad.RefitHome = Transport(Homeworld.Position + new Vector2(5000, 0));
        Assert.AreEqual(Plasmas.Name, squad.RefitTo, "setup: marked");

        squad.ChangeLoyalty(Enemy);

        Assert.IsNull(squad.RefitTo, "its new owner does not refit it to the player's design");
        Assert.IsNull(squad.RefitHome, "nor send it to the player's ship");
    }

    [TestMethod]
    public void ARefitCancelledAfterItsColonyPassedWithItsQueueComesBackToTheNewOwner()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Refit(squad);
        Homeworld.SetOwner(Enemy);

        Homeworld.Construction.Cancel(RefitItem(Homeworld));

        Assert.IsTrue(OnPlanet(Homeworld, squad), "the squad is back on the colony");
        Assert.AreSame(Enemy, squad.Loyalty, "on its new owner's side, as an absorbed empire's squads are");
    }

    [TestMethod]
    public void SquadsOnAColonyWithEnemyTroopsOrOneThatCannotTrainSquadsKeepTheirMarkAndRefitLater()
    {
        Troop squad = Squad(Rifles, Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop("Space Marine", Enemy, out Troop invader));
        Homeworld.AddTroop(invader);
        Planet outpost = NoBarracks();
        Troop far = Squad(Rifles, outpost);

        Refit(squad, far);

        Assert.IsTrue(OnPlanet(Homeworld, squad) && OnPlanet(outpost, far), "neither leaves its planet");
        Assert.IsNull(RefitItem(Homeworld));
        Assert.IsNull(RefitItem(outpost));
        AssertEqual(Plasmas.Name, squad.RefitTo, "the marks stay");
        AssertEqual(Plasmas.Name, far.RefitTo);

        Homeworld.Troops.TryRemoveTroop(invader);
        Player.StartMarkedRefits();
        Assert.AreSame(squad, RefitItem(Homeworld)?.RefitTroop, "it refits once the enemy is gone");
    }

    [TestMethod]
    public void TheEmpiresTurnStartsTheRefitsOfMarkedSquads()
    {
        AddDummyPlanetToEmpire(new Vector2(-400_000), Enemy);
        Troop squad = Squad(Rifles, Homeworld);
        Player.SetRefitMarks(new[] { squad }, Empty<Troop>.Array, Plasmas.Name);
        Assert.IsTrue(OnPlanet(Homeworld, squad), "setup: marked, not yet refitting");

        Assert.IsTrue(Player.Update(UState, new FixedSimTime(UState.P.TurnTimer + 1f)), "setup: the empire's turn ran");

        Assert.IsFalse(OnPlanet(Homeworld, squad), "the marked squad left the colony");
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
        Assert.IsFalse(OnPlanet(Homeworld, squad), "the squad is not put back");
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
    public void ARefitGoesOnWhenEnemiesLandAndLaunchesToRebaseWithNoRoomLeft()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 2);
        Refit(squad);
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        while (Homeworld.RoomForSquads(Player) > 0)
            Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.AreEqual(0, Homeworld.RoomForSquads(Player), "setup: no room left for the squad");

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
        Assert.IsFalse(home.Troops.GetTroopsOf(loaded.UState.Player).Any(), "off the colony");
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
        Homeworld.AddTroop(tank);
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

            CollectionAssert.AreEqual(new[] { "Space Marine", "Space Marine Basic", "TEST_Plasmas, earlier gear", "TEST_Rifles" },
                                      rows.Select(r => r.ShownName).ToArray(),
                                      "one type, its designs by name; the squad on the design and the vehicle are left out");
            ArmoryRefitScreen.RefitRow type = rows[0];
            ArmoryRefitScreen.RefitRow rifles = rows[3];
            Assert.IsTrue(type.IsType && !rifles.IsType);
            AssertEqual(6, type.Squads.Count);
            AssertEqual(5, type.Now);
            AssertEqual(1, type.Later);
            AssertEqual(4, rifles.Squads.Count);
            AssertEqual(3, rifles.Now, "on the homeworld, and aboard an idle ship");
            AssertEqual(1, rifles.Later, "on a colony that cannot train squads");
            Assert.IsFalse(rows.Any(r => r.Ticked), "nothing marked yet");

            popup.ToggleForTesting(rows[1]);
            popup.ToggleForTesting(rows[2]);
            Assert.IsFalse(type.Ticked, "a type is ticked when all its designs are");
            popup.ToggleForTesting(rifles);
            Assert.IsTrue(type.Ticked, "and then it is");
            popup.ToggleForTesting(rows[1]);
            popup.ToggleForTesting(rows[2]);
            popup.TotalsForTesting(out int now, out int later, out float cost);
            AssertEqual(3, now);
            AssertEqual(1, later);
            AssertEqual(0.01f, Player.TroopRefitCost(a, Plasmas) + Player.TroopRefitCost(b, Plasmas) + Player.TroopRefitCost(aboard, Plasmas), cost,
                        "the cost of refitting now");
            AssertEqual(string.Format(Localizer.Token(GameText.RefitTotals), 3, 1, cost.String(0)), popup.TotalsTextForTesting,
                        "the totals line follows the ticks");

            popup.ToggleForTesting(type);
            Assert.IsTrue(rows.All(r => r.Ticked), "ticking the type ticks all its designs");
            popup.ToggleForTesting(type);
            Assert.IsFalse(rows.Any(r => r.Ticked));
            popup.ToggleForTesting(rifles);

            popup.RefitForTesting();
            Universe.InvokePendingSimThreadActions();

            Assert.IsTrue(!OnPlanet(Homeworld, a) && !OnPlanet(Homeworld, b), "the ticked squads that can refit now leave");
            AssertEqual(2, Homeworld.ConstructionQueue.Count(q => q.RefitTroop != null));
            Assert.IsTrue(OnPlanet(outpost, far) && far.RefitTo == Plasmas.Name, "the one that must wait keeps its mark");
            Assert.IsTrue(transport.GetOurTroops().ContainsRef(aboard) && aboard.RefitTo == Plasmas.Name, "the one aboard a ship keeps its mark");
            Assert.IsNotNull(Trip(transport), "while its idle ship sets off with it");
            Assert.IsTrue(OnPlanet(Homeworld, premade) && premade.RefitTo == null, "the unticked are left alone");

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

    void AcceptTheMessage()
    {
        Game.Tick();
        MessageBoxScreen box = Game.Manager.Screens.OfType<MessageBoxScreen>().Last();
        box.Accepted?.Invoke();
        Game.Manager.RemoveScreen(box);
    }

    [TestMethod]
    public void SavingADesignRepricesItsQueuedSquadsAndRefitsButOneWithSquadsQueuedIsNotDeleted()
    {
        AssertEqual("", Player.PlanetsBuildingTroopDesign(Rifles.Name), "setup: none queued");
        Homeworld.Construction.Enqueue(Rifles, Rifles.Name, QueueItemType.Troop);
        QueueItem fresh = Homeworld.ConstructionQueue.Single(q => q.isTroop && q.RefitTroop == null);
        Troop squad = Squad(Rifles, Homeworld);
        Refit(squad);
        QueueItem refit = RefitItem(Homeworld);
        AssertEqual(Homeworld.Name, Player.PlanetsBuildingTroopDesign(Rifles.Name), "a squad of it in a queue");
        AssertEqual(Homeworld.Name, Player.PlanetsBuildingTroopDesign(Plasmas.Name.ToLower()), "a squad refitting to it, named in any case");

        var armory = new ArmoryScreen(Universe, null);
        try
        {
            armory.LoadContent();
            TroopDesign dearer = SaveOver(armory, Rifles.Name, Plasma);
            Assert.IsTrue(Player.TroopDesignActualCost(dearer) > Player.TroopDesignActualCost(Rifles), "setup: it costs more now");
            AssertEqual(0.01f, Player.TroopDesignActualCost(dearer), fresh.Cost, "a queued squad of it costs what it is now built as (3293)");

            TroopDesign cheaper = SaveOver(armory, Plasmas.Name, Rifle);
            Assert.IsTrue(Player.TroopRefitCost(squad, cheaper) < Player.TroopRefitCost(squad, Plasmas), "setup: refitting to it costs less now");
            AssertEqual(0.01f, Player.TroopRefitCost(squad, cheaper), refit.Cost, "and so does a refit to it");

            var load = new ArmoryLoadScreen(armory);
            load.LoadContent();
            MethodInfo promptDelete = typeof(ArmoryLoadScreen).GetMethod("PromptDelete", Private);
            promptDelete.Invoke(load, new object[] { cheaper });
            AcceptTheMessage();
            Assert.IsTrue(ResourceManager.GetTroopDesign(Plasmas.Name, out _), "a design with a squad refitting to it is not deleted");
            Homeworld.Construction.Cancel(refit);
            promptDelete.Invoke(load, new object[] { cheaper });
            AcceptTheMessage();
            Assert.IsFalse(ResourceManager.GetTroopDesign(Plasmas.Name, out _), "with none, it is once the player agrees");
        }
        finally
        {
            armory.Dispose();
        }
    }

    TroopDesign SaveOver(ArmoryScreen armory, string name, string weapon)
    {
        Assert.IsTrue(ResourceManager.GetTroopDesign(name, out TroopDesign current), $"setup: {name}");
        armory.Edit(current);
        armory.Editor.Put(LoadoutKind.Weapons, 0, weapon);
        var save = new ArmorySaveScreen(armory);
        save.LoadContent();
        typeof(ArmorySaveScreen).GetMethod("TrySave", Private).Invoke(save, null);
        AcceptTheMessage();
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(ResourceManager.GetTroopDesign(name, out TroopDesign saved) && saved.WeaponOf(0) == weapon, $"setup: {name} is saved over");
        return saved;
    }

    [TestMethod]
    public void AStationsSquadsRefitWhereTheyAreDoneSoonestCountingTheirShuttlesTrip()
    {
        Planet outpost = NoBarracks();
        Planet far = AddHomeWorldToEmpire(new Vector2(650_000), Player);
        Troop a = Loose(Rifles);
        Ship station = Station(outpost, a);
        Mark(a);
        Assert.IsTrue(station.Position.Distance(Homeworld.Position) < station.Position.Distance(far.Position),
                      "setup: the other colony is farther from the station");

        Homeworld.ProdHere = 0f;
        far.ProdHere = 1_000_000f;
        Assert.AreSame(far, Player.SquadRefitColonyFor(station, travelBack: true, needsRoom: true),
                       "the farther one, with the production at hand, by the shuttles' trip and not the station's own speed (3147 A)");

        Homeworld.ProdHere = 1_000_000f;
        Assert.AreSame(Homeworld, Player.SquadRefitColonyFor(station, travelBack: true, needsRoom: true),
                       "with the refit paid from storage at both, the nearer");

        float trip = Player.SquadTripTurns(station, far);
        Player.data.FTLModifier *= 4f;
        Assert.IsTrue(Player.SquadTripTurns(station, far) < trip * 0.5f, "its empire's faster shuttles make the trip shorter");
    }

    [TestMethod]
    public void AStationsSquadRefittingOnAColonyLetsItsGarrisonTrainButTheColonysOwnSquadDoesNot()
    {
        Planet outpost = NoBarracks();
        Ship station = Station(outpost);
        Troop visitor = OnColonyFromStation(station, Homeworld, marked: true);
        for (int i = 0; i < 3 && RefitItem(Homeworld)?.RefitTroop != visitor; ++i)
            Player.StartMarkedRefits();
        Assert.AreSame(visitor, RefitItem(Homeworld)?.RefitTroop, "setup: the station's squad refits on the colony");
        Assert.IsFalse(Homeworld.TroopsInTheWorks, "a squad that flies back to its station is no troop of the colony's");

        Homeworld.AutoBuildTroops = true;
        Homeworld.GarrisonSize = Homeworld.Troops.Count + 2;
        Homeworld.BuildTroops();
        Assert.IsTrue(Homeworld.ConstructionQueue.Any(q => q.isTroop && q.RefitTroop == null), "so its garrison trains one (3161)");

        Refit(Squad(Rifles, Homeworld));
        AssertEqual(1, Homeworld.ConstructionQueue.Count(q => q.RefitTroop != null && q.TroopStaysHere), "setup: the colony's own squad refits");
        AssertEqual(2, Homeworld.NumTroopsInTheWorks, "and counts, as it comes back to the colony");
    }

    [TestMethod]
    public void ASquadRefittingInTheQueueMovesWithTheStrengthBonus()
    {
        Troop squad = Squad(Rifles, Homeworld, level: 3);
        squad.DamageUnits(1f);
        float maxBefore = squad.MaxHP;
        float before = squad.HP;
        Assert.IsTrue(before < maxBefore, "setup: a wounded squad");
        Refit(squad);
        Assert.AreSame(squad, RefitItem(Homeworld)?.RefitTroop, "setup: it refits");

        Player.AddGroundCombatModifier(0.5f);

        Assert.IsTrue(squad.MaxHP > maxBefore, "setup: the bonus raised its max");
        AssertEqual(0.001f, before + squad.MaxHP - maxBefore, squad.HP, "its HP moved by as much as its max, should its refit be cancelled");
    }

    Troop Loose(TroopDesign design, int level = 0)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: the squad");
        squad.Level = level;
        return squad;
    }

    Ship Transport(Vector2 at, params Troop[] squads)
    {
        Ship ship = SpawnShip(Carrier, Player, at);
        ship.KillAllTroops();
        foreach (Troop squad in squads)
            squad.LandOnShip(ship);
        UState.Objects.UpdateLists();
        Assert.IsTrue(ship.TroopCapacity >= squads.Length && ship.TroopCount == squads.Length, "setup: the squads are aboard");
        return ship;
    }

    RefitShipSquads Trip(Ship ship) => Player.AI.FindGoal(g => g is RefitShipSquads r && r.OldShip == ship) as RefitShipSquads;

    static bool Orbits(Ship ship, Planet planet)
        => ship.AI.OrderQueue.ToArray().Any(o => o.Plan == ShipAI.Plan.Orbit && o.TargetPlanet == planet);

    void Mark(params Troop[] squads) => Player.SetRefitMarks(squads, Empty<Troop>.Array, Plasmas.Name);

    RefitShipSquads InOrbitWithSquadsHanded(Ship ship)
    {
        Player.StartMarkedRefits();
        RefitShipSquads trip = Trip(ship);
        Assert.IsNotNull(trip, "setup: the ship sets off");
        RunSimWhile((120, fatal: true), () => !ship.IsOrbiting(trip.PlanetBuildingAt));
        trip.Evaluate();
        Assert.IsTrue(trip.TakesSquadsBack, "setup: the ship waits in orbit");
        return trip;
    }

    Ship Station(Planet tether, params Troop[] squads)
    {
        Ship station = SpawnShip(Draug, Player, tether.Position + new Vector2(2000, 0));
        station.TetherToPlanet(tether);
        station.KillAllTroops();
        foreach (Troop squad in squads)
            squad.LandOnShip(station);
        UState.Objects.UpdateLists();
        Assert.IsTrue(station.IsPlatformOrStation && station.TroopCapacity >= squads.Length, "setup: a station with room for the squads");
        return station;
    }

    Troop OnColonyFromStation(Ship station, Planet planet, bool marked)
    {
        Troop squad = Squad(Rifles, planet);
        squad.RefitHome = station;
        if (marked)
            Mark(squad);
        return squad;
    }

    [TestMethod]
    public void AnUntickedSquadThatLandedFliesBackToItsStationUnrefitted()
    {
        Ship station = Station(NoBarracks());
        Troop squad = OnColonyFromStation(station, Homeworld, marked: false);

        Player.StartMarkedRefits();

        Assert.IsFalse(OnPlanet(Homeworld, squad), "it leaves the colony");
        Assert.IsTrue(squad.HostShip?.AI.EscortTarget == station && squad.Design == Rifles.Name, "for its station, as it was");
        Assert.AreSame(station, squad.RefitHome, "still the station's until it is aboard");
        Assert.IsNull(RefitItem(Homeworld));
    }

    [TestMethod]
    public void ASquadThatJustLandedWaitsATurnToFlyHomeAndOneWithNoRoomHomeStays()
    {
        Ship station = Station(NoBarracks());
        Troop squad = OnColonyFromStation(station, Homeworld, marked: false);
        squad.LandedThisTurn = true;

        Player.StartMarkedRefits();
        Assert.IsTrue(OnPlanet(Homeworld, squad) && squad.RefitHome == station, "landed this turn, it goes home next turn");

        for (int i = 0; i < station.TroopCapacity; ++i)
            Loose(Rifles).LandOnShip(station);
        squad.LandedThisTurn = false;
        Player.StartMarkedRefits();
        Assert.IsTrue(OnPlanet(Homeworld, squad) && squad.RefitHome == null, "with no room at its station it stays on the colony");
    }

    [TestMethod]
    public void ASquadAboardAShuttleWhoseStationIsGoneIsNoLongerBoundForIt()
    {
        Ship station = Station(NoBarracks());
        Troop squad = Loose(Rifles);
        Ship shuttle = Transport(Homeworld.Position + new Vector2(5000, 0), squad);
        squad.RefitHome = station;
        station.QueueTotalRemoval();

        Player.StartMarkedRefits();

        Assert.IsNull(squad.RefitHome);
        Assert.IsFalse(shuttle.OnSquadRefitTrip);
    }

    [TestMethod]
    public void ASquadWhoseStationIsGoneIsNoLongerBoundForIt()
    {
        Ship station = Station(NoBarracks());
        Troop squad = OnColonyFromStation(station, NoBarracks(), marked: true);
        station.QueueTotalRemoval();
        Assert.IsFalse(station.Active, "setup: the station is gone");

        Player.StartMarkedRefits();

        Assert.IsNull(squad.RefitHome, "no ship gone is kept, nor saved");
    }

    [TestMethod]
    public void ASquadOnAColonyThatCannotTrainSquadsFliesBackToItsStation()
    {
        Ship station = Station(NoBarracks());
        Planet outpost = NoBarracks();
        Troop squad = OnColonyFromStation(station, outpost, marked: true);

        Player.StartMarkedRefits();

        Assert.IsTrue(squad.HostShip?.AI.EscortTarget == station, "it cannot be refit there, so it goes back to the station");
        AssertEqual(Plasmas.Name, squad.RefitTo, "keeping its mark");
    }

    [TestMethod]
    public void AStationSendsNoMoreSquadsThanTheColonyHasRoomFor()
    {
        Troop a = Loose(Rifles);
        Troop b = Loose(Rifles);
        Ship station = Station(NoBarracks(), a, b);
        Mark(a, b);
        while (Homeworld.RoomForSquads(Player) > 1)
            Squad(Rifles, Homeworld);

        Player.StartMarkedRefits();

        AssertEqual(1, station.TroopCount, "one squad waits aboard for room");
    }

    [TestMethod]
    public void AStationTetheredToItsColonyWaitsWhileEnemyTroopsAreThere()
    {
        Troop a = Loose(Rifles);
        Ship station = Station(Homeworld, a);
        Mark(a);
        AddHomeWorldToEmpire(new Vector2(500_000), Player);
        Assert.IsTrue(ResourceManager.TryCreateTroop("Space Marine", Enemy, out Troop invader));
        Homeworld.AddTroop(invader);

        Player.StartMarkedRefits();

        Assert.IsNull(Trip(station), "no refit at the colony while it is invaded");
        Assert.IsTrue(station.GetOurTroops().ContainsRef(a), "nor is the squad sent to another colony");
        Assert.IsFalse(Player.SquadsForRefit(Plasmas).Single(s => s.Squad == a).Now, "later");
    }

    [TestMethod]
    public void AStationsSquadAwayAndTheRoomItHoldsAreSaved()
    {
        Troop a = Loose(Rifles);
        Ship station = Station(NoBarracks(), a);
        Mark(a);
        Player.StartMarkedRefits();
        UState.Objects.UpdateLists();
        Assert.IsTrue(station.OnSquadRefitTrip && a.RefitHome == station, "setup: the squad is away");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.TroopRefitStation", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Empire player = loaded.UState.Player;
        Ship loadedStation = player.OwnedShips.Single(s => s.Id == station.Id);
        Troop away = player.OwnedShips.Single(s => s.Id == a.HostShip.Id).GetOurTroops().Single();
        Assert.AreSame(loadedStation, away.RefitHome, "the squad is still the station's");
        Assert.IsTrue(loadedStation.OnSquadRefitTrip, "which still holds its room");
    }

    [TestMethod]
    public void AShipWaitingForItsSquadsAsksForNoTroopsAndTheTripsEndLetsItAskAgain()
    {
        Troop a = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        Mark(a);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);
        ship.Carrier.SetSendTroopsToShip(true);

        Assert.AreNotEqual(ResupplyReason.LowTroops, ship.Supply.Resupply(), "its empty room is held for its own squads");

        FinishQueue(Homeworld);
        trip.Evaluate();
        Assert.IsFalse(ship.OnSquadRefitTrip, "once the trip is over the ship is supplied as before");
        ship.AI.SetPriorityOrder(false);
        AssertEqual(ResupplyReason.LowTroops, ship.Supply.Resupply(), "and asks for troops to fill its room again");
    }

    [TestMethod]
    public void AShipFlyingToOrbitAPlanetIsNotIdle()
    {
        Troop a = Loose(Rifles);
        Planet far = AddDummyPlanet(new Vector2(700_000));
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        ship.AI.OrderToOrbit(far, clearOrders: true);
        Assert.AreEqual(AIState.Orbit, ship.AI.State, "setup: an orbit order sets the state at once");

        Assert.IsFalse(Empire.ShipTakesSquadsNow(ship), "it is still on its way");
    }

    [TestMethod]
    public void AFightInOrbitDoesNotEndTheTripAndASquadDoneWhileItsShipIsAwayFliesUpToIt()
    {
        Troop a = Loose(Rifles);
        Troop b = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a, b);
        Mark(a, b);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);

        ship.AI.ChangeAIState(AIState.Combat);
        trip.Evaluate();
        Assert.IsTrue(Player.AI.HasGoal(trip) && trip.TakesSquadsBack, "a fight is not an order: the trip goes on");

        UState.Debug = true;
        Homeworld.Construction.RushProduction(0, 100_000, rushButton: true);
        Assert.AreEqual(1, ship.TroopCount, "the first one boards it in orbit");

        ship.Position = Homeworld.Position + new Vector2(40_000, 0);
        RunSimWhile((1, fatal: false), () => ship.IsOrbiting(Homeworld));
        Homeworld.Construction.RushProduction(0, 100_000, rushButton: true);
        UState.Debug = false;
        UState.Objects.UpdateLists();
        Ship shuttle = Player.OwnedShips.Single(s => s != ship && s.HasOurTroops);
        Assert.IsTrue(shuttle.GetOurTroops()[0].Design == Plasmas.Name && shuttle.AI.EscortTarget == ship || shuttle.AI.OrderQueue.ToArray().Any(o => o.TargetShip == ship),
                      "the second flies up to the ship, which is away fighting");
        trip.Evaluate();
        Player.StartMarkedRefits();
        Assert.IsTrue(ship.OnSquadRefitTrip, "the ship holds its room until that squad is aboard");
    }

    [TestMethod]
    public void TheShipGoesBackWhenItsColonyIsLostWhileItWaits()
    {
        Troop a = Loose(Rifles);
        Vector2 start = Homeworld.Position + new Vector2(3000, 0);
        Ship ship = Transport(start, a);
        Mark(a);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);

        Homeworld.ChangeOwnerByInvasion(Enemy, Homeworld.Level);
        trip.Evaluate();

        Assert.IsFalse(Player.AI.HasGoal(trip));
        Assert.IsTrue(ship.AI.OrderQueue.ToArray().Any(o => o.MovePosition.InRadius(start, 10f)), "it heads back to where it left from");
    }

    [TestMethod]
    public void AStationTetheredToAColonyThatTrainsSquadsRefitsThemThereWithoutMoving()
    {
        Troop a = Loose(Rifles, 3);
        Ship station = Station(Homeworld, a);
        Mark(a);

        Player.StartMarkedRefits();
        RefitShipSquads trip = Trip(station);
        Assert.IsNotNull(trip, "the station's trip");
        Assert.AreSame(Homeworld, trip.PlanetBuildingAt);
        trip.Evaluate();
        AssertEqual(0, station.TroopCount, "its squad goes to the colony's queue at once");
        Assert.IsTrue(station.OnSquadRefitTrip, "and it holds the room");

        FinishQueue(Homeworld);
        Troop back = station.GetOurTroops().Single();
        Assert.IsTrue(back.Design == Plasmas.Name && back.Level == 3, "refit, it comes back aboard");
    }

    [TestMethod]
    public void AStationAwayFromAColonyThatTrainsSquadsSendsThemInShuttlesAndTheyFlyBackRefit()
    {
        Planet outpost = NoBarracks();
        Troop a = Loose(Rifles, 3);
        Ship station = Station(outpost, a);
        Mark(a);

        Player.StartMarkedRefits();

        Assert.IsNull(Trip(station), "a station cannot fly to the colony");
        AssertEqual(0, station.TroopCount, "its squad left it");
        Assert.AreSame(station, a.RefitHome, "for a refit, to come back to it");
        Ship shuttle = a.HostShip;
        Assert.IsTrue(shuttle != null && shuttle != station && shuttle.AI.OrderQueue.ToArray().Any(o => o.TargetPlanet == Homeworld),
                      "in a shuttle bound for the colony that trains squads");
        UState.Objects.UpdateLists();
        Player.StartMarkedRefits();
        Assert.IsTrue(station.OnSquadRefitTrip, "the station holds its room while the squad is away");

        a.LandOnShip(station);
        a.RefitHome = station;
        station.RemoveAnyTroop(a);
        a.SetShip(null);
        Homeworld.AddTroop(a);
        Player.StartMarkedRefits();
        Assert.IsTrue(station.OnSquadRefitTrip, "landed on the colony, it is still the station's");
        Player.StartMarkedRefits();
        Assert.IsTrue(RefitItem(Homeworld)?.RefitTroop == a && station.OnSquadRefitTrip, "and in its queue");
        FinishQueue(Homeworld);
        UState.Objects.UpdateLists();
        Ship back = Player.OwnedShips.Single(s => s != station && s != shuttle && s.HasOurTroops);
        Troop refit = back.GetOurTroops().Single();
        Assert.IsTrue(refit.Design == Plasmas.Name && refit.Level == 3, "landed and refit at the colony");
        Assert.IsTrue(back.AI.OrderQueue.ToArray().Any(o => o.TargetShip == station) || back.AI.EscortTarget == station,
                      "it flies back to its station");

        Player.StartMarkedRefits();
        Assert.IsTrue(station.OnSquadRefitTrip, "the station holds its room until the squad is back");
        Ship other = Transport(Homeworld.Position + new Vector2(5000, 0));
        refit.LandOnShip(other);
        Player.StartMarkedRefits();
        Assert.IsFalse(station.OnSquadRefitTrip, "a squad that boards another ship is no longer the station's, which is supplied as before");
    }

    [TestMethod]
    public void AnIdleShipTakesItsMarkedSquadsToAColonyThatTrainsSquadsOnceAtATime()
    {
        Troop a = Loose(Rifles, 2);
        Troop b = Loose(Rifles, 5);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a, b);
        AddHomeWorldToEmpire(new Vector2(900_000), Player);
        Assert.IsTrue(Empire.ShipTakesSquadsNow(ship), "setup: an idle ship");
        Mark(a, b);

        Player.StartMarkedRefits();

        RefitShipSquads trip = Trip(ship);
        Assert.IsNotNull(trip, "the ship sets off");
        Assert.AreSame(Homeworld, trip.PlanetBuildingAt, "for the colony where the refit is done soonest");
        Assert.IsTrue(Orbits(ship, Homeworld), "ordered into its orbit");
        trip.Evaluate();
        Assert.IsTrue(ship.TroopCount == 2 && RefitItem(Homeworld) == null, "its squads stay aboard until it is in orbit");
        Player.StartMarkedRefits();
        Assert.AreEqual(1, Player.AI.CountGoals(g => g is RefitShipSquads), "one trip per ship");
    }

    [TestMethod]
    public void TheColonyChosenIsTheOneWhereTheRefitIsDoneSoonestCountingTheTripThereAndBack()
    {
        Planet other = AddHomeWorldToEmpire(new Vector2(260_000), Player);
        Troop a = Loose(Rifles);
        Ship ship = Transport(other.Position + new Vector2(30_000, 30_000), a);
        Mark(a);
        Homeworld.ProdHere = 1_000_000f;
        other.ProdHere = 1_000_000f;
        Assert.IsTrue(ship.GetAstrogateTimeTo(other) < ship.GetAstrogateTimeTo(Homeworld), "setup: the other colony is the quicker to reach");
        Assert.AreSame(other, Player.SquadRefitColonyFor(ship, travelBack: true), "with the refit paid from storage at both, the nearer");

        other.ProdHere = 0f;
        float slower = Player.TroopRefitCost(a, Plasmas) / Math.Max(other.CurrentProductionToQueue, 0.01f);
        float extraTrip = (ship.GetAstrogateTimeTo(Homeworld) - ship.GetAstrogateTimeTo(other)) * 2f;
        Assert.IsTrue(slower > extraTrip, "setup: building it at the nearer takes longer than the longer trip");
        Assert.AreSame(Homeworld, Player.SquadRefitColonyFor(ship, travelBack: true), "the farther one, with the production at hand");

        Homeworld.Quarantine = true;
        Assert.AreSame(other, Player.SquadRefitColonyFor(ship, travelBack: true), "never a colony that is not safe");
    }

    [TestMethod]
    public void AShipBusyWithAnOrderOrInCombatWaitsAndItsSquadsCountAsLater()
    {
        Troop a = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        Mark(a);
        ship.AI.OrderMoveTo(Homeworld.Position + new Vector2(200_000, 0), Vectors.Up);
        Assert.IsFalse(Empire.ShipTakesSquadsNow(ship), "setup: busy");

        Player.StartMarkedRefits();
        Assert.IsNull(Trip(ship), "a ship with orders of its own keeps them");
        Assert.IsFalse(Player.SquadsForRefit(Plasmas).Single(s => s.Squad == a).Now, "later");

        ship.AI.OrderAwaitOrders();
        ship.InCombat = true;
        Player.StartMarkedRefits();
        Assert.IsNull(Trip(ship), "nor does a ship in combat go");

        ship.InCombat = false;
        Assert.IsTrue(Player.SquadsForRefit(Plasmas).Single(s => s.Squad == a).Now, "an idle one counts as now");
        Player.StartMarkedRefits();
        Assert.IsNotNull(Trip(ship), "and goes");
    }

    [TestMethod]
    public void AShipOfAFleetWithATaskWaitsAndOneOfAnIdleFleetGoes()
    {
        Troop a = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        Mark(a);
        Fleet fleet = Player.CreateFleet(1, null);
        fleet.AddShip(ship);
        ship.AI.OrderHoldPosition();
        fleet.FleetTask = MilitaryTask.CreateGuardTask(Player, Homeworld);

        Player.StartMarkedRefits();
        Assert.IsNull(Trip(ship), "the fleet keeps its ships until its task ends");

        fleet.FleetTask = null;
        Player.StartMarkedRefits();
        Assert.IsNotNull(Trip(ship), "an idle fleet's ship goes");
    }

    [TestMethod]
    public void InOrbitTheSquadsGoToTheQueueTheShipHoldsTheirRoomAndTakesThemBackThenReturns()
    {
        Troop a = Loose(Rifles, 2);
        Troop b = Loose(Rifles, 5);
        Vector2 start = Homeworld.Position + new Vector2(3000, 0);
        Ship ship = Transport(start, a, b);
        Mark(a, b);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);

        AssertEqual(0, ship.TroopCount, "the squads left the ship");
        AssertEqual(2, Homeworld.ConstructionQueue.Count(q => q.RefitTroop != null && q.Goal == trip), "for the colony's queue");

        Troop spare = Squad(Rifles, Homeworld);
        Homeworld.GarrisonSize = 0;
        Assert.IsTrue(Homeworld.NumTroopsCanLaunch > 0, "setup: a squad the colony could load on the ship");
        if (!Homeworld.System.ShipList.ContainsRef(ship))
            Homeworld.System.ShipList.Add(ship);
        Assert.IsTrue(trip.TakesSquadsBack, "setup: the ship waits in the colony's orbit");
        Homeworld.GeodeticManager.AffectNearbyShips();
        Assert.IsTrue(OnPlanet(Homeworld, spare), "the ship keeps its room for its own squads");

        FinishQueue(Homeworld);

        Troop[] aboard = ship.GetOurTroops().ToArray();
        AssertEqual(2, aboard.Length, "refit, they board it again");
        Assert.IsTrue(aboard.All(t => t.Design == Plasmas.Name), "in the new gear");
        CollectionAssert.AreEquivalent(new[] { 2, 5 }, aboard.Select(t => t.Level).ToArray(), "with their levels");

        trip.Evaluate();
        Assert.IsFalse(Player.AI.HasGoal(trip), "the trip is over");
        Assert.IsTrue(ship.AI.OrderQueue.ToArray().Any(o => o.MovePosition.InRadius(start, 10f)), "and the ship heads back to where it left from");
    }

    TroopDesign Tanks()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        TroopDesign tanks = Marines("TEST_Tanks", Cannon, body: "Spider Tank");
        Assert.IsTrue(Player.CanBuildTroopDesign(tanks), "setup: the player can build the vehicle design");
        return tanks;
    }

    Troop Tank()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop("Spider Tank", Player, out Troop tank), "setup: a vehicle squad");
        return tank;
    }

    void TakeTheTroopBays(Ship ship)
    {
        Assert.IsTrue(ship.Carrier.HasTroopBays, "setup: a ship with troop bays");
        while (ship.HasFreeTroopBay)
            Tank().LandOnShip(ship);
        Assert.IsTrue(ship.TroopCount < ship.TroopCapacity, "setup: other vehicle squads take its troop bays, leaving room");
    }

    [TestMethod]
    public void ARefitVehicleSquadWhoseWaitingShipsTroopBaysWereTakenStaysOnTheColony()
    {
        TroopDesign tanks = Tanks();
        Troop tank = Tank();
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), tank);
        Player.SetRefitMarks(new[] { tank }, Empty<Troop>.Array, tanks.Name);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);
        AssertEqual(0, ship.TroopCount, "setup: the vehicle squad left the ship for the colony's queue");
        TakeTheTroopBays(ship);
        int aboard = ship.TroopCount;
        Assert.IsTrue(trip.ShipNear, "setup: the ship waits near the colony");

        FinishQueue(Homeworld);

        AssertEqual(aboard, ship.TroopCount, "refit, it does not board the ship");
        Assert.IsTrue(Homeworld.Troops.GetTroopsOf(Player).Any(t => t.Design == tanks.Name), "it lands on the colony");
    }

    [TestMethod]
    public void ARefitVehicleSquadWhoseHomeShipsTroopBaysWereTakenStaysOnTheColony()
    {
        TroopDesign tanks = Tanks();
        Ship home = Transport(Homeworld.Position + new Vector2(30_000, 0));
        Troop tank = Tank();
        Homeworld.AddTroop(tank);
        tank.RefitHome = home;
        Player.SetRefitMarks(new[] { tank }, Empty<Troop>.Array, tanks.Name);
        Player.StartMarkedRefits();
        Assert.IsTrue(RefitItem(Homeworld)?.RefitTroop?.RefitHome == home, "setup: it refits on the colony, bound for its home");
        TakeTheTroopBays(home);

        FinishQueue(Homeworld);

        Assert.IsTrue(Homeworld.Troops.GetTroopsOf(Player).Any(t => t.Design == tanks.Name), "refit, it lands on the colony, not sent home");
    }

    [TestMethod]
    public void NewOrdersEndTheTripAndSquadsAlreadyRefittingStayOnTheColony()
    {
        Troop a = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        Mark(a);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);

        ship.AI.OrderMoveTo(Homeworld.Position + new Vector2(100_000, 0), Vectors.Up);
        trip.Evaluate();
        Assert.IsFalse(Player.AI.HasGoal(trip), "the trip ends");
        Assert.IsNull(RefitItem(Homeworld).Goal, "the refit goes on for the colony");

        FinishQueue(Homeworld);
        AssertEqual(0, ship.TroopCount);
        Assert.IsTrue(Homeworld.Troops.GetTroopsOf(Player).Any(t => t.Design == Plasmas.Name), "the refit squad lands on the colony");
    }

    [TestMethod]
    public void NewOrdersBeforeTheShipArrivesEndTheTripWithItsSquadsAboardAndMarked()
    {
        Troop a = Loose(Rifles);
        Ship ship = Transport(Homeworld.Position + new Vector2(30_000, 0), a);
        Mark(a);
        Player.StartMarkedRefits();
        RefitShipSquads trip = Trip(ship);

        ship.AI.OrderMoveTo(Homeworld.Position + new Vector2(100_000, 0), Vectors.Up);
        trip.Evaluate();

        Assert.IsFalse(Player.AI.HasGoal(trip));
        Assert.IsTrue(ship.GetOurTroops().ContainsRef(a) && a.RefitTo == Plasmas.Name, "aboard, still marked");
        Assert.IsNull(RefitItem(Homeworld));
    }

    [TestMethod]
    public void ALoneTroopShipLandsItsMarkedSquadAtAColonyThatTrainsSquads()
    {
        Planet outpost = NoBarracks();
        Troop squad = Squad(Rifles, outpost);
        outpost.GarrisonSize = 0;
        Ship lone = squad.Launch(forceLaunch: true);
        Assert.IsNotNull(lone, "setup: launched in a troop ship");
        UState.Objects.UpdateLists();
        lone.AI.OrderAwaitOrders();
        Assert.IsTrue(lone.IsDefaultTroopShip && Empire.ShipTakesSquadsNow(lone), "setup: an idle lone troop ship");
        Mark(squad);

        Player.StartMarkedRefits();

        Assert.IsNull(Trip(lone), "no trip to wait in orbit");
        AssertEqual(AIState.Rebase, lone.AI.State, "it lands its squad");
        Assert.IsTrue(lone.AI.OrderQueue.ToArray().Any(o => o.TargetPlanet == Homeworld), "at the colony that trains squads");

        while (Homeworld.RoomForSquads(Player) > 0)
            Squad(Rifles, Homeworld);
        Assert.IsNull(Player.SquadRefitColonyFor(lone, travelBack: false, needsRoom: true), "never at a colony with no room");
    }

    [TestMethod]
    public void AShipsTripAndItsSquadsInTheQueueAreSaved()
    {
        Troop a = Loose(Rifles, 4);
        Ship ship = Transport(Homeworld.Position + new Vector2(3000, 0), a);
        Mark(a);
        RefitShipSquads trip = InOrbitWithSquadsHanded(ship);
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.TroopRefitTrip", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Empire player = loaded.UState.Player;
        var loadedTrip = player.AI.FindGoal(g => g is RefitShipSquads) as RefitShipSquads;
        Assert.IsNotNull(loadedTrip, "the trip");
        AssertEqual(ship.Id, loadedTrip.OldShip.Id, "with its ship");
        AssertEqual(1, loadedTrip.Step, "waiting for its squads");
        QueueItem item = loaded.UState.GetPlanet(Homeworld.Id).ConstructionQueue.Single(q => q.RefitTroop != null);
        Assert.AreSame(loadedTrip, item.Goal, "the queued squad still belongs to the trip");
        AssertEqual(4, item.RefitTroop.Level);

        loaded.UState.Debug = true;
        Planet home = loaded.UState.GetPlanet(Homeworld.Id);
        Ship lship = loadedTrip.OldShip;
        Assert.IsTrue(loadedTrip.TakesSquadsBack, "setup: the loaded ship still waits for its squad");
        home.Construction.RushProduction(0, 100_000, rushButton: true);
        loaded.UState.Objects.UpdateLists();
        Troop back = lship.GetOurTroops().SingleOrDefault()
                     ?? player.OwnedShips.Single(s => s != lship && s.HasOurTroops && s.AI.EscortTarget == lship).GetOurTroops().Single();
        Assert.IsTrue(back.Design == Plasmas.Name && back.Level == 4, "refit after the load, it goes back to its ship");
    }
}
