using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon hits at its full chance out to its GroundEffectiveRange; past that the chance falls evenly, to half
/// at its GroundMaxRange. A weapon with no max range has its effective range as its max and loses nothing (guided
/// rockets). A building's weapons reach its whole tile, and beyond the max range the chance keeps falling, to no less
/// than a quarter. A unit walks at its full speed until its target is within the max range and keeps that speed while
/// it closes in to the effective range, firing as it goes, and then stands still (3254).
/// Distances to and from a combat building count from its edge, so units close in on it only as far as its edge.
/// </summary>
[TestClass]
public class HitFalloffAndReachTests : StarDriveTest
{
    const string Gun = "TEST_FalloffGun";
    readonly Planet Homeworld;

    public HitFalloffAndReachTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons() => ResourceManager.RemoveGroundWeaponForTesting(Gun);

    static WeaponTemplate Weapon(float hit, float range, float effective = -1f, float damage = 0.001f, float delay = 1f)
    {
        return new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = damage, HitChance = hit, FireDelay = delay,
            GroundEffectiveRange = effective < 0f ? range / 2f : effective, GroundMaxRange = range, GroundTarget = GroundTarget.Buildings,
            GroundMount = GroundMount.Vehicle,
        };
    }

    static void Arm(Troop troop, string weapon)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = 0f;
        }
    }

    Troop Place(Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: the troop of {owner.Name} is on the tile");
        return troop;
    }

    static void PutAt(Troop troop, float x, float y)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.X = x;
            unit.Y = y;
        }
    }

    static float DistanceToTarget(TroopUnit unit)
        => new Vector2(unit.X, unit.Y).Distance(new Vector2(unit.Target.X, unit.Target.Y));

    bool Tick(PlanetGridSquare tile, float dt = 0.02f) => TileFight.Update(tile, Homeworld, dt);

    [TestMethod]
    public void TheHitChanceIsFullToTheEffectiveRangeThenFallsToHalfAtTheMaxRange()
    {
        WeaponTemplate w = Weapon(hit: 60f, range: 40f, effective: 10f);
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(w, 5f), "well inside its effective range");
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(w, 10f), "at its effective range");
        AssertEqual(0.001f, 45f, TileFight.HitChanceAt(w, 25f), "halfway to its max range it has lost a quarter");
        AssertEqual(0.001f, 30f, TileFight.HitChanceAt(w, 40f), "half the chance at its max range");
    }

    [TestMethod]
    public void AWeaponWithNoMaxRangeLosesNothingAnywhereItReaches()
    {
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, effective: 40f), 40f), "no falloff");
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, effective: 40f), 90f), "nor beyond its range");

        var rocket = new WeaponTemplate { UID = "TEST_Rocket", FireDelay = 1f, GroundEffectiveRange = 60f };
        ResourceManager.ValidateGroundWeaponStats(rocket);
        AssertEqual(0.001f, 60f, rocket.GroundMaxRange, "a weapon given no max range has its effective range as its max");

        IWeaponTemplate rockets = ResourceManager.GetGroundWeaponOrNull("Rocket Launcher");
        Assert.IsTrue(rockets.GroundEffectiveRange == 60f && rockets.GroundMaxRange == 60f, "guided rockets lose nothing out to 60");
        IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull("Basic Rifle");
        Assert.IsTrue(rifle.GroundEffectiveRange == 20f && rifle.GroundMaxRange == 40f, "a rifle hits fully to 20 and reaches 40");
    }

    [TestMethod]
    public void BeyondItsRangeTheChanceKeepsFallingButNeverBelowAQuarter()
    {
        WeaponTemplate w = Weapon(hit: 60f, range: 40f);
        AssertEqual(0.001f, 22.5f, TileFight.HitChanceAt(w, 45f), "a building firing past its range keeps falling");
        AssertEqual(0.001f, 15f, TileFight.HitChanceAt(w, 50f), "to a quarter");
        AssertEqual(0.001f, 15f, TileFight.HitChanceAt(w, 80f), "and no lower");
    }

    [TestMethod]
    public void BadGroundWeaponNumbersAreReplacedAtLoadBySafeOnes()
    {
        var bad = new WeaponTemplate
        {
            UID = "TEST_Bad", DamageAmount = float.NaN, HitChance = 150f, CritChance = -5f, GroundEffectiveRange = -10f, GroundMaxRange = float.NaN,
            ProjectileSpeed = float.PositiveInfinity, FireDelay = 0f, GroundArmorPiercing = -1f,
        };
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 0f, bad.DamageAmount, "not a number does no damage");
        AssertEqual(0.001f, 100f, bad.HitChance, "a chance above 100 is certain");
        AssertEqual(0.001f, 0f, bad.CritChance, "a negative chance is none");
        AssertEqual(0.001f, 0f, bad.GroundEffectiveRange, "a negative range is none, so units still close in");
        AssertEqual(0.001f, 0f, bad.GroundMaxRange, "and a max range that is not a number is none");
        AssertEqual(0.001f, 0f, bad.GroundArmorPiercing, "negative armor piercing is none, so it never adds armor");
        AssertEqual(0.001f, 0f, bad.ProjectileSpeed, "an endless speed lands at once");
        AssertEqual(0.001f, ResourceManager.FallbackGroundFireDelay, bad.FireDelay, "no fire delay fires at the fallback rate");
        Assert.IsTrue(float.IsFinite(Troop.StrengthOf(100f, bad.DamageAmount * bad.HitChance / 100f / bad.FireDelay, 0f)),
                      "so no strength is endless or not a number");

        var good = new WeaponTemplate
        {
            UID = "TEST_Good", DamageAmount = 2f, HitChance = 40f, CritChance = 5f, GroundEffectiveRange = 20f, GroundMaxRange = 40f, ProjectileSpeed = 200f, FireDelay = 1f,
        };
        ResourceManager.ValidateGroundWeaponStats(good);
        Assert.IsTrue(good.DamageAmount == 2f && good.HitChance == 40f && good.CritChance == 5f && good.GroundEffectiveRange == 20f && good.GroundMaxRange == 40f
                      && good.ProjectileSpeed == 200f && good.FireDelay == 1f, "good numbers stay as they are");
    }

    [TestMethod]
    public void ABadMaxRangeIsFixedAtLoadAndTheChanceStaysBetweenAQuarterAndFull()
    {
        var shortMax = new WeaponTemplate { UID = "TEST_ShortMax", FireDelay = 1f, GroundEffectiveRange = 30f, GroundMaxRange = 10f };
        ResourceManager.ValidateGroundWeaponStats(shortMax);
        AssertEqual(0.001f, 30f, shortMax.GroundMaxRange, "a max range short of the effective range becomes the effective range");

        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, effective: float.NaN), 40f),
                    "an effective range that is not a number never changes the chance");
        AssertEqual(0.001f, 15f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f), 1_000_000f),
                    "a target far past the max range falls to the quarter floor, never to no chance at all");
    }

    [TestMethod]
    public void AShotRollsItsChanceAtTheDistanceWhenFired()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 100f, range: 40f, effective: 0f, delay: 0.016f));
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop shooters = Place(Enemy, tile);
        Troop targets = Place(Player, tile);
        Arm(targets, null);
        Arm(shooters, Gun);
        shooters.UnitSpeed = 0f;
        PutAt(shooters, 10f, 30f);
        PutAt(targets, 50f, 30f);
        foreach (TroopUnit unit in targets.Units)
            unit.HP = 1_000_000f;

        int shots = 0, hits = 0;
        UState.EvtOnGroundShot += shot =>
        {
            ++shots;
            if (shot.Hit) ++hits;
        };
        for (int i = 0; i < 100; ++i)
            Tick(tile);

        Assert.IsTrue(shots >= 200, $"setup: many shots fired from the max range of 40: {shots}");
        Assert.IsTrue(hits > shots * 0.35f && hits < shots * 0.65f, $"a 100% weapon hits about half the time at its max range: {hits} of {shots}");
    }

    [TestMethod]
    public void ABuildingReachesItsWholeTileWhateverItsWeaponsRange()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 100f, range: 5f, delay: 0.5f, damage: 1000f));
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon, range 5");
        Troop raiders = Place(Enemy, tile);
        Arm(raiders, null);
        raiders.UnitSpeed = 0f;
        PutAt(raiders, 0f, TileFight.MiddleY);
        b.EnsureGroundSlotState(b.GroundSlots);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) ++shots; };
        Tick(tile);

        AssertEqual(b.GroundSlots, shots, "every slot fires at raiders at the far edge, many times its weapon's range away");
    }

    [TestMethod]
    public void AUnitClosesInOnABuildingOnlyAsFarAsItsEdge()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 0f, range: 5f));
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Troop raiders = Place(Enemy, tile);
        Arm(raiders, Gun);
        PutAt(raiders, 0f, TileFight.MiddleY);
        foreach (TroopUnit unit in raiders.Units)
            unit.HP = 1_000_000f;

        for (int i = 0; i < 400; ++i)
            Tick(tile, dt: 0.13f);

        Assert.IsTrue(tile.Fighting, "setup: the fight goes on");
        Assert.IsTrue(raiders.Units.All(u => u.TargetsBuilding), "setup: every raider fights the building");
        float expected = TileFight.BuildingRadius + ResourceManager.GetGroundWeaponOrNull(Gun).GroundEffectiveRange;
        foreach (TroopUnit unit in raiders.Units)
        {
            float fromMiddle = new Vector2(unit.X, unit.Y).Distance(new Vector2(TileFight.BuildingX, TileFight.BuildingY));
            AssertEqual(0.02f, expected, fromMiddle, "a range 5 soldier stops at his effective range from the building's edge, not its middle");
        }
    }

    [TestMethod]
    public void ABuildingsShotsCountTheirDistanceFromItsEdge()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 100f, range: 20f, delay: 0.05f, damage: 1000f));
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon, full chance to 10");
        Troop raiders = Place(Enemy, tile);
        Arm(raiders, null);
        raiders.UnitSpeed = 0f;
        PutAt(raiders, TileFight.BuildingX - TileFight.BuildingRadius - 10f, TileFight.BuildingY);
        foreach (TroopUnit unit in raiders.Units)
            unit.HP = 1_000_000f;

        int shots = 0, hits = 0;
        UState.EvtOnGroundShot += shot =>
        {
            if (shot.ShooterBuilding != b) return;
            ++shots;
            if (shot.Hit) ++hits;
        };
        for (int i = 0; i < 100; ++i)
            Tick(tile);

        Assert.IsTrue(shots >= 20, $"setup: the building fired many shots: {shots}");
        AssertEqual(shots, hits, "raiders 10 from its edge are within its effective range: every shot hits");
    }

    [TestMethod]
    public void InRangeAUnitClosesInAtItsFullSpeedWhileFiring()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 0f, range: 40f));
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop walkers = Place(Enemy, tile);
        Troop targets = Place(Player, tile);
        Arm(targets, null);
        Arm(walkers, Gun);
        PutAt(walkers, 10f, 30f);
        PutAt(targets, 50f, 30f);
        walkers.UnitSpeed = 10f;

        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == walkers) ++shots; };
        Tick(tile, dt: 1f);

        Assert.IsTrue(walkers.Units.All(u => DistanceToTarget(u).AlmostEqual(30f, 0.01f)),
                      $"in range at 40, each unit closes 10 in a second, its full speed (3254): {DistanceToTarget(walkers.Units[0])}");
        AssertEqual(walkers.Units.Count, shots, "and each fires as it goes");
    }

    [TestMethod]
    public void AUnitStandsStillOnceAtItsEffectiveRangeAndNeverStepsBack()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 0f, range: 40f, effective: 12f));
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop walkers = Place(Enemy, tile);
        Troop targets = Place(Player, tile);
        Arm(targets, null);
        Arm(walkers, Gun);
        PutAt(walkers, 0f, 30f);
        PutAt(targets, 60f, 30f);

        float last = float.MaxValue;
        for (int i = 0; i < 300; ++i)
        {
            Tick(tile, dt: 0.13f);
            float distance = DistanceToTarget(walkers.Units[0]);
            Assert.IsTrue(distance <= last + 0.001f, $"tick {i}: the distance never grows, {distance} after {last}");
            last = distance;
        }
        AssertEqual(0.02f, 12f, last, "it ends at its effective range of 12, whatever share of its max range that is");

        float x = walkers.Units[0].X;
        for (int i = 0; i < 50; ++i)
            Tick(tile, dt: 0.13f);
        AssertEqual(0.0001f, x, walkers.Units[0].X, "and stays there");
    }
}
