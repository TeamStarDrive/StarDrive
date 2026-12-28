using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Bombing on the field (3681-3692). During a fight a bomb aims at an enemy ground unit on the battlefield, or at a combat
/// building when none is there, landing within 5 of it, and a miss lands anywhere on the battlefield; it bursts across its
/// weapon's ExplosionRadius, 5 when it has none, and every ground unit at war with the bomber within it, outside the staging
/// area, takes the bomb's full damage, a soldier its soft damage and a vehicle its hard damage, through his shield and armor,
/// times the HP scale (3905), unless he dodges it, 4% of the time for each point of his speed, at most 75% (3908); airborne
/// units, the bomber's side and those at peace with it are never hit. A burst on a combat building strikes that building's
/// tile, any other a tile without one. With no fight a bomb hits one squad at war with the bomber, each of its ground units
/// at the share of the squad a burst covers, dodging alike. The tests' squads stand, so they never dodge, but for the
/// dodge's own test. A bomb's planet damage, not its hard damage, takes the planet's shield, ruins tiles and biospheres and
/// adds bombing intensity, at the pace bombs had.
/// </summary>
[TestClass]
public class GroundBombingTests : StarDriveTest
{
    const string TestBomb = "TEST_Bomb";
    const float Soft = 7f;
    const float Hard = 50f;
    const float Radius = 5f;
    readonly Planet Target;

    public GroundBombingTests()
    {
        CreateUniverseAndPlayerEmpire();
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        DisarmBuildings(Target);
        AddBomb();
    }

    [TestCleanup]
    public void RemoveTestBomb() => ResourceManager.RemoveWeaponForTesting(TestBomb);

    static void AddBomb(float planetDamage = 0f, float radius = Radius)
    {
        ResourceManager.RemoveWeaponForTesting(TestBomb);
        ResourceManager.AddWeaponForTesting(new WeaponTemplate
        {
            UID = TestBomb, Name = TestBomb, Tag_Bomb = true, BombTroopDamageMin = (int)Soft, BombTroopDamageMax = (int)Soft,
            BombHardDamageMin = (int)Hard, BombHardDamageMax = (int)Hard, BombPlanetDamage = planetDamage, ExplosionRadius = radius,
        });
    }

    Bomb NewBomb(float health = 1f) => new(Vector3.Zero, Player, TestBomb, shipLevel: 15, shipHealthPercent: health);

    Troop Place(Planet planet, string body, Empire owner, float x, float y)
    {
        Troop troop = ResourceManager.CreateTroop(body, owner);
        foreach (TroopUnit unit in troop.Units)
            TakeOffPieces(unit);
        troop.UnitSpeed = 0f;
        planet.AddTroop(troop);
        Assert.IsTrue(planet.Troops.Contains(troop), $"setup: {body} of {owner.Name} is on the planet");
        Deploy(troop, x, y);
        return troop;
    }

    Troop Place(string body, Empire owner, float x = 150f, float y = 60f) => Place(Target, body, owner, x, y);

    static float Lost(Troop troop, TroopUnit unit) => troop.UnitMaxHP - unit.HP;

    static bool AllLost(Troop troop, float hp) => troop.Units.All(u => Lost(troop, u).AlmostEqual(hp, 0.001f));

    static float Dealt(float damage) => damage * Troop.HPScale;

    void Burst(float x = 150f, float y = 60f, float soft = Soft, float hard = Hard)
    {
        var drop = new OrbitalDrop { Surface = Target, TargetTile = EmptyTile(Target), OnField = true, FieldSpot = new Vector2(x, y) };
        drop.BurstOnField(soft, hard, Radius, Player);
    }

    [TestMethod]
    public void ABurstHitsEveryEnemyGroundUnitWithinItsRadiusWithTheWholeDamageAndNoneBeyond()
    {
        Troop near = Place("Space Marine", Enemy);
        Troop edge = Place("Space Marine", Enemy, 150f + Radius, 60f);
        Troop beyond = Place("Space Marine", Enemy, 150f + Radius + 0.5f, 60f);
        Assert.IsTrue(near.Units.All(u => near.ArmorOf(u) == 0), "setup: soldiers with no armor");

        Burst();

        Assert.IsTrue(AllLost(near, Dealt(Soft)), "every soldier at the spot loses the bomb's whole soft damage, not a share of it");
        Assert.IsTrue(AllLost(edge, Dealt(Soft)), "and every one at the burst's edge");
        Assert.IsTrue(AllLost(beyond, 0f), "none beyond it");
    }

    [TestMethod]
    public void SoldiersTakeTheSoftDamageGroundVehiclesTheHardDamageLessTheirArmorAndAirborneUnitsNone()
    {
        Troop soldiers = Place("Space Marine", Enemy);
        Troop tanks = Place("Spider Tank", Enemy);
        Troop flyers = Place("Federation Gunship", Enemy);
        Assert.IsTrue(!soldiers.IsVehicle && tanks.IsVehicle && !tanks.IsAirborne && flyers.IsAirborne, "setup: soldiers, ground vehicles, airborne");
        int tankArmor = tanks.ArmorOf(tanks.Units[0]);
        Assert.IsTrue(tankArmor > 0, "setup: the tanks have armor");

        Burst();

        Assert.IsTrue(AllLost(soldiers, Dealt(Soft)), "a soldier takes the soft damage");
        Assert.IsTrue(AllLost(tanks, Dealt(Hard - tankArmor)), "a ground vehicle the hard damage less its armor");
        Assert.IsTrue(AllLost(flyers, 0f), "an airborne unit nothing");
    }

    [TestMethod]
    public void AtAGroundHPScaleOf2ABombTakesTwiceTheHP()
    {
        GamePlayGlobals globals = GlobalStats.Defaults;
        float scale = globals.GroundHPScale;
        try
        {
            globals.GroundHPScale = 2f;
            Troop soldiers = Place("Space Marine", Enemy);
            Troop tanks = Place("Spider Tank", Enemy);
            int tankArmor = tanks.ArmorOf(tanks.Units[0]);

            Burst();

            Assert.IsTrue(AllLost(soldiers, 2f * Soft), "a soldier loses twice the soft damage (3905)");
            Assert.IsTrue(AllLost(tanks, 2f * (Hard - tankArmor)), "a vehicle twice the hard damage less its armor");
        }
        finally
        {
            globals.GroundHPScale = scale;
        }
    }

    [TestMethod]
    public void AGroundUnitDodgesABombFourPercentOfTheTimeForEachPointOfItsSpeed()
    {
        Troop soldiers = Place("Space Marine", Enemy);
        soldiers.UnitSpeed = 5f;
        float dodge = OrbitalDrop.BombDodgeChance(soldiers, soldiers.Units[0]);
        AssertEqual(0.001f, OrbitalDrop.BombDodgePerSpeed * 5f, dodge, "setup: a soldier at speed 5 dodges 20% of the time (3908)");

        RollAlways(Target, (dodge - 1f) / 100f);
        Burst();
        Assert.IsTrue(AllLost(soldiers, 0f), "a roll under his dodge chance and the burst passes him by");
        RollAlways(Target, (dodge + 1f) / 100f);
        Burst();
        Assert.IsTrue(AllLost(soldiers, Dealt(Soft)), "a roll over it and he takes the bomb's damage");

        Troop standing = Place("Space Marine", Enemy, 100f, 60f);
        RollAlways(Target, 0.0);
        Burst(100f, 60f);
        Assert.IsTrue(AllLost(standing, Dealt(Soft)), "a unit at speed 0 never dodges");

        soldiers.UnitSpeed = 50f;
        AssertEqual(0.001f, OrbitalDrop.MostBombDodge, OrbitalDrop.BombDodgeChance(soldiers, soldiers.Units[0]),
                    "and the fastest dodges 75% of the time at most");
    }

    [TestMethod]
    public void TheBombersOwnSquadsItsAlliesAndThoseAtPeaceWithItAreSpared()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        Troop own = Place("Space Marine", Player);
        Troop ally = Place("Space Marine", ThirdMajor);
        Troop enemy = Place("Space Marine", Enemy);

        Burst();
        Assert.IsTrue(AllLost(own, 0f), "the bomber's own squads are spared");
        Assert.IsTrue(AllLost(ally, 0f), "its ally's too");
        Assert.IsTrue(AllLost(enemy, Dealt(Soft)), "setup: the burst hit the enemy beside them");

        Player.GetRelations(ThirdMajor).Treaty_Alliance = false;
        ThirdMajor.GetRelations(Player).Treaty_Alliance = false;
        Assert.IsFalse(GroundFight.AtWar(Player, ThirdMajor), "setup: at peace");
        Burst();
        Assert.IsTrue(AllLost(ally, 0f), "and those of an empire at peace with it");
    }

    [TestMethod]
    public void ABurstDoesNotReachIntoTheStagingArea()
    {
        Troop staging = Place("Space Marine", Enemy, GroundFight.StagingWidth - 1f, 60f);
        Burst(GroundFight.StagingWidth + 1f, 60f);
        Assert.IsTrue(AllLost(staging, 0f), "a squad in the staging area is not on the battlefield the bombs fall on");
    }

    [TestMethod]
    public void ASquadBombedToItsLastUnitLeavesThePlanet()
    {
        Troop doomed = Place("Space Marine", Enemy);
        Troop survivors = Place("Space Marine", Enemy, 100f, 60f);
        Burst(soft: 1000f);
        Assert.IsFalse(Target.Troops.Contains(doomed), "a squad the burst wiped out leaves the planet");
        Assert.IsTrue(Target.Troops.Contains(survivors), "one it did not reach stays");
    }

    [TestMethod]
    public void DuringAFightABomberAimsAtAnEnemyGroundUnitOnTheBattlefield()
    {
        Place("Space Marine", Player, 60f, 20f);
        Place("Federation Gunship", Enemy, 220f, 100f);
        Place("Space Marine", Enemy, GroundFight.StagingWidth - 2f, 100f);
        Place("Space Marine", Enemy);
        Assert.IsTrue(Target.Troops.Field.Fighting, "setup: a fight on the field");
        Bomb bomb = NewBomb();
        AssertEqual(0.001f, 100f, bomb.HitChance, "setup: a bomber that never misses");

        for (int i = 0; i < 40; ++i)
        {
            OrbitalDrop drop = Target.GeodeticManager.Aim(bomb);
            Assert.IsTrue(drop.OnField, "a bomb in a fight lands on the field");
            Assert.IsTrue(drop.FieldSpot.Distance(new Vector2(150f, 60f)) <= OrbitalDrop.AimScatter + 0.001f,
                          $"within 5 of the one enemy ground unit on the battlefield, not the airborne one or the one in the staging area: {drop.FieldSpot}");
        }
    }

    [TestMethod]
    public void ABombDroppedDuringAFightBurstsAmongTheEnemyItAimedAt()
    {
        Place("Space Marine", Player, 60f, 20f);
        Troop enemy = Place("Space Marine", Enemy);
        AssertEqual(0.001f, 0f, Target.ShieldStrengthCurrent, "setup: no planetary shield");
        Bomb bomb = NewBomb();
        bomb.SetTarget(Target);
        Target.GeodeticManager.DropBomb(bomb);
        Assert.IsTrue(AllLost(enemy, Dealt(Soft)), "the burst lands among the soldiers it aimed at, all of them within its reach");
    }

    [TestMethod]
    public void WithNoEnemyGroundUnitABomberAimsAtACombatBuildingAndStrikesItsTile()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Place(home, "Space Marine", Player, 60f, 20f);
        Place(home, "Federation Gunship", Enemy, 150f, 60f);
        Assert.IsTrue(home.Troops.Field.Fighting, "setup: a fight on the field");
        Bomb bomb = NewBomb();

        for (int i = 0; i < 40; ++i)
        {
            OrbitalDrop drop = home.GeodeticManager.Aim(bomb);
            Building b = drop.TargetTile.Building;
            Assert.IsTrue(GroundFight.StandsInFight(b), "the tile it strikes holds a combat building");
            Assert.IsTrue(drop.FieldSpot.Distance(new Vector2(b.FieldX, b.FieldY)) <= OrbitalDrop.AimScatter + 0.001f,
                          "the building the burst landed on");
        }
    }

    [TestMethod]
    public void ABurstOnNoCombatBuildingStrikesATileWithoutOne()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Assert.IsTrue(home.TilesList.Any(t => t.CombatBuildingOnTile), "setup: combat buildings stand");
        Place(home, "Space Marine", Player, 60f, 20f);
        Place(home, "Space Marine", Enemy, 100f, 60f);
        Bomb bomb = NewBomb();

        for (int i = 0; i < 100; ++i)
        {
            OrbitalDrop drop = home.GeodeticManager.Aim(bomb);
            Assert.IsTrue(drop.OnField && !drop.TargetTile.CombatBuildingOnTile, "a burst among the squads far from the buildings strikes a tile without one");
        }
    }

    [TestMethod]
    public void ABurstStrikesACombatBuildingItsRadiusReachesTheEdgeOf()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Building b = OnlyArmedBuilding(home);
        Place(home, "Space Marine", Player, 60f, 20f);
        Assert.IsTrue(b.FieldX > 0f, "setup: the building stands on the field");
        var center = new Vector2(b.FieldX, b.FieldY);
        float edge = Radius + GroundFight.BuildingRadius;
        Vector2 inside = center - new Vector2(edge - 0.5f, 0f);
        Vector2 outside = center - new Vector2(edge + 0.5f, 0f);
        Assert.IsTrue(inside.Distance(center) > Radius, "setup: farther from its center than the burst's radius");

        Assert.AreSame(b, home.GeodeticManager.CoveredBuilding(inside, Radius), "a burst that reaches the building's edge strikes it");
        Assert.IsNull(home.GeodeticManager.CoveredBuilding(outside, Radius), "one that falls short of it does not");
    }

    [TestMethod]
    public void ABombAimedAtAUnitByTheFieldsEdgeLandsOnTheField()
    {
        Place("Space Marine", Player, 60f, 20f);
        Place("Space Marine", Enemy, GroundFight.FieldWidth, GroundFight.FieldDepth);
        Bomb bomb = NewBomb();
        for (int i = 0; i < 40; ++i)
        {
            Vector2 spot = Target.GeodeticManager.Aim(bomb).FieldSpot;
            Assert.IsTrue(spot.X <= GroundFight.FieldWidth && spot.Y <= GroundFight.FieldDepth, $"on the field: {spot}");
        }
    }

    [TestMethod]
    public void WithNoFightTheSquadsVehiclesTakeTheHardDamageAndItsSoldiersTheSoft()
    {
        Troop tanks = Place("Spider Tank", Enemy, 0f, 0f);
        int armor = tanks.ArmorOf(tanks.Units[0]);
        var drop = new OrbitalDrop { Surface = Target, TargetTile = EmptyTile(Target) };
        drop.DamageTroops(Soft, Hard, GroundFight.StartSpread, Player);
        Assert.IsTrue(AllLost(tanks, Dealt(Hard - armor)), "a vehicle takes the hard damage less its armor");

        Assert.IsTrue(Target.Troops.TryRemoveTroop(tanks), "setup: the tanks leave");
        Troop soldiers = Place("Space Marine", Enemy, 0f, 0f);
        drop.DamageTroops(Soft, Hard, GroundFight.StartSpread, Player);
        Assert.IsTrue(AllLost(soldiers, Dealt(Soft)), "a soldier the soft damage");
    }

    [TestMethod]
    public void AMissLandsAnywhereOnTheBattlefield()
    {
        Place("Space Marine", Player, 60f, 20f);
        Place("Space Marine", Enemy);
        Bomb bomb = NewBomb(health: 0f);
        AssertEqual(0.001f, 10f, bomb.HitChance, "setup: a wreck of a bomber hits one time in ten");

        int far = 0;
        for (int i = 0; i < 100; ++i)
        {
            Vector2 spot = Target.GeodeticManager.Aim(bomb).FieldSpot;
            Assert.IsTrue(spot.X >= GroundFight.StagingWidth && spot.X <= GroundFight.FieldWidth && spot.Y >= 0f && spot.Y <= GroundFight.FieldDepth,
                          $"on the battlefield: {spot}");
            if (spot.Distance(new Vector2(150f, 60f)) > OrbitalDrop.AimScatter)
                ++far;
        }
        Assert.IsTrue(far > 50, $"most of its bombs miss, anywhere: {far} of 100");
    }

    [TestMethod]
    public void WithNoFightABombHitsEachGroundUnitOfOneSquadAtTheShareOfItsBurst()
    {
        Troop squad = Place("Space Marine", Enemy, 0f, 0f);
        Assert.IsFalse(Target.Troops.Field.Fighting, "setup: no fight");
        Assert.IsTrue(Target.GeodeticManager.Aim(NewBomb()) is { OnField: false }, "with no fight a bomb lands on a tile");

        float half = GroundFight.StartSpread / 2f;
        AssertEqual(0.001f, 25f, OrbitalDrop.SquadShareHit(half), "a burst half as wide as a squad's spread takes in a quarter of it");
        var drop = new OrbitalDrop { Surface = Target, TargetTile = EmptyTile(Target) };
        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1f, 1f, half, Player);
        float hits = squad.Units.Sum(u => Lost(squad, u)) / Troop.HPScale;
        Assert.IsTrue(hits >= 50f && hits <= 130f, $"about a quarter of 12 soldiers in 30 bombs, 90: {hits}");
    }

    [TestMethod]
    public void WithNoFightABombPassesOverAirborneSquads()
    {
        Troop flyers = Place("Federation Gunship", Enemy, 0f, 0f);
        Troop soldiers = Place("Space Marine", Enemy, 0f, 0f);
        var drop = new OrbitalDrop { Surface = Target, TargetTile = EmptyTile(Target) };
        for (int i = 0; i < 10; ++i)
            drop.DamageTroops(1f, 1f, GroundFight.StartSpread, Player);
        Assert.IsTrue(AllLost(flyers, 0f), "an airborne squad is never hit");
        Assert.IsTrue(AllLost(soldiers, Dealt(10f)), "every bomb falls on the squad it can hit");
    }

    [TestMethod]
    public void TheShieldAndBombingIntensityTakeTheBombsPlanetDamageNotItsHardDamage()
    {
        AddBomb(planetDamage: 2f);
        Bomb bomb = NewBomb();
        Assert.IsTrue(bomb.PlanetDamage < bomb.HardDamageMax, "setup: less planet damage than hard damage");

        Target.SetShieldStrengthMax(100f);
        Target.ChangeCurrentplanetaryShield(100f);
        Target.GeodeticManager.DropBomb(bomb);
        AssertEqual(0.001f, 98f, Target.ShieldStrengthCurrent, "a bomb takes its planet damage off the planet's shield");

        PlanetGridSquare tile = EmptyTile(Target);
        int before = Target.BombingIntensity;
        Assert.IsTrue(before <= 90, "setup: room for more intensity");
        new OrbitalDrop { Surface = Target, TargetTile = tile }.DamageColonySurface(bomb);
        AssertEqual(before + 4, Target.BombingIntensity, "and adds two points of bombing intensity for each point of it");
    }

    [TestMethod]
    public void ABombWithNoPlanetDamageRuinsNoTileAndNoBiospheres()
    {
        AddBomb(planetDamage: 0f);
        Bomb bomb = NewBomb();
        PlanetGridSquare land = Target.TilesList.Find(t => t.Habitable && !t.Biosphere && t.NoBuildingOnTile);
        PlanetGridSquare barren = Target.TilesList.Find(t => !t.Habitable && t.NoBuildingOnTile);
        Assert.IsTrue(land != null && barren != null, "setup: an open habitable tile and a barren one");
        Building biospheres = ResourceManager.CreateBuilding(Target, Building.BiospheresId);
        biospheres.CannotBeBombed = true;
        barren.PlaceBuilding(biospheres, Target);
        Assert.IsTrue(barren.Biosphere, "setup: biospheres on the barren tile, out of the bomb's building damage");

        for (int i = 0; i < 40; ++i)
        {
            new OrbitalDrop { Surface = Target, TargetTile = land }.DamageColonySurface(bomb);
            new OrbitalDrop { Surface = Target, TargetTile = barren }.DamageColonySurface(bomb);
        }
        Assert.IsTrue(land.Habitable, "its hard damage ruins no tile");
        Assert.IsTrue(barren.Biosphere, "and destroys no biospheres");
    }

    [TestMethod]
    public void ABurstIsTheBombsExplosionRadiusOrFiveWhenItHasNone()
    {
        AddBomb(radius: 8f);
        AssertEqual(0.001f, 8f, NewBomb().BurstRadius, "a bomb's burst reaches its weapon's ExplosionRadius");
        AddBomb(radius: 0f);
        AssertEqual(0.001f, Bomb.DefaultBurstRadius, NewBomb().BurstRadius, "and 5 when it has none");
    }
}
