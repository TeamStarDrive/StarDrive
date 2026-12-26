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
/// weapon slots, at most five, and a building with more starts over at slot 1 (3360); these tests hold every building
/// to 3 slots, so there are 3 to set. Each slot holds Balanced, Infantry or Vehicle automatic or a weapon: at the start
/// slot 1 is Balanced, slot 2 Infantry, slot 3 Vehicle, slot 4 Infantry and slot 5 Vehicle, which the AI keeps (3361,
/// 3378). The automatic picks compare each weapon's reference fights as a building's against the empire's reference
/// enemies, wearing the armor of the enemy forces its own fights have met (3380, 3796): Infantry takes the best against
/// soldiers, Vehicle the best against vehicles, and Balanced the best all-rounder (3379), each switching to a better
/// weapon as soon as the empire has it (3362); these tests give the empire harmless reference enemies, so a fight is
/// decided by how soon the building kills them. Each side of a ground fight remembers the enemy squads and combat
/// buildings it meets there (3380). The player sets the slots on the Building weapons screen, which a button in the
/// Armory opens, the Armory's own tabs being Weapons and Gear (3359, 3479); an automatic slot counts a weapon only
/// against what it hits (3483); Execute switches every combat building of the player's 25 turns later at the normal
/// pace, later at a slower one, at no cost; executing again starts the wait over and Cancel drops it, and a building
/// in a fight keeps the weapons it had when the fight started until the fight is over (3118, 3363). While a switch
/// waits the screen shows the turns left (3364). It lists the planets with combat buildings, their total first, and a
/// click on one opens its colony screen (3365).
/// </summary>
[TestClass]
public class BuildingWeaponPickTests : StarDriveTest
{
    const string Light = "TEST_LightGun";
    const string Heavy = "TEST_HeavyGun";
    const string Cheap = "TEST_CheapGun";
    const string Rifle = "TEST_PickRifle";
    const string Locked = "TEST_LockedGun";
    const string AntiAir = "TEST_AntiAirGun";
    const string Twin = "TEST_TwinGun";
    const string Critical = "TEST_CriticalGun";
    const string Piercer = "TEST_ShieldPiercer";
    const string Balanced = Empire.BalancedAutomatic;
    const string Infantry = Empire.InfantryAutomatic;
    const string Vehicle = Empire.VehicleAutomatic;
    readonly Planet Homeworld;
    readonly Map<Building, int> SlotsBefore = new();

    public BuildingWeaponPickTests()
    {
        foreach (Building template in ResourceManager.BuildingsDict.Values)
        {
            if (template.GroundWeaponSlots > 3)
            {
                SlotsBefore[template] = template.GroundWeaponSlots;
                template.GroundWeaponSlots = 3;
            }
        }
        try
        {
            Empire.RecountBuildingSlotSettingsForTesting();
            CreateUniverseAndPlayerEmpire();
            UState.Paused = false;
            Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
            Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
            AddWeapon(Light, GroundMount.Vehicle, damage: 24f, delay: 0.5f, cost: 6f);
            AddWeapon(Heavy, GroundMount.Vehicle, damage: 120f, delay: 4f, cost: 9f);
            AddWeapon(Cheap, GroundMount.Vehicle, damage: 5f, delay: 1f, cost: 4f);
            AddWeapon(Rifle, GroundMount.Infantry, damage: 10000f, delay: 1f, cost: 5f);
            AddWeapon(Locked, GroundMount.Vehicle, damage: 1000f, delay: 1f, cost: 20f);
            foreach (string uid in new[] { Light, Heavy, Cheap, Rifle })
                Player.UnlockEmpireGroundWeapon(uid);
            FieldSetup.GiveHarmlessReferenceEnemies(Player);
        }
        catch
        {
            RemoveTestWeapons();
            throw;
        }
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        foreach (KeyValuePair<Building, int> before in SlotsBefore)
            before.Key.GroundWeaponSlots = before.Value;
        Empire.RecountBuildingSlotSettingsForTesting();
        foreach (string uid in new[] { Light, Heavy, Cheap, Rifle, Locked, AntiAir, Twin, Critical, Piercer })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        FieldSetup.RemoveHarmlessReferenceGun();
    }

    static void AddWeapon(string uid, GroundMount mount, float damage, float delay, float cost, float hard = -1f, float crit = 0f)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = hard >= 0f ? hard : damage, CritChance = crit,
            HitChance = 100f, FireDelay = delay, GroundMount = mount,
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

    // the player meets that many enemy vehicles of this armor at war, which its reference enemies' vehicles then wear
    void MeetVehicles(float armor, bool airborne = false, int count = 1)
    {
        SetWar(Player, Enemy, true);
        for (int i = 0; i < count; ++i)
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Vehicles, armor, 0f, airborne);
        Player.UpdateHeavyTeams();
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
        Assert.IsFalse(Empire.FitsBuildings(new WeaponTemplate { UID = "TEST_NoClass", GroundDamageSoft = 500f, GroundDamageHard = 500f, HitChance = 100f, FireDelay = 1f }),
                       "never a weapon naming no class, which never loads (3150)");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull(Rifle)), "never an infantry weapon");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull("Antlion Mandibles")), "nor a creature's");
        string[] listed = Player.BuildingWeapons().Select(w => w.UID).Where(uid => uid.StartsWith("TEST_")).ToArray();
        CollectionAssert.AreEqual(new[] { Cheap, Light, Heavy }, listed, "the screen lists the unlocked ones that fit, cheapest first");
    }

    [TestMethod]
    public void TheSlotsStartBalancedInfantryAndVehicleAndABuildingWithMoreThanFiveStartsOver()
    {
        AssertEqual(3, Empire.BuildingSlotSettingCount(), "as many slots as the largest buildings have (3360), held at 3 here");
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
            CollectionAssert.AreEqual(new[] { Balanced, Infantry, Vehicle, Infantry, Vehicle }, Player.CurrentBuildingSlotSettings(),
                                      "slot 4 Infantry and slot 5 Vehicle automatic, as slots 2 and 3 (3378)");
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
    public void AtPeaceEverySlotTakesTheWeaponThatKillsTheReferenceEnemiesSoonest()
    {
        CollectionAssert.AreEqual(new[] { Light, Light, Light, Light }, Slots(4),
                                  "48 a second against soldiers and 38 through a tank's armor of 5, to the heavy gun's 30 and 29");
    }

    [TestMethod]
    public void AtWarBalancedTakesTheBestAllRounderInfantryFightsSoldiersAndVehicleVehicles()
    {
        MeetVehicles(0f);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(0).UID, "against enemy vehicles with no armor the light gun is best everywhere");
        MeetVehicles(30f);
        CollectionAssert.AreEqual(new[] { Heavy, Light, Heavy, Heavy }, Slots(4),
            "against the vehicles met, 15 armor on average, Balanced takes the heavy gun, whose weaker side, 26 a second through the "
            + "armor, beats the light gun's 18 (3379); the light is best against soldiers, the heavy against the armor; a fourth "
            + "slot starts over at slot 1");
    }

    [TestMethod]
    public void AnAutomaticSlotTakesABetterWeaponAsSoonAsItIsUnlocked()
    {
        MeetVehicles(15f);
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(2).UID, "setup: Vehicle automatic fires the heavy gun");
        Player.UnlockEmpireGroundWeapon(Locked);
        Assert.AreEqual(Locked, Player.GroundWeaponForSlot(2).UID, "and the new gun as soon as it is unlocked, with no switch to wait for (3362)");
        Assert.AreEqual(0, Player.BuildingSwitchTurnsLeft, "nothing waits");
    }

    [TestMethod]
    public void ExecuteSwitchesTheBuildingsTwentyFiveTurnsLaterAtNoCostAndAgainStartsTheWaitOver()
    {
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
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Balanced, Heavy, Vehicle }), "setup: a switch is ordered");
        PassTurns(24);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "setup: still waiting");
        Assert.IsTrue(Player.Update(UState, new FixedSimTime(UState.P.TurnTimer + 1f)), "setup: the empire's turn ran");
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID, "the empire's own 25th turn switches the buildings (3363)");
    }

    [TestMethod]
    public void AnEmpireLearnsTheArmorOfTheEnemysVehiclesOnlyFromItsOwnGroundFights()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        foreach (Troop t in theirs.Troops.GetTroopsOf(Enemy).ToArray())
            theirs.Troops.TryRemoveTroop(t, quiet: true);
        Troop far = ResourceManager.CreateTroop("Spider Tank", Enemy);
        far.UnitArmor = 3;
        theirs.AddTroop(far);
        SetWar(Player, Enemy, true);
        Player.UpdateHeavyTeams();
        Assert.AreEqual(new ArmorAndResist(Empire.DefaultEnemyVehicleArmor, 0f), Player.BuildingPickArmor,
                        "a tank on the enemy's own planet that no fight of ours met is not counted: the default until we meet one (3380)");

        Troop tank = ResourceManager.CreateTroop("Spider Tank", Enemy);
        tank.UnitArmor = 3;
        tank.UnitAPResist = 2;
        foreach (TroopUnit unit in tank.Units)
        {
            unit.Equipment = null;
            unit.MoreGear = null;
        }
        Homeworld.AddTroop(tank);
        for (int i = 0; i < 5; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight on our homeworld");
        Player.UpdateHeavyTeams();
        Assert.AreEqual(new ArmorAndResist(3f, 2f), Player.BuildingPickArmor, "the tank our buildings fight is: the picks count its armor and AP resist");
        AssertEqual(1, Player.GroundForcesMetForTesting(Enemy).Length, "once, though the fight goes on");

        SetWar(Player, Enemy, false);
        Player.UpdateHeavyTeams();
        Assert.AreEqual(default(ArmorAndResist), Player.BuildingPickArmor, "at peace the picks count no armor");
    }

    [TestMethod]
    public void AnEmpireNotesWhetherTheEnemyVehiclesItsFightsMeetFly()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool wasAirborne = body.Airborne;
        try
        {
            body.Airborne = true;
            SetWar(Player, Enemy, true);
            Troop tank = ResourceManager.CreateTroop("Spider Tank", Enemy);
            Assert.IsTrue(tank.IsAirborne, "setup: an airborne tank");
            Homeworld.AddTroop(tank);
            for (int i = 0; i < 5; ++i)
                GroundFight.Update(Homeworld, 0.02f);
            Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight on our homeworld");
            Assert.IsTrue(Player.GroundForcesMetForTesting(Enemy).Single().Airborne, "the fight notes that the tank it met flies");
            Player.UpdateHeavyTeams();
            AssertEqual(0.001f, 1f, Player.BuildingPickArmor.AirShare, "so all of the enemy vehicles met fly (3483)");
        }
        finally
        {
            body.Airborne = wasAirborne;
        }
    }

    [TestMethod]
    public void AnAutomaticSlotCountsAWeaponOnlyAgainstWhatItHits()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = AntiAir, Name = AntiAir, GroundDamageSoft = 100_000f, GroundDamageHard = 100_000f, HitChance = 100f, FireDelay = 1f,
            GroundMount = GroundMount.Vehicle, Hits = GroundMount.Airborne, GroundEffectiveRange = 100f, GroundMaxRange = 100f, GroundCost = 5f,
        });
        Player.UnlockEmpireGroundWeapon(AntiAir);
        Assert.AreNotEqual(AntiAir, Player.AutomaticBuildingWeapon(1).UID, "Infantry automatic never takes a weapon that cannot hit soldiers");
        Assert.AreNotEqual(AntiAir, Player.AutomaticBuildingWeapon(2).UID, "nor Vehicle automatic while no enemy vehicle met flies");
        MeetVehicles(0f, airborne: true, count: 2);
        AssertEqual(0.001f, 1f, Player.BuildingPickArmor.AirShare, "setup: every enemy vehicle met flies");
        Assert.AreEqual(AntiAir, Player.AutomaticBuildingWeapon(2).UID, "then it takes the weapon that downs them soonest (3483)");
        MeetVehicles(0f);
        AssertEqual(0.001f, 2f / 3f, Player.BuildingPickArmor.AirShare, "setup: one of the three met is on the ground");
        Assert.AreEqual(Light, Player.AutomaticBuildingWeapon(2).UID,
                        "and once some are on the ground, the gun that kills them all, the fights against each kind weighed by its share");
    }

    [TestMethod]
    public void AWarDeclaredDuringAFightIsMetWithinItsNextFiveSeconds()
    {
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        CreateThirdMajorEmpire();
        SetWar(Player, ThirdMajor, false);
        Troop guests = ResourceManager.CreateTroop("Space Marine", ThirdMajor);
        Homeworld.AddTroop(guests);
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: we fight the enemy");
        AssertEqual(0, Player.GroundForcesMetForTesting(ThirdMajor).Length, "setup: at peace with the guests, they are not met");

        SetWar(Player, ThirdMajor, true);
        for (int i = 0; i < 260; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(1, Player.GroundForcesMetForTesting(ThirdMajor).Length, "a war declared during the fight: met within 5 s (3380)");
    }

    [TestMethod]
    public void AFightThatStartsAgainWithNoSquadLandingMeetsItsEnemiesAgain()
    {
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(raiders);
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");
        AssertEqual(1, Player.GroundForcesMetForTesting(Enemy).Length, "setup: the raiders met");

        SetWar(Player, Enemy, false);
        for (int i = 0; i < 500 && Homeworld.Troops.Field.Fighting; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: peace ends the fight, the raiders staying");
        SetWar(Player, Enemy, true);
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: war starts it again");
        AssertEqual(2, Player.GroundForcesMetForTesting(Enemy).Length, "the new fight meets them again (3380)");
    }

    [TestMethod]
    public void EachSideOfAGroundFightRemembersEveryEnemySquadAndCombatBuildingOncePerFight()
    {
        Troop ours = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(ours);
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Enemy);
        Homeworld.AddTroop(raiders);
        Homeworld.AddTroop(tanks);
        int buildings = Homeworld.Buildings.ToArray().Count(GroundFight.StandsInFight);
        Assert.IsTrue(buildings > 0, "setup: our combat buildings stand in the fight");
        for (int i = 0; i < 5; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight goes on");

        GroundForceMet[] seenByUs = Player.GroundForcesMetForTesting(Enemy);
        AssertEqual(2, seenByUs.Length, "we met their two squads once each, though our squad and our buildings both fought them (3380)");
        Assert.IsTrue(seenByUs.Count(m => m.Kind == MetGroundForce.Soldiers) == 1 && seenByUs.Count(m => m.Kind == MetGroundForce.Vehicles) == 1,
                      "their marines as soldiers and their tanks as vehicles");
        AssertEqual(0.001f, tanks.AverageArmor(livingOnly: false), seenByUs.First(m => m.Kind == MetGroundForce.Vehicles).Armor,
                    "with the tanks' armor");
        GroundForceMet[] seenByThem = Enemy.GroundForcesMetForTesting(Player);
        AssertEqual(1 + buildings, seenByThem.Length, "they met our squad and each of our combat buildings");
        AssertEqual(buildings, seenByThem.Count(m => m.Kind == MetGroundForce.Building), "the buildings as buildings");

        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(3, Player.GroundForcesMetForTesting(Enemy).Length, "a squad landing during the fight is met when it joins");
        Homeworld.Troops.TryRemoveTroop(tanks, quiet: true);
        Homeworld.AddTroop(tanks);
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(4, Player.GroundForcesMetForTesting(Enemy).Length, "and one that left and landed again is met again");

        foreach (Troop t in Homeworld.Troops.GetTroopsOf(Enemy).ToArray())
            Homeworld.Troops.TryRemoveTroop(t, quiet: true);
        for (int i = 0; i < 500 && Homeworld.Troops.Field.Fighting; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(2 * buildings, Enemy.GroundForcesMetForTesting(Player).Count(m => m.Kind == MetGroundForce.Building),
                    "a new fight meets our combat buildings again");

        for (int i = 0; i < Empire.GroundForcesRemembered; ++i)
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 0f, 0f);
        GroundForceMet[] kept = Player.GroundForcesMetForTesting(Enemy);
        Assert.IsTrue(kept.Length == Empire.GroundForcesRemembered && kept.All(m => m.Kind == MetGroundForce.Soldiers),
                      "only the last 30 are remembered");
    }

    [TestMethod]
    public void AFightingBuildingKeepsItsWeaponsUntilTheFightIsOver()
    {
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
    public void AgainstArmorNoHitGetsThroughTheVehicleSlotTakesTheWeaponWhoseCriticalHitsDo()
    {
        AddWeapon(Critical, GroundMount.Vehicle, damage: 24f, delay: 0.5f, cost: 6f, crit: 50f);
        Player.UnlockEmpireGroundWeapon(Critical);
        MeetVehicles(1_000_000f);
        Assert.AreEqual(Critical, Player.GroundWeaponForSlot(2).UID,
                        "a critical hit ignores armor, so the light gun's twin with half its hits critical, not the building's own default weapon");
        Assert.AreEqual(Critical, Player.GroundWeaponForSlot(0).UID, "and Balanced, every other weapon's weaker side doing nothing");
    }

    [TestMethod]
    public void AnAutomaticSlotCountsTheShieldsOfTheEnemySoldiersMetAndAWeaponsShieldPenetration()
    {
        AddWeapon(Piercer, GroundMount.Vehicle, damage: 15f, delay: 0.5f, cost: 6f);
        ((WeaponTemplate)ResourceManager.GetGroundWeaponOrNull(Piercer)).ShieldPenChance = 100f;
        Player.UnlockEmpireGroundWeapon(Piercer);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "setup: against soldiers with no shields the light gun's 24 a shot beats 15");
        SetWar(Player, Enemy, true);
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 0f, 0f, shield: 40f);
        Player.UpdateHeavyTeams();
        Assert.AreEqual(Piercer, Player.GroundWeaponForSlot(1).UID,
                        "against the 40-point shields of the soldiers met, the gun whose every hit gets past them (3790, 3796)");
    }

    [TestMethod]
    public void AnAutomaticSlotCountsTheArmorOfTheEnemySoldiersMet()
    {
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "setup: against soldiers with no armor the light gun, 48 a second to 30");
        SetWar(Player, Enemy, true);
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 20f, 0f);
        Player.UpdateHeavyTeams();
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID,
                        "against the soldiers met with armor 20, the heavy gun, 25 a second through it to the light gun's 8 (3796)");
    }

    [TestMethod]
    public void ATieGoesToTheWeaponBetterAgainstTheOtherKind()
    {
        AddWeapon(Twin, GroundMount.Vehicle, damage: 24f, delay: 0.5f, cost: 6f, hard: 60f);
        Player.UnlockEmpireGroundWeapon(Twin);
        Assert.AreEqual(Twin, Player.GroundWeaponForSlot(1).UID,
                        "Infantry automatic: its fights against soldiers are the light gun's, so its 60 hard damage to the light gun's 24 decides, "
                        + "not the light gun coming first by name");
    }

    [TestMethod]
    public void TheSlotsTheSwitchWaitingAndAFightingBuildingsWeaponsAreSaved()
    {
        SetWar(Player, Enemy, true);
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Vehicles, 0.5f, 1f, airborne: true);
        Player.SetBuildingSlotSettingsForTesting(new[] { Balanced, Heavy, Vehicle });
        UState.StarDate = 1001f;
        Assert.IsTrue(Player.OrderBuildingSwitch(new[] { Cheap, Heavy, Infantry }), "setup: a switch waits");
        PassTurns(5);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.Building.GroundSlots > 0);
        tile.Building.GroundSlotWeapons = new[] { Cheap };
        tile.Building.MetByEmpires = new() { Enemy.Id };

        SavedGame save = Universe.Save("UnitTest.BuildingWeaponPicks", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Empire player = loaded.UState.Player;

        CollectionAssert.AreEqual(new[] { Balanced, Heavy, Vehicle }, player.CurrentBuildingSlotSettings());
        CollectionAssert.AreEqual(new[] { Cheap, Heavy, Infantry }, player.PendingBuildingSlotSettingsCopy());
        AssertEqual(20, player.BuildingSwitchTurnsLeft, "with its turns left");
        Empire enemy = loaded.UState.GetEmpireById(Enemy.Id);
        GroundForceMet[] met = player.GroundForcesMetForTesting(enemy);
        Assert.IsTrue(met.Length == 1 && met[0].Kind == MetGroundForce.Vehicles && met[0].Armor == 0.5f && met[0].Resist == 1f && met[0].Airborne,
                      "the enemy forces it met, with their AP resist and whether they fly (3380, 3438, 3483)");
        Assert.AreEqual(new ArmorAndResist(0.5f, 1f, 1f), player.BuildingPickArmor, "and what they tell, worked out again at load");
        Building back = loaded.UState.GetPlanet(Homeworld.Id).TilesList.First(t => t.X == tile.X && t.Y == tile.Y).Building;
        Assert.AreEqual(Cheap, back.GroundWeapon(0, player).UID, "the weapon a fighting building locked");
        CollectionAssert.AreEqual(new[] { Enemy.Id }, back.MetByEmpires?.ToArray(), "and who has met it in this fight");
    }

    [TestMethod]
    public void TheArmorysBuildingWeaponsTabOpensThePageWhereTheSlotsAreSetAndExecuted()
    {
        bool paused = UState.Paused;
        var armory = new ArmoryScreen(Universe, null);
        BuildingWeaponsScreen screen = null;
        try
        {
            armory.LoadContent();
            CollectionAssert.AreEqual(new[] { Localizer.Token(GameText.ArmoryTabWeapons), Localizer.Token(GameText.ArmoryTabGear) },
                                      armory.GearTabsForTesting.Select(t => t.Title).ToArray(),
                                      "the Armory's tabs: Weapons and Gear, armor listed under Gear, no Buildings (3359)");
            UIButton tab = armory.PageTabForTesting(ArmoryPage.BuildingWeapons);
            tab.OnClick(tab);
            screen = Universe.ScreenManager.FindScreen<BuildingWeaponsScreen>();
            Assert.IsNotNull(screen, "its Building weapons tab opens the page (3418)");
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
            screen.Update(1f / 60f);
            Assert.IsTrue(Player.PendingBuildingSlotSettingsCopy() == null
                          && !screen.ExecuteButtonForTesting.Enabled && !screen.CancelButtonForTesting.Enabled,
                          "Execute goes through the sim thread, both buttons grayed until it has run");
            Universe.InvokePendingSimThreadActions();
            screen.Update(1f / 60f);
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
            Assert.IsTrue(rows.ContainsKey(GameText.GroundDpsSoftHard) && !rows.ContainsKey(GameText.ProductionCost),
                          "the Active Item panel gives a weapon's numbers without its cost, as arming buildings costs nothing (3366)");

            screen.CancelButtonForTesting.OnClick(screen.CancelButtonForTesting);
            Universe.InvokePendingSimThreadActions();
            screen.Update(1f / 60f);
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
        BuildingWeaponsScreen screen = null;
        try
        {
            armory.LoadContent();
            armory.ShowPage(ArmoryPage.BuildingWeapons);
            screen = (BuildingWeaponsScreen)armory.PageScreenForTesting;
            AssertEqual(expected, screen.CombatBuildings, "the total of combat buildings (3365)");
            BuildingPlanetItem home = screen.PlanetListForTesting.AllEntries.First(e => e.Planet == Homeworld);
            AssertEqual(2, screen.PlanetListForTesting.AllEntries.Count, "a row for each planet with combat buildings");
            AssertEqual(homeSlots, home.Slots, "with its total slots");
            Assert.IsTrue(home.Buildings > 0 && home.Buildings + screen.PlanetListForTesting.AllEntries.First(e => e.Planet == second).Buildings == expected,
                          "and its combat buildings");

            Universe.pInfoUI ??= new PlanetInfoUIElement(new SDGraphics.Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
            screen.PlanetListForTesting.OnItemClicked(home);
            Assert.IsTrue(screen.IsExiting && armory.IsExiting, "a click on a planet leaves the page and the Armory");
            Assert.AreEqual(Homeworld, Universe.SelectedPlanet, "for that planet's colony screen");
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
}
