using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon's shot flies at the weapon's ProjectileSpeed, in field units per second, without speed technologies;
/// a weapon without one lands the tick it fires. The flight time is the distance to the target when the shot is fired
/// divided by the speed. The hit and critical rolls and the damage are decided when the shot is fired, and the damage
/// lands when it arrives; a shot whose target died or left is wasted. Shots in flight are saved with the planet's field,
/// and a planet whose last enemy is gone still lands the shots in flight before its fight ends. The shot is reported
/// when it lands, and lands on a shield as any hit does when its weapon is gone. The squads on a planet take turns acting first, swapping every tick. A ground weapon shows the name
/// its text id gives, or its id without one.
/// </summary>
[TestClass]
public class ShotFlightTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_FlightGun";
    const string Killer = "TEST_FlightKiller";
    const string FlightShield = "TEST_FlightShield";
    const int SquadUnits = 12;
    readonly Planet Homeworld;
    GroundField Field => Homeworld.Troops.Field;

    public ShotFlightTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(Killer);
        ResourceManager.RemoveGroundGearForTesting(FlightShield);
    }

    static void AddKiller()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Killer, Name = Killer, GroundDamageSoft = 1000f, GroundDamageHard = 1000f, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 100f, GroundMaxRange = 200f
        });
    }

    (Troop defenders, Troop invaders) LastInvaderDiesWithShotsInFlight()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        AddKiller();
        (Troop defenders, Troop invaders) = Facing();
        for (int i = 1; i < SquadUnits; ++i)
            invaders.DamageUnit(invaders.Units[i], 1000f);
        defenders.UnitSpeed = 0f;
        invaders.UnitSpeed = 0f;
        defenders.Units[0].Weapon = Killer;
        defenders.Units[0].Cooldown = 0.05f;
        defenders.Units[0].Target = invaders.Units[0];
        for (int i = 1; i < SquadUnits; ++i)
        {
            defenders.Units[i].Weapon = Gun;
            defenders.Units[i].Cooldown = 0f;
            defenders.Units[i].Target = invaders.Units[0];
        }
        return (defenders, invaders);
    }

    static void AddWeapon(float damage, float hit, float speed, float crit = 0f, float delay = 100f,
                          bool kinetic = false, int nameIndex = 0)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hit, CritChance = crit, FireDelay = delay,
            GroundEffectiveRange = 100f, GroundMaxRange = 200f, ProjectileSpeed = speed, Tag_Kinetic = kinetic, NameIndex = nameIndex
        });
    }

    Troop Place(string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        foreach (TroopUnit unit in troop.Units)
            TakeOffArmor(unit);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    (Troop defenders, Troop attackers) Facing(float cooldown = 0f)
    {
        DisarmBuildings(Homeworld);
        Troop defenders = Place("Space Marine", Player);
        Troop attackers = Place("Space Marine", Enemy);
        AssertEqual(SquadUnits, defenders.Units.Count, "setup: a Space Marines squad has twelve soldiers");
        defenders.UnitSpeed = 0f;
        for (int i = 0; i < SquadUnits; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.X = 110f;
            d.Y = a.Y = 6f * i;
            a.X = 60f;
            a.Weapon = Gun;
            a.Cooldown = cooldown;
            a.Target = d;
        }
        return (defenders, attackers);
    }

    static float HP(Troop troop) => troop.Units.Sum(u => u.HP);

    bool Tick(float dt) => GroundFight.Update(Homeworld, dt);

    [TestMethod]
    public void AShotLandsAfterTheDistanceToItsTargetDividedByItsWeaponsSpeed()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, _) = Facing();

        Tick(0.5f);
        AssertEqual(SquadUnits, Field.ShotsInFlight?.Count ?? 0, "a shot leaves from each unit");
        AssertEqual(0.001f, 2f, Field.ShotsInFlight[0].TimeLeft, "50 field units at 25 per second");
        for (int i = 0; i < 3; ++i)
        {
            Tick(0.5f);
            AssertEqual(0.001f, SquadUnits * 100f, HP(defenders), "nothing lands before two seconds");
        }

        Tick(0.5f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "every shot lands after two seconds");
        Assert.IsNull(Field.ShotsInFlight, "nothing is left in flight");
    }

    [TestMethod]
    public void AWeaponWithNoSpeedLandsTheTickItFires()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 0f);
        (Troop defenders, _) = Facing();

        Tick(0.02f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "every shot lands at once");
        Assert.IsNull(Field.ShotsInFlight, "nothing flies");
    }

    [TestMethod]
    public void SpeedTechnologiesDoNotShortenAGroundShotsFlight()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f, kinetic: true);
        Enemy.data.WeaponTags[WeaponTag.Kinetic].Speed = 1f;
        (_, _) = Facing();

        Tick(0.5f);
        AssertEqual(0.001f, 2f, Field.ShotsInFlight[0].TimeLeft, "the weapon's own speed, not doubled");
    }

    [TestMethod]
    public void AShotWhoseTargetDiedOnTheWayIsWasted()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, _) = Facing();
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        Tick(0.5f);
        defenders.DamageUnit(defenders.Units[0], 1000f);
        float before = HP(defenders);
        for (int i = 0; i < 4; ++i)
            Tick(0.5f);

        AssertEqual(0.001f, before - (SquadUnits - 1) * 2f, HP(defenders), "only the shots at living units land");
        AssertEqual(SquadUnits, shots.Count, "every shot is reported");
        GroundShot wasted = shots.First(s => s.TargetTroop == null);
        Assert.IsFalse(wasted.Hit, "the wasted shot hits nothing");
        AssertEqual(SquadUnits - 1, shots.Count(s => s.Hit && s.TargetTroop == defenders), "the others hit");
    }

    [TestMethod]
    public void TheRollsAndTheDamageAreDecidedWhenTheShotIsFired()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, Troop attackers) = Facing();

        Tick(0.5f);
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(damage: 7f, hit: 0f, speed: 25f);
        attackers.Level = 10;
        for (int i = 0; i < 4; ++i)
            Tick(0.5f);

        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "the shots fired as hits of 2 land as hits of 2");
    }

    [TestMethod]
    public void AShotWhoseWeaponIsGoneStillLandsOnAShieldedUnitItsShieldTakingIt()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = FlightShield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f,
            ShieldRechargeRate = 1f, ShieldRechargeDelay = 100f,
        });
        (Troop defenders, _) = Facing();
        foreach (TroopUnit unit in defenders.Units)
            unit.Equipment = FlightShield;

        Tick(0.5f);
        AssertEqual(SquadUnits, Field.ShotsInFlight?.Count ?? 0, "setup: the shots fly");
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        for (int i = 0; i < 4; ++i)
            Tick(0.5f);

        Assert.IsNull(Field.ShotsInFlight, "the shots land with their weapon gone");
        AssertEqual(0.001f, SquadUnits * 100f, HP(defenders), "each on a shield, which takes it");
        AssertEqual(0.001f, 2f, defenders.ShieldOf(defenders.Units[0]), "spending its 2");
    }

    [TestMethod]
    public void AShotIsReportedWhenItLands()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, Troop attackers) = Facing();
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        Tick(0.5f);
        AssertEqual(0, shots.Count, "no report while the shots fly");
        for (int i = 0; i < 4; ++i)
            Tick(0.5f);

        AssertEqual(SquadUnits, shots.Count, "each shot is reported as it lands");
        Assert.AreSame(attackers, shots[0].ShooterTroop);
        Assert.AreSame(defenders, shots[0].TargetTroop);
        Assert.IsTrue(shots[0].Hit, "a hit");
    }

    [TestMethod]
    public void ShotsInFlightAreSavedAndLandAfterLoading()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, Troop attackers) = Facing();
        for (int i = 0; i < SquadUnits; ++i)
        {
            defenders.Units[i].X += 10f;
            attackers.Units[i].X += 10f;
        }
        Tick(0.5f);
        Tick(0.5f);
        AssertEqual(0.001f, 1.5f, Field.ShotsInFlight[0].TimeLeft, "setup: half a second gone");
        GroundShotInFlight sent = Field.ShotsInFlight[3];
        Field.ShotsInFlight[1].Silent = true;
        Field.ShotsInFlight[2].DamageMultiplier = 1.5f;
        Field.ShotsInFlight[2].MissLeft = true;
        int shooter = attackers.Units.IndexOf(sent.ShooterUnit);
        Assert.IsTrue(shooter >= 0 && sent.FromX > 0f && sent.FromY > 0f, "setup: a shot from a unit off the field's corner");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.ShotFlight", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        GroundField loadedField = planet.Troops.Field;
        Troop loadedDefenders = planet.Troops.FieldTroops.First(t => t.Loyalty == loaded.UState.Player);
        Troop loadedAttackers = planet.Troops.FieldTroops.First(t => t.Loyalty != loaded.UState.Player);
        AssertEqual(SquadUnits, loadedField.ShotsInFlight?.Count ?? 0, "the shots in flight are saved");
        GroundShotInFlight shot = loadedField.ShotsInFlight[0];
        AssertEqual(0.001f, 1.5f, shot.TimeLeft, "with their time left");
        AssertEqual(0.001f, 2f, shot.Damage, "their damage");
        Assert.IsTrue(shot.Hit, "their roll");
        Assert.IsTrue(loadedField.ShotsInFlight[1].Silent && !shot.Silent, "whether they sound their fire cue (3514)");
        AssertEqual(0.001f, 1.5f, loadedField.ShotsInFlight[2].DamageMultiplier, "the damage multiplier their bursts deal (3810)");
        Assert.IsTrue(loadedField.ShotsInFlight[2].MissLeft && !shot.MissLeft, "and the side a miss falls on (3812)");
        Assert.AreSame(loadedDefenders.Units[0], shot.TargetUnit, "their target");
        Assert.AreSame(loadedAttackers, shot.ShooterTroop, "and their shooter");
        GroundShotInFlight loadedSent = loadedField.ShotsInFlight[3];
        Assert.AreSame(loadedAttackers.Units[shooter], loadedSent.ShooterUnit, "the unit that fired it");
        AssertEqual(0.001f, sent.FromX, loadedSent.FromX, "where it left");
        AssertEqual(0.001f, sent.FromY, loadedSent.FromY);
        AssertEqual(0.001f, 2f, loadedSent.FlightTime, "and how long it flies, so the view still draws it");

        GroundFight.Update(planet, 1f);
        AssertEqual(0.001f, SquadUnits * 100f, HP(loadedDefenders), "still in flight after one more second");
        GroundFight.Update(planet, 0.5f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(loadedDefenders), "and they land on time");
    }

    [TestMethod]
    public void ShotsStillInFlightLandBeforeTheFightEnds()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (Troop defenders, Troop attackers) = Facing();
        Tick(0.5f);
        Homeworld.Troops.TryRemoveTroop(attackers);
        Assert.IsFalse(GroundFight.HasFight(Homeworld), "setup: no enemy is left on the planet");

        Assert.IsFalse(Tick(0.5f), "no fight runs on the planet");
        Assert.IsTrue(Field.Fighting && Field.ShotsInFlight != null, "but it has not ended while shots fly");
        for (int i = 0; i < 3; ++i)
            Tick(0.5f);

        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "the shots of a squad that left still land");
        Assert.IsFalse(Tick(0.5f), "then the fight ends");
        Assert.IsFalse(Field.Fighting, "and the planet is quiet");
        Assert.IsNull(Field.ShotsInFlight);
    }

    [TestMethod]
    public void TheSquadsOnAPlanetTakeTurnsActingFirst()
    {
        AddWeapon(damage: 1f, hit: 0f, speed: 0f, delay: 0.02f);
        (Troop defenders, Troop attackers) = Facing();
        foreach (TroopUnit unit in defenders.Units)
        {
            unit.Weapon = Gun;
            unit.Cooldown = 0f;
        }
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        var firstShooters = new Array<Troop>();
        for (int i = 0; i < 4; ++i)
        {
            shots.Clear();
            Tick(0.02f);
            AssertEqual(2 * SquadUnits, shots.Count, "setup: every unit fires every tick");
            firstShooters.Add(shots[0].ShooterTroop);
        }

        Assert.AreNotSame(firstShooters[0], firstShooters[1], "the other squad acts first the next tick");
        Assert.AreSame(firstShooters[0], firstShooters[2], "and they keep swapping");
        Assert.AreNotSame(firstShooters[2], firstShooters[3]);
    }

    [TestMethod]
    public void AGroundWeaponShowsTheNameItsTextIdGivesOrItsIdWithoutOne()
    {
        AddWeapon(damage: 1f, hit: 50f, speed: 0f);
        IWeaponTemplate unnamed = ResourceManager.GetGroundWeaponOrNull(Gun);
        Assert.AreEqual(Gun, WeaponTemplate.GroundDisplayName(unnamed), "no text id shows the id");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        int basicRifle = (int)GameText.GroundWeaponBasicRifle;
        AddWeapon(damage: 1f, hit: 50f, speed: 0f, nameIndex: basicRifle);
        IWeaponTemplate named = ResourceManager.GetGroundWeaponOrNull(Gun);
        Assert.AreEqual(Localizer.Token(basicRifle), WeaponTemplate.GroundDisplayName(named), "a text id shows its text");
        Assert.AreNotEqual(Gun, WeaponTemplate.GroundDisplayName(named));

        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Gun;
        Assert.AreEqual(Localizer.Token(basicRifle), squad.WeaponNames(), "the troop panel shows the name");
    }

    [TestMethod]
    public void EveryVanillaGroundWeaponHasItsOwnName()
    {
        string[] uids = Directory.GetFiles("Content/GroundWeapons", "*.xml").Select(Path.GetFileNameWithoutExtension).ToArray();
        AssertEqual(25, uids.Length, "setup: the vanilla ground weapons");
        var ids = new Array<int>();
        foreach (string uid in uids)
        {
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(uid);
            Assert.IsNotNull(w, uid);
            Assert.IsTrue(w.NameIndex > 0 && Localizer.Contains(w.NameIndex), $"{uid} names a text that exists");
            Assert.AreEqual(uid, WeaponTemplate.GroundDisplayName(w), $"{uid}'s English name");
            Assert.IsTrue(ids.AddUnique(w.NameIndex), $"{uid} has a text of its own");
        }
    }

    [TestMethod]
    public void TheFightIsReportedOnTheFrameItEndsAndNotWhileItsLastShotsFly()
    {
        (_, Troop invaders) = LastInvaderDiesWithShotsInFlight();

        int frame = 0;
        while (Homeworld.Troops.Contains(invaders) && frame < 10)
        {
            Assert.IsTrue(Homeworld.Troops.UpdateFight(new FixedSimTime(0.02f), out _), "setup: the fight runs");
            ++frame;
        }
        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "setup: the last invader dies");
        Assert.IsNotNull(Field.ShotsInFlight, "setup: with shots still in flight");

        int fightFrames = 0, shotFrames = 0;
        for (int i = 0; i < 300; ++i)
        {
            if (Homeworld.Troops.UpdateFight(new FixedSimTime(0.02f), out bool shotsInFlight))
                ++fightFrames;
            if (shotsInFlight)
                ++shotFrames;
        }

        AssertEqual(0, fightFrames, "no fight is reported after the frame it ended, so the defenders win once");
        Assert.IsTrue(shotFrames > 50, "the shots in flight are reported on their own until they land");
        Assert.IsNull(Field.ShotsInFlight);
        Assert.IsFalse(Field.Fighting, "then the planet is quiet");
    }

    [TestMethod]
    public void ShotsInFlightKeepThePlanetInCombatUntilTheyLand()
    {
        (Troop defenders, Troop invaders) = LastInvaderDiesWithShotsInFlight();
        invaders.Units[0].Weapon = Gun;
        invaders.Units[0].Cooldown = 0f;
        invaders.Units[0].Target = defenders.Units[0];

        for (int i = 0; i < 400; ++i)
            Homeworld.Troops.Update(new FixedSimTime(0.02f));

        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "setup: the invader died");
        AssertEqual(0.001f, 98f, defenders.Units[0].HP, "the dead invader's shot still lands, seconds later");
        Assert.IsNull(Field.ShotsInFlight);
        Assert.IsFalse(Field.Fighting, "and the planet is quiet");
    }

    [TestMethod]
    public void AnEnemyLandingWhileOnlyShotsAreInFlightStartsAFreshFight()
    {
        (Troop defenders, Troop invaders) = LastInvaderDiesWithShotsInFlight();
        for (int frame = 0; frame < 10 && Homeworld.Troops.Contains(invaders); ++frame)
            Tick(0.02f);
        Assert.IsFalse(GroundFight.HasFight(Homeworld), "setup: no enemy is left");
        int inFlight = Field.ShotsInFlight?.Count ?? 0;
        Assert.IsTrue(inFlight > 0, "setup: shots still fly");
        defenders.Units[2].X = 70f;

        Troop newcomers = Place("Space Marine", Enemy);

        AssertEqual(0.001f, 70f, defenders.Units[2].X, "the squad already there fights on from where it stands");
        Assert.IsTrue(newcomers.Units.All(GroundFight.InStaging), "the newcomers enter in the staging area");
        AssertEqual(inFlight, Field.ShotsInFlight?.Count ?? 0, "the shots in flight fly on");
    }
}
