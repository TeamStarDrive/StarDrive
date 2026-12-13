using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon hits at its full chance out to half its range; past that the chance falls evenly, by half of it at
/// full range unless the weapon's XML sets its own falloff (guided rockets none). A building's weapons reach its whole
/// tile, and beyond the XML range the chance keeps falling, to no less than a quarter. Once its target is in range, a
/// unit keeps closing in at half its speed until it is at half its range, firing as it goes, and then stands still.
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

    static WeaponTemplate Weapon(float hit, float range, float falloff = 0.5f, float damage = 0.001f, float delay = 1f)
    {
        return new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = damage, HitChance = hit, FireDelay = delay, BaseRange = range,
            GroundHitFalloff = falloff, GroundTarget = GroundTarget.Buildings,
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
    public void TheHitChanceIsFullToHalfRangeThenFallsToHalfAtFullRange()
    {
        WeaponTemplate w = Weapon(hit: 60f, range: 40f);
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(w, 10f), "well inside half its range");
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(w, 20f), "at half its range");
        AssertEqual(0.001f, 45f, TileFight.HitChanceAt(w, 30f), "three quarters of the way");
        AssertEqual(0.001f, 30f, TileFight.HitChanceAt(w, 40f), "half the chance at full range");
    }

    [TestMethod]
    public void AWeaponCanSetItsOwnFalloffOrNone()
    {
        AssertEqual(0.001f, 48f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, falloff: 0.2f), 40f),
                    "a falloff of 0.2 loses a fifth of the chance at full range");
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, falloff: 0f), 40f), "no falloff");
        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, falloff: 0f), 90f),
                    "nor beyond its range");

        AssertEqual(0f, ResourceManager.GetGroundWeaponOrNull("Rocket Launcher").GroundHitFalloff, "guided rockets lose none");
        AssertEqual(0.5f, ResourceManager.GetGroundWeaponOrNull("Terran Rifle").GroundHitFalloff, "a weapon without its own loses half");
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
            UID = "TEST_Bad", DamageAmount = float.NaN, HitChance = 150f, CritChance = -5f, BaseRange = -10f,
            ProjectileSpeed = float.PositiveInfinity, FireDelay = 0f,
        };
        ResourceManager.ValidateGroundWeaponStats(bad);
        AssertEqual(0.001f, 0f, bad.DamageAmount, "not a number does no damage");
        AssertEqual(0.001f, 100f, bad.HitChance, "a chance above 100 is certain");
        AssertEqual(0.001f, 0f, bad.CritChance, "a negative chance is none");
        AssertEqual(0.001f, 0f, bad.BaseRange, "a negative range is none, so units still close in");
        AssertEqual(0.001f, 0f, bad.ProjectileSpeed, "an endless speed lands at once");
        AssertEqual(0.001f, ResourceManager.FallbackGroundFireDelay, bad.FireDelay, "no fire delay fires at the fallback rate");
        Assert.IsTrue(float.IsFinite(Troop.StrengthOf(100f, bad.DamageAmount * bad.HitChance / 100f / bad.FireDelay, 0f)),
                      "so no strength is endless or not a number");

        var good = new WeaponTemplate
        {
            UID = "TEST_Good", DamageAmount = 2f, HitChance = 40f, CritChance = 5f, BaseRange = 40f, ProjectileSpeed = 200f, FireDelay = 1f,
        };
        ResourceManager.ValidateGroundWeaponStats(good);
        Assert.IsTrue(good.DamageAmount == 2f && good.HitChance == 40f && good.CritChance == 5f && good.BaseRange == 40f
                      && good.ProjectileSpeed == 200f && good.FireDelay == 1f, "good numbers stay as they are");
    }

    [TestMethod]
    public void ABadFalloffIsClampedAtLoadAndTheChanceStaysBetweenAQuarterAndFull()
    {
        Assert.IsFalse(ResourceManager.ValidGroundHitFalloff(-0.5f, out float v) || v != 0f, $"a negative falloff becomes 0: {v}");
        Assert.IsFalse(ResourceManager.ValidGroundHitFalloff(1.5f, out v) || v != 1f, $"above 1 becomes 1: {v}");
        Assert.IsFalse(ResourceManager.ValidGroundHitFalloff(float.NaN, out v) || v != 0.5f, $"not a number becomes the default: {v}");
        Assert.IsTrue(ResourceManager.ValidGroundHitFalloff(0.3f, out v) && v == 0.3f, "0.3 is fine");

        AssertEqual(0.001f, 60f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, falloff: -1f), 40f),
                    "a negative falloff never raises the chance past the weapon's own");
        AssertEqual(0.001f, 15f, TileFight.HitChanceAt(Weapon(hit: 60f, range: 40f, falloff: float.NaN), 40f),
                    "one that is not a number falls to the quarter floor, never to no chance at all");
    }

    [TestMethod]
    public void AShotRollsItsChanceAtTheDistanceWhenFired()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 100f, range: 40f, falloff: 1f, delay: 0.016f));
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

        Assert.IsTrue(shots >= 200, $"setup: many shots fired from the full range of 40: {shots}");
        Assert.IsTrue(hits < shots * 0.5f, $"a 100% weapon that loses all its chance at full range hits about a quarter: {hits} of {shots}");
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

        AssertEqual(b.GroundSlots, shots, "every slot fires at raiders 50 away from the middle, ten times its weapon's range");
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

        for (int i = 0; i < 200; ++i)
            Tick(tile, dt: 0.13f);

        Assert.IsTrue(tile.Fighting, "setup: the fight goes on");
        Assert.IsTrue(raiders.Units.All(u => u.TargetsBuilding), "setup: every raider fights the building");
        float expected = TileFight.BuildingRadius + TileFight.FullChanceDistance(ResourceManager.GetGroundWeaponOrNull(Gun));
        foreach (TroopUnit unit in raiders.Units)
        {
            float fromMiddle = new Vector2(unit.X, unit.Y).Distance(new Vector2(TileFight.MiddleX, TileFight.MiddleY));
            AssertEqual(0.02f, expected, fromMiddle, "a range 5 unit stops half its range from the building's edge, not its middle");
        }
    }

    [TestMethod]
    public void ABuildingsShotsCountTheirDistanceFromItsEdge()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 100f, range: 20f, falloff: 1f, delay: 0.05f, damage: 1000f));
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon, full chance to 10");
        Troop raiders = Place(Enemy, tile);
        Arm(raiders, null);
        raiders.UnitSpeed = 0f;
        PutAt(raiders, TileFight.MiddleX - TileFight.BuildingRadius - 10f, TileFight.MiddleY);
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
        AssertEqual(shots, hits, "raiders 10 from its edge are within half its range: every shot hits");
    }

    [TestMethod]
    public void InRangeAUnitClosesInAtHalfItsSpeedWhileFiring()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 0f, range: 40f));
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop walkers = Place(Enemy, tile);
        Troop targets = Place(Player, tile);
        Arm(targets, null);
        Arm(walkers, Gun);
        PutAt(walkers, 10f, 30f);
        PutAt(targets, 50f, 30f);
        AssertEqual(10f, walkers.UnitSpeed, "setup: the walkers' speed");

        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == walkers) ++shots; };
        Tick(tile, dt: 1f);

        Assert.IsTrue(walkers.Units.All(u => DistanceToTarget(u).AlmostEqual(35f, 0.01f)),
                      $"in range at 40, each unit closes 5 in a second, half its speed: {DistanceToTarget(walkers.Units[0])}");
        AssertEqual(5, shots, "and each fires as it goes");
    }

    [TestMethod]
    public void AUnitStandsStillOnceAtHalfItsRangeAndNeverStepsBack()
    {
        ResourceManager.AddGroundWeaponForTesting(Weapon(hit: 0f, range: 40f));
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
        AssertEqual(0.02f, 20f, last, "it ends at half its range");

        float x = walkers.Units[0].X;
        for (int i = 0; i < 50; ++i)
            Tick(tile, dt: 0.13f);
        AssertEqual(0.0001f, x, walkers.Units[0].X, "and stays there");
    }
}
