using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Empire;

/// <summary>
/// The AI asks at least four squads of its strongest troop for an enemy's planet, also while its own squads are already
/// on it, and still four squads once troop strength bonuses make each squad stronger. Its squads are pulled off a
/// peaceful planet of another empire.
/// </summary>
[TestClass]
public class InvasionTroopAskTests : StarDriveTest
{
    readonly Planet Target;

    public InvasionTroopAskTests()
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
            b.Attackable = false;
            b.InvadeInjurePoints = 0;
        }
        return p;
    }

    Troop Place(Planet p, Ship_Game.Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        p.AddTroop(troop);
        Assert.IsTrue(p.Troops.Contains(troop), $"setup: a squad of {owner.Name} is on the planet");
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
        Enemy.AddGroundCombatModifier(1f);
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
    public void WithItsSquadsOnAnUndefendedEnemyPlanetEachAskIsStillTheFullFourSquads()
    {
        for (int i = 0; i < 3; ++i)
            Place(Target, Enemy);
        Assert.IsFalse(Target.Troops.GetTroopsNotOf(Enemy).Any(), "setup: no defender is left");
        Assert.IsTrue(Target.GetGroundStrength(Enemy) > 0f, "setup: its squads on the planet have strength");

        AssertEqual(FourSquads(), TroopsAskedFor(Target), "the squads already there are not taken off what it asks");
    }

    [TestMethod]
    public void APlanetWithNoOwnerIsStillAskedForAtLeast40()
    {
        Enemy.AddGroundCombatModifier(0.5f);
        Planet free = AddDummyPlanet(new Vector2(600_000));
        Assert.IsNull(free.Owner, "setup: nobody owns the planet");
        AssertEqual((int)(40 * Enemy.DifficultyModifiers.EnemyTroopStrength), TroopsAskedFor(free),
                    "a planet with no owner is asked for at least 40");
    }

    [TestMethod]
    public void TheAIPullsItsTroopsOffAPeacefulPlanetOfAnotherEmpire()
    {
        CreateThirdMajorEmpire();
        Planet peaceful = UndefendedPlanet(new Vector2(600_000), ThirdMajor);
        Assert.IsFalse(Enemy.IsAtWarWith(ThirdMajor) || ThirdMajor.IsAtWarWith(Enemy), "setup: they are at peace");
        Troop visitor = Place(peaceful, Enemy);
        peaceful.Troops.SetInCombat(0f);

        Enemy.AI.DefensiveCoordinator.ClearEmptyPlanetsOfTroops();
        Assert.IsFalse(peaceful.Troops.Contains(visitor), "the squad is pulled off");
    }
}
