using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon has soft damage, against soldiers, and hard damage, against vehicles and combat buildings, set by
/// GroundDamageSoft and GroundDamageHard; one left out is 0, and a weapon with neither cannot be carried (3371, 3372).
/// The target's armor comes off after (3373). Infantry automatic picks a building weapon by its reference fight against
/// soldiers, where its soft damage counts, Vehicle automatic by its fight against vehicles, where its hard damage
/// counts, and Balanced the one whose weaker side is strongest (3379, 3796), and the AI arms its main teams by soft
/// damage, with a weapon aiming at troops first when it has one, and its heavy team by hard, and gives a vehicle whose
/// main weapon does not aim at troops first one that does in its other slot (3801, 3802); the screens show both as soft
/// / hard (3374). A weapon goes for the kind of unit it hurts more, among the units in its reach or, with none there,
/// the nearest, and when both are equal for the nearest of either kind (3375, 3893), and a squad's strength counts the
/// average of the two (3376).
/// </summary>
[TestClass]
public class SoftHardDamageTests : StarDriveTest
{
    const string Gun = "TEST_SoftHardGun";
    const string Other = "TEST_SoftHardOther";
    const string Third = "TEST_SoftHardThird";
    const string Fourth = "TEST_SoftHardFourth";
    const string Fifth = "TEST_SoftHardFifth";
    const float Full = 1000f;
    const float Step = 0.02f;
    readonly Planet Homeworld;

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public SoftHardDamageTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        foreach (string uid in new[] { Gun, Other, Third, Fourth, Fifth })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        RemoveHarmlessReferenceGun();
    }

    static WeaponTemplate AddWeapon(string uid, float soft, float hard, GroundMount mount = GroundMount.Vehicle,
                                    GroundTarget aim = GroundTarget.Any, bool beam = false, float delay = 100f, float range = 500f)
    {
        ResourceManager.RemoveGroundWeaponForTesting(uid);
        var w = new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = soft, GroundDamageHard = hard, HitChance = 100f, FireDelay = delay,
            GroundEffectiveRange = range / 2f, GroundMaxRange = range, GroundMount = mount, GroundTarget = aim,
            IsBeam = beam, BeamDuration = beam ? 1f : 0f,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    Troop Place(string body, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(body, owner);
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            unit.MoreWeapons = null;
            TakeOffPieces(unit);
            unit.HP = Full;
        }
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: the {body} squad of {owner.Name} is on the planet");
        return troop;
    }

    static void Aim(TroopUnit shooter, string weapon, TroopUnit target, Building building = null)
    {
        shooter.Weapon = weapon;
        shooter.Cooldown = 0f;
        shooter.Target = target;
        shooter.TargetBuilding = building;
    }

    [TestMethod]
    public void AShotDealsItsSoftDamageToASoldierAndItsHardDamageToAVehicleOrABuilding()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        WeaponTemplate w = AddWeapon(Gun, soft: 3f, hard: 7f);
        Troop shooters = Place("Space Marine", Enemy);
        Troop soldiers = Place("Space Marine", Player);
        Troop tanks = Place("Spider Tank", Player);
        soldiers.UnitSpeed = 0f;
        tanks.UnitSpeed = 0f;
        Deploy(shooters, 60f);
        Deploy(soldiers, 100f);
        Deploy(tanks, 100f);
        TroopUnit soldier = soldiers.Units[0], tank = tanks.Units[0];
        Aim(shooters.Units[0], Gun, soldier);
        Aim(shooters.Units[1], Gun, tank);
        Aim(shooters.Units[2], Gun, null, b);
        float hp = b.GroundHP;
        float soft = GroundFight.ShotDamage(w, Enemy, shooters.LevelDamageMultiplier, hard: false);
        float hard = GroundFight.ShotDamage(w, Enemy, shooters.LevelDamageMultiplier, hard: true);
        AssertEqual(0.001f, 7f / 3f, hard / soft, "setup: the shots' hard damage is 7 to their soft 3");

        GroundFight.Update(Homeworld, Step);
        AssertEqual(0.001f, Full - (soft - soldiers.ArmorOf(soldier)), soldier.HP, "a soldier takes the soft damage, less his armor (3371, 3373)");
        AssertEqual(0.001f, Full - (hard - tanks.ArmorOf(tank)), tank.HP, "a vehicle the hard damage, less its armor");
        AssertEqual(0.001f, hard - b.ActualGroundArmor, hp - b.GroundHP,
                    "and a combat building the hard damage, less its armor");

        AddWeapon(Gun, soft: 0f, hard: 7f);
        Aim(shooters.Units[0], Gun, soldier);
        float before = soldier.HP;
        GroundFight.Update(Homeworld, Step);
        AssertEqual(0.001f, before, soldier.HP, "a weapon with no soft damage does nothing to a soldier (3372)");
    }

    [TestMethod]
    public void ABeamBurnsASoldierWithItsSoftDamageASecondAndAVehicleWithItsHard()
    {
        DisarmBuildings(Homeworld);
        WeaponTemplate w = AddWeapon(Gun, soft: 2f, hard: 5f, beam: true);
        Troop shooters = Place("Space Marine", Enemy);
        Troop soldiers = Place("Space Marine", Player);
        Troop tanks = Place("Spider Tank", Player);
        tanks.UnitArmor = 1;
        soldiers.UnitSpeed = 0f;
        tanks.UnitSpeed = 0f;
        Deploy(shooters, 60f);
        Deploy(soldiers, 100f);
        Deploy(tanks, 100f);
        TroopUnit soldier = soldiers.Units[0], tank = tanks.Units[0];
        Aim(shooters.Units[0], Gun, soldier);
        Aim(shooters.Units[1], Gun, tank);
        float soft = GroundFight.ShotDamage(w, Enemy, shooters.LevelDamageMultiplier, hard: false);
        float hard = GroundFight.ShotDamage(w, Enemy, shooters.LevelDamageMultiplier, hard: true);

        for (int i = 0; i < 60; ++i)
            GroundFight.Update(Homeworld, Step);
        AssertEqual(0.05f, Full - (soft - soldiers.ArmorOf(soldier)), soldier.HP, "a second of beam burns a soldier with its soft damage a second");
        AssertEqual(0.05f, Full - (hard - tanks.ArmorOf(tank)), tank.HP, "and a vehicle with its hard");
    }

    [TestMethod]
    public void AUnitGoesForTheKindOfUnitItsWeaponHurtsMoreAndOtherwiseForTheNearest()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Place("Space Marine", Enemy);
        Troop soldiers = Place("Space Marine", Player);
        Troop tanks = Place("Spider Tank", Player);
        TroopUnit shooter = shooters.Units[0];

        TroopUnit Pick(float soft, float hard, float soldiersX, float tanksX)
        {
            AddWeapon(Gun, soft, hard, range: 10f);
            Deploy(shooters, 60f, GroundFight.MiddleY);
            Deploy(soldiers, soldiersX, GroundFight.MiddleY);
            Deploy(tanks, tanksX, GroundFight.MiddleY);
            Aim(shooter, Gun, null);
            GroundFight.Update(Homeworld, Step);
            Assert.IsNotNull(shooter.Target, "setup: the shooter picks a unit");
            return shooter.Target;
        }

        AssertEqual(0.001f, Troop.ReferenceHardShot / Troop.ReferenceSoftShot, GroundFight.VehiclesFirstRatio,
                    "setup: the line is the rating's reference shots, 60 against 12");
        Assert.IsTrue(tanks.Units.ContainsRef(Pick(soft: 1f, hard: 6f, soldiersX: 80f, tanksX: 150f)),
                      "with none in reach, a weapon whose hard damage is above 5 times its soft goes for the vehicles, past nearer soldiers (3470 A, 3893)");
        Assert.IsTrue(soldiers.Units.ContainsRef(Pick(soft: 1f, hard: 3f, soldiersX: 150f, tanksX: 80f)),
                      "one whose hard damage is higher but below 5 times its soft for the soldiers, past nearer vehicles");
        Assert.IsTrue(soldiers.Units.ContainsRef(Pick(soft: 5f, hard: 1f, soldiersX: 150f, tanksX: 80f)),
                      "and so one whose soft damage is higher");
        Assert.IsTrue(soldiers.Units.ContainsRef(Pick(soft: 1f, hard: 5f, soldiersX: 80f, tanksX: 150f))
                      && tanks.Units.ContainsRef(Pick(soft: 1f, hard: 5f, soldiersX: 150f, tanksX: 80f)),
                      "and one right on the line for the nearest");

        shooters.UnitSpeed = 0f;
        AddWeapon(Gun, soft: 1f, hard: 6f);
        Deploy(soldiers, 80f, GroundFight.MiddleY);
        Deploy(tanks, 150f, GroundFight.MiddleY);
        int atTanks = 0;
        for (int i = 0; i < 20; ++i)
        {
            Aim(shooter, Gun, null);
            GroundFight.Update(Homeworld, Step);
            if (tanks.Units.ContainsRef(shooter.Target))
                ++atTanks;
        }
        AssertEqual(20, atTanks, "a unit that stands picks among the vehicles in reach too, every time");

        AddWeapon(Gun, soft: 1f, hard: 5f);
        int atSoldiers = 0;
        for (int i = 0; i < 20; ++i)
        {
            Aim(shooter, Gun, null);
            GroundFight.Update(Homeworld, Step);
            if (soldiers.Units.ContainsRef(shooter.Target))
                ++atSoldiers;
        }
        Assert.IsTrue(atSoldiers > 0, "and one on the line, among every unit in reach");
    }

    [TestMethod]
    public void OnTheMoveAUnitFiresAtAnEnemyInItsReachBeforeWalkingToTheKindItPrefers()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Place("Space Marine", Enemy);
        Troop soldiers = Place("Space Marine", Player);
        Troop tanks = Place("Spider Tank", Player);
        soldiers.UnitSpeed = 0f;
        tanks.UnitSpeed = 0f;
        TroopUnit shooter = shooters.Units[0];
        AddWeapon(Gun, soft: 1f, hard: 6f, range: 100f);
        Deploy(shooters, 60f, GroundFight.MiddleY);
        Deploy(soldiers, 100f, GroundFight.MiddleY);
        Deploy(tanks, 200f, GroundFight.MiddleY);

        Aim(shooter, Gun, null);
        GroundFight.Update(Homeworld, Step);
        Assert.IsTrue(soldiers.Units.ContainsRef(shooter.Target),
                      "a weapon that goes for vehicles first fires at the soldiers in its reach before the vehicles beyond it (3893)");
        AssertEqual(0.001f, 60f, shooter.X, "from where it stands, not walking to the vehicles");

        Aim(shooter, Gun, tanks.Units[0]);
        for (int i = 0; i < GroundFight.ReachScanSteps; ++i)
            GroundFight.Update(Homeworld, Step);
        Assert.IsTrue(soldiers.Units.ContainsRef(shooter.Target),
                      "and leaves a vehicle it was walking to for a soldier in its reach, looking around every few steps on its way");
    }

    [TestMethod]
    public void ACombatBuildingGoesForTheKindOfUnitItsWeaponHurtsMore()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Gun, soft: 1f, hard: 6f);
        Player.UnlockEmpireGroundWeapon(Gun);
        Player.SetBuildingSlotSettingsForTesting(Enumerable.Repeat(Gun, Empire.BuildingSlotSettingCount()).ToArray());
        b.GroundSlotWeapons = null;
        Troop soldiers = Place("Space Marine", Enemy);
        Troop tanks = Place("Spider Tank", Enemy);
        Deploy(soldiers, 60f);
        Deploy(tanks, 60f);
        GroundFight.Update(Homeworld, Step);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player)?.UID, "setup: the building fires the test gun");

        int picks = 0, atTanks = 0;
        for (int i = 0; i < 20; ++i)
        {
            for (int slot = 0; slot < b.GroundSlotTargets.Length; ++slot)
                b.GroundSlotTargets[slot] = null;
            GroundFight.Update(Homeworld, Step);
            foreach (TroopUnit target in b.GroundSlotTargets)
            {
                ++picks;
                if (tanks.Units.ContainsRef(target))
                    ++atTanks;
            }
        }
        Assert.IsTrue(picks > 0, "setup: the building picks targets");
        AssertEqual(picks, atTanks, "a building whose weapon's hard damage is above 5 times its soft fires at the vehicles every time (3470 A)");
    }

    [TestMethod]
    public void ASquadsStrengthCountsTheAverageOfItsSoftAndHardDamage()
    {
        float StrengthWith(float soft, float hard)
        {
            AddWeapon(Gun, soft, hard, GroundMount.Infantry).Tag_Guided = true;
            Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
            foreach (TroopUnit unit in squad.Units)
            {
                unit.Weapon = Gun;
                TakeOffPieces(unit);
            }
            return squad.FormulaStrengthFor(Player);
        }

        float softOnly = StrengthWith(8f, 0f);
        Assert.IsTrue(softOnly > 0f, "setup: a weapon hurting only soldiers rates");
        AssertEqual(0.001f, StrengthWith(4f, 4f), softOnly,
                    "8 soft and no hard rates as 4 of each, their average (3376), for a guided weapon, whose chance no target's speed changes");
        AssertEqual(0.001f, softOnly, StrengthWith(0f, 8f), "and so does 8 hard and no soft");
        Assert.IsTrue(StrengthWith(8f, 8f) > softOnly * 1.3f, "8 of each rates above either alone");
    }

    [TestMethod]
    public void TheAIArmsItsMainTeamsByTheirSoftDamageAndItsHeavyTeamByItsHard()
    {
        AddWeapon(Gun, soft: 100f, hard: 0f, GroundMount.Infantry, GroundTarget.Units, delay: 1f);
        AddWeapon(Other, soft: 60f, hard: 200f, GroundMount.Infantry, GroundTarget.Units, delay: 1f);
        AddWeapon(Third, soft: 300f, hard: 10f, GroundMount.Infantry, GroundTarget.Buildings, delay: 1f);
        AddWeapon(Fourth, soft: 10f, hard: 120f, GroundMount.Infantry, GroundTarget.Buildings, delay: 1f);
        AddWeapon(Fifth, soft: 400f, hard: 10f, GroundMount.Infantry, GroundTarget.Any, delay: 1f);
        foreach (string uid in new[] { Gun, Other, Third, Fourth, Fifth })
            Player.UnlockEmpireGroundWeapon(uid);
        Player.SetHeavyTeamsForTesting(1);
        TroopDesign design = Player.ReferenceTroopDesign("Space Marine");
        CollectionAssert.AreEqual(new[] { Gun, Gun, Fourth }, Enumerable.Range(0, 3).Select(design.WeaponOf).ToArray(),
                                  "the main teams carry the rifle with the most soft damage, among those aiming at troops first though a weapon "
                                  + "aiming at anything has more (3801), and the heavy team the launcher with the most hard (3374)");

        TroopDesign automatic = Player.AutomaticTroopDesign("Space Marine");
        Assert.IsTrue(automatic.IsAutomatic && automatic.WeaponOf(0) != Fifth
                      && ResourceManager.GetGroundWeaponOrNull(automatic.WeaponOf(0)).GroundTarget == GroundTarget.Units,
                      $"the automatic design's main teams keep a weapon aiming at troops first too, not {automatic.WeaponOf(0)} (3801)");
    }

    [TestMethod]
    public void AVehicleWhoseMainWeaponAimsAtAnythingTakesOneAimingAtTroopsFirstInItsOtherSlot()
    {
        AddWeapon(Gun, soft: 100f, hard: 100f, aim: GroundTarget.Any, delay: 1f);
        AddWeapon(Other, soft: 120f, hard: 0f, aim: GroundTarget.Any, delay: 1f);
        AddWeapon(Third, soft: 60f, hard: 0f, aim: GroundTarget.Units, delay: 1f);
        foreach (string uid in new[] { Gun, Other, Third })
            Player.UnlockEmpireGroundWeapon(uid);
        Player.UnlockEmpireTroop("Ancient Assault Drone");
        TroopDesign design = Player.ReferenceTroopDesign("Ancient Assault Drone");
        Assert.IsTrue(design.IsAutomatic && design.WeaponOf(0) == Gun, "setup: its main weapon has the most damage on average");
        Assert.AreEqual(Third, design.WeaponAt(0, 1), "its second slot takes the weapon aiming at troops first, "
                                                     + "though one aiming at anything has more soft damage (3802)");
    }

    [TestMethod]
    public void TheAIArmsAVehicleByTheAverageOfSoftAndHardDamageAndItsOtherSlotByWhatItAdds()
    {
        AddWeapon(Gun, soft: 100f, hard: 100f, aim: GroundTarget.Units, delay: 1f);
        AddWeapon(Other, soft: 120f, hard: 0f, aim: GroundTarget.Any, delay: 1f);
        AddWeapon(Third, soft: 0f, hard: 90f, aim: GroundTarget.Buildings, delay: 1f);
        foreach (string uid in new[] { Gun, Other, Third })
            Player.UnlockEmpireGroundWeapon(uid);
        Player.UnlockEmpireTroop("Ancient Assault Drone");
        TroopDesign design = Player.ReferenceTroopDesign("Ancient Assault Drone");
        Assert.IsTrue(design.IsAutomatic, "setup: the drone's automatic design");
        Assert.AreEqual(Gun, design.WeaponOf(0), "its main weapon has the most damage on average, 100 to 120 soft and no hard (3374)");
        Assert.AreEqual(Third, design.WeaponAt(0, 1), "and its second slot the buildings-first weapon, which adds its hard damage though it hurts no soldier");
    }

    [TestMethod]
    public void InfantryAutomaticPicksABuildingWeaponBySoftDamageVehicleByHardAndBalancedTheBestAllRounder()
    {
        AddWeapon(Gun, soft: 100f, hard: 10f, aim: GroundTarget.Buildings, delay: 5f);
        AddWeapon(Other, soft: 10f, hard: 100f, aim: GroundTarget.Buildings, delay: 5f);
        AddWeapon(Third, soft: 50f, hard: 60f, aim: GroundTarget.Buildings, delay: 5f);
        AddWeapon(Fourth, soft: 90f, hard: 30f, aim: GroundTarget.Buildings, delay: 5f);
        AddWeapon(Fifth, soft: 50f, hard: 50f, aim: GroundTarget.Buildings, delay: 5f);
        foreach (string uid in new[] { Gun, Other, Third, Fourth, Fifth })
            Player.UnlockEmpireGroundWeapon(uid);
        GiveHarmlessReferenceEnemies(Player);
        string[] Picks() => Empire.AutomaticSettings.Select(s => Player.BuildingSettingWeapon(s)?.UID).ToArray();
        void MeetVehicles(float armor)
        {
            SetWar(Player, Enemy, true);
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Vehicles, armor, 0f);
            Player.UpdateHeavyTeams();
        }

        CollectionAssert.AreEqual(new[] { Third, Gun, Other }, Picks(),
                                  "at peace Infantry takes the weapon that kills the reference soldiers soonest, by its soft damage, and "
                                  + "Vehicle the one that kills the tanks soonest, by its hard damage through their armor of 5 (3374, 3796); "
                                  + "Balanced the one whose slower kill is quickest, its weaker side 50 soft and 55 through the armor, not the "
                                  + "best soldier killer, nor the 90 and 25 weapon (3379)");
        MeetVehicles(0f);
        CollectionAssert.AreEqual(new[] { Third, Gun, Other }, Picks(), "the same at war against the unarmored vehicles met");
        MeetVehicles(110f);
        Assert.AreEqual(Other, Player.BuildingSettingWeapon(Empire.BalancedAutomatic).UID,
                        "through the 55 armor of the vehicles met on average only 5 of the 50 and 60 weapon's hard damage gets through, "
                        + "so the 10 and 100 weapon, its weaker side 10 soft, is the better all-rounder");
    }

    [TestMethod]
    public void AWeaponDealingEitherDamageCanBeCarriedAndOneDealingNeitherCannot()
    {
        WeaponTemplate hardRifle = AddWeapon(Gun, soft: 0f, hard: 5f, GroundMount.Infantry);
        WeaponTemplate dudRifle = AddWeapon(Other, soft: 0f, hard: 0f, GroundMount.Infantry);
        WeaponTemplate hardCannon = AddWeapon(Third, soft: 0f, hard: 5f);
        WeaponTemplate dudCannon = AddWeapon(Fourth, soft: 0f, hard: 0f);
        foreach (string uid in new[] { Gun, Other, Third, Fourth })
            Player.UnlockEmpireGroundWeapon(uid);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");

        Assert.IsTrue(Player.CanArm(marine, hardRifle), "a weapon with only hard damage can be carried (3372)");
        Assert.IsFalse(Player.CanArm(marine, dudRifle), "one with neither cannot");
        Assert.IsTrue(Empire.FitsBuildings(hardCannon) && !Empire.FitsBuildings(dudCannon), "one with only hard damage can be fired by a building, one with neither cannot");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("ok", $"Version=4\nName=ok\nTroop=Space Marine\nWeapons={Gun}\n"), "ok"),
            "a design whose only weapon deals hard damage loads");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("ok", $"Version=4\nName=ok\nTroop=Ancient Assault Drone\nWeapons={Fourth} + {Third}\n"), "ok"),
            "and so does a vehicle whose second slot holds the weapon dealing damage");
    }

    [TestMethod]
    public void TheScreensShowSoftAndHardDamageAsSoftSlashHard()
    {
        WeaponTemplate rifle = AddWeapon(Gun, soft: 3f, hard: 7f, GroundMount.Infantry, delay: 1f);
        var rows = new Map<GameText, string>();
        ArmoryScreen.WeaponStatRows(rifle, Player, (label, value, _) => rows.Add(label, value), forBuilding: false);
        Assert.AreEqual("3 / 7", rows[GameText.ItemDamagePerShot], "the Armory's damage per shot");
        Assert.AreEqual("3 / 7", rows[GameText.GroundDpsSoftHard], "and its damage per second: every hit lands once a second");

        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Gun;
        float soft = squad.GroundDamagePerSecond(Player, hard: false);
        float hard = squad.GroundDamagePerSecond(Player, hard: true);
        AssertEqual(0.001f, 7f / 3f, hard / soft, "a squad's damage per second is soft and hard");
        Assert.AreEqual($"{soft.String(1)} / {hard.String(1)}", squad.GroundDamagePerSecondText(Player, 1), "and shown so");

        Player.UnlockEmpireGroundWeapon(Gun);
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine) && screen.Editor.NewDesign(marine), "setup: a marine design");
            Assert.IsTrue(screen.Editor.Put(LoadoutKind.Weapons, 0, Gun), "setup: team 1 carries the gun");
            screen.OnDesignChanged();
            TroopDesignEditor.TeamStats team = screen.Editor.StatsOf(0);
            AssertEqual(0.001f, 7f / 3f, team.HardDamagePerSecond / team.SoftDamagePerSecond, "a team's damage per second is soft and hard");
            var shown = new Array<string>();
            screen.TeamStatRows(0, (label, value, _) => { if (label == GameText.GroundDpsSoftHard) shown.Add(value); });
            Assert.AreEqual(WeaponTemplate.SoftHardText(team.SoftDamagePerSecond, team.HardDamagePerSecond, 2), shown.FirstOrDefault(), "and its card shows both");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }

        Building b = ArmedBuilding(Homeworld);
        AddWeapon(Other, soft: 3f, hard: 7f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Other);
        Player.SetBuildingSlotSettingsForTesting(Enumerable.Repeat(Other, Empire.BuildingSlotSettingCount()).ToArray());
        AssertEqual(0.001f, 7f / 3f, b.GroundDamagePerSecond(Player, hard: true, planetLevel: 1) / b.GroundDamagePerSecond(Player, hard: false, planetLevel: 1),
                    "a combat building's too");
    }
}
