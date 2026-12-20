using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.GameScreens.Armory;
using Ship_Game.Gameplay;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Every empire arms its combat buildings slot by slot: a building with two slots fires slots 1 and 2 (2904). Only
/// vehicle weapons fit a building slot (3113, 3150). There are as many slots to set as the game's largest building has
/// weapon slots, at most five, and a building with more starts over at slot 1 (3360). Each slot holds Balanced, Infantry
/// or Vehicle automatic or a weapon: at the start slot 1 is Balanced, slot 2 Infantry, slot 3 Vehicle and any further
/// slot Balanced, which the AI keeps (3361). The automatic picks (3114): at peace each takes the strongest weapon; at war
/// Balanced takes the strongest against the enemies' share of vehicles, Infantry the best against soldiers and Vehicle
/// the best against vehicles, each switching to a better weapon as soon as the empire has it (3362). The player sets the
/// slots on the Building weapons screen, which a button in the Armory opens, the Armory's own tabs being Weapons, Armor
/// and Gear (3359); Execute switches every combat building of the player's 25 turns later at the normal pace, later at a
/// slower one, at no cost; executing again starts the wait over and Cancel drops it, and a building in a fight keeps the
/// weapons it had when the fight started until the fight is over (3118, 3363). While a switch waits the screen shows the
/// turns left (3364). It lists the planets with combat buildings, their total first, and a click on one opens its
/// colony screen (3365).
/// </summary>
[TestClass]
public class BuildingWeaponPickTests : StarDriveTest
{
    const string Light = "TEST_LightGun";
    const string Heavy = "TEST_HeavyGun";
    const string Cheap = "TEST_CheapGun";
    const string Rifle = "TEST_PickRifle";
    const string Locked = "TEST_LockedGun";
    const string Balanced = Empire.BalancedAutomatic;
    const string Infantry = Empire.InfantryAutomatic;
    const string Vehicle = Empire.VehicleAutomatic;
    readonly Planet Homeworld;

    public BuildingWeaponPickTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        AddWeapon(Light, GroundMount.Vehicle, damage: 1000f, delay: 0.5f, cost: 6f);
        AddWeapon(Heavy, GroundMount.Vehicle, damage: 6000f, delay: 4f, cost: 9f);
        AddWeapon(Cheap, GroundMount.Vehicle, damage: 500f, delay: 1f, cost: 4f);
        AddWeapon(Rifle, GroundMount.Infantry, damage: 10000f, delay: 1f, cost: 5f);
        AddWeapon(Locked, GroundMount.Vehicle, damage: 100000f, delay: 1f, cost: 20f);
        foreach (string uid in new[] { Light, Heavy, Cheap, Rifle })
            Player.UnlockEmpireGroundWeapon(uid);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        foreach (string uid in new[] { Light, Heavy, Cheap, Rifle, Locked })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, GroundMount mount, float damage, float delay, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = 100f, FireDelay = delay, GroundMount = mount,
            GroundTarget = GroundTarget.Buildings, GroundEffectiveRange = 100f, GroundMaxRange = 100f, GroundCost = cost,
        });
    }

    string[] Slots(int count) => Enumerable.Range(0, count).Select(s => Player.GroundWeaponForSlot(s)?.UID).ToArray();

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

    static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    void PassTurns(int turns)
    {
        for (int i = 0; i < turns; ++i)
        {
            UState.StarDate += 0.1f;
            Player.UpdateBuildingSwitchForTesting();
        }
    }

    void SwitchNow(params string[] settings)
    {
        Assert.IsTrue(Player.OrderBuildingSwitch(settings), "setup: the switch is ordered");
        PassTurns(Player.BuildingSwitchTurnsLeft);
        Assert.AreEqual(0, Player.BuildingSwitchTurnsLeft, "setup: the switch is done");
    }

    [TestMethod]
    public void OnlyVehicleWeaponsFitABuildingSlot()
    {
        Assert.IsTrue(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull(Light)), "a vehicle weapon");
        Assert.IsFalse(Empire.FitsBuildings(new WeaponTemplate { UID = "TEST_NoClass", DamageAmount = 500f, HitChance = 100f, FireDelay = 1f }),
                       "never a weapon naming no class, which never loads (3150)");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull(Rifle)), "never an infantry weapon");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull("Antlion Mandibles")), "nor a creature's");
        string[] listed = Player.BuildingWeapons().Select(w => w.UID).Where(uid => uid.StartsWith("TEST_")).ToArray();
        CollectionAssert.AreEqual(new[] { Cheap, Light, Heavy }, listed, "the screen lists the unlocked ones that fit, cheapest first");
    }

    [TestMethod]
    public void TheSlotsStartBalancedInfantryAndVehicleAndABuildingWithMoreThanFiveStartsOver()
    {
        AssertEqual(3, Empire.BuildingSlotSettingCount(), "as many slots as vanilla's largest buildings have (3360)");
        CollectionAssert.AreEqual(new[] { Balanced, Infantry, Vehicle }, Player.CurrentBuildingSlotSettings(),
                                  "slot 1 Balanced, slot 2 Infantry and slot 3 Vehicle automatic at the start (3361)");
        Player.SetBuildingSlotSettingsForTesting(new[] { Heavy, "TEST_Missing", "TEST_Missing", Light });
        CollectionAssert.AreEqual(new[] { Heavy, Infantry, Vehicle }, Player.CurrentBuildingSlotSettings(),
                                  "a saved weapon that is gone leaves its slot on its first setting, and a slot past the count is dropped");
        Player.SetBuildingSlotSettingsForTesting(new string[0]);
        Building template = ResourceManager.GetBuildingTemplate("Gun Emplacement");
        int slots = template.GroundWeaponSlots;
        try
        {
            template.GroundWeaponSlots = 7;
            Empire.RecountBuildingSlotSettingsForTesting();
            AssertEqual(5, Empire.BuildingSlotSettingCount(), "a building of 7 slots: at most five to set");
            CollectionAssert.AreEqual(new[] { Balanced, Infantry, Vehicle, Balanced, Balanced }, Player.CurrentBuildingSlotSettings(),
                                      "slots 4 and 5 Balanced");
            Player.SetBuildingSlotSettingsForTesting(new[] { Heavy, Cheap, Light, Light, Light });
            CollectionAssert.AreEqual(new[] { Heavy, Cheap, Light, Light, Light, Heavy, Cheap }, Slots(7),
                                      "its sixth slot fires slot 1's weapon and its seventh slot 2's");
        }
        finally
        {
            template.GroundWeaponSlots = slots;
            Empire.RecountBuildingSlotSettingsForTesting();
        }
    }

    [TestMethod]
    public void AtPeaceEverySlotTakesTheStrongestWeapon()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Assert.AreEqual(Light, Player.StrongestGroundWeapon().UID, "2000 per second unarmored, to the heavy gun's 1500");
        CollectionAssert.AreEqual(new[] { Light, Light, Light, Light }, Slots(4));
    }

    [TestMethod]
    public void AtWarBalancedWeighsTheEnemiesVehiclesInfantryFightsSoldiersAndVehicleVehicles()
    {
        Player.SetEnemySquadsForTesting(0.2f, 750f);
        CollectionAssert.AreEqual(new[] { Light, Light, Heavy, Light }, Slots(4),
            "a fifth vehicles: the light gun's 1700 beats the heavy's 1462 in Balanced; the light is best against infantry, "
            + "the heavy against 750 armor (1312 to 500); a fourth slot starts over at slot 1");
        Player.SetEnemySquadsForTesting(0.8f, 750f);
        CollectionAssert.AreEqual(new[] { Heavy, Light, Heavy, Heavy }, Slots(4), "four fifths vehicles: the heavy gun takes Balanced");
        Player.SetEnemySquadsForTesting(0.8f, 0f);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(0).UID, "against vehicles without armor the light gun is better again");
    }

    [TestMethod]
    public void AnAutomaticSlotTakesABetterWeaponAsSoonAsItIsUnlocked()
    {
        Player.SetEnemySquadsForTesting(0.5f, 750f);
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(2).UID, "setup: Vehicle automatic fires the heavy gun");
        Player.UnlockEmpireGroundWeapon(Locked);
        Assert.AreEqual(Locked, Player.GroundWeaponForSlot(2).UID, "and the new gun as soon as it is unlocked, with no switch to wait for (3362)");
        Assert.AreEqual(0, Player.BuildingSwitchTurnsLeft, "nothing waits");
    }

    [TestMethod]
    public void ExecuteSwitchesTheBuildingsTwentyFiveTurnsLaterAtNoCostAndAgainStartsTheWaitOver()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        float money = Player.Money;
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Heavy, Vehicle }), "a weapon in slot 2");
        AssertEqual(25, Player.BuildingSwitchTurnsLeft, "25 turns at the normal pace (3363)");
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "the buildings keep their weapons meanwhile");
        PassTurns(24);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "for 24 turns");
        AssertEqual(1, Player.BuildingSwitchTurnsLeft, "with one left");
        PassTurns(1);
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID, "and switch on the 25th");
        Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "with nothing left waiting");
        AssertEqual(money, Player.Money, "at no cost");

        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Cheap, Vehicle }), "setup: another switch");
        PassTurns(10);
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Cheap, Cheap, Vehicle }), "a change to it, executed");
        AssertEqual(25, Player.BuildingSwitchTurnsLeft, "starts the wait over");
        CollectionAssert.AreEqual(new[] { Cheap, Cheap, Vehicle }, Player.PendingBuildingSlotSettingsCopy(), "with the new slots");
        Player.CancelBuildingSwitch();
        Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "Cancel drops it");
        PassTurns(30);
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID, "and the buildings keep what they have");

        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Cheap, Vehicle }), "setup: a switch waits");
        Assert.IsTrue(Player.OrderBuildingSwitch(Player.CurrentBuildingSlotSettings()), "executing the slots the buildings have");
        Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "drops the switch");

        Assert.IsFalse(Player.OrderBuildingSwitch(new[] { Balanced, Rifle, Vehicle }), "an infantry weapon never fits");
        Assert.IsFalse(Player.OrderBuildingSwitch(new[] { Balanced, Locked, Vehicle }), "nor one not unlocked");
        Assert.IsFalse(Player.OrderBuildingSwitch(new[] { Balanced, Heavy }), "and every slot is set");

        UState.P.Pace = 3f;
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Cheap, Vehicle }), "setup: a switch at pace 3");
        AssertEqual(50, Player.BuildingSwitchTurnsLeft, "takes longer at a slower pace, 25 turns times the production pace of 2");
        UState.P.Pace = 2f;
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Light, Vehicle }), "setup: a switch at pace 2");
        AssertEqual(38, Player.BuildingSwitchTurnsLeft, "37.5 turns at a production pace of 1.5, rounded up");
    }

    [TestMethod]
    public void TheEmpiresTurnCarriesOutTheSwitchWhenItsTurnsArePast()
    {
        AddDummyPlanetToEmpire(new Vector2(-400_000), Enemy);
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Heavy, Vehicle }), "setup: a switch is ordered");
        PassTurns(24);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "setup: still waiting");
        Assert.IsTrue(Player.Update(UState, new FixedSimTime(UState.P.TurnTimer + 1f)), "setup: the empire's turn ran");
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID, "the empire's own 25th turn switches the buildings (3363)");
    }

    [TestMethod]
    public void AnEmpireMeasuresTheVehiclesAmongTheSquadsOfTheEmpiresAtWarWithIt()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        foreach (Troop t in theirs.Troops.GetTroopsOf(Enemy).ToArray())
            theirs.Troops.TryRemoveTroop(t, quiet: true);
        for (int i = 0; i < 3; ++i)
            theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        Troop tank = ResourceManager.CreateTroop("Spider Tank", Enemy);
        tank.UnitArmor = 0.6f;
        theirs.AddTroop(tank);

        SetWar(Player, Enemy, false);
        Player.UpdateHeavyTeams();
        AssertEqual(-1f, Player.VehicleShareOfEnemies, "at peace nothing is measured");

        SetWar(Player, Enemy, true);
        Player.UpdateHeavyTeams();
        AssertEqual(0.25f, Player.VehicleShareOfEnemies, "one tank squad of four squads; their combat buildings do not count");
        AssertEqual(0.6f, Player.VehicleArmorOfEnemies, "the armor of their vehicles");
    }

    [TestMethod]
    public void AFightingBuildingKeepsItsWeaponsUntilTheFightIsOver()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Building b = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.Building.GroundSlots > 0).Building;
        Assert.AreEqual(Light, b.GroundWeapon(0, Player).UID, "setup: the building fires the strongest");
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(raiders);
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");

        SwitchNow(Heavy, Infantry, Vehicle);
        Assert.AreEqual(Light, b.GroundWeapon(0, Player).UID, "the fight goes on with the weapon it started with");
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(0).UID, "while a building not fighting switches with the rest");

        Homeworld.Troops.TryRemoveTroop(raiders, quiet: true);
        for (int i = 0; i < 500 && Homeworld.Troops.Field.Fighting; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        Assert.AreEqual(Heavy, b.GroundWeapon(0, Player).UID, "then it switches");
    }

    [TestMethod]
    public void ABuildingFinishedDuringAFightLocksItsWeaponsWhenItFirstFights()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Building b = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.Building.GroundSlots > 0).Building;
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");
        b.GroundSlotWeapons = null;
        SwitchNow(Heavy, Infantry, Vehicle);
        GroundFight.Update(Homeworld, 0.02f);
        GroundFight.Update(Homeworld, 0.02f);
        SwitchNow(Cheap, Infantry, Vehicle);
        Assert.AreEqual(Heavy, b.GroundWeapon(0, Player).UID, "it locks the weapon it had when it first fought");
    }

    [TestMethod]
    public void ArmorNoWeaponGetsThroughLeavesTheStrongestInTheVehicleSlot()
    {
        Player.SetEnemySquadsForTesting(0.5f, 1_000_000f);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(2).UID, "the strongest, not the building's own default weapon");
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(0).UID, "and Balanced still weighs infantry");
    }

    [TestMethod]
    public void TheSlotsTheSwitchWaitingAndAFightingBuildingsWeaponsAreSaved()
    {
        Player.SetEnemySquadsForTesting(0.4f, 0.5f);
        Player.SetBuildingSlotSettingsForTesting(new[] { Balanced, Heavy, Vehicle });
        UState.StarDate = 1001f;
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Cheap, Heavy, Infantry }), "setup: a switch waits");
        PassTurns(5);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.Building.GroundSlots > 0);
        tile.Building.GroundSlotWeapons = new[] { Cheap };

        SavedGame save = Universe.Save("UnitTest.BuildingWeaponPicks", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Empire player = loaded.UState.Player;

        CollectionAssert.AreEqual(new[] { Balanced, Heavy, Vehicle }, player.CurrentBuildingSlotSettings());
        CollectionAssert.AreEqual(new[] { Cheap, Heavy, Infantry }, player.PendingBuildingSlotSettingsCopy());
        AssertEqual(20, player.BuildingSwitchTurnsLeft, "with its turns left");
        AssertEqual(0.4f, player.VehicleShareOfEnemies);
        AssertEqual(0.5f, player.VehicleArmorOfEnemies);
        Building back = loaded.UState.GetPlanet(Homeworld.Id).TilesList.First(t => t.X == tile.X && t.Y == tile.Y).Building;
        Assert.AreEqual(Cheap, back.GroundWeapon(0, player).UID, "the weapon a fighting building locked");
    }

    [TestMethod]
    public void TheArmorysButtonOpensTheBuildingWeaponsScreenWhereTheSlotsAreSetAndExecuted()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        bool paused = UState.Paused;
        var armory = new ArmoryScreen(Universe, null);
        BuildingWeaponsScreen screen = null;
        try
        {
            armory.LoadContent();
            CollectionAssert.AreEqual(new[] { Localizer.Token(GameText.ArmoryTabWeapons), Localizer.Token(GameText.ArmoryTabArmor),
                                              Localizer.Token(GameText.ArmoryTabGear) }, armory.GearTabsForTesting.Select(t => t.Title).ToArray(),
                                      "the Armory's tabs: Weapons, Armor and Gear, no Buildings (3359)");
            UIButton button = armory.BuildingWeaponsButtonForTesting;
            button.OnClick(button);
            Game.Tick();
            screen = Universe.ScreenManager.FindScreen<BuildingWeaponsScreen>();
            Assert.IsNotNull(screen, "its button opens the Building weapons screen");
            screen.Update(1f / 60f);

            ScrollList<BuildingWeaponItem> list = screen.WeaponListForTesting;
            IReadOnlyList<BuildingWeaponItem> listed = screen.ListedForTesting;
            Assert.IsTrue(list.AllEntries[0].IsHeader && list.AllEntries[0].HeaderText == Localizer.Token(GameText.Automatic)
                          && listed.Take(3).Select(e => e.Setting).SequenceEqual(new[] { Balanced, Infantry, Vehicle }),
                          "the list starts with the three automatic settings under Automatic (3361)");
            string[] weapons = listed.Select(e => e.Setting).ToArray();
            Assert.IsTrue(weapons.Contains(Light) && weapons.Contains(Cheap) && !weapons.Contains(Rifle), "then the vehicle weapons only");
            AssertEqual(3, screen.SlotCountForTesting, "a row for each slot");
            Assert.IsFalse(screen.ExecuteButtonForTesting.Enabled || screen.CancelButtonForTesting.Enabled,
                           "with nothing changed and no switch waiting, Execute and Cancel are grayed out (3368)");
            Assert.IsTrue(screen.ExecuteButtonForTesting.Visible && screen.CancelButtonForTesting.Visible, "but shown");

            Assert.IsFalse(list.EnableDragOutEvents, "nothing is dragged out of the list (3369)");
            list.OnItemClicked(listed.First(e => e.Setting == Heavy));
            Press(screen.SlotRow(1).Center, right: false, screen.HandleInput);
            Assert.AreEqual(Heavy, screen.EditedSettingForTesting(1), "a weapon picked up and clicked onto slot 2 sets it");
            Assert.IsTrue(screen.SlotHoverLitForTesting(1) && !screen.SlotHoverLitForTesting(0),
                          "the slot under it framed in white while it is picked up (3370)");
            Assert.IsTrue(screen.IsSlotChangedForTesting(1) && screen.HasUnexecutedChanges, "not executed yet");
            Assert.IsTrue(screen.ExecuteButtonForTesting.Enabled && screen.CancelButtonForTesting.Enabled, "a change lights both");
            list.OnItemClicked(listed.First(e => e.Setting == Vehicle));
            Press(screen.SlotRow(0).Center, right: false, screen.HandleInput);
            Assert.AreEqual(Vehicle, screen.EditedSettingForTesting(0), "an automatic setting is put in as a weapon is");
            Press(new Vector2(2f, 2f), right: true, screen.HandleInput);
            Assert.IsTrue(screen.HeldItemForTesting == null && !screen.SlotHoverLitForTesting(0), "a right-click lets it go, and no slot is framed");
            Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "the buildings keep firing the old weapon");
            Assert.IsNull(screen.SwitchLine(), "and no switch waits");

            screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
            CollectionAssert.AreEqual(new[] { Vehicle, Heavy, Vehicle }, Player.PendingBuildingSlotSettingsCopy(), "Execute orders the switch");
            StringAssert.Contains(screen.SwitchLine(), "25", "and the screen shows its 25 turns left (3364)");
            Assert.IsFalse(screen.HasUnexecutedChanges, "nothing left to execute");
            Assert.IsTrue(!screen.ExecuteButtonForTesting.Enabled && screen.CancelButtonForTesting.Enabled,
                          "so Execute grays out while Cancel stays lit for the waiting switch");
            var again = new BuildingWeaponsScreen(armory);
            CollectionAssert.AreEqual(Player.PendingBuildingSlotSettingsCopy(), Enumerable.Range(0, 3).Select(again.EditedSettingForTesting).ToArray(),
                                      "opened again, the screen shows the slots waiting to switch");
            again.Dispose();

            list.OnItemClicked(listed.First(e => e.Setting == Light));
            Press(screen.SlotRow(0).Center, right: true, screen.HandleInput);
            Assert.IsTrue(screen.HeldItemForTesting == null && screen.EditedSettingForTesting(0) == Vehicle,
                          "a right-click with a weapon picked up lets it go and leaves the slot as it was");

            Press(screen.SlotRow(1).Center, right: true, screen.HandleInput);
            Assert.AreEqual(Infantry, screen.EditedSettingForTesting(1), "a right-click sets slot 2 back to Infantry automatic, its first setting");
            list.OnItemDoubleClicked(listed.First(e => e.Setting == Cheap));
            Assert.IsTrue(Enumerable.Range(0, 3).All(s => screen.EditedSettingForTesting(s) == Cheap), "a double-click puts it in every slot");
            list.OnItemClicked(listed.First(e => e.Setting == Light));
            Press(screen.SlotRow(2).Center, right: false, screen.HandleInput);
            Assert.AreEqual(Light, screen.EditedSettingForTesting(2), "a weapon clicked in the list goes to the slot clicked next (3149)");
            Assert.AreEqual(Cheap, screen.EditedSettingForTesting(1), "only that one");
            Assert.IsFalse(screen.SetSlot(0, Rifle), "an infantry weapon never fits");

            screen.ExitScreen();
            Game.Tick();
            MessageBoxScreen ask = Universe.ScreenManager.FindScreen<MessageBoxScreen>();
            Assert.IsTrue(ask != null && !screen.IsExiting, "leaving with changes not executed asks to execute or discard them first (3363)");
            Universe.ScreenManager.RemoveScreen(ask);

            var rows = new Map<GameText, string>();
            ArmoryScreen.WeaponStatRows(ResourceManager.GetGroundWeaponOrNull(Light), Player, (label, value, _) => rows.Add(label, value), forBuilding: true);
            Assert.IsTrue(rows.ContainsKey(GameText.TroopDamagePerSecond) && !rows.ContainsKey(GameText.ProductionCost),
                          "the Active Item panel gives a weapon's numbers without its cost, as arming buildings costs nothing (3366)");

            screen.CancelButtonForTesting.OnClick(screen.CancelButtonForTesting);
            Assert.IsNull(Player.PendingBuildingSlotSettingsCopy(), "Cancel drops the waiting switch");
            CollectionAssert.AreEqual(Player.CurrentBuildingSlotSettings(), Enumerable.Range(0, 3).Select(screen.EditedSettingForTesting).ToArray(),
                                      "and the changes not executed");
            Assert.IsNull(screen.SwitchLine(), "and no turns are shown");
            Assert.IsFalse(screen.ExecuteButtonForTesting.Enabled || screen.CancelButtonForTesting.Enabled, "and both gray out again");
        }
        finally
        {
            if (screen != null)
            {
                Universe.ScreenManager.RemoveScreen(screen);
                screen.Dispose();
            }
            armory.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheScreenListsThePlanetsWithCombatBuildingsTheirTotalFirstAndAClickOpensTheColony()
    {
        Planet second = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        PlanetGridSquare free = Homeworld.TilesList.First(t => !t.BuildingOnTile);
        free.PlaceBuilding(ResourceManager.CreateBuilding(Homeworld, "Bunker"), Homeworld);
        int expected = 0;
        int homeSlots = 0;
        foreach (Planet p in new[] { Homeworld, second })
            foreach (Building b in p.Buildings)
                if (b.GroundSlots > 0)
                {
                    ++expected;
                    if (p == Homeworld)
                        homeSlots += b.GroundSlots;
                }
        Assert.IsTrue(expected > 2 && homeSlots > 1, "setup: combat buildings on both planets");
        bool paused = UState.Paused;
        var armory = new ArmoryScreen(Universe, null);
        var screen = new BuildingWeaponsScreen(armory);
        try
        {
            armory.LoadContent();
            screen.LoadContent();
            AssertEqual(expected, screen.CombatBuildings, "the total of combat buildings (3365)");
            BuildingPlanetItem home = screen.PlanetListForTesting.AllEntries.First(e => e.Planet == Homeworld);
            AssertEqual(2, screen.PlanetListForTesting.AllEntries.Count, "a row for each planet with combat buildings");
            AssertEqual(homeSlots, home.Slots, "with its total slots");
            Assert.IsTrue(home.Buildings > 0 && home.Buildings + screen.PlanetListForTesting.AllEntries.First(e => e.Planet == second).Buildings == expected,
                          "and its combat buildings");

            Universe.pInfoUI ??= new PlanetInfoUIElement(new SDGraphics.Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
            screen.PlanetListForTesting.OnItemClicked(home);
            Assert.IsTrue(screen.IsExiting && armory.IsExiting, "a click on a planet leaves the screen and the Armory");
            Assert.AreEqual(Homeworld, Universe.SelectedPlanet, "for that planet's colony screen");
        }
        finally
        {
            screen.Dispose();
            armory.Dispose();
            UState.Paused = paused;
        }
    }
}
