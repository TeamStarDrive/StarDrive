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

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon's shot flies at the weapon's ProjectileSpeed, in field units per second, without speed technologies;
/// a weapon without one lands the tick it fires. The flight time is the distance to the target when the shot is fired
/// divided by the speed. The hit and critical rolls and the damage are decided when the shot is fired, and the damage
/// lands when it arrives; a shot whose target died or left is wasted. Shots in flight are saved with their tile, and a
/// tile whose last enemy is gone still lands the shots in flight before its fight ends. The shot is reported when it
/// lands. The squads on a tile take turns acting first, swapping every tick. A ground weapon shows the name its text id
/// gives, or its id without one.
/// </summary>
[TestClass]
public class ShotFlightTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_FlightGun";
    const string Killer = "TEST_FlightKiller";
    const int SquadUnits = 20;
    readonly Planet Homeworld;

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
    }

    static void AddKiller()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Killer, Name = Killer, DamageAmount = 1000f, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 100f, GroundMaxRange = 200f
        });
    }

    (PlanetGridSquare, Troop defenders, Troop invaders) LastInvaderDiesWithShotsInFlight()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        AddKiller();
        (PlanetGridSquare tile, Troop defenders, Troop invaders) = Facing();
        for (int i = 1; i < SquadUnits; ++i)
            invaders.DamageUnit(invaders.Units[i], 1000f);
        defenders.Units[0].Weapon = Killer;
        defenders.Units[0].Cooldown = 0.05f;
        defenders.Units[0].Target = invaders.Units[0];
        for (int i = 1; i < SquadUnits; ++i)
        {
            defenders.Units[i].Weapon = Gun;
            defenders.Units[i].Cooldown = 0f;
            defenders.Units[i].Target = invaders.Units[0];
        }
        return (tile, defenders, invaders);
    }

    static void AddWeapon(float damage, float hit, float speed, float crit = 0f, float delay = 100f,
                          bool kinetic = false, int nameIndex = 0)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = damage, HitChance = hit, CritChance = crit, FireDelay = delay,
            GroundEffectiveRange = 100f, GroundMaxRange = 200f, ProjectileSpeed = speed, Tag_Kinetic = kinetic, NameIndex = nameIndex
        });
    }

    PlanetGridSquare EmptyTile() => Homeworld.TilesList.First(t => t.NothingOnTile);

    Troop Place(string troopType, Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        foreach (TroopUnit unit in troop.Units)
            unit.Armor = null;
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: {troopType} of {owner.Name} is on the tile");
        return troop;
    }

    (PlanetGridSquare, Troop defenders, Troop attackers) Facing(float cooldown = 0f)
    {
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = Place("Space Marine", Player, tile);
        Troop attackers = Place("Space Marine", Enemy, tile);
        AssertEqual(SquadUnits, defenders.Units.Count, "setup: a Space Marines squad has twenty soldiers");
        defenders.UnitCount = SquadUnits;
        attackers.UnitCount = SquadUnits;
        for (int i = 0; i < SquadUnits; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.X = 50f;
            d.Y = a.Y = 6f * i;
            a.X = 0f;
            a.Weapon = Gun;
            a.Cooldown = cooldown;
            a.Target = d;
        }
        return (tile, defenders, attackers);
    }

    static float HP(Troop troop) => troop.Units.Sum(u => u.HP);

    bool Tick(PlanetGridSquare tile, float dt) => TileFight.Update(tile, Homeworld, dt);

    [TestMethod]
    public void AShotLandsAfterTheDistanceToItsTargetDividedByItsWeaponsSpeed()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (PlanetGridSquare tile, Troop defenders, _) = Facing();

        Tick(tile, 0.5f);
        AssertEqual(SquadUnits, tile.ShotsInFlight?.Count ?? 0, "a shot leaves from each unit");
        AssertEqual(0.001f, 2f, tile.ShotsInFlight[0].TimeLeft, "50 field units at 25 per second");
        for (int i = 0; i < 3; ++i)
        {
            Tick(tile, 0.5f);
            AssertEqual(0.001f, SquadUnits * 100f, HP(defenders), "nothing lands before two seconds");
        }

        Tick(tile, 0.5f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "every shot lands after two seconds");
        Assert.IsNull(tile.ShotsInFlight, "nothing is left in flight");
    }

    [TestMethod]
    public void AWeaponWithNoSpeedLandsTheTickItFires()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 0f);
        (PlanetGridSquare tile, Troop defenders, _) = Facing();

        Tick(tile, 0.02f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "every shot lands at once");
        Assert.IsNull(tile.ShotsInFlight, "nothing flies");
    }

    [TestMethod]
    public void SpeedTechnologiesDoNotShortenAGroundShotsFlight()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f, kinetic: true);
        Enemy.data.WeaponTags[WeaponTag.Kinetic].Speed = 1f;
        (PlanetGridSquare tile, _, _) = Facing();

        Tick(tile, 0.5f);
        AssertEqual(0.001f, 2f, tile.ShotsInFlight[0].TimeLeft, "the weapon's own speed, not doubled");
    }

    [TestMethod]
    public void AShotWhoseTargetDiedOnTheWayIsWasted()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (PlanetGridSquare tile, Troop defenders, _) = Facing();
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        Tick(tile, 0.5f);
        defenders.DamageUnit(defenders.Units[0], 1000f);
        float before = HP(defenders);
        for (int i = 0; i < 4; ++i)
            Tick(tile, 0.5f);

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
        (PlanetGridSquare tile, Troop defenders, Troop attackers) = Facing();

        Tick(tile, 0.5f);
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(damage: 7f, hit: 0f, speed: 25f);
        attackers.Level = 10;
        for (int i = 0; i < 4; ++i)
            Tick(tile, 0.5f);

        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "the shots fired as hits of 2 land as hits of 2");
    }

    [TestMethod]
    public void AShotIsReportedWhenItLands()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (PlanetGridSquare tile, Troop defenders, Troop attackers) = Facing();
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        Tick(tile, 0.5f);
        AssertEqual(0, shots.Count, "no report while the shots fly");
        for (int i = 0; i < 4; ++i)
            Tick(tile, 0.5f);

        AssertEqual(SquadUnits, shots.Count, "each shot is reported as it lands");
        Assert.AreSame(attackers, shots[0].ShooterTroop);
        Assert.AreSame(defenders, shots[0].TargetTroop);
        Assert.IsTrue(shots[0].Hit, "a hit");
    }

    [TestMethod]
    public void ShotsInFlightAreSavedAndLandAfterLoading()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (PlanetGridSquare tile, Troop defenders, Troop attackers) = Facing();
        for (int i = 0; i < SquadUnits; ++i)
        {
            defenders.Units[i].X += 10f;
            attackers.Units[i].X += 10f;
        }
        Tick(tile, 0.5f);
        Tick(tile, 0.5f);
        AssertEqual(0.001f, 1.5f, tile.ShotsInFlight[0].TimeLeft, "setup: half a second gone");
        GroundShotInFlight sent = tile.ShotsInFlight[3];
        int shooter = attackers.Units.IndexOf(sent.ShooterUnit);
        Assert.IsTrue(shooter >= 0 && sent.FromX > 0f && sent.FromY > 0f, "setup: a shot from a unit off the field's corner");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.ShotFlight", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        PlanetGridSquare loadedTile = planet.TilesList.First(t => t.X == tile.X && t.Y == tile.Y);
        Troop loadedDefenders = loadedTile.TroopsHere.First(t => t.Loyalty == loaded.UState.Player);
        Troop loadedAttackers = loadedTile.TroopsHere.First(t => t.Loyalty != loaded.UState.Player);
        AssertEqual(SquadUnits, loadedTile.ShotsInFlight?.Count ?? 0, "the shots in flight are saved");
        GroundShotInFlight shot = loadedTile.ShotsInFlight[0];
        AssertEqual(0.001f, 1.5f, shot.TimeLeft, "with their time left");
        AssertEqual(0.001f, 2f, shot.Damage, "their damage");
        Assert.IsTrue(shot.Hit, "their roll");
        Assert.AreSame(loadedDefenders.Units[0], shot.TargetUnit, "their target");
        Assert.AreSame(loadedAttackers, shot.ShooterTroop, "and their shooter");
        GroundShotInFlight loadedSent = loadedTile.ShotsInFlight[3];
        Assert.AreSame(loadedAttackers.Units[shooter], loadedSent.ShooterUnit, "the unit that fired it");
        AssertEqual(0.001f, sent.FromX, loadedSent.FromX, "where it left");
        AssertEqual(0.001f, sent.FromY, loadedSent.FromY);
        AssertEqual(0.001f, 2f, loadedSent.FlightTime, "and how long it flies, so the view still draws it");

        TileFight.Update(loadedTile, planet, 1f);
        AssertEqual(0.001f, SquadUnits * 100f, HP(loadedDefenders), "still in flight after one more second");
        TileFight.Update(loadedTile, planet, 0.5f);
        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(loadedDefenders), "and they land on time");
    }

    [TestMethod]
    public void ShotsStillInFlightLandBeforeTheFightEnds()
    {
        AddWeapon(damage: 2f, hit: 100f, speed: 25f);
        (PlanetGridSquare tile, Troop defenders, Troop attackers) = Facing();
        Tick(tile, 0.5f);
        Homeworld.Troops.TryRemoveTroop(tile, attackers);
        Assert.IsFalse(TileFight.HasFight(tile, Homeworld), "setup: no enemy is left on the tile");

        Assert.IsFalse(Tick(tile, 0.5f), "no fight runs on the tile");
        Assert.IsTrue(tile.Fighting && tile.ShotsInFlight != null, "but it has not ended while shots fly");
        for (int i = 0; i < 3; ++i)
            Tick(tile, 0.5f);

        AssertEqual(0.001f, SquadUnits * (100f - 2f), HP(defenders), "the shots of a squad that left still land");
        Assert.IsFalse(Tick(tile, 0.5f), "then the fight ends");
        Assert.IsFalse(tile.Fighting, "and the tile is quiet");
        Assert.IsNull(tile.ShotsInFlight);
    }

    [TestMethod]
    public void TheSquadsOnATileTakeTurnsActingFirst()
    {
        AddWeapon(damage: 1f, hit: 0f, speed: 0f, delay: 0.02f);
        (PlanetGridSquare tile, Troop defenders, Troop attackers) = Facing();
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
            Tick(tile, 0.02f);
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
        int terranRifle = (int)GameText.GroundWeaponTerranRifle;
        AddWeapon(damage: 1f, hit: 50f, speed: 0f, nameIndex: terranRifle);
        IWeaponTemplate named = ResourceManager.GetGroundWeaponOrNull(Gun);
        Assert.AreEqual(Localizer.Token(terranRifle), WeaponTemplate.GroundDisplayName(named), "a text id shows its text");
        Assert.AreNotEqual(Gun, WeaponTemplate.GroundDisplayName(named));

        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Gun;
        Assert.AreEqual(Localizer.Token(terranRifle), squad.WeaponNames(), "the troop panel shows the name");
    }

    [TestMethod]
    public void EveryVanillaGroundWeaponHasItsOwnName()
    {
        string[] uids = Directory.GetFiles("Content/GroundWeapons", "*.xml").Select(Path.GetFileNameWithoutExtension).ToArray();
        AssertEqual(28, uids.Length, "setup: the vanilla ground weapons");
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
        (PlanetGridSquare tile, _, Troop invaders) = LastInvaderDiesWithShotsInFlight();

        int frame = 0;
        while (Homeworld.Troops.Contains(invaders) && frame < 10)
        {
            Assert.IsTrue(Homeworld.Troops.UpdateTileFights(new FixedSimTime(0.02f), out _), "setup: the fight runs");
            ++frame;
        }
        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "setup: the last invader dies");
        Assert.IsNotNull(tile.ShotsInFlight, "setup: with shots still in flight");

        int fightFrames = 0, shotFrames = 0;
        for (int i = 0; i < 300; ++i)
        {
            if (Homeworld.Troops.UpdateTileFights(new FixedSimTime(0.02f), out bool shotsInFlight))
                ++fightFrames;
            if (shotsInFlight)
                ++shotFrames;
        }

        AssertEqual(0, fightFrames, "no fight is reported after the frame it ended, so the defenders win once");
        Assert.IsTrue(shotFrames > 50, "the shots in flight are reported on their own until they land");
        Assert.IsNull(tile.ShotsInFlight);
        Assert.IsFalse(tile.Fighting, "then the tile is quiet");
    }

    [TestMethod]
    public void ShotsInFlightKeepThePlanetInCombatUntilTheyLand()
    {
        (PlanetGridSquare tile, Troop defenders, Troop invaders) = LastInvaderDiesWithShotsInFlight();
        invaders.Units[0].Weapon = Gun;
        invaders.Units[0].Cooldown = 0f;
        invaders.Units[0].Target = defenders.Units[0];

        for (int i = 0; i < 400; ++i)
            Homeworld.Troops.Update(new FixedSimTime(0.02f));

        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "setup: the invader died");
        AssertEqual(0.001f, 98f, defenders.Units[0].HP, "the dead invader's shot still lands, seconds later");
        Assert.IsNull(tile.ShotsInFlight);
        Assert.IsFalse(tile.Fighting, "and the tile is quiet");
    }

    [TestMethod]
    public void AnEnemyEnteringATileWithOnlyShotsInFlightStartsAFreshFight()
    {
        (PlanetGridSquare tile, Troop defenders, Troop invaders) = LastInvaderDiesWithShotsInFlight();
        for (int frame = 0; frame < 10 && Homeworld.Troops.Contains(invaders); ++frame)
            Tick(tile, 0.02f);
        Assert.IsFalse(TileFight.HasFight(tile, Homeworld), "setup: no enemy is left");
        int inFlight = tile.ShotsInFlight?.Count ?? 0;
        Assert.IsTrue(inFlight > 0, "setup: shots still fly");
        defenders.Units[2].X = 70f;

        Troop newcomers = Place("Space Marine", Enemy, tile);

        Assert.IsTrue(new Vector2(defenders.Units[2].X, defenders.Units[2].Y).Distance(new Vector2(TileFight.MiddleX, TileFight.MiddleY))
                      <= TileFight.StartSpread + 0.001f, "the squad already there starts near the middle again");
        AssertEqual(0.001f, 0f, newcomers.Units[0].X, "the newcomers enter from their side");
        AssertEqual(inFlight, tile.ShotsInFlight?.Count ?? 0, "the shots in flight fly on");
    }
}
