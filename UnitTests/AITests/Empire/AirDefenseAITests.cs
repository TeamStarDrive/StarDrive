using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using static UnitTests.Troops.FieldSetup;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.AITests.Empire;

/// <summary>
/// The AI counts a planet's air defense only once it has explored the planet, as the player's planet panel shows it
/// (3706, 3738): the troops it asks grow by 1 / (1 - the chance), at most its difficulty's cap (3739), and its bombing
/// time by a minute for each 5% (3740), minutes that troops do not make up when its bombers fall short (3742); a fleet
/// over the planet counts its troops after those losses before it goes in;
/// and while it plans to invade a planet its bombs go for the interceptors first, before squads and other buildings.
/// </summary>
[TestClass]
public class AirDefenseAITests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    readonly Planet Target;
    readonly Building Interceptor;
    Building Placed;

    public AirDefenseAITests()
    {
        LoadStarterShips(Warship);
        Interceptor = TestTemplate("TEST_Interceptor", "Gun Emplacement");
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Enemy.data.DefaultTroopShip);
        UState.Objects.EnableParallelUpdate = false;
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        for (int i = 0; i < 6; ++i)
            Assert.IsTrue(ResourceManager.CreateTroop("Wyvern", Player).TryLandTroop(Target), "setup: a defending troop lands");
        Enemy.ShipsReadyForFleet = new FleetShips(Enemy, Enemy.AllFleetReadyShips());
    }

    [TestCleanup]
    public void RemoveTestBuildings() => ResourceManager.RemoveBuildingForTesting(Interceptor);

    static Building TestTemplate(string name, string from)
    {
        Building template = ResourceManager.GetBuildingTemplate(from).Clone();
        template.Name = name;
        return ResourceManager.AddBuildingForTesting(template);
    }

    void PutInterceptor()
    {
        Interceptor.InterceptChance = 0f;
        PlanetGridSquare tile = EmptyTile(Target);
        tile.PlaceBuilding(ResourceManager.CreateBuilding(Target, Interceptor.Name), Target);
        Placed = tile.Building;
        AssertEqual(0.001f, 0f, Target.InterceptChance, "setup: the interceptor stands with no chance yet");
    }

    void SetChance(float chance)
    {
        Interceptor.InterceptChance = chance;
        AssertEqual(0.001f, chance, Target.InterceptChance, "setup: the planet's chance");
    }

    void SetDifficulty(GameDifficulty difficulty)
        => typeof(Ship_Game.Empire).GetProperty(nameof(Ship_Game.Empire.DifficultyModifiers))!
               .SetValue(Enemy, new DifficultyModifiers(Enemy, difficulty));

    int TroopsAsked()
    {
        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal);
        task.GetMoreTroops(Target, out _);
        return task.NeededTroopStrength;
    }

    int BombTime()
    {
        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal);
        return (int)typeof(MilitaryTask).GetMethod("BombTimeNeeded", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(task, null)!;
    }

    [TestMethod]
    public void TheTroopsAskedGrowForTheAirDefenseOfAPlanetItHasExplored()
    {
        PutInterceptor();
        int noChance = TroopsAsked();
        SetChance(10f);
        Assert.IsTrue(1f / 0.9f < Enemy.DifficultyModifiers.AirDefenseLossCap, "setup: 10% is under the difficulty's cap");

        AssertEqual(noChance, TroopsAsked(), "an unexplored planet's air defense is not counted");

        Target.SetExploredBy(Enemy);
        AssertEqual(0.02f, 1f / 0.9f, TroopsAsked() / (float)noChance, "the troops grow so those that land are what it needs");
    }

    [TestMethod]
    public void TheTroopsAskedGrowAtMostByTheDifficultysCap()
    {
        PutInterceptor();
        Target.SetExploredBy(Enemy);
        SetDifficulty(GameDifficulty.Normal);
        int noChance = TroopsAsked();
        SetChance(AirDefense.MostChance);
        float cap = Enemy.DifficultyModifiers.AirDefenseLossCap;

        Assert.IsTrue(cap < 1f / (1f - AirDefense.MostChance / 100f), "setup: Normal's cap is under what the most chance asks");
        AssertEqual(0.02f, cap, TroopsAsked() / (float)noChance, "the troops stop at the cap");
    }

    [TestMethod]
    public void TheBombingTimeGrowsAMinuteForEachFivePercentOfTheAirDefenseItHasSeen()
    {
        PutInterceptor();
        int noChance = BombTime();
        SetChance(30f);
        AssertEqual(noChance, BombTime(), "an unexplored planet's air defense adds no bombing");

        Target.SetExploredBy(Enemy);
        AssertEqual(noChance + (int)(30f / AirDefense.ChancePerBombMinute), BombTime(), "a minute for each 5%");
    }

    int TroopsForMissingBombing(int bombing)
    {
        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal) { TaskBombTimeNeeded = bombing, NeededTroopStrength = 50 };
        typeof(MilitaryTask).GetMethod("CoverMissingBombingWithTroops", BindingFlags.Instance | BindingFlags.NonPublic)!
                            .Invoke(task, new object[] { 0 });
        AssertEqual(0, task.TaskBombTimeNeeded, "with no bomber on hand the task asks no bombing");
        return task.NeededTroopStrength - 50;
    }

    [TestMethod]
    public void TroopsMakeUpForMissingBombingButNotForTheMinutesAskedAgainstAirDefense()
    {
        PutInterceptor();
        int otherDefenses = TroopsForMissingBombing(4);
        Assert.IsTrue(otherDefenses > 0, "setup: troops make up for missing bombing");

        SetChance(30f);
        Target.SetExploredBy(Enemy);
        int airDefense = AirDefense.BombMinutesAgainst(Target, Enemy);
        Assert.IsTrue(airDefense > 0, "setup: the planet's air defense asks bombing");
        AssertEqual(otherDefenses, TroopsForMissingBombing(airDefense + 4), "the minutes asked against air defense add no troops");
    }

    [TestMethod]
    public void AFleetCountsItsTroopsAfterTheAirDefenseBeforeItGoesIn()
    {
        PutInterceptor();
        SetDifficulty(GameDifficulty.Insane);
        Target.SetExploredBy(Enemy);
        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal);
        var fleet = new Fleet(UState, Enemy) { FleetTask = task };
        fleet.AddShip(SpawnShip(Warship, Enemy, Target.Position + new Vector2(Target.Radius + 1000f, 0f)));
        float ground = Target.GetGroundStrength(Player) * Target.InvasionResistance * Enemy.DifficultyModifiers.EnemyTroopStrength;
        float troops = 0f;
        while (troops < 2f * ground)
        {
            Ship troopShip = SpawnShip(Enemy.data.DefaultTroopShip, Enemy, Target.Position + new Vector2(Target.Radius + 3000f, 0f));
            ResourceManager.CreateTroop("Wyvern", Enemy).LandOnShip(troopShip);
            fleet.AddShip(troopShip);
            troops += troopShip.GetOurTroopStrength(troopShip.TroopCount);
        }
        SetChance(AirDefense.MostChance);
        Assert.IsTrue(troops < ground * AirDefense.LossFactor(Target, Enemy), "setup: the troops fall short after the crafts the most chance downs");

        bool CanInvadeNow() => (bool)typeof(Fleet).GetMethod("CanInvadeNow", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                  .Invoke(fleet, new object[] { Target, task })!;
        Assert.IsFalse(CanInvadeNow(), "the troops that would land are too few");
        SetChance(0f);
        Assert.IsTrue(CanInvadeNow(), "with no air defense they are enough");
    }

    [TestMethod]
    public void WhileItPlansToInvadeAPlanetItsBombsGoForTheInterceptorsFirst()
    {
        PutInterceptor();
        SetChance(10f);
        Assert.IsTrue(Target.TilesList.Count(t => t.CombatBuildingOnTile) > 1, "setup: other combat buildings stand");
        Assert.IsTrue(Target.Troops.TroopsHereAreEnemies(Enemy), "setup: the planet's squads would draw the bombs");
        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Enemy, "NuclearBomb", 20, 1f);
        AssertEqual(100f, bomb.HitChance, "setup: the bomb always hits where it aims");
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(Target.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: false }, "with no invasion planned the squads draw its bombs");

        var task = new MilitaryTask(Target, Enemy, MilitaryTaskImportance.Normal);
        Enemy.AI.AddPendingTask(task);
        Enemy.AI.ApplyPendingChanges();
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(Target.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: false }, "a task that needs no troops plans no invasion");

        task.NeededTroopStrength = 40;
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(Target.GeodeticManager.SelectTargetTile(bomb)?.Building == Placed, "an invasion planned sends its bombs at the interceptor");

        SetChance(0f);
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(Target.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: false }, "a building with no chance is no interceptor");

        SetChance(10f);
        task.EndTask();
        Assert.IsTrue(task.QueuedForRemoval, "setup: the task ends, still in the list until the AI's next update");
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(Target.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: false }, "an invasion called off plans no more");
    }
}
