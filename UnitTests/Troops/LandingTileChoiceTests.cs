using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Where a troop lands when enemies are present, for the AI, Land All and invasion orders: a tile its side does not hold
/// with no enemy on it comes first, since landing takes it at once. Among those, a tile next to its own troops is
/// better, next to enemy troops worse, and next to an enemy building that fires and is stronger than the troop worse,
/// since it would step into it the next turn. A building fires only on its own tile, so having ground weapons alone no
/// longer counts against a tile next to it.
/// </summary>
[TestClass]
public class LandingTileChoiceTests : StarDriveTest
{
    readonly Planet Target;

    public LandingTileChoiceTests()
    {
        LoadStarterShips();
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        foreach (Building b in Target.Buildings)
        {
            b.CombatStrength = 0;
            b.InvadeInjurePoints = 0;
        }
        Assert.IsFalse(Target.TilesList.Any(t => t.CombatBuildingOnTile), "setup: no combat building stands");
    }

    PlanetGridSquare Tile(int x, int y) => Target.TilesList[x + y * SolarSystemBody.TileMaxX];

    Troop Place(Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Target.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: a troop of {owner.Name} is on the tile");
        return troop;
    }

    PlanetGridSquare Land(Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Assert.IsTrue(troop.TryLandTroop(Target), "setup: the troop lands");
        return Target.Troops.TileOf(troop);
    }

    static bool Beside(PlanetGridSquare a, PlanetGridSquare b) => a != b && a.InRangeOf(b, 1);

    int Score(Troop lander, PlanetGridSquare tile) => lander.CombatLandingTileScore(tile, Target, lander.Strength);

    PlanetGridSquare PlaceBunker(PlanetGridSquare tile)
    {
        Building bunker = ResourceManager.CreateBuilding(Target, ResourceManager.GetBuildingTemplate("Bunker"));
        tile.PlaceBuilding(bunker, Target);
        Assert.IsTrue(tile.CombatBuildingOnTile && bunker.GroundSlots > 0, "setup: an enemy building that fires stands");
        return tile;
    }

    PlanetGridSquare EmptyTileAwayFrom(params PlanetGridSquare[] others)
    {
        return Target.TilesList.First(t => t.NothingOnTile && others.All(o => Math.Max(Math.Abs(o.X - t.X), Math.Abs(o.Y - t.Y)) >= 3));
    }

    [TestMethod]
    public void ALandingPrefersATileItsSideDoesNotHoldOverOneItHolds()
    {
        PlanetGridSquare ours = Tile(0, 0);
        PlanetGridSquare enemy = Tile(6, 4);
        PlanetGridSquare open = Tile(5, 4);
        Place(Player, ours);
        Place(Enemy, enemy);
        foreach (PlanetGridSquare tile in Target.TilesList)
            if (tile != open && tile != enemy)
                tile.Holder = Player;

        Troop lander = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(Score(lander, Tile(1, 0)) > Score(lander, open) - Troop.LandingTakesTileScore,
                      "setup: without taking a tile, landing next to our troop would score higher");

        Assert.IsFalse(Target.Troops.LandingTakes(enemy, Player), "landing on a tile with an enemy troop starts a fight there and takes nothing yet");
        Assert.AreSame(open, Land(Player), "the one tile our side does not hold is taken by landing on it");
        Assert.AreSame(Player, open.Holder, "and landing took it");
    }

    [TestMethod]
    public void AmongTilesItDoesNotHoldTroopsLandNextToEachOther()
    {
        PlanetGridSquare first = Tile(1, 1);
        Place(Player, first);
        Place(Enemy, Tile(6, 4));

        for (int i = 0; i < 4; ++i)
        {
            PlanetGridSquare landed = Land(Player);
            bool besideOurs = Target.TilesList.Any(t => Beside(t, landed) && t.TroopsHere.Any(troop => troop.Loyalty == Player));
            Assert.IsTrue(besideOurs, $"landing {i + 1} at {landed.X},{landed.Y} is next to one of our troops");
            Assert.AreSame(Player, landed.Holder, $"landing {i + 1} takes its tile");
        }
    }

    [TestMethod]
    public void ALandingAvoidsATileNextToAStrongerEnemyBuildingThatFires()
    {
        PlanetGridSquare bunkerTile = Target.TilesList.First(t => t.Habitable && t.NoBuildingOnTile
                                                                 && t.X is > 0 and < 6 && t.Y is > 0 and < 4);
        PlaceBunker(bunkerTile);
        Troop lander = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(bunkerTile.Building.Strength > lander.Strength, "setup: the building is stronger than the troop");

        PlanetGridSquare beside = Target.TilesList.First(t => Beside(t, bunkerTile) && t.CanLandOn(Player));
        PlanetGridSquare away = EmptyTileAwayFrom(bunkerTile);
        Assert.IsTrue(Target.Troops.LandingTakes(beside, Player) && Target.Troops.LandingTakes(away, Player),
                      "setup: landing takes either tile");

        Assert.IsTrue(Score(lander, beside) < Score(lander, away),
                      "next to a stronger building that fires, the troop would step into it and lose");
    }

    [TestMethod]
    public void AnEnemyBuildingThatFiresButIsWeakerDrawsALandingNextToIt()
    {
        PlanetGridSquare bunkerTile = Target.TilesList.First(t => t.Habitable && t.NoBuildingOnTile
                                                                 && t.X is > 0 and < 6 && t.Y is > 0 and < 4);
        PlaceBunker(bunkerTile);
        Troop lander = ResourceManager.CreateTroop("Space Marine", Player);
        bunkerTile.Building.Strength = 1;
        Assert.IsTrue(bunkerTile.Building.Strength < lander.Strength && bunkerTile.CombatBuildingOnTile,
                      "setup: the building fires and is weaker than the troop");

        PlanetGridSquare beside = Target.TilesList.First(t => Beside(t, bunkerTile) && t.CanLandOn(Player));
        PlanetGridSquare away = EmptyTileAwayFrom(bunkerTile);
        Assert.IsTrue(Score(lander, beside) > Score(lander, away),
                      "a building fires only on its own tile, so the troop lands next to one it can take");
        Assert.IsTrue(Beside(Land(Player), bunkerTile), "and a landing troop does land next to it");
    }

    [TestMethod]
    public void AStrongerEnemyBuildingWithNoGroundWeaponsDoesNotKeepALandingAway()
    {
        PlanetGridSquare shieldTile = Target.TilesList.First(t => t.Habitable && t.NoBuildingOnTile
                                                                 && t.X is > 0 and < 6 && t.Y is > 0 and < 4);
        Building shield = ResourceManager.CreateBuilding(Target, ResourceManager.GetBuildingTemplate("Planetary Shield"));
        shieldTile.PlaceBuilding(shield, Target);
        Assert.IsTrue(shieldTile.CombatBuildingOnTile && shield.GroundSlots == 0,
                      "setup: an enemy combat building that has no ground weapons");
        Troop lander = ResourceManager.CreateTroop("Space Marine", Player);
        PlanetGridSquare beside = Target.TilesList.First(t => Beside(t, shieldTile) && t.CanLandOn(Player));

        shield.Strength = 1;
        int besideWeaker = Score(lander, beside);
        shield.Strength = (int)lander.Strength + 10;
        Assert.IsTrue(shield.Strength > lander.Strength && shieldTile.CombatBuildingOnTile, "setup: the building is stronger");
        AssertEqual(besideWeaker, Score(lander, beside), "it cannot fire, so being stronger does not count against the tile next to it");
    }
}
