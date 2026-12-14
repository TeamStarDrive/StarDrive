using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// The soldiers in the zoomed tile view. Each living soldier is drawn where the fight put him, back to front, at his
/// troop type's draw size; on a tile without a fight a squad stands scattered close to the middle, clear of a combat
/// building, which stands at the owner's side. A unit faces its target, or
/// the enemy's side without one. It plays its troop's attack frames for a moment each time it fires, which the fight
/// counts unit by unit, and its idle frames otherwise. A health bar in its empire's color shows how hurt it is.
/// </summary>
[TestClass]
public class ZoomedTileUnitsTests : StarDriveTest
{
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;

    public ZoomedTileUnitsTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    PlanetGridSquare QuietTile() => Homeworld.TilesList.First(t => t.NothingOnTile);

    Troop Place(string troopType, Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: {troopType} of {owner.Name} is on the tile");
        return troop;
    }

    [TestMethod]
    public void EachLivingUnitIsDrawnWhereTheFightPutItBackToFront()
    {
        PlanetGridSquare tile = QuietTile();
        Troop invaders = Place("Space Marine", Enemy, tile);
        Troop defenders = Place("Space Marine", Player, tile);
        Assert.IsTrue(tile.Fighting, "setup: the fight started");
        float[] ys = { 80f, 10f, 66f, 116f, 42f, 24f, 94f, 54f, 104f, 4f };
        for (int u = 0; u < invaders.Units.Count; ++u)
        {
            float lift = u < ys.Length ? 0f : 0.5f;
            invaders.Units[u].X = 10f + u;
            invaders.Units[u].Y = ys[u % ys.Length] + lift;
            defenders.Units[u].X = 90f - u;
            defenders.Units[u].Y = ys[ys.Length - 1 - u % ys.Length] + 1f + lift;
        }
        TroopUnit dead = defenders.Units[2];
        dead.HP = 0f;

        View.CollectFigures(tile, fighting: true);
        Assert.AreEqual(39, View.Figures.Count, "every living soldier of both squads, and not the dead one");
        for (int i = 0; i < View.Figures.Count; ++i)
        {
            ZoomedTileView.Figure figure = View.Figures[i];
            Assert.AreNotSame(dead, figure.Unit, "the dead unit is left out");
            Assert.AreEqual(figure.Unit.X, figure.X, "at the unit's own place across the tile");
            Assert.AreEqual(figure.Unit.Y, figure.Y, "and in depth");
            Assert.AreSame(figure.Unit.X < 50f ? invaders : defenders, figure.Troop, "with its own squad");
            if (i > 0)
                Assert.IsTrue(View.Figures[i - 1].Y <= figure.Y, "drawn back to front");
        }

        int behind = View.Figures.Count(f => f.Y <= TileFight.MiddleY);
        Assert.IsTrue(behind > 0 && behind < View.Figures.Count, "setup: units on both sides of the middle");
        Assert.AreEqual(behind, View.BuildingAt, "a building is drawn after the soldiers behind it and before those in front");
    }

    [TestMethod]
    public void OnATileWithoutAFightASquadStandsScatteredWhereAFightWouldStartIt()
    {
        PlanetGridSquare tile = QuietTile();
        Place("Space Marine", Player, tile);
        Assert.IsFalse(tile.Fighting, "setup: no fight");
        View.CollectFigures(tile, fighting: false);
        Assert.AreEqual(20, View.Figures.Count);
        Assert.IsTrue(View.Figures.All(f => FromMiddle(f) <= TileFight.StartSpread + 0.001f), "close to the middle, as a fight would start it");
        Assert.AreEqual(20, View.Figures.Select(f => (f.X, f.Y)).Distinct().ToArray().Length, "each at his own spot");

        PlanetGridSquare fort = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Place("Space Marine", Player, fort);
        View.CollectFigures(fort, fighting: false);
        Assert.AreEqual(20, View.Figures.Count);
        Vector2 spot = TileFight.StartSpot(fort.TroopsHere[0], fort, Homeworld);
        Assert.IsTrue(spot.X > TileFight.MiddleX + TileFight.StartSpread, $"setup: the owner's start spot is in front of the building: {spot}");
        Assert.IsTrue(View.Figures.All(f => new Vector2(f.X, f.Y).Distance(spot) <= TileFight.StartSpread + 0.001f),
                      "on a combat building's tile the owner's squad stands in front of the building, where its fight starts");
        Assert.IsTrue(View.Figures.All(f => new Vector2(f.X, f.Y).Distance(new Vector2(TileFight.BuildingX, TileFight.BuildingY))
                                            > TileFight.BuildingRadius + TileFight.BuildingClearance),
                      "clear of the building");
    }

    static float FromMiddle(ZoomedTileView.Figure f)
        => new Vector2(f.X, f.Y).Distance(new Vector2(TileFight.MiddleX, TileFight.MiddleY));

    [TestMethod]
    public void AUnitFacesItsTargetAndWithoutOneTheEnemysSide()
    {
        PlanetGridSquare tile = QuietTile();
        Troop invaders = Place("Space Marine", Enemy, tile);
        Troop defenders = Place("Space Marine", Player, tile);
        TroopUnit invader = invaders.Units[0];
        TroopUnit defender = defenders.Units[0];

        invader.ClearTarget();
        defender.ClearTarget();
        Assert.IsTrue(View.FacesRight(invaders, invader, 30f, fighting: true), "an invader with no target faces the defenders' side");
        Assert.IsFalse(View.FacesRight(defenders, defender, 30f, fighting: true), "a defender with no target faces the invaders' side");

        defender.Target = invader;
        invader.X = 80f;
        Assert.IsTrue(View.FacesRight(defenders, defender, 30f, fighting: true), "a unit faces its target, here to its right");
        invader.X = 30.2f;
        Assert.IsFalse(View.FacesRight(defenders, defender, 30f, fighting: true), "a target almost straight ahead leaves it facing its enemy's side");

        invader.Target = null;
        invader.TargetsBuilding = true;
        Assert.IsFalse(View.FacesRight(invaders, invader, 190f, fighting: true), "a soldier past the building faces back at it when he targets it");
        Assert.IsTrue(View.FacesRight(invaders, invader, 150f, fighting: true), "and one short of it faces forward to it");

        Assert.IsTrue(View.FacesRight(defenders, defender, 20f, fighting: false), "on a quiet tile a unit faces the middle");
        Assert.IsFalse(View.FacesRight(defenders, defender, 150f, fighting: false));
    }

    [TestMethod]
    public void TheFightCountsEachShotAUnitFires()
    {
        PlanetGridSquare tile = QuietTile();
        Troop invaders = Place("Space Marine", Enemy, tile);
        Troop defenders = Place("Space Marine", Player, tile);
        int landed = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == invaders) ++landed; };

        for (int frame = 0; frame < 3600 && !invaders.IsDead && !defenders.IsDead
                            && invaders.Units.Count(u => u.ShotsFired > 0) < 3; ++frame)
            TileFight.Update(tile, Homeworld, 1f / 60f);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(invaders), "setup: the invaders are still there to be named as shooters");

        int inFlight = tile.ShotsInFlight?.Count(s => s.ShooterTroop == invaders) ?? 0;
        int counted = invaders.Units.Sum(u => u.ShotsFired);
        Assert.IsTrue(counted > 0, "setup: the invaders fired");
        Assert.AreEqual(landed + inFlight, counted, "each shot is counted once, on the unit that fired it");
        Assert.IsTrue(invaders.Units.Count(u => u.ShotsFired > 0) > 1, "each unit keeps its own count");
    }

    [TestMethod]
    public void AUnitPlaysItsAttackFramesForAMomentEachTimeItFires()
    {
        const double attack = ZoomedTileView.AttackTime;
        PlanetGridSquare tile = QuietTile();
        Troop troop = Place("Space Marine", Player, tile);
        TroopUnit firing = troop.Units[0];
        TroopUnit quiet = troop.Units[1];
        firing.ShotsFired = 3;

        Assert.IsFalse(View.PlaysAttack(firing, 10.0, out _), "shots fired before the view saw the unit play nothing");
        Assert.IsFalse(View.PlaysAttack(quiet, 10.0, out _));

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 10.25, out float share), "a new shot starts the attack frames");
        Assert.AreEqual(0f, share, 0.0001f, "from the first one");
        Assert.IsFalse(View.PlaysAttack(quiet, 10.25, out _), "only on the unit that fired");
        Assert.IsTrue(View.PlaysAttack(firing, 10.25 + attack / 2.0, out share));
        Assert.AreEqual(0.5f, share, 0.0001f, "half way through after half the attack time");

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 10.25 + attack * 0.75, out share), "a shot while they play");
        Assert.AreEqual(0.75f, share, 0.0001f, "does not start them over");
        Assert.IsFalse(View.PlaysAttack(firing, 10.25 + attack, out _), "then the unit is idle again");

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 11.25, out share), "the next shot plays them again");
        Assert.AreEqual(0f, share, 0.0001f);

        ++firing.ShotsFired;
        Assert.IsFalse(View.PlaysAttack(firing, 30.0, out _), "a shot fired while the view was not drawing the unit plays nothing when it is back");
        Assert.IsFalse(View.PlaysAttack(firing, 30.25, out _));
    }

    [TestMethod]
    public void AUnitsFramesRunFromItsTroopsFirstFrameThroughItsIdleAndAttackFrames()
    {
        PlanetGridSquare tile = QuietTile();
        Troop marine = Place("Space Marine", Player, tile);
        Assert.AreEqual("marine_idle0000", marine.UnitFrame(UState, attacking: false, 0f).Name);
        Assert.AreEqual("marine_idle0003", marine.UnitFrame(UState, attacking: false, 0.99f).Name, "4 idle frames from frame 0");
        Assert.AreEqual("marine_attack0005", marine.UnitFrame(UState, attacking: true, 0.5f).Name, "10 attack frames");

        Troop tank = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.AreEqual("tank_idle02", tank.UnitFrame(UState, attacking: false, 0.99f).Name, "2 idle frames from frame 1");
        Assert.AreEqual("tank_attack05", tank.UnitFrame(UState, attacking: true, 0.5f).Name, "9 attack frames from frame 1");

        Universe.TransientContent.Unload();
        SubTexture frame = marine.UnitFrame(UState, attacking: true, 0.5f);
        Assert.AreEqual("marine_attack0005", frame.Name, "after a load from the game unloads the troop art");
        Assert.IsFalse(frame.Texture.IsDisposed, "the frames come from the art loaded again");
    }

    [TestMethod]
    public void TheDrone_TheAntlionAndTheWyvernAreDrawnLargerFromTheirTroopXml()
    {
        foreach (string large in new[] { "Ancient Assault Drone", "Antlion", "Wyvern" })
        {
            Troop troop = ResourceManager.CreateTroop(large, Player);
            troop.UnitDrawSize = 1f;
            Assert.AreEqual(1.5f, ZoomedTileView.DrawSizeOf(troop), $"{large}: its template's draw size, even on a troop loaded from a save");
        }
        Assert.AreEqual(1f, ZoomedTileView.DrawSizeOf(ResourceManager.CreateTroop("Space Marine", Player)), "1 when the XML leaves it out");
    }

    [TestMethod]
    public void AUnitsHealthBarShowsItsShareOfItsFullHealth()
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit unit = troop.Units[0];
        unit.HP = troop.UnitMaxHP / 2f;
        Assert.AreEqual(0.5f, ZoomedTileView.HealthShare(troop, unit), 0.0001f);
        unit.HP = troop.UnitMaxHP * 2f;
        Assert.AreEqual(1f, ZoomedTileView.HealthShare(troop, unit), 0.0001f, "never past full");
    }
}
