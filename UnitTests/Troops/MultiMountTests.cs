using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A unit whose body has more than one weapon mount carries its weapon on each, and the fight lets each mount carry its
/// own weapon. Each mount fires on its own cooldown, staggered when a fight starts, and picks its own target by its weapon's
/// aim, as building slots do; the unit walks toward its first mount's target, and another mount fires only once its own
/// target is in its weapon's range, picking again among the enemies within its range when its target is beyond it.
/// Strength, damage per second, the squad's price and its weapon names count every mount, the mounts' state is saved,
/// and it is cleared when the fight ends.
/// </summary>
[TestClass]
public class MultiMountTests : StarDriveTest
{
    const string Cannon = "TEST_MMCannon";
    const string Rifle = "TEST_MMRifle";
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly int TankMounts;

    public MultiMountTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out TankBody), "setup: the Spider Tank");
        TankMounts = TankBody.WeaponMounts;
        TankBody.WeaponMounts = 2;
        AddWeapon(Cannon, delay: 3f, range: 100f, target: GroundTarget.Buildings, cost: 7f);
        AddWeapon(Rifle, delay: 1f, range: 100f, target: GroundTarget.Units, cost: 4.5f);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        TankBody.WeaponMounts = TankMounts;
        ResourceManager.RemoveTroopDesignForTesting("TEST_Twin");
        ResourceManager.RemoveGroundWeaponForTesting(Cannon);
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
    }

    static void AddWeapon(string uid, float delay, float range, GroundTarget target, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 0.001f, HitChance = 100f, FireDelay = delay, BaseRange = range,
            GroundTarget = target, GroundCost = cost,
        });
    }

    static TroopDesign Twin(string weapon = Cannon)
        => TroopDesign.Parse("x", $"Version=3\nName=TEST_Twin\nTroop=Spider Tank\nWeapons={weapon}\n");

    static Troop TwinTanks(Empire owner, string first, string second)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin(first), owner, out Troop tanks), "setup: a squad of the design");
        foreach (TroopUnit unit in tanks.Units)
            unit.ExtraMounts[0].Weapon = second;
        return tanks;
    }

    Troop Tanks(PlanetGridSquare tile, string first = Cannon, string second = Rifle)
    {
        Troop tanks = TwinTanks(Enemy, first, second);
        Homeworld.AddTroop(tanks, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(tanks), "setup: the tanks are on the tile");
        return tanks;
    }

    Troop Marines(PlanetGridSquare tile)
    {
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(marines, tile);
        return marines;
    }

    static void Ready(Troop troop, float x)
    {
        troop.UnitSpeed = 0f;
        foreach (TroopUnit unit in troop.Units)
        {
            unit.HP = 1_000_000f;
            unit.X = x;
            unit.Y = TileFight.MiddleY;
            unit.Cooldown = 0f;
            if (unit.ExtraMounts != null)
                foreach (TroopMount mount in unit.ExtraMounts)
                    mount.Cooldown = 0f;
        }
    }

    static void Disarm(Troop troop)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            unit.ExtraMounts = null;
        }
    }

    void Tick(PlanetGridSquare tile, int ticks = 1, float dt = 0.02f)
    {
        for (int i = 0; i < ticks; ++i)
            TileFight.Update(tile, Homeworld, dt);
    }

    [TestMethod]
    public void ADesignFillsEachUnitsMountsUpToItsBodysMounts()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin(), Enemy, out Troop tanks));
        Assert.IsTrue(tanks.Units.All(u => u.Weapon == Cannon && u.Mounts == 2 && u.WeaponOn(1) == Cannon), "two mounts, both carrying the unit's weapon");

        TankBody.WeaponMounts = 1;
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin(), Enemy, out Troop single));
        Assert.IsTrue(single.Units.All(u => u.Mounts == 1 && u.ExtraMounts == null), "a one-mount body carries only the first");
    }

    [TestMethod]
    public void EachMountFiresOnItsOwnCooldown()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile, Rifle, Cannon);
        Troop marines = Marines(tile);
        Ready(tanks, 10f);
        Ready(marines, 50f);
        Disarm(marines);
        int rifle = 0, cannon = 0;
        UState.EvtOnGroundShot += shot =>
        {
            if (shot.ShooterTroop != tanks) return;
            if (shot.Weapon.UID == Rifle) ++rifle;
            if (shot.Weapon.UID == Cannon) ++cannon;
        };

        Tick(tile, ticks: 156);

        AssertEqual(3 * 4, rifle, "each tank's rifle every second: at 0, 1, 2 and 3 s");
        AssertEqual(3 * 2, cannon, "and its cannon every 3 s: at 0 and 3 s");
    }

    [TestMethod]
    public void EachMountPicksItsOwnTargetByItsWeaponsAim()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Troop tanks = Tanks(tile);
        Troop marines = Marines(tile);
        Ready(tanks, 60f);
        Ready(marines, 140f);
        Disarm(marines);

        Tick(tile);

        TroopUnit tank = tanks.Units[0];
        Assert.IsTrue(tank.TargetsBuilding, "the cannon, aimed at buildings first, takes the building");
        TroopMount second = tank.ExtraMounts[0];
        Assert.IsTrue(!second.TargetsBuilding && marines.Units.ContainsRef(second.Target), "the rifle, aimed at troops first, takes a marine");
    }

    [TestMethod]
    public void AnotherMountKeepsItsOwnTargetWhenTheFirstMountTakesATroop()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Troop tanks = Tanks(tile, Rifle, Cannon);
        Troop marines = Marines(tile);
        Ready(tanks, 60f);
        Ready(marines, 140f);
        Disarm(marines);

        Tick(tile);

        TroopUnit tank = tanks.Units[0];
        Assert.IsTrue(!tank.TargetsBuilding && marines.Units.ContainsRef(tank.Target), "the rifle on the first mount takes a marine");
        Assert.IsTrue(tank.ExtraMounts[0].TargetsBuilding, "the cannon on the second, aimed at buildings first, takes the building");

    }

    [TestMethod]
    public void AnotherMountKeepsItsTargetWhileItStandsAndIsInRange()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile, Rifle, Rifle);
        Troop marines = Marines(tile);
        Ready(tanks, 60f);
        Ready(marines, 140f);
        Disarm(marines);
        TroopMount second = tanks.Units[0].ExtraMounts[0];

        Tick(tile);
        TroopUnit kept = second.Target;
        Assert.IsTrue(marines.Units.ContainsRef(kept), "setup: the second rifle takes a marine");
        Tick(tile, ticks: 30);

        Assert.AreSame(kept, second.Target, "and keeps it");
    }

    [TestMethod]
    public void AnotherMountWhoseTargetIsBeyondItsRangePicksAgainAmongTheEnemiesWithinIt()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        AddWeapon(Rifle, delay: 1f, range: 10f, target: GroundTarget.Units, cost: 4.5f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile);
        Troop marines = Marines(tile);
        Ready(tanks, 10f);
        Ready(marines, 150f);
        Disarm(marines);
        TroopUnit near = marines.Units[4];
        near.X = 15f;
        TroopMount rifle = tanks.Units[0].ExtraMounts[0];
        TroopUnit far = marines.Units[1];
        rifle.Target = far;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == tanks.Units[0] && shot.Weapon.UID == Rifle) ++shots; };

        Tick(tile);

        Assert.AreSame(near, rifle.Target, "the rifle drops the marine beyond its range for the one within it");
        Assert.IsTrue(shots > 0, "and fires");

        near.X = 150f;
        rifle.Target = far;
        Tick(tile);
        Assert.AreSame(far, rifle.Target, "with nobody within its range it keeps its target");
    }

    [TestMethod]
    public void AFightStartStaggersEveryMountsCooldown()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile);
        Marines(tile);

        float[] cooldowns = tanks.Units.Select(u => u.ExtraMounts[0].Cooldown).ToArray();
        Assert.IsTrue(cooldowns.All(c => c >= 0f && c <= 1f), "a random part of the rifle's firing cycle");
        Assert.IsTrue(cooldowns.Distinct().ToArray().Length > 1, "different for each tank's second mount");
    }

    [TestMethod]
    public void AnotherMountFiresOnlyOnceItsTargetIsInItsRangeWhileTheUnitWalksToTheFirstMountsTarget()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        AddWeapon(Rifle, delay: 1f, range: 10f, target: GroundTarget.Units, cost: 4.5f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile);
        Troop marines = Marines(tile);
        Ready(tanks, 10f);
        tanks.UnitSpeed = 5f;
        Ready(marines, 160f);
        Disarm(marines);
        marines.Units[0].Y = TileFight.MiddleY - 40f;
        marines.Units[1].Y = TileFight.MiddleY + 40f;
        foreach (TroopUnit tank in tanks.Units)
        {
            tank.Target = marines.Units[0];
            tank.ExtraMounts[0].Target = marines.Units[1];
        }
        int rifle = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == tanks && shot.Weapon.UID == Rifle) ++rifle; };

        Tick(tile, ticks: 50);
        Assert.IsTrue(tanks.Units.All(u => u.X > 10f && u.Y < TileFight.MiddleY), "the tanks walk toward their cannons' target");
        AssertEqual(0, rifle, "while their rifles, with a range of 10, wait");

        foreach (TroopUnit unit in marines.Units)
            unit.X = tanks.Units[0].X + 5f;
        Tick(tile);
        Assert.IsTrue(rifle > 0, "and fires once its target is within its range");
    }

    [TestMethod]
    public void StrengthPriceAndWeaponNamesCountEveryMount()
    {
        Troop tanks = TwinTanks(Enemy, Cannon, Rifle);
        float cannon = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Cannon));
        float rifle = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Rifle));
        AssertEqual(0.0001f, 3 * (cannon + rifle) * tanks.LevelDamageMultiplier, tanks.GroundDamagePerSecond(null), "both mounts of all three tanks");
        AssertEqual(0.001f, ResourceManager.TroopBodyCost("Spider Tank") + 3 * (7f + 4.5f), tanks.BaseCost, "and both mounts' gear");
        StringAssert.Contains(tanks.WeaponNames(), Rifle, "the second mount's weapon is named");
        StringAssert.Contains(tanks.WeaponNames(), Cannon);

        TroopDesign premade = ResourceManager.PremadeTroopDesign("Spider Tank");
        TroopDesign twinPremade = Twin();
        twinPremade.Name = "Spider Tank";
        try
        {
            ResourceManager.AddTroopDesignForTesting(twinPremade);
            AssertEqual(0.0001f, 3 * 2 * cannon, TankBody.GroundDamagePerSecond(null), "a template rates its premade design on every mount");
        }
        finally
        {
            ResourceManager.AddTroopDesignForTesting(premade);
        }
    }

    [TestMethod]
    public void TheMountsStateIsSavedAndClearedWhenTheFightEnds()
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop tanks = Tanks(tile);
        Troop marines = Marines(tile);
        TroopMount mount = tanks.Units[1].ExtraMounts[0];
        mount.Cooldown = 2.5f;
        mount.SalvoLeft = 1;
        mount.Target = marines.Units[3];
        UState.StarDate = 1001f;

        var save = Universe.Save("UnitTest.MultiMount", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        PlanetGridSquare loadedTile = loaded.UState.GetPlanet(Homeworld.Id).TilesList.First(t => t.X == tile.X && t.Y == tile.Y);
        Troop loadedTanks = loadedTile.TroopsHere.First(t => t.Loyalty != loaded.UState.Player);
        Troop loadedMarines = loadedTile.TroopsHere.First(t => t.Loyalty == loaded.UState.Player);
        TroopMount loadedMount = loadedTanks.Units[1].ExtraMounts[0];
        Assert.AreEqual(Rifle, loadedMount.Weapon, "the mount's weapon");
        AssertEqual(0.001f, 2.5f, loadedMount.Cooldown, "its cooldown");
        AssertEqual(1, loadedMount.SalvoLeft, "its salvo");
        Assert.AreSame(loadedMarines.Units[3], loadedMount.Target, "and its target");

        TileFight.ClearFightState(tanks);
        Assert.IsTrue(mount.Cooldown == 0f && mount.SalvoLeft == 0 && mount.Target == null && !mount.TargetsBuilding,
                      "the fight's end clears every mount");
    }
}
