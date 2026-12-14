using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A vehicle body with more than one weapon mount carries its weapon on every mount, and its mounts only multiply its
/// fire: each firing of a two-mount tank fires its weapon twice, at its target. Strength, damage per
/// second, the squad's price and a troop type's rating count every mount, each vehicle at its share of the units the
/// squad weighs.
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
            UID = uid, Name = uid, DamageAmount = 0.001f, HitChance = 100f, FireDelay = delay, GroundEffectiveRange = range / 2f, GroundMaxRange = range,
            GroundTarget = target, GroundCost = cost,
        });
    }

    static TroopDesign Twin(string weapons = Cannon)
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Twin\nTroop=Spider Tank\nWeapons={weapons}\n");

    [TestMethod]
    public void ADesignArmsEveryVehicleOfTheSquad()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin(), Enemy, out Troop tanks));
        AssertEqual(4, tanks.Units.Count, "a squad of 4 tanks");
        Assert.IsTrue(tanks.Units.All(u => u.Weapon == Cannon), "each carrying the design's cannon, on both its mounts");
        AssertEqual(2, tanks.MountsPerUnit);
    }

    int ShotsInSixSeconds(int mounts)
    {
        TankBody.WeaponMounts = mounts;
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin(), Enemy, out Troop tanks), "setup: a squad of the design");
        Homeworld.AddTroop(tanks, tile);
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(marines, tile);
        tanks.UnitSpeed = 0f;
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.X = 50f;
            unit.Y = TileFight.MiddleY;
            unit.Cooldown = 0f;
            unit.SalvoLeft = 0;
        }
        foreach (TroopUnit unit in marines.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = 100f;
            unit.Y = TileFight.MiddleY;
        }

        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == tanks) ++shots; };
        for (int i = 0; i < 60; ++i)
            TileFight.Update(tile, Homeworld, 0.1f);
        Homeworld.Troops.TryRemoveTroop(tile, tanks, quiet: true);
        Homeworld.Troops.TryRemoveTroop(tile, marines, quiet: true);
        return shots;
    }

    [TestMethod]
    public void ATwoMountTankFiresItsWeaponTwiceEachTime()
    {
        int one = ShotsInSixSeconds(mounts: 1);
        int two = ShotsInSixSeconds(mounts: 2);
        AssertEqual(8, one, "each of the 4 tanks fires its cannon at once and again 4 s later: every 3 s, slowed by its 3/4 share");
        AssertEqual(16, two, "twice that with two mounts");
    }

    [TestMethod]
    public void StrengthPriceAndATroopTypesRatingCountEveryMount()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Twin($"{Cannon}; {Cannon}; {Rifle}; {Rifle}"), Enemy, out Troop tanks), "setup: two cannon tanks and two rifle tanks");
        float cannon = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Cannon));
        float rifle = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Rifle));
        AssertEqual(0.0001f, 3 * (cannon + rifle) * tanks.LevelDamageMultiplier, tanks.GroundDamagePerSecond(null),
                    "two mounts of 2 cannon and 2 rifle tanks, at 3/4: the totals of the 3 tanks a squad had");
        AssertEqual(0.001f, ResourceManager.TroopBodyCost("Spider Tank") + 3 * (7f + 4.5f), tanks.BaseCost, "and both mounts' gear");
        StringAssert.Contains(tanks.WeaponNames(), Rifle, "both weapons are named");
        StringAssert.Contains(tanks.WeaponNames(), Cannon);

        TroopDesign premade = ResourceManager.PremadeTroopDesign("Spider Tank");
        TroopDesign twinPremade = Twin();
        twinPremade.Name = "Spider Tank";
        try
        {
            ResourceManager.AddTroopDesignForTesting(twinPremade);
            AssertEqual(0.0001f, 3 * 2 * cannon, TankBody.GroundDamagePerSecond(null), "a troop type rates its premade design on every mount");
        }
        finally
        {
            ResourceManager.AddTroopDesignForTesting(premade);
        }
    }
}
