using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;

namespace UnitTests.Troops;

static class FieldSetup
{
    public const float BattleX = GroundFight.StagingWidth + 10f;

    public static void DisarmBuildings(Planet p, Building except = null)
    {
        foreach (Building b in p.Buildings)
            if (b != except)
                b.CombatStrength = 0;
        foreach (Building b in p.Buildings)
            Assert.IsTrue(b == except || !GroundFight.StandsInFight(b), "setup: no other combat building stands");
    }

    public static Building ArmedBuilding(Planet p)
    {
        foreach (Building b in p.Buildings)
            if (GroundFight.StandsInFight(b) && b.GroundSlots > 0)
                return b;
        throw new AssertFailedException("setup: no armed combat building on the planet");
    }

    public static Building OnlyArmedBuilding(Planet p)
    {
        Building b = ArmedBuilding(p);
        DisarmBuildings(p, except: b);
        return b;
    }

    public static string PlainBuilding()
        => ResourceManager.BuildingsDict.Values.First(b => b.Scrappable && !b.IsBiospheres && b.CombatStrength == 0).Name;

    public static PlanetGridSquare PlaceBuilding(Planet p, PlanetGridSquare tile)
    {
        tile.PlaceBuilding(ResourceManager.CreateBuilding(p, PlainBuilding()), p);
        Assert.IsTrue(tile.BuildingOnTile, "setup: a building on the tile");
        return tile;
    }

    public static PlanetGridSquare PlaceArmedBuilding(Planet p, PlanetGridSquare tile)
    {
        string armed = ResourceManager.BuildingsDict.Values.First(b => Building.GroundSlotsOf(b) > 0 && !b.IsCapitalOrOutpost).Name;
        tile.PlaceBuilding(ResourceManager.CreateBuilding(p, armed), p);
        Assert.IsTrue(GroundFight.StandsInFight(tile.Building) && tile.Building.GroundSlots > 0, "setup: an armed combat building on the tile");
        return tile;
    }

    public static void AddUnarmedCombatBuildings(Planet p, int count)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
        {
            if (count == 0)
                break;
            if (tile.BuildingOnTile)
                continue;
            Building b = PlaceBuilding(p, tile).Building;
            b.CombatStrength = 10;
            Assert.AreEqual(0, b.GroundSlots, "setup: a combat building with no weapons");
            --count;
        }
        Assert.AreEqual(0, count, "setup: room for the buildings");
    }

    public static PlanetGridSquare TileOf(Planet p, Building b)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
            if (tile.Building == b)
                return tile;
        throw new AssertFailedException("setup: the building stands on no tile");
    }

    public static PlanetGridSquare EmptyTile(Planet p, int skip = 0)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
            if (tile.NoBuildingOnTile && skip-- == 0)
                return tile;
        throw new AssertFailedException("setup: no empty tile");
    }

    public static void Deploy(Troop troop, float x = BattleX)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.X = x;
    }

    public static void Deploy(Troop troop, float x, float y)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.X = x;
            unit.Y = y;
        }
    }

    public static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    public static void Ally(Empire a, Empire b)
    {
        a.GetRelations(b).Treaty_Alliance = true;
        b.GetRelations(a).Treaty_Alliance = true;
    }
}
