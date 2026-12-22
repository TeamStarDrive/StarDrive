using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon with IsBeam fires a beam (3197-3201): one hit and one critical roll when it starts, then it stays on
/// its target for its BeamDuration, its GroundDamageSoft and GroundDamageHard being damage a second, and the weapon is ready again its FireDelay
/// after the beam ends. Armor, less armor piercing, is taken off each second of beam, and a critical beam ignores
/// armor; a shield takes the beam first. When its target falls a beam that hit swings to the enemy nearest where its
/// target stood within the shooter's reach, rolling only what that enemy's speed takes off its chance (3498), and ends when none is left; a beam also ends when its
/// target gets out of reach, its shooter falls or the fight ends. Combat buildings fire beams the same way, within their
/// weapons' reach, a running
/// beam is saved, the damage per second counts the beam's seconds, the research popup and the Armory give a beam's
/// numbers, and a beam with no BeamDuration fires single shots.
/// </summary>
[TestClass]
public class GroundBeamTests : StarDriveTest
{
    const string Beam = "TEST_GroundBeam";
    const float Step = 0.02f;
    const float Full = 1000f;
    readonly Planet Homeworld;
    GroundField Field => Homeworld.Troops.Field;

    public GroundBeamTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Beam);
        ResourceManager.RemoveGroundWeaponForTesting("TEST_BeamTexture");
    }

    static WeaponTemplate AddBeam(float damage = 3f, float duration = 1f, float delay = 2f, float hit = 100f, float crit = 0f,
                                  GroundTarget target = GroundTarget.Any)
    {
        var w = new WeaponTemplate
        {
            UID = Beam, Name = Beam, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hit, CritChance = crit, FireDelay = delay,
            IsBeam = true, BeamDuration = duration, GroundEffectiveRange = 50f, GroundMaxRange = 100f,
            SalvoCount = 1, ProjectileCount = 1, GroundTarget = target, GroundMount = GroundMount.Vehicle,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    static Troop Place(Planet planet, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        planet.AddTroop(troop);
        Assert.IsTrue(planet.Troops.Contains(troop), $"setup: the troop of {owner.Name} is on the planet");
        return troop;
    }

    static void Ready(Troop troop, float x)
    {
        troop.UnitSpeed = 0f;
        troop.UnitArmor = 0;
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            TakeOffPieces(unit);
            unit.HP = Full;
            unit.X = x;
            unit.Y = GroundFight.MiddleY;
        }
    }

    (Troop shooters, TroopUnit shooter, Troop targets) Duel(Planet planet = null)
    {
        planet ??= Homeworld;
        DisarmBuildings(planet);
        Troop shooters = Place(planet, Enemy);
        Troop targets = Place(planet, Player);
        Ready(shooters, 60f);
        Ready(targets, 100f);
        TroopUnit shooter = shooters.Units[0];
        shooter.Weapon = Beam;
        shooter.Cooldown = 0f;
        shooter.Target = targets.Units[0];
        return (shooters, shooter, targets);
    }

    void Tick(float seconds) => Tick(Homeworld, seconds);

    static void Tick(Planet planet, float seconds)
    {
        int ticks = (int)System.Math.Round(seconds / Step);
        for (int i = 0; i < ticks; ++i)
            GroundFight.Update(planet, Step);
    }

    static float DamageASecond(IWeaponTemplate w, Troop shooters)
        => GroundFight.ShotDamage(w, shooters.Loyalty, shooters.LevelDamageMultiplier, hard: false);

    [TestMethod]
    public void ABeamBurnsItsTargetEverySecondOfItsDurationThenWaitsItsFireDelay()
    {
        WeaponTemplate w = AddBeam(damage: 3f, duration: 1f, delay: 2f);
        (Troop shooters, TroopUnit shooter, Troop targets) = Duel();
        float perSecond = DamageASecond(w, shooters);
        var starts = new Array<float>();
        float now = 0f;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == shooter && !shot.Killed) starts.Add(now); };

        GroundFight.Update(Homeworld, Step);
        AssertEqual(1, Field.Beams?.Count ?? 0, "a beam starts when the weapon is ready");
        GroundFight.Update(Homeworld, 0f);
        AssertEqual(1, Field.Beams?.Count ?? 0, "a tick of no time keeps it");
        AssertEqual(0.0001f, 1f, Field.Beams[0].TimeLeft, "and takes none of its time");
        for (int i = 1; i < 200; ++i)
        {
            now = i * Step;
            GroundFight.Update(Homeworld, Step);
            if (i == 60)
            {
                AssertEqual(0.01f, Full - perSecond, targets.Units[0].HP, "it burns its damage a second for its one second");
                Assert.IsNull(Field.Beams, "and then ends");
            }
        }

        AssertEqual(2, starts.Count, "two beams in 4 s");
        AssertEqual(0.031f, 3f, starts[1] - starts[0], "the next its beam time of 1 s plus its fire delay of 2 s after the first");
        AssertEqual(0.001f, 3f, WeaponTemplate.GroundFiringCycle(w), "which is its firing cycle");
    }

    [TestMethod]
    public void ArmorIsTakenOffEachSecondOfBeamAndACriticalBeamIgnoresIt()
    {
        WeaponTemplate w = AddBeam(damage: 3f, duration: 1f, delay: 100f);
        (Troop shooters, TroopUnit shooter, Troop targets) = Duel();
        float perSecond = DamageASecond(w, shooters);
        targets.UnitArmor = 1;

        Tick(1.2f);
        AssertEqual(0.01f, Full - (perSecond - 1f), targets.Units[0].HP, "armor 1 takes 1 off each second of beam");

        w.CritChance = 100f;
        targets.Units[0].HP = Full;
        shooter.Cooldown = 0f;
        Tick(1.2f);
        AssertEqual(0.01f, Full - perSecond, targets.Units[0].HP, "a critical beam ignores armor for its whole run");

        w.CritChance = 0f;
        targets.UnitArmor = (int)System.Math.Ceiling(perSecond) + 1;
        targets.Units[0].HP = Full;
        shooter.Cooldown = 0f;
        Tick(1.2f);
        AssertEqual(0.01f, Full, targets.Units[0].HP, "and armor at least its damage a second stops it");

        w.GroundArmorPiercing = 1;
        targets.Units[0].HP = Full;
        shooter.Cooldown = 0f;
        Tick(1.2f);
        AssertEqual(0.01f, Full - perSecond, targets.Units[0].HP, "armor piercing 1 above an AP resist of 0 ignores that armor for its whole run (3438)");

        targets.UnitAPResist = 1;
        targets.Units[0].HP = Full;
        shooter.Cooldown = 0f;
        Tick(1.2f);
        AssertEqual(0.01f, Full, targets.Units[0].HP, "and at a resist of 1 the armor stops it again");
    }

    [TestMethod]
    public void WhenItsTargetFallsABeamSwingsToTheEnemyNearestWhereItStoodAndEndsWithNoneInReach()
    {
        AddBeam(damage: 3f, duration: 5f, delay: 100f);
        (_, TroopUnit shooter, Troop targets) = Duel();
        for (int i = 4; i < targets.Units.Count; ++i)
            targets.Units[i].HP = 0f;
        TroopUnit first = targets.Units[0], nearIt = targets.Units[1], nearShooter = targets.Units[2], beyond = targets.Units[3];
        first.HP = 0.5f;
        nearIt.X = 120f;
        nearShooter.X = 70f;
        beyond.X = 60f + 100f + 2f;

        GroundFight.Update(Homeworld, Step);
        AssertEqual(1, Field.Beams?.Count ?? 0, "setup: the beam starts");
        shooter.Weapon = null;
        Tick(0.5f);
        Assert.IsFalse(first.Alive, "setup: the first target falls, the shooter no longer picking targets of its own");
        AssertEqual(1, Field.Beams?.Count ?? 0, "the beam goes on");
        Assert.AreSame(nearIt, Field.Beams[0].TargetUnit, "on the enemy nearest where its target stood, not the one nearest the shooter");
        Assert.AreSame(nearIt, shooter.Target, "which the shooter now aims at");
        Assert.IsTrue(nearIt.HP < Full, "and burns");

        nearIt.HP = 0.01f;
        Tick(0.1f);
        Assert.IsFalse(nearIt.Alive, "setup: the second target falls");
        Assert.AreSame(nearShooter, Field.Beams?[0].TargetUnit, "an enemy out of the shooter's reach is passed over, though it stands nearer");

        nearShooter.HP = 0.01f;
        Tick(0.1f);
        Assert.IsFalse(nearShooter.Alive, "setup: the third target falls");
        Assert.IsNull(Field.Beams, "with no enemy left in reach the beam ends before its time");
        AssertEqual(0.001f, Full, beyond.HP, "and the one out of reach is not touched");
    }

    bool ShortBeamSwingsToATank(bool airborne)
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = airborne;
            WeaponTemplate w = AddBeam(damage: 3f, duration: 5f, delay: 100f);
            w.GroundEffectiveRange = 5f;
            w.GroundMaxRange = 8f;
            Planet planet = AddHomeWorldToEmpire(new Vector2(airborne ? 600_000 : 800_000), Player);
            GroundField field = planet.Troops.Field;
            (_, TroopUnit shooter, Troop targets) = Duel(planet);
            for (int i = 1; i < targets.Units.Count; ++i)
                targets.Units[i].HP = 0f;
            TroopUnit first = targets.Units[0];
            first.X = 64f;
            first.HP = 0.5f;
            Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
            planet.AddTroop(tanks);
            foreach (TroopUnit unit in tanks.Units)
            {
                unit.X = 65f;
                unit.Y = GroundFight.MiddleY;
                unit.HP = Full;
                unit.Cooldown = 1000f;
            }
            GroundFight.Update(planet, Step);
            AssertEqual(1, field.Beams?.Count ?? 0, "setup: the beam starts on the soldier");
            shooter.Weapon = null;
            Tick(planet, 0.5f);
            Assert.IsFalse(first.Alive, "setup: the soldier falls");
            return field.Beams != null && tanks.Units.ContainsRef(field.Beams[0].TargetUnit);
        }
        finally
        {
            body.Airborne = was;
            ResourceManager.RemoveGroundWeaponForTesting(Beam);
        }
    }

    [TestMethod]
    public void ABeamWithLessThanTenRangeDoesNotSwingToAnAirborneUnit()
    {
        Assert.IsTrue(ShortBeamSwingsToATank(airborne: false), "a short beam swings to a tank on the ground");
        Assert.IsFalse(ShortBeamSwingsToATank(airborne: true), "but not to one in the air, which it cannot reach (3287)");
    }

    [TestMethod]
    public void AMissedBeamDoesNothingAndDoesNotSwing()
    {
        AddBeam(damage: 3f, duration: 5f, delay: 100f, hit: 0f);
        (_, _, Troop targets) = Duel();
        Tick(0.02f);
        AssertEqual(1, Field.Beams?.Count ?? 0, "setup: a beam runs");
        Field.Beams[0].Hit = false;
        targets.Units[0].HP = Full;
        Tick(0.5f);
        AssertEqual(0.001f, Full, targets.Units[0].HP, "a beam that missed, as a 0% one does but one time in a hundred (3491), does nothing");

        targets.Units[0].HP = 0f;
        Tick(0.1f);
        Assert.IsNull(Field.Beams, "when its target falls it ends instead of swinging");
    }

    [TestMethod]
    public void ABeamEndsWhenItsTargetGetsOutOfReach()
    {
        AddBeam(damage: 3f, duration: 5f, delay: 100f);
        (_, _, Troop targets) = Duel();
        Tick(0.5f);
        AssertEqual(1, Field.Beams?.Count ?? 0, "setup: the beam runs");

        targets.Units[0].X = 60f + 100f + 5f;
        Tick(0.04f);
        Assert.IsNull(Field.Beams, "past the weapon's maximum range the beam ends");
        float hp = targets.Units[0].HP;
        Tick(0.5f);
        AssertEqual(0.001f, hp, targets.Units[0].HP, "and burns no more");
    }

    [TestMethod]
    public void ABeamEndsWhenItsShooterFallsOrTheFightEnds()
    {
        AddBeam(damage: 3f, duration: 5f, delay: 100f);
        (_, TroopUnit shooter, Troop targets) = Duel();
        Tick(0.2f);
        AssertEqual(1, Field.Beams?.Count ?? 0, "setup: the beam runs");
        shooter.HP = 0f;
        Tick(0.04f);
        Assert.IsNull(Field.Beams, "a beam ends when its shooter falls");
        float hp = targets.Units[0].HP;
        Tick(0.2f);
        AssertEqual(0.001f, hp, targets.Units[0].HP, "and burns no more");

        Planet other = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        GroundField otherField = other.Troops.Field;
        (_, _, Troop others) = Duel(other);
        Tick(other, 0.2f);
        AssertEqual(1, otherField.Beams?.Count ?? 0, "setup: another beam runs");
        otherField.ShotsInFlight = new() { new GroundShotInFlight { Owner = Enemy, Weapon = Beam, TimeLeft = 1f, FlightTime = 1f } };
        other.Troops.TryRemoveTroop(others);
        GroundFight.Update(other, Step);
        Assert.IsNotNull(otherField.ShotsInFlight, "setup: a shot is still in flight");
        Assert.IsNull(otherField.Beams, "and a beam ends with the fight, even while shots are still in flight");
    }

    [TestMethod]
    public void ABeamEndsWhenItsShooterChangesSides()
    {
        CreateThirdMajorEmpire();
        Player.GetRelations(ThirdMajor).AtWar = ThirdMajor.GetRelations(Player).AtWar = true;
        AddBeam(damage: 3f, duration: 5f, delay: 100f);
        (Troop shooters, _, _) = Duel();
        Tick(0.2f);
        AssertEqual(1, Field.Beams?.Count ?? 0, "setup: the beam runs");

        shooters.Loyalty = ThirdMajor;
        Assert.IsTrue(GroundFight.HasFight(Homeworld), "setup: the troop now fights for another empire, still at war");
        Tick(0.04f);
        Assert.IsNull(Field.Beams, "the beam it fired for its old empire ends");
    }

    [TestMethod]
    public void AShieldTakesABeamFirst()
    {
        WeaponTemplate w = AddBeam(damage: 3f, duration: 1f, delay: 100f);
        (Troop shooters, _, Troop targets) = Duel();
        float perSecond = DamageASecond(w, shooters);
        TroopUnit target = targets.Units[0];
        target.Equipment = "Personal Shield";
        float shield = targets.ShieldOf(target);
        Assert.IsTrue(shield > perSecond, "setup: a shield bigger than one second of beam");

        Tick(0.5f);
        Assert.IsTrue(Field.Beams[0].Shielded, "the beam meets the shield");
        Tick(0.7f);
        AssertEqual(0.001f, Full, target.HP, "which takes it all");
        AssertEqual(0.1f, shield - perSecond, targets.ShieldOf(target), "and is spent by it");
    }

    [TestMethod]
    public void ACombatBuildingFiresBeamsTheSameWay()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        WeaponTemplate w = AddBeam(damage: 100f, duration: 5f, delay: 2f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Beam);
        Assert.AreEqual(Beam, b.GroundWeapon(0, Player).UID, "setup: the building fires the test beam");
        Troop raiders = Place(Homeworld, Enemy);
        Ready(raiders, b.FieldX - GroundFight.BuildingRadius - 40f);
        foreach (TroopUnit unit in raiders.Units)
            unit.HP = 100_000f;
        b.EnsureGroundSlotState(b.GroundSlots);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        GroundFight.Update(Homeworld, Step);
        AssertEqual(b.GroundSlots, Field.Beams?.Count(beam => beam.ShooterBuilding == b && beam.Hit) ?? 0, "every slot starts a beam");
        Tick(1f);
        float perSlot = GroundFight.ShotDamage(w, Player, 1f, hard: false);
        float burned = raiders.Units.Sum(u => 100_000f - u.HP);
        AssertEqual(0.5f, b.GroundSlots * perSlot, burned, "each burning its damage a second");

        GroundBeam one = Field.Beams.First(beam => beam.ShooterBuilding == b);
        TroopUnit fallen = one.TargetUnit;
        fallen.HP = 0f;
        Tick(0.04f);
        Assert.IsTrue(Field.Beams?.Contains(one) == true && one.TargetUnit != fallen && one.TargetUnit.Alive,
                      "and swinging to another raider in its reach");

        foreach (TroopUnit unit in raiders.Units)
            unit.X = 60f;
        Assert.IsTrue(b.FieldX - GroundFight.BuildingRadius - 60f > w.GroundMaxRange, "setup: the raiders stand beyond the weapon's range");
        float burnedBefore = raiders.Units.Sum(u => 100_000f - u.HP);
        Tick(0.5f);
        AssertEqual(0, Field.Beams?.Count(beam => beam.ShooterBuilding == b) ?? 0,
                    "a building's beam ends past its weapon's reach, as its shots do not reach there");
        AssertEqual(0.001f, burnedBefore, raiders.Units.Sum(u => 100_000f - u.HP), "and burns no more");
    }

    [TestMethod]
    public void ARunningBeamIsSavedAndGoesOnAfterLoading()
    {
        WeaponTemplate w = AddBeam(damage: 3f, duration: 2f, delay: 100f);
        (Troop shooters, _, Troop targets) = Duel();
        float perSecond = DamageASecond(w, shooters);
        Tick(0.52f);
        AssertEqual(0.001f, 1.5f, Field.Beams[0].TimeLeft, "setup: half a second burned");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.GroundBeam", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        GroundField loadedField = planet.Troops.Field;
        Troop loadedTargets = planet.Troops.FieldTroops.First(t => t.Loyalty == loaded.UState.Player);
        Troop loadedShooters = planet.Troops.FieldTroops.First(t => t.Loyalty != loaded.UState.Player);
        AssertEqual(1, loadedField.Beams?.Count ?? 0, "the running beam is saved");
        GroundBeam beam = loadedField.Beams[0];
        AssertEqual(0.001f, 1.5f, beam.TimeLeft, "with its time left");
        AssertEqual(0.001f, perSecond, beam.SoftDamagePerSecond, "its damage a second");
        Assert.IsTrue(beam.Hit, "its roll");
        Assert.AreSame(loadedTargets.Units[0], beam.TargetUnit, "its target");
        Assert.AreSame(loadedShooters.Units[0], beam.ShooterUnit, "and its shooter");

        float hp = loadedTargets.Units[0].HP;
        for (int i = 0; i < 100; ++i)
            GroundFight.Update(planet, Step);
        AssertEqual(0.01f, hp - perSecond * 1.5f, loadedTargets.Units[0].HP, "and it burns the rest of its time after loading");
        Assert.IsNull(loadedField.Beams, "then ends");
    }

    [TestMethod]
    public void TheDamagePerSecondCountsTheBeamsSecondsAndThePopupAndTheArmoryGiveItsNumbers()
    {
        WeaponTemplate w = AddBeam(damage: 3f, duration: 2f, delay: 4f, hit: 50f);
        AssertEqual(0.001f, 6f, WeaponTemplate.GroundFiringCycle(w), "a beam of 2 s every 4 s fires every 6 s");
        AssertEqual(0.001f, 0.5f, WeaponTemplate.GroundDamagePerSecond(w, hard: false), "3 a second for 2 s at half chance every 6 s");
        Assert.AreEqual("Ground weapon: a beam of 3 / 3 damage a second (soft/hard) for 2 s, every 6 s, range 50-100. Aims at troops and combat buildings alike.",
                        UnlockItem.GroundWeaponStats(w));

        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.WeaponStatRows(w, (label, value, _) => rows.Add(label, value));
            Assert.AreEqual("3 / 3", rows[GameText.ItemBeamDamage], "the Armory gives its damage a second");
            Assert.AreEqual("2 s", rows[GameText.ItemBeamTime], "how long the beam lasts");
            Assert.AreEqual("6 s", rows[GameText.ItemFiresEvery], "how often it fires");
            Assert.IsFalse(rows.ContainsKey(GameText.ItemDamagePerShot) || rows.ContainsKey(GameText.ItemShotsPerFiring),
                           "and no shots");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ABeamTextureThatDoesNotExistIsReportedAndLeftOut()
    {
        WeaponTemplate Loaded(string texture)
        {
            var w = new WeaponTemplate
            {
                UID = "TEST_BeamTexture", FireDelay = 1f, IsBeam = true, BeamDuration = 1f, BeamTexture = texture,
                GroundMount = GroundMount.Vehicle,
            };
            Assert.IsTrue(ResourceManager.AddLoadedGroundWeapon(w), "setup: the weapon loads");
            return w;
        }
        Assert.IsNull(Loaded("TEST_NoSuchBeam").BeamTexture, "a beam texture that does not exist is left out, so its projectile art draws it");
        AssertEqual("beam_red", Loaded("beam_red").BeamTexture, "one that exists stays");
    }

    [TestMethod]
    public void TheBeamTechnologiesUnlockTheVanillaBeamRiflesForEveryRace()
    {
        foreach ((string name, string tech, float damage, string texture) in new[]
                 {
                     ("Fusion Beam Rifle", "Fusion Beam", 3f, "beam_purple"),
                     ("Phasor Beam Rifle", "Phasors", 4f, "beam_red"),
                 })
        {
            Assert.IsTrue(ResourceManager.GetGroundWeapon(name, out IWeaponTemplate w), $"the {name} loads");
            Assert.IsTrue(w.IsBeam, $"{name}: a beam");
            AssertEqual(0.001f, damage, w.GroundDamageSoft, $"{name}: its soft damage a second");
            AssertEqual(0.001f, damage, w.GroundDamageHard, $"{name}: its hard damage a second");
            AssertEqual(0.001f, 1.5f, w.BeamDuration, $"{name}: for 1.5 s");
            AssertEqual(0.001f, 3f, WeaponTemplate.GroundFiringCycle(w), $"{name}: every 3 s");
            Assert.AreEqual(GroundMount.Infantry, w.GroundMount, $"{name}: carried by soldiers");
            Assert.AreEqual(name, WeaponTemplate.GroundDisplayName(w), $"{name}: under its name");
            Assert.AreEqual(texture, w.BeamTexture, $"{name}: drawn with its ship beam's texture, which exists");
            Assert.IsTrue(ResourceManager.Tech(tech).GroundWeaponsUnlocked.Any(u => u.Name == name && u.Type == "ALL"),
                          $"{name}: the {tech} technology unlocks it for every race");
            Assert.AreEqual("Energy", ArmoryScreen.WeaponCategory(w), $"{name}: listed in the Armory under Energy, as a beam");
        }
    }

    [TestMethod]
    public void ABeamWithNoBeamDurationFiresSingleShots()
    {
        var bad = new WeaponTemplate { UID = "TEST_BadBeam", FireDelay = 1f, IsBeam = true, BeamDuration = 0f };
        ResourceManager.ValidateGroundWeaponStats(bad);
        Assert.IsFalse(bad.IsBeam, "a beam that lasts no time is no beam");

        bad.IsBeam = true;
        bad.BeamDuration = float.NaN;
        ResourceManager.ValidateGroundWeaponStats(bad);
        Assert.IsFalse(bad.IsBeam, "nor is one whose time is not a number");

        var good = new WeaponTemplate { UID = "TEST_GoodBeam", FireDelay = 1f, IsBeam = true, BeamDuration = 2f };
        ResourceManager.ValidateGroundWeaponStats(good);
        Assert.IsTrue(good.IsBeam, "a beam with a time stays one");
    }
}
