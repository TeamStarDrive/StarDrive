using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon with a SalvoCount fires that many shots each time it is ready, the first at once and the rest evenly
/// over its SalvoTimer, and is ready again its FireDelay plus its SalvoTimer after the salvo began, as ship weapons are.
/// Each shot fires ProjectileCount projectiles, and every projectile rolls its own hit. The rest of a salvo waits while
/// nothing is in range, without firing what it missed in one go, and a gap shorter than a tick still fires the salvo in
/// its time; a salvo cut short by a new weapon does not go on with it. A fight starts with the units' first shots spread
/// over the whole fire delay plus salvo time. Combat buildings fire salvos the same way, their fire delay divided by
/// their planet's level and their share of HP left, never longer than the weapon's own, as their space weapons' is
/// (3523), with up to a tenth of that delay more at random after each firing, so their slots drift apart (3528, 3531).
/// The damage per second counts every shot, and the research popup gives a salvo weapon's shots. A load check keeps
/// both counts at one or more and the salvo's time at zero or more.
/// </summary>
[TestClass]
public class SalvoTests : StarDriveTest
{
    const string Gun = "TEST_SalvoGun";
    const float Step = 0.02f;
    readonly Planet Homeworld;

    public SalvoTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons() => ResourceManager.RemoveGroundWeaponForTesting(Gun);

    static WeaponTemplate AddGun(int salvo, float salvoTime, int projectiles = 1, float delay = 1f, float hit = 100f,
                                 float damage = 0.001f, GroundTarget target = GroundTarget.Any)
    {
        var w = new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hit, FireDelay = delay, GroundEffectiveRange = 50f, GroundMaxRange = 100f,
            SalvoCount = salvo, SalvoDuration = salvoTime, ProjectileCount = projectiles, GroundTarget = target, GroundMount = GroundMount.Vehicle,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    Troop Place(Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: the troop of {owner.Name} is on the planet");
        return troop;
    }

    static void Ready(Troop troop, float x)
    {
        troop.UnitSpeed = 0f;
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = x;
            unit.Y = GroundFight.MiddleY;
        }
    }

    static void MoveTo(Troop troop, float x)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.X = x;
    }

    (TroopUnit shooter, Troop targets) Duel()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Place(Enemy);
        Troop targets = Place(Player);
        Ready(shooters, 60f);
        Ready(targets, 100f);
        TroopUnit shooter = shooters.Units[0];
        shooter.Weapon = Gun;
        shooter.Cooldown = 0f;
        shooter.Target = targets.Units[0];
        return (shooter, targets);
    }

    void Tick(int ticks = 1, float dt = Step)
    {
        for (int i = 0; i < ticks; ++i)
            GroundFight.Update(Homeworld, dt);
    }

    [TestMethod]
    public void AWeaponFiresItsSalvoOverTheSalvosTimeAndIsReadyAgainItsFireDelayAfterIt()
    {
        AddGun(salvo: 3, salvoTime: 0.3f, delay: 1f);
        (TroopUnit shooter, _) = Duel();
        var times = new Array<float>();
        float now = 0f;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) times.Add(now); };

        for (int i = 0; i < 100; ++i)
        {
            now = i * Step;
            Tick();
        }

        AssertEqual(6, times.Count, "two salvos of three in 2 s");
        AssertEqual(0.001f, 0f, times[0], "the first shot as soon as the weapon is ready");
        AssertEqual(0.031f, 0.1f, times[1], "the rest evenly over its 0.3 s");
        AssertEqual(0.031f, 0.2f, times[2]);
        AssertEqual(0.031f, 1.3f, times[3], "and the next salvo its fire delay of 1 s plus the salvo's 0.3 s after the first");
        AssertEqual(0.031f, 0.2f, times[5] - times[3]);
    }

    [TestMethod]
    public void EveryProjectileIsAShotWithItsOwnHitRoll()
    {
        AddGun(salvo: 1, salvoTime: 0f, projectiles: 20, delay: 100f, hit: 50f);
        (TroopUnit shooter, _) = Duel();
        int shots = 0, hits = 0;
        UState.EvtOnGroundShot += shot =>
        {
            if (shot.ShooterUnit != shooter)
                return;
            ++shots;
            if (shot.Hit) ++hits;
        };

        Tick();

        AssertEqual(20, shots, "one firing of a weapon with 20 projectiles is 20 shots");
        Assert.IsTrue(hits > 0 && hits < 20, $"each rolls its own hit at 50%: {hits} of 20 hit");
    }

    [TestMethod]
    public void AGapShorterThanATickStillFiresTheSalvoInItsTime()
    {
        AddGun(salvo: 10, salvoTime: 0.1f, delay: 100f);
        (TroopUnit shooter, _) = Duel();
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };

        Tick(ticks: 7, dt: 1f / 60f);

        AssertEqual(10, shots, "ten shots 0.01 s apart within 0.1 s at 60 ticks a second");
    }

    [TestMethod]
    public void TheRestOfASalvoWaitsWhileNothingIsInRangeAndDoesNotFireAllAtOnce()
    {
        AddGun(salvo: 3, salvoTime: 0.3f, delay: 100f);
        (TroopUnit shooter, Troop targets) = Duel();
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };
        Tick();
        AssertEqual(1, shots, "setup: the salvo began");

        MoveTo(targets, GroundFight.FieldWidth);
        Tick(ticks: 50);
        AssertEqual(1, shots, "with its target 190 away and a range of 100, the salvo waits");

        MoveTo(targets, 100f);
        Tick();
        AssertEqual(2, shots, "back in range, the salvo goes on");
        Tick(ticks: 3);
        AssertEqual(2, shots, "with the shot after it a gap later, not at once");
        Tick(ticks: 3);
        AssertEqual(3, shots);
    }

    [TestMethod]
    public void ASalvoCutShortByANewWeaponDoesNotGoOnWithIt()
    {
        AddGun(salvo: 1, salvoTime: 0f, delay: 100f);
        (TroopUnit shooter, _) = Duel();
        shooter.SalvoLeft = 5;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };

        Tick();

        AssertEqual(1, shots, "a weapon of one shot fires one, not the five left of the old weapon's salvo");
        AssertEqual(0, shooter.SalvoLeft);
    }

    [TestMethod]
    public void AFightStartsWithCooldownsSpreadOverTheWholeFiringCycle()
    {
        AddGun(salvo: 3, salvoTime: 9f, delay: 1f);
        DisarmBuildings(Homeworld);
        Troop shooters = Place(Enemy);
        foreach (TroopUnit unit in shooters.Units)
            unit.Weapon = Gun;
        Place(Player);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");

        float latest = shooters.Units.Max(u => u.Cooldown);
        Assert.IsTrue(latest > 2f && latest < 20f,
                      $"the first shots are spread over the fire delay of 1 s plus the salvo's 9 s, twice as long at a marine's half rate: the latest at {latest}");
    }

    [TestMethod]
    public void ABuildingFiresItsSalvosTheSameWay()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddGun(salvo: 3, salvoTime: 0.3f, projectiles: 2, delay: 100f, damage: 10_000f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop raiders = Place(Enemy);
        Ready(raiders, b.FieldX - GroundFight.BuildingRadius - 20f);
        b.EnsureGroundSlotState(b.GroundSlots);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) ++shots; };

        Tick(ticks: 13);

        AssertEqual(6 * b.GroundSlots, shots, "every slot fires its salvo of three shots of two projectiles in 0.3 s");
    }

    [TestMethod]
    public void ABuildingsFireDelayIsDividedByItsPlanetsLevelAndItsShareOfHPLeftNeverLongerThanItsWeapons()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddGun(salvo: 1, salvoTime: 0f, delay: 1f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Gun);
        Player.SetBuildingSlotSettingsForTesting(Enumerable.Repeat(Gun, Empire.BuildingSlotSettingCount()).ToArray());
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop raiders = Place(Enemy);
        Ready(raiders, b.FieldX - GroundFight.BuildingRadius - 20f);
        int tick = 0;
        var fired = new Array<int>();
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) fired.Add(tick); };

        void SetPlanet(float population, int level, float hpShare)
        {
            Homeworld.Population = population;
            Homeworld.UpdateDevelopmentLevel();
            AssertEqual(level, Homeworld.Level, $"setup: level {level}");
            b.GroundHP = b.GroundHPMax * hpShare;
        }

        void WaitsBetweenFirings(float population, int level, float hpShare, float delay, string what)
        {
            SetPlanet(population, level, hpShare);
            b.EnsureGroundSlotState(b.GroundSlots);
            b.GroundSlotWeapons = new string[b.GroundSlots];
            b.GroundSlotWeapons[0] = Gun;
            b.GroundSlotCooldowns[0] = 0.5f * Step;
            fired.Clear();
            for (tick = 0; tick < 1000; ++tick)
                GroundFight.Update(Homeworld, Step);
            Assert.IsTrue(fired.Count >= 10, $"setup: its one armed slot fired many times: {fired.Count}");
            for (int i = 1; i < fired.Count; ++i)
            {
                float wait = (fired[i] - fired[i - 1]) * Step;
                Assert.IsTrue(wait > delay - 1.5f * Step && wait < delay * (1f + Building.GroundFireJitterShare) + 1.5f * Step,
                              $"{what}: {delay} s and up to a tenth more between firings, not {wait} s");
            }
        }

        SetPlanet(3000f, 3, 1f);
        float own = WeaponTemplate.GroundDamagePerSecondWithTechs(ResourceManager.GetGroundWeaponOrNull(Gun), Player.data, hard: false);
        AssertEqual(0.0001f, 3f / (1f + Building.GroundFireJitterShare / 2f),
                    b.GroundDamagePerSecond(Player, hard: false, Homeworld.Level) / (b.GroundSlots * own),
                    "its damage per second counts three times its weapon's rate at level 3, and its random wait on average");
        WaitsBetweenFirings(300f, 1, 1f, 1f, "at level 1 its weapon's own delay");
        WaitsBetweenFirings(3000f, 3, 1f, 1f / 3f, "at level 3 a third of it (3523)");
        WaitsBetweenFirings(3000f, 3, 0.5f, 2f / 3f, "at half its HP twice that");
        WaitsBetweenFirings(1500f, 2, 0.25f, 1f, "but never longer than its weapon's own, at level 2 with a quarter of its HP");
    }

    [TestMethod]
    public void EachFiringOfABuildingsSlotWaitsUpToATenthOfItsDelayMoreAtRandom()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddGun(salvo: 1, salvoTime: 0f, delay: 2f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Gun);
        Player.SetBuildingSlotSettingsForTesting(Enumerable.Repeat(Gun, Empire.BuildingSlotSettingCount()).ToArray());
        Troop raiders = Place(Enemy);
        Ready(raiders, b.FieldX - GroundFight.BuildingRadius - 20f);
        Homeworld.Population = 300f;
        Homeworld.UpdateDevelopmentLevel();
        AssertEqual(1, Homeworld.Level, "setup: level 1, so the delay is the weapon's whole 2 s");
        b.EnsureGroundSlotState(b.GroundSlots);
        b.GroundSlotWeapons = new string[b.GroundSlots];
        b.GroundSlotWeapons[0] = Gun;
        b.GroundSlotCooldowns[0] = 0.5f * Step;
        int tick = 0;
        var fired = new Array<int>();
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) fired.Add(tick); };
        for (tick = 0; tick < 3000; ++tick)
            GroundFight.Update(Homeworld, Step);

        Assert.IsTrue(fired.Count >= 20, $"setup: its one armed slot fired many times: {fired.Count}");
        var gaps = new HashSet<int>();
        int longest = 0;
        for (int i = 1; i < fired.Count; ++i)
        {
            int gap = fired[i] - fired[i - 1];
            Assert.IsTrue(gap >= 100 && gap <= 111, $"each wait is its 2 s and 0 to 0.2 s more, 100 to 110 ticks of 0.02 s (3528, 3531): {gap}");
            gaps.Add(gap);
            if (gap > longest)
                longest = gap;
        }
        Assert.IsTrue(gaps.Count >= 3, $"and at random, not the same each time: {gaps.Count} different waits");
        Assert.IsTrue(longest >= 107, $"a tenth of its delay, more than 0.1 s at a 2 s delay: the longest wait {longest} ticks");
    }

    [TestMethod]
    public void TheDamagePerSecondCountsEveryShot()
    {
        WeaponTemplate w = AddGun(salvo: 3, salvoTime: 0.5f, projectiles: 2, delay: 1f, hit: 50f, damage: 2f);
        AssertEqual(0.001f, 4f, WeaponTemplate.GroundDamagePerSecond(w, hard: false),
                    "2 damage at half chance, 3 shots of 2 projectiles every 1.5 s");
        AssertEqual(0.001f, WeaponTemplate.GroundDamageWithTechs(w, Player.data, hard: false) * 0.5f * 6f / 1.5f,
                    WeaponTemplate.GroundDamagePerSecondWithTechs(w, Player.data, hard: false), "and with the empire's damage technologies");

        Troop squad = Place(Player);
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Gun;
        AssertEqual(0.001f, squad.Units.Count * 4f * squad.LevelDamageMultiplier, squad.GroundDamagePerSecond(null, hard: false),
                    "a squad's damage per second counts them too, each soldier at his weapon's full rate (3471)");
    }

    [TestMethod]
    public void TheResearchPopupGivesASalvoWeaponsShotsAndHowOftenAWeaponFires()
    {
        WeaponTemplate w = AddGun(salvo: 3, salvoTime: 0.5f, projectiles: 2, delay: 1f, damage: 2f);
        Assert.AreEqual("Ground weapon: 2 / 2 damage per shot (soft/hard), 6 shots every 1.5 s, range 50-100. Aims at troops and combat buildings alike.",
                        UnlockItem.GroundWeaponStats(w));

        WeaponTemplate single = AddGun(salvo: 1, salvoTime: 0.5f, delay: 1f, damage: 2f);
        Assert.AreEqual("Ground weapon: 2 / 2 damage per shot (soft/hard), fires every 1.5 s, range 50-100. Aims at troops and combat buildings alike.",
                        UnlockItem.GroundWeaponStats(single), "one shot fires every fire delay plus salvo time, as the fight does");
    }

    [TestMethod]
    public void BadSalvoNumbersAreReplacedAtLoadBySafeOnes()
    {
        var bad = new WeaponTemplate
        {
            UID = "TEST_BadSalvo", FireDelay = 1f, SalvoCount = 0, ProjectileCount = -2, SalvoDuration = float.NaN,
        };
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(1, bad.SalvoCount, "no salvo fires one shot");
        AssertEqual(1, bad.ProjectileCount, "and no projectiles one");
        AssertEqual(0.001f, 0f, bad.SalvoDuration, "a salvo time that is not a number is none");

        bad.SalvoDuration = -1f;
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 0f, bad.SalvoDuration, "nor is a negative one");

        var good = new WeaponTemplate
        {
            UID = "TEST_GoodSalvo", FireDelay = 1f, SalvoCount = 4, ProjectileCount = 3, SalvoDuration = 0.5f,
        };
        ResourceManager.ValidateGroundWeaponStats(good);
        Assert.IsTrue(good.SalvoCount == 4 && good.ProjectileCount == 3 && good.SalvoDuration == 0.5f,
                      "good numbers stay as they are");
    }
}
