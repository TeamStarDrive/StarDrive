using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon with a SalvoCount fires that many shots each time it is ready, the first at once and the rest evenly
/// over its SalvoTimer, and is ready again its FireDelay plus its SalvoTimer after the salvo began, as ship weapons are.
/// Each shot fires ProjectileCount projectiles, and every projectile rolls its own hit. The rest of a salvo waits while
/// nothing is in range, without firing what it missed in one go, and a gap shorter than a tick still fires the salvo in
/// its time; a salvo cut short by a new weapon does not go on with it. A fight starts with the units' first shots spread
/// over the whole fire delay plus salvo time. Combat buildings fire salvos the same way. The damage per second counts every shot, and the research
/// popup gives a salvo weapon's shots. A load check keeps both counts at one or more and the salvo's time at zero or
/// more.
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
            UID = Gun, Name = Gun, DamageAmount = damage, HitChance = hit, FireDelay = delay, GroundEffectiveRange = 50f, GroundMaxRange = 100f,
            SalvoCount = salvo, SalvoDuration = salvoTime, ProjectileCount = projectiles, GroundTarget = target, GroundMount = GroundMount.Vehicle,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    Troop Place(Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: the troop of {owner.Name} is on the tile");
        return troop;
    }

    static void Ready(Troop troop, float x)
    {
        troop.UnitSpeed = 0f;
        troop.UnitCount = troop.Units.Count;
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = x;
            unit.Y = TileFight.MiddleY;
        }
    }

    static void MoveTo(Troop troop, float x)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.X = x;
    }

    (PlanetGridSquare tile, TroopUnit shooter, Troop targets) Duel()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop shooters = Place(Enemy, tile);
        Troop targets = Place(Player, tile);
        Ready(shooters, 10f);
        Ready(targets, 50f);
        TroopUnit shooter = shooters.Units[0];
        shooter.Weapon = Gun;
        shooter.Cooldown = 0f;
        shooter.Target = targets.Units[0];
        return (tile, shooter, targets);
    }

    void Tick(PlanetGridSquare tile, int ticks = 1, float dt = Step)
    {
        for (int i = 0; i < ticks; ++i)
            TileFight.Update(tile, Homeworld, dt);
    }

    [TestMethod]
    public void AWeaponFiresItsSalvoOverTheSalvosTimeAndIsReadyAgainItsFireDelayAfterIt()
    {
        AddGun(salvo: 3, salvoTime: 0.3f, delay: 1f);
        (PlanetGridSquare tile, TroopUnit shooter, _) = Duel();
        var times = new Array<float>();
        float now = 0f;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) times.Add(now); };

        for (int i = 0; i < 100; ++i)
        {
            now = i * Step;
            Tick(tile);
        }

        AssertEqual(6, times.Count, "two salvos of three in 2 s");
        AssertEqual(0.001f, 0f, times[0], "the first shot as soon as the weapon is ready");
        AssertEqual(0.031f, 0.1f, times[1], "the rest evenly over its 0.3 s");
        AssertEqual(0.031f, 0.2f, times[2]);
        AssertEqual(0.031f, 1.3f, times[3], "and the next salvo its fire delay of 1 s plus the salvo's 0.3 s after the first");
        AssertEqual(0.031f, 0.2f, times[5] - times[3]);
    }

    [TestMethod]
    public void AtHalfRateASoldiersSalvoAndTheDelayAfterItTakeTwiceAsLong()
    {
        AddGun(salvo: 3, salvoTime: 0.3f, delay: 1f);
        (PlanetGridSquare tile, TroopUnit shooter, _) = Duel();
        Troop shooters = tile.TroopsHere.First(t => t.Units.ContainsRef(shooter));
        shooters.UnitCount = shooters.Units.Count / 2;
        AssertEqual(0.001f, 0.5f, shooters.SoldierShare, "setup: each soldier fires at half his weapon's rate");
        var times = new Array<float>();
        float now = 0f;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) times.Add(now); };

        for (int i = 0; i < 200; ++i)
        {
            now = i * Step;
            Tick(tile);
        }

        AssertEqual(6, times.Count, "two salvos of three in 4 s");
        AssertEqual(0.031f, 0.2f, times[1], "a salvo's shots twice as far apart");
        AssertEqual(0.031f, 0.4f, times[2]);
        AssertEqual(0.031f, 2.6f, times[3], "and the next salvo twice its fire delay and salvo time after the first");
    }

    [TestMethod]
    public void EveryProjectileIsAShotWithItsOwnHitRoll()
    {
        AddGun(salvo: 1, salvoTime: 0f, projectiles: 20, delay: 100f, hit: 50f);
        (PlanetGridSquare tile, TroopUnit shooter, _) = Duel();
        int shots = 0, hits = 0;
        UState.EvtOnGroundShot += shot =>
        {
            if (shot.ShooterUnit != shooter)
                return;
            ++shots;
            if (shot.Hit) ++hits;
        };

        Tick(tile);

        AssertEqual(20, shots, "one firing of a weapon with 20 projectiles is 20 shots");
        Assert.IsTrue(hits > 0 && hits < 20, $"each rolls its own hit at 50%: {hits} of 20 hit");
        AssertEqual(1, shooter.ShotsFired, "and the unit is seen firing once");
    }

    [TestMethod]
    public void AGapShorterThanATickStillFiresTheSalvoInItsTime()
    {
        AddGun(salvo: 10, salvoTime: 0.1f, delay: 100f);
        (PlanetGridSquare tile, TroopUnit shooter, _) = Duel();
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };

        Tick(tile, ticks: 7, dt: 1f / 60f);

        AssertEqual(10, shots, "ten shots 0.01 s apart within 0.1 s at 60 ticks a second");
        AssertEqual(10, shooter.ShotsFired, "and the unit is seen firing each of them");
    }

    [TestMethod]
    public void TheRestOfASalvoWaitsWhileNothingIsInRangeAndDoesNotFireAllAtOnce()
    {
        AddGun(salvo: 3, salvoTime: 0.3f, delay: 100f);
        (PlanetGridSquare tile, TroopUnit shooter, Troop targets) = Duel();
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };
        Tick(tile);
        AssertEqual(1, shots, "setup: the salvo began");

        MoveTo(targets, TileFight.FieldWidth);
        Tick(tile, ticks: 50);
        AssertEqual(1, shots, "with its target 190 away and a range of 100, the salvo waits");

        MoveTo(targets, 50f);
        Tick(tile);
        AssertEqual(2, shots, "back in range, the salvo goes on");
        Tick(tile, ticks: 3);
        AssertEqual(2, shots, "with the shot after it a gap later, not at once");
        Tick(tile, ticks: 3);
        AssertEqual(3, shots);
    }

    [TestMethod]
    public void ASalvoCutShortByANewWeaponDoesNotGoOnWithIt()
    {
        AddGun(salvo: 1, salvoTime: 0f, delay: 100f);
        (PlanetGridSquare tile, TroopUnit shooter, _) = Duel();
        shooter.SalvoLeft = 5;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter) ++shots; };

        Tick(tile);

        AssertEqual(1, shots, "a weapon of one shot fires one, not the five left of the old weapon's salvo");
        AssertEqual(0, shooter.SalvoLeft);
    }

    [TestMethod]
    public void AFightStartsWithCooldownsSpreadOverTheWholeFiringCycle()
    {
        AddGun(salvo: 3, salvoTime: 9f, delay: 1f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop shooters = Place(Enemy, tile);
        foreach (TroopUnit unit in shooters.Units)
            unit.Weapon = Gun;
        Place(Player, tile);
        Assert.IsTrue(tile.Fighting, "setup: the fight started");

        float latest = shooters.Units.Max(u => u.Cooldown);
        Assert.IsTrue(latest > 2f && latest < 20f,
                      $"the first shots are spread over the fire delay of 1 s plus the salvo's 9 s, twice as long at a marine's half rate: the latest at {latest}");
    }

    [TestMethod]
    public void ABuildingFiresItsSalvosTheSameWay()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        AddGun(salvo: 3, salvoTime: 0.3f, projectiles: 2, delay: 100f, damage: 10_000f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop raiders = Place(Enemy, tile);
        Ready(raiders, 0f);
        b.EnsureGroundSlotState(b.GroundSlots);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) ++shots; };

        Tick(tile, ticks: 13);

        AssertEqual(6 * b.GroundSlots, shots, "every slot fires its salvo of three shots of two projectiles in 0.3 s");
    }

    [TestMethod]
    public void TheDamagePerSecondCountsEveryShot()
    {
        WeaponTemplate w = AddGun(salvo: 3, salvoTime: 0.5f, projectiles: 2, delay: 1f, hit: 50f, damage: 2f);
        AssertEqual(0.001f, 4f, WeaponTemplate.GroundDamagePerSecond(w),
                    "2 damage at half chance, 3 shots of 2 projectiles every 1.5 s");
        AssertEqual(0.001f, WeaponTemplate.DamageWithTechs(w, Player.data) * 0.5f * 6f / 1.5f,
                    WeaponTemplate.GroundDamagePerSecondWithTechs(w, Player.data), "and with the empire's damage technologies");

        Troop squad = Place(Player, Homeworld.TilesList.First(t => t.NothingOnTile));
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Gun;
        AssertEqual(0.001f, squad.Units.Count * 4f * squad.SoldierShare * squad.LevelDamageMultiplier, squad.GroundDamagePerSecond(null),
                    "a squad's damage per second counts them too, each soldier at his share of the units the squad weighs");
    }

    [TestMethod]
    public void TheResearchPopupGivesASalvoWeaponsShotsAndHowOftenAWeaponFires()
    {
        WeaponTemplate w = AddGun(salvo: 3, salvoTime: 0.5f, projectiles: 2, delay: 1f, damage: 2f);
        Assert.AreEqual("Ground weapon: 2 damage per shot, 6 shots every 1.5 s, range 50-100. Aims at troops and combat buildings alike.",
                        UnlockItem.GroundWeaponStats(w));

        WeaponTemplate single = AddGun(salvo: 1, salvoTime: 0.5f, delay: 1f, damage: 2f);
        Assert.AreEqual("Ground weapon: 2 damage per shot, fires every 1.5 s, range 50-100. Aims at troops and combat buildings alike.",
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
