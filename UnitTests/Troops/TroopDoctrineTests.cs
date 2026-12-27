using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.GameScreens.Armory;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// The Troop Doctrine (3403-3410). A barracks module carries the Doctrine or a design named in the ship designer, which
/// is always used, even once obsolete, though the designer no longer lists an obsolete one (3403). A ship's Nth infantry
/// squad under the Doctrine takes infantry slot N and its vehicles for the troop bays the vehicle slots, starting over
/// after slot 5 (3406). Each slot holds a design or Balanced, Infantry or Vehicle automatic, which take the design
/// strongest against both, against soldiers, or against vehicles, by its reference fights, the armor of the enemy
/// vehicles the empire has fought standing in for its own at war (3405, 3768).
/// Execute marks the squads aboard that do not match for the squad refit and new ships follow it; squads on planets are
/// left as they are (3407). Research that changes what an automatic slot picks marks the squads for refit at once
/// (3408). The AI keeps the default slots and picks among bodies, each in its own design choice (3409). Auto garrison
/// trains the garrison's vehicle design while vehicles stay at or under their share, else its infantry design (3410).
/// The AI's troop planner trains by the same share over the squads on all its colonies and in their queues (3923).
/// A troop design named by a ship design or held in the Doctrine cannot be deleted (3404).
/// </summary>
[TestClass]
public class TroopDoctrineTests : StarDriveTest
{
    const string CarrierName = "TEST_Excalibur-Class Supercarrier";
    const string Marine = "Space Marine";
    const string Tank = "Spider Tank";
    const string Barracks = "MarineBarracks2x2";
    const string Bay = "TroopAssaultBay";
    const string Soft = "TEST_DocSoftGun";
    const string Hard = "TEST_DocHardGun";
    const string Even = "TEST_DocEvenGun";
    const string Many = "TEST_DocManyShots";
    const string Big = "TEST_DocBigShots";
    const string Balanced = Empire.BalancedAutomatic;
    const string Infantry = Empire.InfantryAutomatic;
    const string Vehicle = Empire.VehicleAutomatic;
    const string SavedShipDesign = "TEST_DocSavedCarrier";
    readonly Planet Home;

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public TroopDoctrineTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
        LoadStarterShips(CarrierName);
        CreateUniverseAndPlayerEmpire();
        Home = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop(Marine);
        Player.SetHeavyTeamsForTesting(0);
        Player.SetEnemyVehiclesForTesting(atWar: false, Empire.DefaultEnemyVehicleArmor);
        AddWeapon(Soft, soft: 6f, hard: 0f, delay: 1f);
        AddWeapon(Hard, soft: 2f, hard: 30f, delay: 1f);
        AddWeapon(Even, soft: 4f, hard: 27f, delay: 1f);
        AddWeapon(Many, soft: 0f, hard: 25f, delay: 0.25f);
        AddWeapon(Big, soft: 0f, hard: 50f, delay: 1f);
        Assert.IsTrue(Home.CanBuildInfantry, "setup: the player's homeworld trains squads");
    }

    [TestCleanup]
    public void RemoveTestContent()
    {
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        foreach (GameScreen screen in Universe.ScreenManager.Screens.ToArray())
            if (screen != Universe)
                Universe.ScreenManager.RemoveScreen(screen);
        foreach (string uid in new[] { Soft, Hard, Even, Many, Big })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_Doc")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.Ships.Delete(SavedShipDesign);
    }

    static void AddWeapon(string uid, float soft, float hard, float delay)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = soft, GroundDamageHard = hard, HitChance = 50f, FireDelay = delay, GroundCost = 2f,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Units,
        });
    }

    static TroopDesign AddDesign(string name, string body, string weapon = null, bool obsolete = false, TroopDesign wearing = null)
    {
        var design = new TroopDesign
        {
            Name = name, Troop = body, Weapons = weapon != null ? new[] { weapon } : ResourceManager.PremadeTroopDesign(body).Weapons,
            IsPlayerDesign = true, Obsolete = obsolete,
            Gear = wearing?.Gear ?? Empty<string>.Array,
            MoreGear = wearing?.MoreGear ?? Empty<string[]>.Array,
            Ranges = wearing?.Ranges ?? Empty<string>.Array,
        };
        ResourceManager.AddTroopDesignForTesting(design);
        return design;
    }

    static ShipDesign CarrierDesign(string name, string choice, int barracks, bool bays)
    {
        Assert.IsTrue(ResourceManager.Ships.GetDesign(CarrierName, out IShipDesign from), "setup: the carrier design");
        ShipDesign design = ((ShipDesign)from).GetClone(name);
        var slots = new Array<DesignSlot>();
        int kept = 0;
        foreach (DesignSlot slot in from.GetOrLoadDesignSlots())
        {
            if (slot.ModuleUID == Bay && !bays)
                continue;
            if (slot.ModuleUID == Barracks)
            {
                if (kept++ < barracks)
                    slots.Add(new DesignSlot(slot) { HangarShipUID = choice });
                continue;
            }
            slots.Add(slot);
        }
        design.SetDesignSlots(slots.ToArray(), updateRole: false);
        return design;
    }

    // the test carrier, 8 barracks and 2 troop bays, with its first barracks kept and set to the choice
    Ship Carrier(Empire owner, string choice = null, int barracks = 8, bool bays = true)
    {
        ShipDesign design = CarrierDesign($"{CarrierName} {choice} {barracks} {bays}", choice, barracks, bays);
        return SpawnShip(Ship.CreateNewShipTemplate(Empire.Void, design), owner, Home.Position + new Vector2(30_000));
    }

    static Troop[] Aboard(Ship ship) => ship.GetOurTroops().ToArray();

    static string[] Designs(Ship ship) => Aboard(ship).Select(t => t.Design).ToArray();

    void FinishQueue(Planet planet)
    {
        UState.Debug = true;
        for (int i = 0; i < 10 && planet.ConstructionQueue.Count > 0; ++i)
            planet.Construction.RushProduction(0, 100_000, rushButton: true);
        UState.Debug = false;
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Press(Vector2 at, bool right, System.Func<InputState, bool> handle)
    {
        try
        {
            MockInput.MousePos = at;
            Update();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    [TestMethod]
    public void TheDoctrineStartsWithTheBuildingSlotsDefaultsForBothColumnsAndBalancedGarrisonSlots()
    {
        TroopDoctrine doctrine = Player.CurrentDoctrine();
        string[] defaults = { Balanced, Infantry, Vehicle, Infantry, Vehicle };
        CollectionAssert.AreEqual(defaults, doctrine.Infantry, "infantry slots (3405)");
        CollectionAssert.AreEqual(defaults, doctrine.Vehicles, "vehicle slots");
        Assert.IsTrue(doctrine.GarrisonInfantry == Balanced && doctrine.GarrisonVehicles == Balanced, "the garrison's two slots");
        AssertEqual(25, doctrine.GarrisonVehiclePercent, "and a quarter vehicles");
        CollectionAssert.AreEqual(defaults, Enemy.CurrentDoctrine().Infantry, "the AI keeps the defaults (3409)");
    }

    [TestMethod]
    public void ANewShipsNthInfantrySquadTakesInfantrySlotNAndItsVehiclesForTheBaysTheVehicleSlots()
    {
        Player.UnlockEmpireTroop(Tank);
        string[] infantry = Enumerable.Range(1, 5).Select(i => AddDesign($"TEST_DocM{i}", Marine).Name).ToArray();
        string[] vehicles = Enumerable.Range(1, 5).Select(i => AddDesign($"TEST_DocT{i}", Tank).Name).ToArray();
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = infantry, Vehicles = vehicles });

        CollectionAssert.AreEqual(new[] { infantry[0], infantry[1], infantry[2], infantry[3], infantry[4], infantry[0], vehicles[0], vehicles[1] },
                                  Designs(Carrier(Player)),
                                  "8 squads and 2 bays: infantry slots 1 to 5 and 1 again, and vehicle slots 1 and 2 (3406)");
        CollectionAssert.AreEqual(new[] { infantry[0], infantry[1], infantry[2] }, Designs(Carrier(Player, barracks: 3, bays: false)),
                                  "no bays, no vehicles");
        CollectionAssert.AreEqual(new[] { "TEST_DocM3", "TEST_DocM3", "TEST_DocM3" }, Designs(Carrier(Player, "TEST_DocM3", barracks: 3)),
                                  "a design named in the designer is used instead");
    }

    [TestMethod]
    public void AnAutomaticSlotPicksTheDesignStrongestForItsFocus()
    {
        foreach (string uid in new[] { Soft, Hard, Even })
            Player.UnlockEmpireGroundWeapon(uid);
        TroopDesign automatic = Player.AutomaticTroopDesign(Marine);
        AddDesign("TEST_DocSoft", Marine, Soft, wearing: automatic);
        AddDesign("TEST_DocHard", Marine, Hard, wearing: automatic);
        AddDesign("TEST_DocEven", Marine, Even, wearing: automatic);

        AssertEqual(Soft, Player.DoctrinePick(Infantry, vehicles: false).WeaponOf(0), "Infantry: the most against soldiers");
        AssertEqual(Hard, Player.DoctrinePick(Vehicle, vehicles: false).WeaponOf(0), "Vehicle: the most against vehicles");
        AssertEqual(Even, Player.DoctrinePick(Balanced, vehicles: false).WeaponOf(0), "Balanced: the strongest weaker side (3405)");
        Player.DoctrineStrengths(Player.DoctrinePick(Balanced, vehicles: false), out float soldiers, out float vehicles);
        Assert.IsTrue(soldiers > 0f && vehicles > 0f, "rated by its reference fights against soldiers and against vehicles (3769)");
    }

    [TestMethod]
    public void TheVehicleFocusCountsTheArmorOfTheEnemyVehiclesFought()
    {
        Player.UnlockEmpireGroundWeapon(Many);
        Player.UnlockEmpireGroundWeapon(Big);
        AddDesign("TEST_DocMany", Marine, Many);
        AddDesign("TEST_DocBig", Marine, Big);
        AssertEqual(Many, Player.DoctrinePick(Vehicle, vehicles: false).WeaponOf(0), "before it has met any, the most damage through its own vehicles' armor");
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Vehicles, armor: 22f, resist: 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(Big, Player.DoctrinePick(Vehicle, vehicles: false).WeaponOf(0), "at war, the most through the armor of the vehicles met (3380, 3768)");
    }

    [TestMethod]
    public void ANamedDesignIsAlwaysUsedEvenObsoleteThoughTheDesignerNoLongerOffersIt()
    {
        TroopDesign old = AddDesign("TEST_DocOld", Marine, obsolete: true);
        Assert.IsTrue(Player.IsObsolete(old), "setup: obsolete");
        CollectionAssert.AreEqual(new[] { "TEST_DocOld", "TEST_DocOld", "TEST_DocOld" }, Designs(Carrier(Player, "TEST_DocOld", barracks: 3)),
                                  "a ship design naming it still gets it (3403)");
        Assert.IsFalse(TroopChoiceScrollList.Offers(old, Player, vehicles: true), "but the designer no longer lists it");
    }

    [TestMethod]
    public void ATroopDesignNamedByAShipDesignOrHeldInTheDoctrineCannotBeDeleted()
    {
        TroopDesign kept = AddDesign("TEST_DocKept", Marine);
        AssertEqual("", Player.ShipDesignsNaming(kept.Name), "setup: no ship design names it");
        AssertEqual("", Player.DoctrineSlotsHolding(kept.Name), "setup: no slot holds it");

        Assert.IsTrue(ResourceManager.Ships.Add(CarrierDesign(SavedShipDesign, kept.Name, barracks: 2, bays: false), playerDesign: true),
                      "setup: a saved ship design naming it");
        Ship ship = Carrier(Player, kept.Name, barracks: 1);
        UState.Objects.UpdateLists();
        AssertEqual($"{SavedShipDesign}, {ship.ShipData.Name}", Player.ShipDesignsNaming(kept.Name),
                    "a saved design, and a design a ship of ours is built to (3404)");
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = new[] { Balanced, kept.Name }, GarrisonInfantry = kept.Name });
        AssertEqual($"{string.Format(Localizer.Token(GameText.DoctrineInfantrySlot), 2)}, {Localizer.Token(GameText.GarrisonInfantrySlot)}",
                    Player.DoctrineSlotsHolding(kept.Name), "and the Doctrine slots holding it");

        var armory = new ArmoryScreen(Universe, null);
        armory.LoadContent();
        var load = new ArmoryLoadScreen(armory);
        typeof(ArmoryLoadScreen).GetMethod("PromptDelete", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(load, new object[] { kept });
        Game.Tick();
        MessageBoxScreen box = Universe.ScreenManager.FindScreen<MessageBoxScreen>();
        Assert.IsTrue(box != null && box.Accepted == null, "the Armory refuses to delete it, offering no confirmation");
        StringAssert.Contains((string)typeof(MessageBoxScreen).GetField("Original", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(box),
                              SavedShipDesign, "naming the ship designs");
        Assert.IsTrue(ResourceManager.GetTroopDesign(kept.Name, out _), "and it is kept");
    }

    [TestMethod]
    public void ExecuteMarksTheSquadsAboardThatDoNotMatchLeavesPlanetsAndNewShipsFollowIt()
    {
        AddDesign("TEST_DocNew", Marine);
        Ship ship = Carrier(Player, barracks: 3, bays: false);
        Troop landed = ResourceManager.CreateTroop(Marine, Player);
        Home.AddTroop(landed);
        UState.Objects.UpdateLists();
        TroopDoctrine original = Player.CurrentDoctrine();
        TroopDoctrine draft = Player.CurrentDoctrine();
        draft.Infantry[1] = "TEST_DocNew";

        Array<DoctrineRefit> refits = Player.DoctrineRefits(draft);
        Assert.IsTrue(refits.Count == 1 && refits[0].Ship == ship && refits[0].Design.Name == "TEST_DocNew",
                      "the draft changes the ship's second squad only (3407)");
        Assert.IsTrue(Aboard(ship).All(t => t.RefitTo == null), "a draft marks nothing");

        Player.ExecuteDoctrine(draft);
        AssertEqual(1, Aboard(ship).Count(t => t.RefitTo == "TEST_DocNew"), "Execute marks it for refit");
        var marked = new Array<Troop>();
        AssertEqual(0, Player.DoctrineRefits(original, marked).Count, "setup: the squads match the Doctrine of before");
        AssertEqual(1, marked.Count, "but one carries a mark for the other");
        Player.ExecuteDoctrine(original);
        Assert.IsTrue(Aboard(ship).All(t => t.RefitTo == null), "executing the Doctrine of before takes the mark off again");
        Player.ExecuteDoctrine(draft);
        Assert.IsNull(landed.RefitTo, "a squad on a planet is left as it is");
        Player.StartMarkedRefits();
        Assert.IsTrue(Player.AI.HasGoal(GoalType.RefitShipSquads, ship), "and the idle ship takes it to a colony that trains squads");
        AssertEqual("TEST_DocNew", Designs(Carrier(Player, barracks: 3, bays: false))[1], "a new ship follows the Doctrine executed");
    }

    [TestMethod]
    public void ASquadMarkedForAnAutomaticDesignComesBackInIt()
    {
        Player.UnlockEmpireGroundWeapon(Soft);
        AddDesign("TEST_DocOld", Marine);
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = Enumerable.Repeat("TEST_DocOld", 5).ToArray() });
        Ship ship = Carrier(Player, barracks: 2, bays: false);
        UState.Objects.UpdateLists();
        Troop[] before = Home.Troops.GetTroopsOf(Player).ToArray();
        TroopDesign automatic = Player.DoctrinePick(Infantry, vehicles: false);
        Assert.IsTrue(automatic.IsAutomatic, "setup: Infantry automatic picks the automatic design");

        Player.ExecuteDoctrine(new TroopDoctrine { Infantry = Enumerable.Repeat(Infantry, 5).ToArray() });
        Assert.IsTrue(Aboard(ship).All(t => t.RefitTo == Empire.AutomaticDesignMark + Marine), "marked by the body for its automatic design");
        AssertEqual(2, Player.HandSquadsForRefit(ship, Home, null), "the ship hands both over at the colony");
        FinishQueue(Home);
        Troop[] back = Home.Troops.GetTroopsOf(Player).Where(t => !before.Contains(t)).ToArray();
        Assert.IsTrue(back.Length == 2 && back.All(t => Empire.WearsDoctrine(t, Player.DoctrinePick(Infantry, vehicles: false))),
                      "and they come back in it");
    }

    [TestMethod]
    public void ASquadKeepsItsDesignWhenANamedCopyOfTheAutomaticDesignIsAboard()
    {
        Player.UnlockEmpireGroundWeapon(Soft);
        TroopDesign automatic = Player.DoctrinePick(Infantry, vehicles: false);
        Assert.IsTrue(automatic.IsAutomatic, "setup: Infantry automatic picks the automatic design");
        TroopDesign copy = automatic.Clone();
        copy.Name = "TEST_DocCopy";
        copy.IsAutomatic = false;
        copy.IsPlayerDesign = true;
        ResourceManager.AddTroopDesignForTesting(copy);
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = new[] { copy.Name, Infantry, Infantry, Infantry, Infantry } });
        Ship ship = Carrier(Player, barracks: 2, bays: false);
        UState.Objects.UpdateLists();
        CollectionAssert.AreEqual(new[] { copy.Name, automatic.Name }, Designs(ship), "setup: the copy first, then the automatic design");

        var swapped = new TroopDoctrine { Infantry = new[] { Infantry, copy.Name, Infantry, Infantry, Infantry } };
        AssertEqual(0, Player.DoctrineRefits(swapped).Count, "each squad still has its design, only in the other slot: nothing to refit");
    }

    [TestMethod]
    public void ASquadRefitsWithinItsBodyWhileItsBodyIsOpen()
    {
        const string BattleTank = "Federation Battle Tank";
        const string Gunship = "Federation Gunship";
        Player.UnlockEmpireTroop(BattleTank);
        Player.UnlockEmpireTroop(Gunship);
        AddDesign("TEST_DocOldTank", BattleTank);
        AddDesign("TEST_DocOldGunship", Gunship);
        AddDesign("TEST_DocNewTank", BattleTank);
        AddDesign("TEST_DocNewGunship", Gunship);
        Player.SetDoctrineForTesting(new TroopDoctrine { Vehicles = new[] { "TEST_DocOldGunship", "TEST_DocOldTank", Vehicle, Vehicle, Vehicle } });
        Ship ship = Carrier(Player, barracks: 4);
        UState.Objects.UpdateLists();
        CollectionAssert.AreEqual(new[] { "TEST_DocOldGunship", "TEST_DocOldTank" }, Designs(ship).Skip(2).ToArray(), "setup: 2 vehicles for 2 bays");

        var draft = new TroopDoctrine { Vehicles = new[] { "TEST_DocNewTank", "TEST_DocNewGunship", Vehicle, Vehicle, Vehicle } };
        Array<DoctrineRefit> refits = Player.DoctrineRefits(draft);
        AssertEqual(2, refits.Count);
        Assert.IsTrue(refits.All(r => r.Design.Troop == r.Squad.Name), "the gunship refits to the new gunship and the tank to the new tank, no body changing");
    }

    [TestMethod]
    public void AutoGarrisonTrainsNothingTheEmpireCannotBuild()
    {
        BindingFlags field = BindingFlags.NonPublic | BindingFlags.Instance;
        ((Array<Troop>)typeof(Empire).GetField("UnlockedTroops", field)!.GetValue(Player)).Clear();
        ((Map<string, bool>)typeof(Empire).GetField("UnlockedTroopDict", field)!.GetValue(Player)).Clear();
        Assert.IsNull(Player.NextGarrisonDesign(Home), "with no troop it can build, nothing (3410)");
        Home.AutoBuildTroops = true;
        Home.GarrisonSize = 4;
        Home.BuildTroops();
        Assert.IsFalse(Home.ConstructionQueue.Any(q => q.isTroop), "and auto garrison queues no squad");
    }

    [TestMethod]
    public void ResearchThatChangesAnAutomaticPickMarksItsSquadsAtOnceAndOtherResearchNone()
    {
        AddDesign("TEST_DocOther", Marine);
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = Enumerable.Repeat(Infantry, 5).ToArray() });
        Ship ship = Carrier(Player, bays: false);
        Troop stranger = Aboard(ship)[0];
        ship.RemoveAnyTroop(stranger);
        stranger.SetShip(null);
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.GetTroopDesign("TEST_DocOther", out TroopDesign other) ? other : null,
                                                     Player, out Troop odd), "setup: a squad of another design");
        odd.LandOnShip(ship);
        UState.Objects.UpdateLists();
        Player.StartMarkedRefits();
        Assert.IsTrue(Aboard(ship).All(t => t.RefitTo == null), "setup: nothing marked");

        Player.GroundWeaponBonusesChanged();
        Player.StartMarkedRefits();
        Assert.IsTrue(Aboard(ship).All(t => t.RefitTo == null), "research that changes no pick marks nothing, not even the odd squad (3408)");

        Player.UnlockEmpireGroundWeapon(Soft);
        Player.StartMarkedRefits();
        AssertEqual(8, Aboard(ship).Count(t => t.RefitTo != null), "a weapon that changes the picks marks all 8 squads at once");
    }

    [TestMethod]
    public void TheAIPicksAmongBodiesEachInItsOwnDesignChoice()
    {
        Enemy.UnlockEmpireTroop(Marine);
        Enemy.UnlockEmpireTroop(Tank);
        string[] Chosen(bool vehicles) => Enemy.GetUnlockedTroops().Where(b => b.IsVehicle == vehicles && !ResourceManager.PremadeTroopDesign(b.Name).IsCreature)
                                               .Select(b => Enemy.AITroopDesign(b.Name).Name).ToArray();
        CollectionAssert.AreEqual(Chosen(false), Enemy.DoctrineCandidates(vehicles: false).Select(d => d.Name).ToArray(),
                                  "one design for each body, the AI's choice for it (3409)");
        CollectionAssert.AreEqual(Chosen(true), Enemy.DoctrineCandidates(vehicles: true).Select(d => d.Name).ToArray());
        Assert.IsTrue(Chosen(false).Contains(Enemy.AITroopDesign(Marine).Name) && Chosen(true).Contains(Enemy.AITroopDesign(Tank).Name),
                      "setup: the bodies unlocked are there");
        Assert.IsTrue(Player.DoctrineCandidates(vehicles: false).Count > 1, "where the player's slots choose among all its designs");
    }

    [TestMethod]
    public void AutoGarrisonTrainsVehiclesWhileTheyStayAtOrUnderTheirShare()
    {
        Player.UnlockEmpireTroop(Tank);
        foreach (Troop t in Home.Troops.GetTroopsOf(Player).ToArray())
            Home.Troops.TryRemoveTroopToLaunch(t);
        string Sequence(int percent)
        {
            foreach (Troop t in Home.Troops.GetTroopsOf(Player).ToArray())
                Home.Troops.TryRemoveTroopToLaunch(t);
            Player.SetDoctrineForTesting(new TroopDoctrine { GarrisonVehiclePercent = percent });
            string kinds = "";
            for (int i = 0; i < 8; ++i)
            {
                TroopDesign next = Player.NextGarrisonDesign(Home);
                kinds += Empire.IsVehicleDesign(next) ? "V" : "I";
                Assert.IsTrue(ResourceManager.TryCreateTroop(next, Player, out Troop squad), "setup: the squad");
                Home.AddTroop(squad);
            }
            return kinds;
        }
        AssertEqual("IIIVIIIV", Sequence(25), "a quarter: a vehicle once it keeps them at a quarter (3410)");
        AssertEqual("IVIVIVIV", Sequence(50), "half");
        AssertEqual("IIIIIIII", Sequence(0), "none");
        AssertEqual("VVVVVVVV", Sequence(100), "all");

        foreach (Troop t in Home.Troops.GetTroopsOf(Player).ToArray())
            Home.Troops.TryRemoveTroopToLaunch(t);
        Player.SetDoctrineForTesting(new TroopDoctrine { GarrisonVehiclePercent = 100 });
        Home.AutoBuildTroops = true;
        Home.GarrisonSize = 4;
        Home.BuildTroops();
        QueueItem item = Home.ConstructionQueue.Single(q => q.isTroop);
        AssertEqual(Tank, item.TroopType, "auto garrison queues the vehicle slot's design");
    }

    Planet AIColonyWithNoSquads()
    {
        Planet colony = AddHomeWorldToEmpire(new Vector2(-200_000), Enemy);
        Enemy.UnlockEmpireTroop(Marine);
        Enemy.UnlockEmpireTroop(Tank);
        Enemy.SetHeavyTeamsForTesting(0);
        foreach (Troop t in colony.Troops.GetTroopsOf(Enemy).ToArray())
            colony.Troops.TryRemoveTroopToLaunch(t);
        colony.Construction.ClearQueue();
        Enemy.UpdateRallyPoints();
        Assert.IsTrue(Enemy.MilitaryOutposts.Length > 0, "setup: the AI's colony trains troops");
        return colony;
    }

    [TestMethod]
    public void TheAITrainsVehiclesUpToItsGarrisonShareOfTheSquadsOnItsColoniesAndInTheirQueues()
    {
        Planet colony = AIColonyWithNoSquads();
        string kinds = "";
        for (int i = 0; i < 8; ++i)
        {
            TroopDesign next = Enemy.NextPlannedTroopDesign();
            kinds += Empire.IsVehicleDesign(next) ? "V" : "I";
            Assert.IsTrue(ResourceManager.TryCreateTroop(next, Enemy, out Troop squad), "setup: the squad");
            colony.AddTroop(squad);
        }
        AssertEqual("IIIVIIIV", kinds, "a vehicle once it keeps them at the Doctrine's garrison share, a quarter, as a garrison does (3923)");

        foreach (Troop t in colony.Troops.GetTroopsOf(Enemy).ToArray())
            colony.Troops.TryRemoveTroopToLaunch(t);
        for (int i = 0; i < 3; ++i)
        {
            Assert.IsTrue(ResourceManager.TryCreateTroop(Enemy.NextPlannedTroopDesign(), Enemy, out Troop soldiers), "setup: a soldier squad");
            colony.AddTroop(soldiers);
        }
        Assert.IsTrue(Empire.IsVehicleDesign(Enemy.NextPlannedTroopDesign()), "setup: three soldier squads call for a vehicle");
        colony.Construction.Enqueue(ResourceManager.GetTroopTemplate(Tank), QueueItemType.Troop);
        Assert.IsFalse(Empire.IsVehicleDesign(Enemy.NextPlannedTroopDesign()), "a vehicle in its colonies' queues counts too");
    }

    [TestMethod]
    public void TheAIsTroopPlannerQueuesTheBodyOfItsNextPlannedDesign()
    {
        Planet colony = AIColonyWithNoSquads();
        for (int i = 0; i < 3; ++i)
        {
            Assert.IsTrue(ResourceManager.TryCreateTroop(Enemy.NextPlannedTroopDesign(), Enemy, out Troop soldiers), "setup: a soldier squad");
            colony.AddTroop(soldiers);
        }
        TroopDesign planned = Enemy.NextPlannedTroopDesign();
        Assert.IsTrue(Empire.IsVehicleDesign(planned), "setup: the next planned squad is a vehicle");
        Assert.AreNotEqual(ResourceManager.GetTroopTemplatesFor(Enemy)[0].Name, planned.Troop, "setup: not the cheapest body");
        MethodInfo planner = typeof(EmpireAI).GetMethod("RunGroundPlanner", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(planner, "setup: the AI's troop planner");
        planner.Invoke(Enemy.AI, null);
        Assert.IsTrue(colony.ConstructionQueue.Any(q => q.isTroop && q.TroopType == planned.Troop),
                      "the planner trains the vehicle, where it trained the cheapest body while short of troops (3923)");
    }

    [TestMethod]
    public void TheDoctrineIsSavedWithTheEmpire()
    {
        AddDesign("TEST_DocKept", Marine);
        Player.SetDoctrineForTesting(new TroopDoctrine
        {
            Infantry = new[] { "TEST_DocKept", Vehicle, Vehicle, Vehicle, Vehicle },
            GarrisonInfantry = Infantry, GarrisonVehiclePercent = 0,
        });
        Enemy.SetDoctrineForTesting(new TroopDoctrine { GarrisonVehiclePercent = 0 });
        UState.StarDate = 1001f;
        SavedGame save = Universe.Save("UnitTest.TroopDoctrine", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        TroopDoctrine back = loaded.UState.GetEmpireById(Player.Id).CurrentDoctrine();
        CollectionAssert.AreEqual(new[] { "TEST_DocKept", Vehicle, Vehicle, Vehicle, Vehicle }, back.Infantry, "its slots");
        Assert.IsTrue(back.GarrisonInfantry == Infantry && back.GarrisonVehiclePercent == 0, "and its garrison, no vehicles kept as none");
        AssertEqual(0, loaded.UState.GetEmpireById(Enemy.Id).CurrentDoctrine().GarrisonVehiclePercent,
                    "also in a Doctrine left at the start's settings but for that");
    }

    [TestMethod]
    public void TheArmorysTroopDoctrineTabOpensThePageWhereSlotsAreSetAndExecuted()
    {
        Player.UnlockEmpireTroop(Tank);
        AddDesign("TEST_DocNew", Marine);
        AddDesign("TEST_DocTanks", Tank);
        Ship ship = Carrier(Player, barracks: 3, bays: false);
        Home.AutoBuildTroops = true;
        UState.Objects.UpdateLists();
        var armory = new ArmoryScreen(Universe, null);
        armory.LoadContent();
        UIButton tab = armory.PageTabForTesting(ArmoryPage.TroopDoctrine);
        tab.OnClick(tab);
        TroopDoctrineScreen screen = Universe.ScreenManager.FindScreen<TroopDoctrineScreen>();
        Assert.IsNotNull(screen, "the Armory's Troop Doctrine tab opens its page (3405, 3418)");
        screen.Update(1f / 60f);

        ScrollList<DoctrineDesignItem> list = screen.DesignPanelForTesting.List;
        DoctrineDesignItem[] Rows()
        {
            var flat = new Array<ScrollListItemBase>();
            foreach (DoctrineDesignItem e in list.AllEntries)
                e.GetFlattenedVisibleExpandedEntries(flat);
            return flat.OfType<DoctrineDesignItem>().Where(e => !e.IsHeader).ToArray();
        }
        string[] Listed() => Rows().Select(e => e.Setting).ToArray();
        CollectionAssert.AreEqual(new[] { Balanced, Infantry, Vehicle }, Listed().Take(3).ToArray(), "the automatic settings first");
        Assert.IsTrue(Listed().Contains("TEST_DocNew") && !Listed().Contains("TEST_DocTanks"), "then the infantry designs on the Troops tab");
        screen.DesignPanelForTesting.SelectedIndex = TroopDoctrineScreen.VehiclesTab;
        Assert.IsTrue(Listed().Contains("TEST_DocTanks") && !Listed().Contains("TEST_DocNew"), "and the vehicle designs on the Vehicles tab");
        Assert.IsFalse(screen.ExecuteButtonForTesting.Enabled || screen.CancelButtonForTesting.Enabled, "nothing to execute or cancel yet");

        list.OnItemClicked(Rows().First(e => e.Setting == "TEST_DocTanks"));
        Press(screen.SlotRect(new DoctrineSlot(false, false, 1)).Center, right: false, screen.HandleInput);
        AssertEqual(Infantry, screen.EditedForTesting.Infantry[1], "a vehicle design does not go into an infantry slot");
        Press(screen.SlotRect(new DoctrineSlot(false, true, 0)).Center, right: false, screen.HandleInput);
        AssertEqual("TEST_DocTanks", screen.EditedForTesting.Vehicles[0], "but into a vehicle slot");
        screen.DesignPanelForTesting.SelectedIndex = TroopDoctrineScreen.TroopsTab;
        list.OnItemClicked(Rows().First(e => e.Setting == "TEST_DocNew"));
        Press(screen.SlotRect(new DoctrineSlot(false, false, 1)).Center, right: false, screen.HandleInput);
        AssertEqual("TEST_DocNew", screen.EditedForTesting.Infantry[1], "an infantry design into an infantry slot");
        screen.Update(1f / 60f);
        Assert.IsTrue(screen.ExecuteButtonForTesting.Enabled && screen.CancelButtonForTesting.Enabled, "a change lights both");
        Assert.IsTrue(screen.RefitShipsForTesting == 1 && screen.RefitSquadsForTesting == 1 && screen.RefitCostForTesting > 0f,
                      "the Statistics give the ship and squad to refit and the cost (3407)");
        Assert.IsTrue(screen.StatsListForTesting.AllEntries.Any(e => e.Title == ship.ShipData.Name && e.Squads == 1), "by ship design");
        Press(new Vector2(2f, 2f), right: true, screen.HandleInput);
        Assert.IsNull(screen.HeldItemForTesting, "a right-click lets the design go");
        Press(screen.SlotRect(new DoctrineSlot(false, true, 0)).Center, right: true, screen.HandleInput);
        AssertEqual(Balanced, screen.EditedForTesting.Vehicles[0], "and one on a slot resets it");

        screen.SlotsPanelForTesting.SelectedIndex = TroopDoctrineScreen.GarrisonTab;
        screen.VehicleShareForTesting.AbsoluteValue = 0.5f;
        AssertEqual(50, screen.EditedForTesting.GarrisonVehiclePercent, "the Garrison tab's slider sets the vehicle share (3410)");
        Assert.IsTrue(screen.StatsListForTesting.AllEntries.Any(e => e.Planet == Home), "and its Statistics list the planets with auto garrison");

        screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
        screen.Update(1f);
        Assert.IsTrue(screen.ExecutingForTesting && !screen.ExecuteButtonForTesting.Enabled,
                      "until the sim thread has executed it, Execute stays grayed and the screen counts no squad");
        Universe.InvokePendingSimThreadActions();
        TroopDoctrine current = Player.CurrentDoctrine();
        Assert.IsTrue(current.Infantry[1] == "TEST_DocNew" && current.GarrisonVehiclePercent == 50, "Execute makes the draft the Doctrine");
        AssertEqual(1, Aboard(ship).Count(t => t.RefitTo == "TEST_DocNew"), "and marks the squad to refit");
        screen.Update(1f);
        Assert.IsFalse(screen.ExecuteButtonForTesting.Enabled || screen.CancelButtonForTesting.Enabled, "then nothing is left to execute");
        Aboard(ship).First(t => t.RefitTo != null).RefitTo = null;
        screen.Update(1f);
        Assert.IsTrue(screen.ExecuteButtonForTesting.Enabled && !screen.CancelButtonForTesting.Enabled,
                      "a squad that differs and is not marked lights Execute again, with no change to cancel");
        screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
        Universe.InvokePendingSimThreadActions();
        Troop matching = Aboard(ship).First(t => t.RefitTo == null);
        matching.RefitTo = "TEST_DocNew";
        screen.Update(1f);
        Assert.IsTrue(screen.ExecuteButtonForTesting.Enabled, "and so does a squad that matches but carries a mark for another design (3416)");
        screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
        Universe.InvokePendingSimThreadActions();
        Assert.IsNull(matching.RefitTo, "which Execute takes off");

        screen.SetSlot(new DoctrineSlot(true, false, 0), Vehicle);
        screen.CancelButtonForTesting.OnClick(screen.CancelButtonForTesting);
        AssertEqual(Balanced, screen.EditedForTesting.GarrisonInfantry, "Cancel drops a change not executed");
        screen.ExitScreen();
    }

    TroopDoctrineScreen OpenDoctrinePage()
    {
        var armory = new ArmoryScreen(Universe, null);
        armory.LoadContent();
        UIButton tab = armory.PageTabForTesting(ArmoryPage.TroopDoctrine);
        tab.OnClick(tab);
        TroopDoctrineScreen screen = Universe.ScreenManager.FindScreen<TroopDoctrineScreen>();
        Assert.IsNotNull(screen, "setup: the Troop Doctrine page is open");
        screen.Update(1f / 60f);
        return screen;
    }

    [TestMethod]
    public void TheResolveTabsSlidersSetEachKindsShareForAttackingAndDefending()
    {
        TroopDoctrineScreen screen = OpenDoctrinePage();
        FloatSlider attacking = screen.ResolveSliderForTesting(GroundMount.GroundVehicle, defending: false);
        FloatSlider defending = screen.ResolveSliderForTesting(GroundMount.GroundVehicle, defending: true);
        Assert.IsFalse(attacking.Visible, "the sliders show on the Resolve tab only");

        screen.SlotsPanelForTesting.SelectedIndex = TroopDoctrineScreen.ResolveTab;
        Assert.IsTrue(attacking.Visible && defending.Visible, "the Resolve tab shows them (3602, 3643)");
        attacking.AbsoluteValue = 0.4f;
        AssertEqual(40, screen.EditedForTesting.AttackVehiclesPercent, "a slider sets its kind's share for its side");
        AssertEqual(TroopDoctrine.DefaultResolvePercent, screen.EditedForTesting.DefendVehiclesPercent, "and no other");
        Assert.IsTrue(screen.HasUnexecutedChanges, "a change to execute");
        Assert.IsTrue(screen.StatsListForTesting.AllEntries.Any(e => e.NoteForTesting == Localizer.Token(GameText.ResolveRefitsNothing)),
                      "the Statistics say the shares refit nothing (3645)");
        Assert.IsTrue(ResourceManager.GetTroopTemplate(TroopDoctrineScreen.KindPictureBody(Player, GroundMount.Airborne), out Troop airborne)
                      && screen.KindPictureForTesting(GroundMount.Airborne)?.Name == airborne.IconTexture.Name, "the tab shows the race's own pictures (3644)");

        ScrollList<DoctrineDesignItem> list = screen.DesignPanelForTesting.List;
        var flat = new Array<ScrollListItemBase>();
        foreach (DoctrineDesignItem e in list.AllEntries)
            e.GetFlattenedVisibleExpandedEntries(flat);
        string[] infantry = screen.EditedForTesting.Infantry.ToArray();
        list.OnItemDoubleClicked(flat.OfType<DoctrineDesignItem>().First(e => e.Setting == Vehicle));
        CollectionAssert.AreEqual(infantry, screen.EditedForTesting.Infantry, "a design double-clicked on the Resolve tab fills no slot");
        list.OnItemClicked(flat.OfType<DoctrineDesignItem>().First(e => e.Setting == Vehicle));
        Assert.IsNull(screen.HeldItemForTesting, "nor is one picked up there, with no slot to drop it in");

        defending.AbsoluteValue = 0f;
        AssertEqual(Localizer.Token(GameText.ResolveNever), defending.StyledValue, "0% reads Never");
        defending.AbsoluteValue = TroopDoctrine.ResolvePercentStep / 100f;
        AssertEqual("5%", defending.StyledValue, "the next step reads as a share, with no leading zero (3651)");

        screen.CancelButtonForTesting.OnClick(screen.CancelButtonForTesting);
        AssertEqual(0.001f, TroopDoctrine.DefaultResolvePercent / 100f, attacking.AbsoluteValue, "Cancel puts the sliders back");

        attacking.AbsoluteValue = 0.4f;
        screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
        Universe.InvokePendingSimThreadActions();
        AssertEqual(40, Player.CurrentDoctrine().AttackVehiclesPercent, "Execute makes the share the Doctrine's");
        screen.ExitScreen();
    }

    [TestMethod]
    public void TheResolveTabShowsTheRacesOwnSoldierVehicleAndAirborneUnit()
    {
        GroundMount[] kinds = { GroundMount.Infantry, GroundMount.GroundVehicle, GroundMount.Airborne };
        string[] OfKind(GroundMount kind) => ResourceManager.TroopTypes.Where(t => ResourceManager.GetTroopTemplate(t, out Troop b) && b.MountKind == kind).ToArray();
        string[] own = kinds.Select(k => OfKind(k).Last()).ToArray();
        var tech = new Technology { UID = "TEST_ResolvePictures" };
        foreach (GroundMount kind in kinds)
        {
            string shared = OfKind(kind).First();
            Assert.AreNotEqual(shared, OfKind(kind).Last(), $"setup: two bodies of kind {kind}");
            tech.TroopsUnlocked.Add(new Technology.UnlockedTroop { Name = shared, Type = "ALL" });
        }
        for (int i = 0; i < own.Length; ++i)
            tech.TroopsUnlocked.Add(new Technology.UnlockedTroop { Name = own[i], Type = "TEST_Race" });

        string race = Player.data.Traits.ShipType;
        ResourceManager.TechTree[tech.UID] = tech;
        try
        {
            Player.data.Traits.ShipType = "TEST_Race";
            CollectionAssert.AreEqual(own, kinds.Select(k => TroopDoctrineScreen.KindPictureBody(Player, k)).ToArray(),
                                      "the race's own bodies, unlocked for it alone, not one unlocked for every race (3644)");

            Player.data.Traits.ShipType = "TEST_NoSuchRace";
            CollectionAssert.AreEqual(new[] { "Space Marine", "Federation Battle Tank", "Opteris Beetle Gunship" },
                                      kinds.Select(k => TroopDoctrineScreen.KindPictureBody(Player, k)).ToArray(),
                                      "a race with none of its own gets these");
        }
        finally
        {
            Player.data.Traits.ShipType = race;
            ResourceManager.TechTree.Remove(tech.UID);
        }
    }
}
