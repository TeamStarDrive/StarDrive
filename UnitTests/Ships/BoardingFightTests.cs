using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A boarding fight is fought unit by unit every tick, all at point-blank (3565): the boarders fire at the ship's
/// internal defenses until they are broken, hitting them with hard damage through their armor, the HP of a point taken
/// off for each point (3566, 3573), and only then at the crew, and take the ship only once no crew infantry and no
/// defenses are left; a weapon fires only at what its Hits letters name; the defenses fire one soft shot a second for
/// every 10 points left, his shield and armor counting, a critical hit getting past his armor, 40% of that while the
/// ship is EMPed (3570, 3573, 3584); a shot goes at the first or the last living soldier of the other side (3583), and
/// every hit wounds at least 1 (3582); vehicles aboard neither fire nor are fired at (3564); kits heal on both sides and
/// the ship's sickbays heal its crew (3574); a crew can win; and the defenses' numbers come from Globals.yaml, a value
/// out of range used as the nearest allowed one with a warning (3577).
/// </summary>
[TestClass]
public class BoardingFightTests : StarDriveTest
{
    const string Infantry = "Space Marine";
    const string Vest = "TEST_BoardingVest";
    const string Shield = "TEST_BoardingShield";
    const string Kit = "TEST_BoardingKit";
    const string InfantryGun = "TEST_InfantryOnlyGun";
    const string BuildingGun = "TEST_BuildingOnlyGun";
    const string WeakGun = "TEST_WeakGun";
    readonly Ship Ship;
    readonly (float damage, float hit, float crit, float hp, float armor, int resist) Settings;

    public BoardingFightTests()
    {
        LoadStarterShips("TEST_Heavy Carrier mk1", "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Player.UnlockEmpireTroop(Infantry);
        Enemy.UnlockEmpireTroop(Infantry);
        ResourceManager.AddGroundGearForTesting(new GroundGear { UID = Vest, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 5 });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Shield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f, ShieldRechargeRate = 1f, ShieldRechargeDelay = 4f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear { UID = Kit, Group = GroundGear.HealingGroup, GroundMount = GroundMount.Infantry, HealPerSecond = 1f });
        AddGun(InfantryGun, GroundMount.Infantry, damage: 50f);
        AddGun(BuildingGun, GroundMount.GroundVehicle, damage: 1000f, projectiles: 10);
        AddGun(WeakGun, GroundMount.Any, damage: 1f, soft: 0f);
        GamePlayGlobals g = GlobalStats.Defaults;
        Settings = (g.BoardingDefenseShotDamage, g.BoardingDefenseHitChance, g.BoardingDefenseCritChance, g.BoardingDefenseHPPerPoint, g.BoardingDefenseArmor, g.BoardingDefenseAPResist);
        Ship = SpawnShip("TEST_Heavy Carrier mk1", Player, Vector2.Zero);
        Ship.KillAllTroops();
        AssertGreaterThan(Ship.CurrentMechanicalBoardingDefense, 0f, "setup: a ship with internal defenses");
    }

    [TestCleanup]
    public void RestoreSettings()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        (g.BoardingDefenseShotDamage, g.BoardingDefenseHitChance, g.BoardingDefenseCritChance, g.BoardingDefenseHPPerPoint, g.BoardingDefenseArmor, g.BoardingDefenseAPResist) = Settings;
        foreach (string uid in new[] { Vest, Shield, Kit })
            ResourceManager.RemoveGroundGearForTesting(uid);
        foreach (string uid in new[] { InfantryGun, BuildingGun, WeakGun })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddGun(string uid, GroundMount hits, float damage, int projectiles = 1, float? soft = null)
    {
        ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = soft ?? damage, GroundDamageHard = damage, HitChance = 100f, CritChance = 0f,
            FireDelay = 1f, GroundMount = GroundMount.Infantry, Hits = hits, ProjectileCount = projectiles,
        });
    }

    static void Arm(Troop squad, string gun)
    {
        foreach (TroopUnit unit in squad.Units)
        {
            unit.Weapon = gun;
            unit.MoreWeapons = null;
        }
    }

    void SetDefenses(float points)
        => typeof(Ship).GetProperty(nameof(Ship.CurrentMechanicalBoardingDefense))!.SetValue(Ship, points);

    Troop Squad(Empire owner, string gear = "-")
    {
        TroopDesign design = TroopDesign.Parse("x", $"Version=4\nName=TEST_Boarder\nTroop={Infantry}\nWeapons=Basic Rifle\nGear={gear}\n");
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, owner, out Troop squad), "setup: the squad");
        squad.LandOnShip(Ship);
        return squad;
    }

    void Fight(float seconds, float dt = 1f / 60f)
    {
        MethodInfo fight = typeof(Ship).GetMethod("UpdateBoardingFight", BindingFlags.Instance | BindingFlags.NonPublic);
        for (float t = 0f; t < seconds - 0.0001f; t += dt)
            fight.Invoke(Ship, new object[] { dt });
    }

    static float HP(Troop squad) => squad.Units.Sum(u => u.HP);

    [TestMethod]
    public void BoardersBreakTheDefensesBeforeTheyWoundTheCrew()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 0f;
        Troop crew = Squad(Player);
        for (int i = 0; i < 4; ++i)
            Squad(Enemy);
        float crewHP = HP(crew);

        for (int i = 0; i < 600 && Ship.CurrentMechanicalBoardingDefense > 0f; ++i)
        {
            Fight(0.1f);
            if (Ship.CurrentMechanicalBoardingDefense > 0f)
                AssertEqual(crewHP, HP(crew), "the crew is not fired at while the defenses stand");
        }
        AssertEqual(0f, Ship.CurrentMechanicalBoardingDefense, "setup: the boarders break the defenses");

        Fight(5f);
        AssertLessThan(HP(crew), crewHP, "then they fire at the crew");
    }

    [TestMethod]
    public void TheDefensesFireAShotASecondForEveryTenPointsLeftAndFewerWhileEMPed()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 1f;
        GlobalStats.Defaults.BoardingDefenseHitChance = 100f;
        Troop[] boarders = { Squad(Enemy), Squad(Enemy), Squad(Enemy) };
        foreach (Troop squad in boarders)
            Arm(squad, InfantryGun);
        float points = Ship.CurrentMechanicalBoardingDefense;
        AssertLessThan(points * 1.4f, boarders.Sum(HP), "setup: the boarders outlast the shots");

        float before = boarders.Sum(HP);
        Fight(10f);
        AssertEqual(1.01f, points, before - boarders.Sum(HP), "one shot a second for every 10 points left, each wounding 1, for 10 s");

        Ship.CauseEmpDamage(1_000_000f);
        Assert.IsTrue(Ship.EMPDisabled, "setup: the ship is EMPed");
        before = boarders.Sum(HP);
        Fight(10f);
        AssertEqual(1.01f, points * 0.4f, before - boarders.Sum(HP), "40% of that while EMPed");
    }

    [TestMethod]
    public void TheDefensesShotWoundsABoarderThroughHisShieldAndArmor()
    {
        GlobalStats.Defaults.BoardingDefenseHitChance = 100f;
        GlobalStats.Defaults.BoardingDefenseCritChance = 0f;
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Troop boarders = Squad(Enemy, $"{Vest} + {Shield}");
        TroopUnit unit = boarders.Units[0];
        float shield = Troop.ShieldOfPieces(unit).Max;
        int armor = boarders.ArmorOf(unit);
        Assert.IsTrue(shield > 0f && armor >= 5, "setup: the boarders wear a shield and armor");
        float before = HP(boarders);
        AssertGreaterThan(Ship.BoardingDefenseShotsPerSecond * 0.25f, 1f, "setup: a quarter of a second is time for a shot");
        AssertLessThan(Ship.BoardingDefenseShotsPerSecond * 0.25f, 2f, "and only one");

        Fight(0.25f, dt: 0.25f);

        AssertEqual(0.01f, Ship.BoardingDefenseShotDamage - shield - armor, before - HP(boarders),
                    "one shot of the defenses' damage, less the boarder's shield and armor");
    }

    [TestMethod]
    public void TheDefensesCriticalHitGetsPastABoardersArmor()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 8f;
        GlobalStats.Defaults.BoardingDefenseHitChance = 100f;
        GlobalStats.Defaults.BoardingDefenseCritChance = 100f;
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Troop boarders = Squad(Enemy, $"{Vest} + {Shield}");
        float shield = Troop.ShieldOfPieces(boarders.Units[0]).Max;
        Assert.IsTrue(shield > 0f && boarders.ArmorOf(boarders.Units[0]) >= Ship.BoardingDefenseShotDamage - shield,
                      "setup: the boarders wear a shield, and armor that would stop the rest");
        AssertLessThan(Ship.BoardingDefenseShotDamage - shield, boarders.UnitMaxHP, "setup: a hit does not kill");
        float before = HP(boarders);

        Fight(0.25f, dt: 0.25f);

        AssertEqual(0.01f, Ship.BoardingDefenseShotDamage - shield, before - HP(boarders), "a critical hit loses only to his shield");
    }

    [TestMethod]
    public void BoardersTakeAShipOnlyOnceItsDefensesAreBroken()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 1f;
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Squad(Enemy);
        Assert.IsFalse(Ship.HasOurBoarders, "setup: no crew infantry aboard");

        Fight(1f);
        Assert.IsFalse(Ship.LoyaltyTracker.ChangesFrom(Player), "the boarders do not take the ship while its defenses stand");

        SetDefenses(0f);
        Fight(1f / 60f);
        Assert.IsTrue(Ship.LoyaltyTracker.ChangesFrom(Player), "they take it once the defenses are broken");
    }

    [TestMethod]
    public void VehiclesAboardNeitherFireNorAreFiredAt()
    {
        SetDefenses(0f);
        Troop tank = ResourceManager.CreateTroop("Spider Tank", Player);
        tank.LandOnShip(Ship);
        Troop crew = Squad(Player);
        Arm(Squad(Enemy), WeakGun);
        Assert.AreSame(tank, Ship.GetOurTroops()[0], "setup: the vehicle is the first aboard");
        float tankHP = HP(tank);
        float[] cooldowns = tank.Units.Select(u => u.Cooldown).ToArray();
        float crewHP = HP(crew);

        Fight(2f);

        AssertLessThan(HP(crew), crewHP, "setup: the boarders fire at the crew");
        AssertEqual(tankHP, HP(tank), "the vehicle aboard is not fired at");
        CollectionAssert.AreEqual(cooldowns, tank.Units.Select(u => u.Cooldown).ToArray(), "and does not fire");
    }

    [TestMethod]
    public void AWeaponThatCannotHitBuildingsLeavesTheDefensesWhole()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 1f;
        Arm(Squad(Enemy), InfantryGun);
        float points = Ship.CurrentMechanicalBoardingDefense;

        Fight(2f);

        AssertEqual(points, Ship.CurrentMechanicalBoardingDefense, "a weapon that does not hit buildings cannot wear the internal defenses");
    }

    [TestMethod]
    public void AWeaponThatCannotHitInfantrySparesTheCrewOnceTheDefensesFallInItsVolley()
    {
        Troop crew = Squad(Player);
        Arm(Squad(Enemy), BuildingGun);
        SetDefenses(0.5f);
        float crewHP = HP(crew);

        Fight(2f);

        AssertEqual(0f, Ship.CurrentMechanicalBoardingDefense, "setup: its first shot breaks the defenses");
        AssertEqual(crewHP, HP(crew), "the rest of its volley does not turn on the crew, which it cannot hit");
    }

    [TestMethod]
    public void EveryHitInABoardingFightWoundsAtLeastOne()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 3f;
        GlobalStats.Defaults.BoardingDefenseHitChance = 100f;
        GlobalStats.Defaults.BoardingDefenseCritChance = 0f;
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Troop boarders = Squad(Enemy, Vest);
        AssertGreaterThan(boarders.ArmorOf(boarders.Units[0]), 3, "setup: his armor stops the defenses' shot");
        float before = HP(boarders);

        Fight(0.25f, dt: 0.25f);
        AssertEqual(0.01f, 1f, before - HP(boarders), "the defenses' shot his armor stops still wounds him 1");

        SetDefenses(0f);
        Arm(Squad(Player), WeakGun);
        before = HP(boarders);
        Fight(1f);
        AssertGreaterThan(before - HP(boarders), 0f, "and so does a soldier's hit with no soft damage, which his armor would stop");
    }

    [TestMethod]
    public void TheDefensesShootTheFirstOrTheLastBoarder()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 1f;
        GlobalStats.Defaults.BoardingDefenseHitChance = 100f;
        Troop[] boarders = { Squad(Enemy), Squad(Enemy), Squad(Enemy) };
        foreach (Troop squad in boarders)
            Arm(squad, InfantryGun);
        float max = boarders[0].UnitMaxHP;
        TroopUnit first = boarders[0].Units[0];
        TroopUnit last = boarders[2].Units[boarders[2].Units.Count - 1];

        Fight((max - 4f) / Ship.BoardingDefenseShotsPerSecond);

        Assert.IsTrue(first.HP < max && last.HP < max, "the first and the last boarder are hit");
        Assert.IsTrue(boarders.SelectMany(s => s.Units).All(u => u == first || u == last || u.HP >= max), "and no other");
    }

    [TestMethod]
    public void BoardersHitTheDefensesWithHardDamageThroughTheirArmor()
    {
        IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull("Basic Rifle");
        IWeaponTemplate magrail = ResourceManager.GetGroundWeaponOrNull("Magrail Rifle");
        float rifleHard = GroundFight.ShotDamage(rifle, Enemy, 1f, hard: true);
        float magrailHard = GroundFight.ShotDamage(magrail, Enemy, 1f, hard: true);
        Assert.IsTrue(GroundFight.ArmorPiercingOf(rifle, Enemy) <= Ship.BoardingDefenseAPResist
                      && GroundFight.ArmorPiercingOf(magrail, Enemy) > Ship.BoardingDefenseAPResist,
                      "setup: the Basic Rifle does not pierce the defenses' armor, the Magrail Rifle does");

        AssertEqual(0.001f, (rifleHard - 10f) / Ship.BoardingDefenseHPPerPoint, Ship.DefensePointsLost(rifle, Enemy, 1f, critical: false),
                    "a hit's hard damage less their armor of 10, at their HP a point");
        AssertEqual(0.001f, rifleHard / Ship.BoardingDefenseHPPerPoint, Ship.DefensePointsLost(rifle, Enemy, 1f, critical: true), "a critical hit ignores their armor");
        AssertEqual(0.001f, magrailHard / Ship.BoardingDefenseHPPerPoint, Ship.DefensePointsLost(magrail, Enemy, 1f, critical: false),
                    "and so does a weapon piercing more than their AP resist of 2");

        IWeaponTemplate weak = ResourceManager.GetGroundWeaponOrNull(WeakGun);
        AssertLessThan(GroundFight.ShotDamage(weak, Enemy, 1f, hard: true), 10f, "setup: a weak weapon their armor stops");
        AssertEqual(0.001f, 1f / Ship.BoardingDefenseHPPerPoint, Ship.DefensePointsLost(weak, Enemy, 1f, critical: false), "its hit still takes 1 HP off them");
    }

    [TestMethod]
    public void ACrewDefeatsWeakBoardersAndKeepsTheShip()
    {
        GlobalStats.Defaults.BoardingDefenseShotDamage = 0f;
        Troop[] crew = { Squad(Player), Squad(Player), Squad(Player) };
        Squad(Enemy);

        Fight(60f);

        Assert.IsFalse(Ship.TroopsAreBoardingShip, "the boarders fall");
        AssertEqual(Player, Ship.Loyalty, "and the ship stays its owner's");
        Assert.IsTrue(crew.Any(s => !s.IsDead), "with crew left");
    }

    [TestMethod]
    public void TheSickbaysHealTheCrewDuringAFight()
    {
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Troop crew = Squad(Player);
        Squad(Enemy);
        float max = crew.UnitMaxHP;
        crew.Units[0].HP = max - 10f;
        Ship.HealPerTurn = 5f;
        float perSecond = 5f * Troop.HPPerStrength / UState.P.TurnTimer;

        Fight(0.5f);

        AssertEqual(0.05f, max - 10f + perSecond * 0.5f, crew.Units[0].HP, "the sickbays heal the most wounded of the crew at their rate, 10 HP a turn a point");
    }

    [TestMethod]
    public void KitsHealDuringABoardingFight()
    {
        GlobalStats.Defaults.BoardingDefenseHPPerPoint = 1_000_000f;
        Troop crew = Squad(Player, Kit);
        Squad(Enemy);
        Ship.HealPerTurn = 0f;
        float max = crew.UnitMaxHP;
        crew.Units[0].HP = max - 6f;

        Fight(0.25f);

        AssertGreaterThan(crew.Units[0].HP, max - 6f + 0.5f, "a squad's kits heal its wounded in a boarding fight");
    }

    [TestMethod]
    public void DefenseSettingsOutOfRangeAreUsedAtTheNearestAllowedValueWithAWarning()
    {
        GamePlayGlobals g = GlobalStats.Defaults;
        (g.BoardingDefenseShotDamage, g.BoardingDefenseHitChance, g.BoardingDefenseCritChance, g.BoardingDefenseHPPerPoint, g.BoardingDefenseArmor, g.BoardingDefenseAPResist)
            = (0.5f, 150f, -1f, 0f, -1f, -2);

        AssertEqual(1f, Ship.BoardingDefenseShotDamage, "a shot's damage under 1 is 1");
        AssertEqual(100f, Ship.BoardingDefenseHitChance, "a hit chance over 100 is 100");
        AssertEqual(0f, Ship.BoardingDefenseCritChance, "a critical chance under 0 is 0");
        AssertEqual(0.1f * Troop.HPScale, Ship.BoardingDefenseHPPerPoint, "HP a point at or under 0 is 0.1, times the HP scale");
        AssertEqual(0f, Ship.BoardingDefenseArmor, "armor under 0 is 0");
        AssertEqual(0, Ship.BoardingDefenseAPResist, "AP resist under 0 is 0");
        AssertWarned(g, "BoardingDefenseShotDamage", "BoardingDefenseHitChance", "BoardingDefenseCritChance", "BoardingDefenseHPPerPoint",
                     "BoardingDefenseArmor", "BoardingDefenseAPResist");

        (g.BoardingDefenseHitChance, g.BoardingDefenseCritChance) = (0.5f, 150f);

        AssertEqual(1f, Ship.BoardingDefenseHitChance, "a hit chance under 1 is 1");
        AssertEqual(100f, Ship.BoardingDefenseCritChance, "a critical chance over 100 is 100");
        AssertWarned(g, "BoardingDefenseHitChance", "BoardingDefenseCritChance");
    }

    void AssertWarned(GamePlayGlobals g, params string[] knobs)
    {
        long logAt = LogLength();
        Ship.WarnOfBoardingDefenseSettings(g, "TEST/Globals.yaml");
        string log = LoggedSince(logAt);
        foreach (string knob in knobs)
            Assert.IsTrue(log.Contains($"TEST/Globals.yaml: {knob}="), $"a warning names {knob}");
    }
}
