using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.UI;

/// <summary>
/// What the field shows of bombing (3686, 3693, 3710, 3711): a combat building destroyed during a fight leaves a ruin in
/// its place, drawn as one of three burnt heaps of rubble with no pad under it, burning until the fight ends, even when the
/// field is opened after it fell, and a ship's wreck taking its place burns there with no rubble over it (3720); a scrapped
/// building leaves none, nor one destroyed with no fight. A burst on the field
/// leaves a scorch that fades away, and only the field of the planet in view gets the bursts. The ship designer's bomb
/// bay panel gives a bomb's own numbers: its damage to soldiers and to vehicles, the middle of each range, its burst and
/// the population it kills.
/// </summary>
[TestClass]
public class FieldRubbleTests : StarDriveTest
{
    const string TestBomb = "TEST_PanelBomb";
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;
    ZoomedTileShots Shots => View.Shots;
    GroundField Field => Homeworld.Troops.Field;

    public FieldRubbleTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a", "Meteor A");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    [TestCleanup]
    public void RemoveTestBomb() => ResourceManager.RemoveWeaponForTesting(TestBomb);

    Troop Raid()
    {
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(raiders);
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        return raiders;
    }

    [TestMethod]
    public void ACombatBuildingDestroyedInAFightLeavesARuinWhereItStoodUntilTheFightEnds()
    {
        Building fort = OnlyArmedBuilding(Homeworld);
        Troop raiders = Raid();
        Assert.IsTrue(fort.FieldX > 0f, "setup: the building stands on the field");
        float x = fort.FieldX, y = fort.FieldY;

        fort.ApplyGroundDamage(Homeworld, fort.GroundHP);

        AssertEqual(1, Field.Ruins.Length, "it leaves a ruin");
        AssertEqual(0.001f, x, Field.Ruins[0].X, "where it stood");
        AssertEqual(0.001f, y, Field.Ruins[0].Y);
        Assert.IsTrue(Field.Ruins[0].Picture >= 0 && Field.Ruins[0].Picture < GroundField.RuinPictures, "one of the rubble pictures");

        Building other = PlaceArmedBuilding(Homeworld, EmptyTile(Homeworld)).Building;
        GroundField.PlaceLateBuildings(Homeworld);
        Assert.IsTrue(other.FieldX > 0f, "setup: a second building on the field");
        Homeworld.DestroyBuildingOn(TileOf(Homeworld, other));
        AssertEqual(2, Field.Ruins.Length, "one destroyed on its tile, by a meteor or a wrecked tile, leaves one too");

        Assert.IsTrue(Homeworld.Troops.TryRemoveTroop(raiders), "setup: the raiders leave");
        Assert.IsFalse(GroundFight.Update(Homeworld, 0.1f), "setup: the fight is over");
        AssertEqual(0, Field.Ruins.Length, "the ruins go when the fight ends");
    }

    [TestMethod]
    public void AShipCrashingOnACombatBuildingInAFightLeavesItsFireButNoRubbleOverTheWreck()
    {
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        PlanetGridSquare tile = PlaceArmedBuilding(Homeworld, EmptyTile(Homeworld));
        Raid();
        Building fort = tile.Building;
        Assert.IsTrue(fort.FieldX > 0f, "setup: the building stands on the field");
        float x = fort.FieldX, y = fort.FieldY;

        tile.CrashShip(Enemy, "TEST_Spearhead mk1-a", "Wyvern", numTroopsSurvived: 0, Homeworld, shipSize: 100);
        Assert.IsTrue(tile.IsCrashSiteActive, "setup: a ship crashed on the combat building");
        AssertEqual(1, Field.Ruins.Length, "the building leaves a ruin");

        View.Open();
        View.StepFigures(10.0);
        Assert.IsFalse(View.Standing.Any(s => s.Rubble > 0), "with no rubble drawn over the wreck");
        ZoomedTileView.StandingBuilding wreck = View.Standing.First(s => s.Building == tile.Building);
        AssertEqual(0.001f, x, wreck.X, "the wreck stands in the building's place");
        AssertEqual(0.001f, y, wreck.Y);

        Shots.Update(10.0);
        AssertEqual(1, Shots.Fires.Count, "and the building's fire and smoke rise there");
        AssertEqual(0.001f, x, Shots.Fires[0].At.X);
        AssertEqual(0.001f, y, Shots.Fires[0].At.Y);
    }

    [TestMethod]
    public void NoRuinIsLeftWithNoFightNorByAScrappedBuilding()
    {
        Building quiet = OnlyArmedBuilding(Homeworld);
        Building scrapped = PlaceArmedBuilding(Homeworld, EmptyTile(Homeworld)).Building;
        GroundField.PlaceBuildings(Homeworld);
        Assert.IsFalse(Field.Fighting, "setup: no fight");
        Assert.IsTrue(quiet.FieldX > 0f, "setup: it has its place on the field");
        quiet.ApplyGroundDamage(Homeworld, quiet.GroundHP);
        AssertEqual(0, Field.Ruins.Length, "a building destroyed with no fight leaves no ruin on the field");

        Raid();
        Assert.IsTrue(scrapped.FieldX > 0f, "setup: the building stands on the field");
        Homeworld.ScrapBuilding(scrapped);
        AssertEqual(0, Field.Ruins.Length, "nor one scrapped during the fight");
    }

    [TestMethod]
    public void TheFieldDrawsAFallenBuildingAsRubbleWithNoPadAndBurnsItUntilTheFightEndsEvenWhenOpenedLater()
    {
        Building fort = OnlyArmedBuilding(Homeworld);
        Raid();
        float x = fort.FieldX, y = fort.FieldY;
        fort.ApplyGroundDamage(Homeworld, fort.GroundHP);

        View.Open();
        View.StepFigures(10.0);
        ZoomedTileView.StandingBuilding rubble = View.Standing.First(s => s.Rubble > 0);
        Assert.IsNull(rubble.Building, "the rubble stands for no building");
        Assert.IsFalse(rubble.Pad, "and has no pad under it");
        AssertEqual(0.001f, x, rubble.X, "it lies where the building stood");
        AssertEqual(0.001f, y, rubble.Y);
        AssertEqual(Field.Ruins[0].Picture + 1, rubble.Rubble, "in the ruin's picture");

        Shots.Update(10.0);
        AssertEqual(1, Shots.Fires.Count, "the field opened after it fell shows it burning");
        AssertEqual(0.001f, x, Shots.Fires[0].At.X);
        Shots.Update(10.5);
        AssertEqual(1, Shots.Fires.Count, "with one fire");

        Field.Fighting = false;
        Shots.Update(11.0);
        View.StepFigures(11.0);
        AssertEqual(0, Shots.Fires.Count, "the fire goes out when the fight ends");
        Assert.IsFalse(View.Standing.Any(s => s.Rubble > 0), "and the rubble is gone");
    }

    [TestMethod]
    public void ABurstLeavesAScorchThatFadesAway()
    {
        View.Open();
        var spot = new Vector2(100f, 60f);
        Shots.Burst(spot, 5f, 10.0, sound: false);

        Assert.IsTrue(Shots.Impacts.Any(i => i.Kind == ZoomedTileShots.Impact.Explosion && i.At == spot), "it explodes where it landed");
        AssertEqual(1, Shots.Scorches.Count, "and scorches the ground there");
        AssertEqual(0.001f, 5f, Shots.Scorches[0].Radius, "for the burst's radius, drawn wider than the burst");
        AssertEqual(0.001f, ZoomedTileShots.ScorchDarkness, ZoomedTileShots.ScorchAlpha(0.0), "darkest at first");
        float half = ZoomedTileShots.ScorchAlpha(ZoomedTileShots.ScorchSeconds / 2.0);
        Assert.IsTrue(half > 0f && half < ZoomedTileShots.ScorchDarkness, "fading");
        AssertEqual(0.001f, 0f, ZoomedTileShots.ScorchAlpha(ZoomedTileShots.ScorchSeconds), "gone in the end");

        Shots.Update(10.0 + ZoomedTileShots.ScorchSeconds / 2.0);
        AssertEqual(1, Shots.Scorches.Count, "still there half way");
        Shots.Update(10.0 + ZoomedTileShots.ScorchSeconds);
        AssertEqual(0, Shots.Scorches.Count, "and dropped once faded");
    }

    [TestMethod]
    public void OnlyTheFieldOfThePlanetInViewGetsTheBursts()
    {
        Planet other = AddHomeWorldToEmpire(new Vector2(600_000f), Player);
        Universe.LookingAtPlanet = true;
        Universe.workersPanel = Screen;
        View.Open();
        var spot = new Vector2(100f, 60f);

        Universe.QueueFieldBurst(other, spot, 5f, sound: false);
        Universe.QueueFieldBurst(Homeworld, spot, 5f, sound: false);
        Universe.PreUpdate(new UpdateTimes(1f / 60f, 0f), false, false);
        AssertEqual(1, Shots.Scorches.Count, "the viewed planet's burst reaches its field, the other planet's does not");

        View.Close();
        Universe.QueueFieldBurst(Homeworld, spot, 5f, sound: false);
        Universe.PreUpdate(new UpdateTimes(1f / 60f, 0f), false, false);
        AssertEqual(1, Shots.Scorches.Count, "and none while the field is closed");
    }

    void ViewTheField()
    {
        Universe.LookingAtPlanet = true;
        Universe.workersPanel = Screen;
        View.Open();
    }

    void NextFrame() => Universe.PreUpdate(new UpdateTimes(1f / 60f, 0f), false, false);

    [TestMethod]
    public void ABombInAFightBurstsOnTheFieldInView()
    {
        ResourceManager.AddWeaponForTesting(new WeaponTemplate
        {
            UID = TestBomb, Name = TestBomb, Tag_Bomb = true, BombTroopDamageMin = 1, BombTroopDamageMax = 1, ExplosionRadius = 7f,
        });
        Raid();
        ViewTheField();
        AssertEqual(0.001f, 0f, Homeworld.ShieldStrengthCurrent, "setup: no planetary shield");
        var bomb = new Bomb(new SDGraphics.Vector3(0f, 0f, 0f), Enemy, TestBomb, shipLevel: 15, shipHealthPercent: 1f);
        bomb.SetTarget(Homeworld);
        Homeworld.GeodeticManager.DropBomb(bomb);
        NextFrame();
        AssertEqual(1, Shots.Scorches.Count, "the bomb bursts on the field in view");
        AssertEqual(0.001f, 7f, Shots.Scorches[0].Radius, "as wide as its burst");
    }

    [TestMethod]
    public void ACrashInAFightBurstsOnTheFieldInView()
    {
        CreateAMinorFaction("Unknown");
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Raid();
        ViewTheField();
        Ship meteor = SpawnShip("Meteor A", Faction, Homeworld.Position + new Vector2(20_000f, 0f));
        PlanetGridSquare tile = TileOf(Homeworld, ArmedBuilding(Homeworld));
        Vector2 spot = GroundField.CrashSpot(tile);
        Assert.IsTrue(spot.Distance(GroundField.TileSpot(tile)) > 1f, "setup: it falls on a combat building, away from its tile's own spot");
        Homeworld.CrashOnTile(meteor, tile);
        NextFrame();
        AssertEqual(1, Shots.Scorches.Count, "the meteor bursts on the field in view");
        AssertEqual(0.001f, GroundField.CrashRadius(meteor.SurfaceArea), Shots.Scorches[0].Radius, "as wide as its burst");
        Assert.IsTrue(Shots.Scorches[0].At == spot, "where it fell, at the building's place");
    }

    [TestMethod]
    public void TheBombBayPanelGivesTheBombsOwnNumbers()
    {
        ResourceManager.AddWeaponForTesting(new WeaponTemplate
        {
            UID = TestBomb, Name = TestBomb, Tag_Bomb = true, BombTroopDamageMin = 2, BombTroopDamageMax = 6,
            BombHardDamageMin = 50, BombHardDamageMax = 70, BombPopulationKillPerHit = 0.02f, ExplosionRadius = 0f,
        });
        IWeaponTemplate bomb = ResourceManager.GetWeaponTemplateOrNull(TestBomb);

        AssertEqual(0.001f, 4f, ModuleSelection.BombSoldierDamage(bomb), "its damage to soldiers, the middle of its range");
        AssertEqual(0.001f, 60f, ModuleSelection.BombVehicleDamage(bomb), "to vehicles and buildings, the same");
        AssertEqual(0.001f, Bomb.DefaultBurstRadius, Bomb.BurstRadiusOf(bomb), "its burst, as it bursts");
        AssertEqual(0.001f, 20f, ModuleSelection.BombPopulationKilled(bomb), "and the millions it kills");

        GamePlayGlobals globals = GlobalStats.Defaults;
        float scale = globals.GroundHPScale;
        try
        {
            globals.GroundHPScale = 2f;
            AssertEqual(0.001f, 8f, ModuleSelection.BombSoldierDamage(bomb), "with a GroundHPScale of 2 the HP it takes doubles, as its hit does (3905)");
            AssertEqual(0.001f, 120f, ModuleSelection.BombVehicleDamage(bomb), "to vehicles and buildings too");
        }
        finally
        {
            globals.GroundHPScale = scale;
        }
    }
}
