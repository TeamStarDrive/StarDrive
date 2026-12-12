using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Empire;

/// <summary>
/// A planet is taken tile by tile, and the number of squads sets how fast the tiles fall, so the AI asks at least four
/// squads of its strongest troop for an enemy's planet, also while its troops sweep one, and still four squads once
/// troop strength bonuses make each squad stronger. Its troops are never pulled off a planet where its side holds a tile.
/// </summary>
[TestClass]
public class InvasionSweepTests : StarDriveTest
{
    readonly Planet Target;

    public InvasionSweepTests()
    {
        LoadStarterShips();
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Target = UndefendedPlanet(new Vector2(200_000), Player);
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, Enemy.AllFleetReadyShips());
    }

    Planet UndefendedPlanet(Vector2 position, Ship_Game.Empire owner)
    {
        Planet p = AddHomeWorldToEmpire(position, owner);
        foreach (Building b in p.Buildings)
        {
            b.CombatStrength = 0;
            b.InvadeInjurePoints = 0;
        }
        return p;
    }

    Troop Place(Planet p, Ship_Game.Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        p.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: a troop of {owner.Name} is on the tile");
        return troop;
    }

    int TroopsAskedFor(Planet p)
    {
        var task = new MilitaryTask(p, Enemy, MilitaryTaskImportance.Normal);
        task.GetMoreTroops(p, out _);
        return task.NeededTroopStrength;
    }

    int FourSquads() => (int)(4 * Enemy.GetTypicalTroopStrength() * Enemy.DifficultyModifiers.EnemyTroopStrength);

    [TestMethod]
    public void TheLeastTroopsAskedForAnEnemyPlanetAreFourSquadsOfTheStrongestTroop()
    {
        AssertEqual(0f, Target.GetGroundStrengthOther(Enemy), "setup: the planet has no ground strength");
        AssertEqual(4, MilitaryTask.LeastInvasionSquads, "four squads");
        AssertEqual(FourSquads(), TroopsAskedFor(Target), "at the start");

        int before = Enemy.GetTypicalTroopStrength();
        Enemy.AddGroundCombatModifier(0.5f);
        Assert.IsTrue(Enemy.GetTypicalTroopStrength() * 4 > 40 && Enemy.GetTypicalTroopStrength() > before,
                      "setup: a troop strength bonus makes each squad stronger than the old flat 40 allowed for");
        AssertEqual(FourSquads(), TroopsAskedFor(Target), "still four squads once each squad is stronger");
    }

    [TestMethod]
    public void ARaceWithWeakTroopsAsksFourOfItsSquadsEvenBelow40()
    {
        Enemy.AddGroundCombatModifier(-0.5f);
        Assert.IsTrue(Enemy.GetTypicalTroopStrength() * 4 < 40, "setup: four of its squads are weaker than the old flat 40");
        AssertEqual(FourSquads(), TroopsAskedFor(Target), "four squads, not 40");
    }

    [TestMethod]
    public void WhileItsTroopsSweepAnUndefendedEnemyPlanetEachAskIsStillTheFullFourSquads()
    {
        for (int i = 0; i < 3; ++i)
            Place(Target, Enemy, Target.TilesList[i]);
        AssertEqual(3, Target.TilesList.Count(t => t.Holder == Enemy), "setup: its troops took three tiles");
        Assert.IsTrue(Target.TilesList.Any(t => t.Holder == null), "setup: tiles are left to take");
        Assert.IsFalse(Target.Troops.GetTroopsNotOf(Enemy).Any(), "setup: no defender is left");
        Assert.IsTrue(Target.GetGroundStrength(Enemy) > 0f, "setup: its troops on the planet have strength");

        AssertEqual(FourSquads(), TroopsAskedFor(Target), "the troops already sweeping are not taken off what it asks");
    }

    [TestMethod]
    public void APlanetWithNoOwnerIsStillAskedForAtLeast40()
    {
        Enemy.AddGroundCombatModifier(0.5f);
        Planet free = AddDummyPlanet(new Vector2(600_000));
        Assert.IsNull(free.Owner, "setup: nobody owns the planet");
        AssertEqual((int)(40 * Enemy.DifficultyModifiers.EnemyTroopStrength), TroopsAskedFor(free),
                    "a planet with no owner has no tiles to sweep");
    }

    [TestMethod]
    public void TheAIDoesNotPullItsTroopsOffAPlanetWhereItsSideHoldsATile()
    {
        Troop sweeper = Place(Target, Enemy, Target.TilesList[0]);
        Assert.IsTrue(Target.Troops.SideTookATile(Enemy), "setup: its troop took a tile");
        Target.Troops.SetInCombat(0f);
        Assert.IsFalse(Target.RecentCombat, "setup: the planet does not count as in combat");

        Enemy.AI.DefensiveCoordinator.ClearEmptyPlanetsOfTroops();
        Assert.IsTrue(Target.Troops.Contains(sweeper), "the troop stays to take the rest of the planet");
    }

    [TestMethod]
    public void TheAIStillPullsItsTroopsOffAPeacefulPlanetOfAnotherEmpire()
    {
        CreateThirdMajorEmpire();
        Planet peaceful = UndefendedPlanet(new Vector2(600_000), ThirdMajor);
        Assert.IsFalse(Enemy.IsAtWarWith(ThirdMajor) || ThirdMajor.IsAtWarWith(Enemy), "setup: they are at peace");
        Troop visitor = Place(peaceful, Enemy, peaceful.TilesList[0]);
        Assert.IsFalse(peaceful.Troops.SideTookATile(Enemy), "setup: it took no tile");
        peaceful.Troops.SetInCombat(0f);

        Enemy.AI.DefensiveCoordinator.ClearEmptyPlanetsOfTroops();
        Assert.IsFalse(peaceful.Troops.Contains(visitor), "the troop is pulled off");
    }
}
