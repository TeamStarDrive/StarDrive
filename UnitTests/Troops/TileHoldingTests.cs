using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Data.Texture;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using Color = Microsoft.Xna.Framework.Color;

namespace UnitTests.Troops;

/// <summary>
/// Every tile starts as the planet owner's. A troop takes a tile by entering it with no enemy there, or by being left
/// when the tile's fight ends, and only from an empire it is at war with; the owner's allies retake tiles for the owner.
/// A combat building's tile is taken only once the building is down. Each planet has a ground turn as long as a game
/// turn: at each one every troop out of a fight moves one tile, into a next tile with an enemy first, else toward the
/// nearest tile its side does not hold. The planet changes hands when invaders that are not at war with each other hold
/// every tile and no defender is left; the one holding the most tiles gets it, the first to land on a tie. A taken
/// tile returns to the owner when its holder has no troop left there or is no longer at war with the owner. Bombs land
/// only on tiles the bomber's side does not hold and hit only troops at war with the bomber.
/// </summary>
[TestClass]
public class TileHoldingTests : StarDriveTest
{
    readonly Planet Target;

    public TileHoldingTests()
    {
        LoadStarterShips();
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Target = PlanetWithNoCombatBuildings(new Vector2(200_000), Enemy);
    }

    Planet PlanetWithNoCombatBuildings(Vector2 position, Empire owner)
    {
        Planet p = AddHomeWorldToEmpire(position, owner);
        AssertEqual(35, p.TilesList.Count, "setup: a planet has 35 tiles");
        foreach (Building b in p.Buildings)
            b.CombatStrength = 0;
        Assert.IsFalse(p.TilesList.Any(t => t.CombatBuildingOnTile), "setup: no combat building stands");
        return p;
    }

    static PlanetGridSquare Tile(Planet p, int x, int y) => p.TilesList[x + y * SolarSystemBody.TileMaxX];
    PlanetGridSquare Tile(int x, int y) => Tile(Target, x, y);

    static Troop Place(Planet p, Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        p.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: a troop of {owner.Name} is on the tile");
        return troop;
    }

    Troop Place(Empire owner, PlanetGridSquare tile) => Place(Target, owner, tile);

    void Tick() => Target.Troops.Update(new FixedSimTime(0.01f));
    void NextTurn() => Target.Troops.Update(new FixedSimTime(Target.Troops.SecondsToNextTurn + 0.01f));
    PlanetGridSquare TileOf(Troop troop) => Target.Troops.TileOf(troop);
    int HeldBy(Empire e) => Target.TilesList.Count(t => t.Holder == e);
    static int Steps(PlanetGridSquare a, PlanetGridSquare b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    static void Ally(Empire a, Empire b)
    {
        a.GetRelations(b).Treaty_Alliance = true;
        b.GetRelations(a).Treaty_Alliance = true;
    }

    void HoldAllBut(Empire e, params PlanetGridSquare[] except)
    {
        foreach (PlanetGridSquare tile in Target.TilesList)
            if (!except.Contains(tile))
                tile.Holder = e;
    }

    [TestMethod]
    public void AnInvaderTakesATileByEnteringItWithNoEnemyThere()
    {
        PlanetGridSquare tile = Tile(3, 2);
        Assert.IsNull(tile.Holder, "setup: no tile is taken");
        Assert.AreSame(Enemy, Target.Troops.HolderOf(tile), "every tile starts as the owner's");

        Place(Player, tile);
        Assert.AreSame(Player, tile.Holder, "landing counts as entering");
    }

    [TestMethod]
    public void ATileWithAFightIsTakenByWhoeverIsLeftWhenItEnds()
    {
        PlanetGridSquare tile = Tile(3, 2);
        Troop defenders = Place(Enemy, tile);
        Place(Player, tile);
        Assert.IsTrue(tile.Fighting, "setup: they fight");
        Assert.IsNull(tile.Holder, "a tile with a fight stays its holder's");

        defenders.KillTroop(Target, tile);
        TileFight.Update(tile, Target, 0.01f);
        Assert.IsFalse(tile.Fighting, "setup: the fight is over");
        Assert.AreSame(Player, tile.Holder, "the survivor takes it");

        PlanetGridSquare lost = Tile(5, 2);
        Troop invaders = Place(Player, lost);
        Place(Enemy, lost);
        invaders.KillTroop(Target, lost);
        TileFight.Update(lost, Target, 0.01f);
        Assert.IsNull(lost.Holder, "the owner's survivor retakes it");
    }

    [TestMethod]
    public void TheOwnersAllyRetakesATileForTheOwner()
    {
        SetWar(ThirdMajor, Player, true);
        Ally(ThirdMajor, Enemy);
        Place(Player, Tile(0, 0));
        PlanetGridSquare tile = Tile(4, 2);
        tile.Holder = Player;

        Place(ThirdMajor, tile);
        Assert.IsNull(tile.Holder, "the ally retakes it for the owner, not for itself");
    }

    [TestMethod]
    public void ATroopTakesATileOnlyFromAnEmpireItIsAtWarWith()
    {
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Place(Player, Tile(0, 0));
        PlanetGridSquare tile = Tile(4, 2);
        tile.Holder = Player;

        Place(ThirdMajor, tile);
        Assert.AreSame(Player, tile.Holder, "entering an ally's tile leaves it the ally's");

        SetWar(ThirdMajor, Enemy, false);
        PlanetGridSquare owners = Tile(6, 4);
        Place(ThirdMajor, owners);
        Assert.IsNull(owners.Holder, "an empire at peace with the owner does not take the owner's tile");
    }

    [TestMethod]
    public void ACombatBuildingsTileIsTakenOnlyOnceTheBuildingIsDown()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        PlanetGridSquare tile = home.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Place(home, Player, tile);
        Assert.IsTrue(tile.Fighting, "setup: the troop fights the building");
        Assert.IsNull(tile.Holder, "the building stands, so the tile is the owner's");
        home.Troops.TakeTile(tile, Player);
        Assert.IsNull(tile.Holder, "it cannot be taken while the building stands");

        Building b = tile.Building;
        b.ApplyDamageAndRemoveIfDestroyed(home, (int)b.Strength + 1);
        Assert.IsFalse(tile.CombatBuildingOnTile, "setup: the building is down");
        TileFight.Update(tile, home, 0.01f);
        Assert.AreSame(Player, tile.Holder, "with the building down and no defender left the tile is taken");

        Planet other = AddHomeWorldToEmpire(new Vector2(900_000), Enemy);
        PlanetGridSquare disabledTile = other.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Place(other, Player, disabledTile);
        Assert.IsNull(disabledTile.Holder, "setup: the building stands");
        disabledTile.Building.CombatStrength = 0;
        Assert.IsTrue(disabledTile.Building.Strength > 0, "setup: the building is disabled, not destroyed");
        TileFight.Update(disabledTile, other, 0.01f);
        Assert.AreSame(Player, disabledTile.Holder, "a disabled building no longer holds the tile");
    }

    [TestMethod]
    public void EveryTroopOutOfAFightMovesOneTilePerTurn()
    {
        PlanetGridSquare start = Tile(0, 0);
        Troop troop = Place(Player, start);

        Tick();
        PlanetGridSquare first = TileOf(troop);
        Assert.AreNotSame(start, first, "it steps on the turn");
        AssertEqual(1, Steps(start, first), "one tile");
        Assert.IsFalse(troop.CanMove, "a troop that moved waits for the next turn to move again");

        for (int i = 0; i < 20; ++i)
            Tick();
        Assert.AreSame(first, TileOf(troop), "no second move in the same turn");

        NextTurn();
        PlanetGridSquare second = TileOf(troop);
        AssertEqual(1, Steps(first, second), "one more tile on the next turn");
        AssertEqual(3, HeldBy(Player), "each tile it entered is taken");
    }

    [TestMethod]
    public void ATroopThatMovedThisTurnCanStillLaunch()
    {
        Troop troop = Place(Player, Tile(0, 0));
        Tick();
        Assert.IsTrue(troop.MovedThisTurn && !troop.CanMove, "setup: it moved this turn");
        Assert.IsTrue(troop.CanLaunch && troop.CanLaunchWounded, "moving does not keep it from launching");
    }

    [TestMethod]
    public void ASweepingTroopCanBeLaunchedMidSweep()
    {
        Troop troop = Place(Player, Tile(0, 0));
        Tick();
        NextTurn();
        AssertEqual(3, HeldBy(Player), "setup: it is sweeping");
        Assert.IsNotNull(Target.LaunchIfStillHere(troop), "it leaves in a troop ship");
        Assert.IsFalse(Target.Troops.Contains(troop), "off the planet");
    }

    [TestMethod]
    public void ATroopThatLandedOnAnEnemyPlanetLaunchesOnlyFromTheNextTurn()
    {
        Tick();
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(Target), "setup: it lands");
        Assert.IsFalse(troop.CanLaunch || troop.CanLaunchWounded || troop.CanMove, "a troop that landed waits for the next turn");
        Assert.IsNull(Target.LaunchIfStillHere(troop), "so a launch does nothing");

        NextTurn();
        Assert.IsTrue(troop.CanLaunch, "from the next turn it can launch");
    }

    [TestMethod]
    public void ALandedTroopWaitsForTheNextTurnToMoveOrLaunch()
    {
        Planet own = PlanetWithNoCombatBuildings(new Vector2(600_000), Player);
        own.Troops.Update(new FixedSimTime(0.01f));
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(own), "setup: it lands on its own planet");
        Assert.IsFalse(troop.CanMove || troop.CanLaunch, "it waits for the next turn");

        own.Troops.Update(new FixedSimTime(1f));
        Assert.IsFalse(troop.CanLaunch, "still the same turn");

        own.Troops.Update(new FixedSimTime(own.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsTrue(troop.CanMove && troop.CanLaunch, "a peaceful planet's turn still comes, so a rebased troop can launch");
    }

    [TestMethod]
    public void ATroopStepsIntoANextTileWithAnEnemyBeforeAnyTileItCouldTake()
    {
        for (int run = 0; run < 6; ++run)
        {
            Planet p = PlanetWithNoCombatBuildings(new Vector2(600_000 + run * 200_000), Enemy);
            Troop ours = Place(p, Player, Tile(p, 0, 0));
            Place(p, Enemy, Tile(p, 1, 1));
            p.Troops.Update(new FixedSimTime(0.01f));
            Assert.AreSame(Tile(p, 1, 1), p.Troops.TileOf(ours), "the next tile with an enemy comes first");
        }
    }

    [TestMethod]
    public void WithNoEnemyNextToItATroopStepsTowardTheNearestTileItsSideDoesNotHold()
    {
        PlanetGridSquare last = Tile(6, 4);
        Troop troop = Place(Player, Tile(0, 0));
        HoldAllBut(Player, last);

        Tick();
        AssertEqual(5, Steps(TileOf(troop), last), "one step closer to the only tile left");
        for (int steps = 4; steps >= 0; --steps)
        {
            NextTurn();
            AssertEqual(steps, Steps(TileOf(troop), last), "one step closer each turn");
        }
        Assert.AreSame(Player, Target.Owner, "it takes the last tile and with it the planet");
    }

    [TestMethod]
    public void TheDefenderRetakesALostTileOnItsOwn()
    {
        Place(Player, Tile(0, 0));
        PlanetGridSquare lost = Tile(5, 2);
        lost.Holder = Player;
        Troop defenders = Place(Enemy, Tile(6, 2));

        Tick();
        Assert.AreSame(lost, TileOf(defenders), "it walks into the nearest tile the attacker holds");
        Assert.IsNull(lost.Holder, "and retakes it for the owner");
    }

    [TestMethod]
    public void ThePlanetChangesHandsOnlyWhenEveryTileIsHeld()
    {
        Place(Player, Tile(0, 0));
        Tick();
        PlanetGridSquare last = Tile(6, 4);
        HoldAllBut(Player, last);

        Tick();
        Assert.AreSame(Enemy, Target.Owner, "34 tiles are not enough");

        last.Holder = Player;
        Tick();
        Assert.AreSame(Player, Target.Owner, "with every tile held the planet changes hands");
        Assert.IsTrue(Target.TilesList.All(t => t.Holder == null), "and every tile is the new owner's");
    }

    [TestMethod]
    public void ADefendingTroopLeftBlocksTheWin()
    {
        Place(Player, Tile(0, 0));
        Tick();
        PlanetGridSquare corner = Tile(6, 4);
        Troop lastDefender = Place(Enemy, corner);
        HoldAllBut(Player);

        Tick();
        Assert.AreSame(Enemy, Target.Owner, "a defending troop is still on the planet");

        lastDefender.KillTroop(Target, corner);
        Tick();
        Assert.AreSame(Player, Target.Owner, "with the last defender gone the planet changes hands");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerAtPeaceWithTheInvadersDoesNotBlockTheWinAndLeaves()
    {
        Ally(ThirdMajor, Enemy);
        Place(Player, Tile(0, 0));
        Tick();
        Troop guest = Place(ThirdMajor, Tile(6, 4));
        HoldAllBut(Player);

        Tick();
        Assert.AreSame(Player, Target.Owner, "a troop that cannot fight the invaders does not hold the planet");
        Assert.IsFalse(Target.Troops.Contains(guest), "it launches, as troops not at war with the new owner do");
    }

    [TestMethod]
    public void AmongAlliedInvadersTheOneHoldingTheMostTilesGetsThePlanet()
    {
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Troop theirs = Place(ThirdMajor, Tile(6, 4));
        Place(Player, Tile(0, 0));
        Tick();
        for (int i = 0; i < Target.TilesList.Count; ++i)
            Target.TilesList[i].Holder = i < 20 ? Player : ThirdMajor;

        Tick();
        Assert.AreSame(Player, Target.Owner, "20 tiles against 15, though the ally landed first");
        Assert.IsFalse(Target.Troops.Contains(theirs), "the ally's troops launch");
    }

    [TestMethod]
    public void InvadersAtPeaceWithEachOtherCountAsOneSide()
    {
        SetWar(ThirdMajor, Enemy, true);
        Troop ours = Place(Player, Tile(0, 0));
        Place(ThirdMajor, Tile(6, 4));
        Tick();
        for (int i = 0; i < Target.TilesList.Count; ++i)
            Target.TilesList[i].Holder = i < 10 ? Player : ThirdMajor;

        SetWar(Player, ThirdMajor, true);
        Tick();
        Assert.AreSame(Enemy, Target.Owner, "invaders at war with each other are not one side");

        SetWar(Player, ThirdMajor, false);
        Tick();
        Assert.AreSame(ThirdMajor, Target.Owner, "at peace they are: 25 tiles against 10");
        Assert.IsFalse(Target.Troops.Contains(ours), "the other's troops launch");
    }

    [TestMethod]
    public void ATieGoesToTheEmpireThatLandedFirst()
    {
        IEmpireData data = ResourceManager.MajorRaces.First(e => UState.GetEmpireByName(e.Name) == null);
        Empire fourth = UState.CreateEmpire(data, isPlayer: false);
        foreach (Empire e in new[] { Player, Enemy, ThirdMajor })
            Empire.SetRelationsAsKnown(fourth, e);
        SetWar(ThirdMajor, Enemy, true);
        SetWar(fourth, Enemy, true);

        Place(ThirdMajor, Tile(6, 4));
        Place(Player, Tile(0, 0));
        Place(fourth, Tile(3, 2));
        Tick();
        for (int i = 0; i < Target.TilesList.Count; ++i)
            Target.TilesList[i].Holder = i < 12 ? Player : i < 24 ? ThirdMajor : fourth;

        Tick();
        Assert.AreSame(ThirdMajor, Target.Owner, "12 tiles each: the one that landed first");
    }

    [TestMethod]
    public void ATakenTileReturnsWhenItsHoldersLastTroopIsGoneWhileItsAllyStays()
    {
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Troop ours = Place(Player, Tile(0, 0));
        Place(ThirdMajor, Tile(6, 4));
        PlanetGridSquare ourOther = Tile(1, 0);
        PlanetGridSquare theirOther = Tile(5, 4);
        ourOther.Holder = Player;
        theirOther.Holder = ThirdMajor;

        Assert.IsTrue(Target.Troops.TryRemoveTroop(Tile(0, 0), ours), "setup: our last troop leaves");
        Tick();
        Assert.IsNull(Tile(0, 0).Holder, "our tiles return to the owner at once");
        Assert.IsNull(ourOther.Holder, "all of them");
        Assert.AreSame(ThirdMajor, theirOther.Holder, "the ally still on the planet keeps its own");
    }

    [TestMethod]
    public void ATakenTileReturnsWhenItsHolderIsNoLongerAtWarWithTheOwner()
    {
        Place(Player, Tile(0, 0));
        Assert.AreSame(Player, Tile(0, 0).Holder, "setup: taken");

        SetWar(Player, Enemy, false);
        Tick();
        Assert.IsNull(Tile(0, 0).Holder, "peace returns it, though the troop is still there");
    }

    [TestMethod]
    public void ABombNeverLandsOnATileTheBombersSideHolds()
    {
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Place(Player, Tile(0, 0));
        Place(ThirdMajor, Tile(6, 4));
        PlanetGridSquare open = Tile(3, 2);
        for (int i = 0; i < Target.TilesList.Count; ++i)
            Target.TilesList[i].Holder = i % 2 == 0 ? Player : ThirdMajor;
        open.Holder = null;
        Place(Enemy, Tile(5, 0));
        Tile(5, 0).Holder = Player;

        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "Owlwok Antidote", 1, 1f);
        for (int i = 0; i < 50; ++i)
            Assert.AreSame(open, Target.GeodeticManager.SelectTargetTile(bomb),
                           "neither the bomber's tiles nor its ally's, even one with an enemy troop on it");

        bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "Owlwok Antidote", 1, 0.05f);
        for (int i = 0; i < 50; ++i)
            Assert.AreSame(open, Target.GeodeticManager.SelectTargetTile(bomb), "a miss too");

        open.Holder = Player;
        Assert.IsNull(Target.GeodeticManager.SelectTargetTile(bomb), "with every tile held there is nowhere to land");
    }

    [TestMethod]
    public void ABombHitsOnlyTroopsAtWarWithTheBomber()
    {
        Ally(Player, ThirdMajor);
        PlanetGridSquare shared = Tile(3, 2);
        Troop own = Place(Player, shared);
        Troop ally = Place(ThirdMajor, shared);
        PlanetGridSquare enemyTile = Tile(5, 2);
        Troop enemy = Place(Enemy, enemyTile);

        var drop = new OrbitalDrop { TargetTile = shared, Surface = Target };
        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1000, Player);
        AssertEqual(0.001f, own.MaxHP, own.HP, "its own troops are spared");
        AssertEqual(0.001f, ally.MaxHP, ally.HP, "its ally's too");

        Player.GetRelations(ThirdMajor).Treaty_Alliance = false;
        ThirdMajor.GetRelations(Player).Treaty_Alliance = false;
        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1000, Player);
        AssertEqual(0.001f, ally.MaxHP, ally.HP, "and those of an empire at peace with it");

        drop = new OrbitalDrop { TargetTile = enemyTile, Surface = Target };
        for (int i = 0; i < 60 && Target.Troops.Contains(enemy); ++i)
            drop.DamageTroops(1000, Player);
        Assert.IsFalse(Target.Troops.Contains(enemy), "an enemy's troops are hit");
    }

    [TestMethod]
    public void TheHoldersAndTheTurnAreSaved()
    {
        Troop troop = Place(Player, Tile(0, 0));
        Tick();
        PlanetGridSquare far = Tile(6, 4);
        far.Holder = Player;
        float toNextTurn = Target.Troops.SecondsToNextTurn;
        Assert.IsTrue(troop.MovedThisTurn, "setup: it moved this turn");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.TileHolding", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Target.Id);
        Empire loadedPlayer = loaded.UState.Player;
        Assert.AreSame(loadedPlayer, Tile(planet, 0, 0).Holder, "a taken tile");
        Assert.AreSame(loadedPlayer, Tile(planet, 6, 4).Holder, "another");
        Assert.IsNull(Tile(planet, 3, 2).Holder, "an owner's tile");
        AssertEqual(0.001f, toNextTurn, planet.Troops.SecondsToNextTurn, "the time to the next turn");
        Troop loadedTroop = planet.Troops.GetTroopsOf(loadedPlayer).First();
        Assert.IsTrue(loadedTroop.MovedThisTurn, "a troop that moved this turn still waits");
    }

    [TestMethod]
    public void EveryTileReturnsWhenThePlanetChangesHands()
    {
        Place(Player, Tile(0, 0));
        Tile(1, 1).Holder = Player;

        Target.SetOwner(ThirdMajor);
        Assert.IsTrue(Target.TilesList.All(t => t.Holder == null), "the new owner holds every tile");
    }

    [TestMethod]
    public void AnAbsorbedEmpiresTilesPassToTheEmpireThatAbsorbedIt()
    {
        SetWar(ThirdMajor, Enemy, true);
        Place(ThirdMajor, Tile(0, 0));
        Tile(1, 1).Holder = ThirdMajor;
        Target.SetInGroundCombat(ThirdMajor);

        Player.AbsorbEmpire(ThirdMajor);
        Assert.AreSame(Player, Tile(0, 0).Holder, "the tile its troop stands on");
        Assert.AreSame(Player, Tile(1, 1).Holder, "and the one it left");
        Tick();
        Assert.IsTrue(Tile(0, 0).Holder == Player && Tile(1, 1).Holder == Player,
                      "the absorbing empire is at war with the owner, so it keeps them");
    }

    [TestMethod]
    public void OnAPlanetWithNoOwnerNoOneHoldsTiles()
    {
        Target.SetOwner(null);
        PlanetGridSquare tile = Tile(3, 2);
        Place(Player, tile);
        Assert.IsNull(tile.Holder, "nothing to take");
        Tick();
        Assert.IsNull(Target.Owner, "and no one takes the planet by invasion");
    }

    [TestMethod]
    public void ATroopWhoseLoyaltyChangedTakesTheTileItStandsOnAtItsTurn()
    {
        SetWar(ThirdMajor, Enemy, true);
        PlanetGridSquare tile = Tile(3, 2);
        Troop turncoats = Place(Enemy, tile);
        turncoats.ChangeLoyalty(ThirdMajor);
        Assert.IsNull(tile.Holder, "setup: the tile is still the owner's");

        Tick();
        Assert.AreSame(ThirdMajor, tile.Holder, "it takes the tile it stood on before it moves on");
    }

    [TestMethod]
    public void ATroopKilledByTheLandingInjuryTakesNoTile()
    {
        Building injurer = Target.Buildings[0];
        injurer.InvadeInjurePoints = 1000;
        Target.UpdatePlanetStatsByRecalculation();
        Troop doomed = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(doomed.TryLandTroop(Target), "setup: it tries to land");
        Assert.IsFalse(Target.Troops.Contains(doomed), "setup: the injury killed it");
        AssertEqual(0, HeldBy(Player), "a dead troop takes no tile");

        injurer.InvadeInjurePoints = 1;
        Target.UpdatePlanetStatsByRecalculation();
        Troop wounded = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(wounded.TryLandTroop(Target), "setup: it lands");
        Assert.IsTrue(!wounded.IsDead && wounded.IsWounded, "setup: it survived the injury");
        Assert.AreSame(Player, Target.Troops.TileOf(wounded).Holder, "a troop that survives the injury takes its tile");
    }

    [TestMethod]
    public void TilesReturnWhenTheirHolderHasNoTroopEvenIfThePlanetsCacheSaysItHas()
    {
        Troop troop = Place(Player, Tile(0, 0));
        Tick();
        HoldAllBut(Player);
        troop.SetOwner(ThirdMajor);
        Assert.IsTrue(Target.Troops.WeHaveTroopsHere(Player), "setup: the cached flag is stale");

        Tick();
        Assert.IsTrue(Target.TilesList.All(t => t.Holder == null), "the tiles return to the owner");
        Assert.AreSame(Enemy, Target.Owner, "and no empire without a troop there takes the planet");
    }

    [TestMethod]
    public void InvadersAtWarOnlyFromOneSideAreNotOneSide()
    {
        SetWar(ThirdMajor, Enemy, true);
        Player.GetRelations(ThirdMajor).AtWar = true;
        ThirdMajor.GetRelations(Player).AtWar = false;
        Place(ThirdMajor, Tile(6, 4));
        Place(Player, Tile(0, 0));
        Tick();
        for (int i = 0; i < Target.TilesList.Count; ++i)
            Target.TilesList[i].Holder = i < 10 ? ThirdMajor : Player;

        Tick();
        Assert.AreSame(Enemy, Target.Owner, "a war declared by either of them keeps them apart");
    }

    [TestMethod]
    public void ABombMayLandOnAHeldTileWhereAnEnemyCombatBuildingStands()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Place(home, Player, home.TilesList.First(t => !t.CombatBuildingOnTile));
        foreach (PlanetGridSquare tile in home.TilesList)
            tile.Holder = Player;
        Assert.IsTrue(home.TilesList.Any(t => t.CombatBuildingOnTile), "setup: a combat building stands on a held tile");

        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "Owlwok Antidote", 1, 1f);
        for (int i = 0; i < 30; ++i)
        {
            PlanetGridSquare hit = home.GeodeticManager.SelectTargetTile(bomb);
            Assert.IsTrue(hit is { CombatBuildingOnTile: true }, "a standing enemy building's tile is not the bomber's");
        }
    }

    [TestMethod]
    public void ATroopLeavesItsTurnFlagsBehindWhenItLaunches()
    {
        Tick();
        Troop landed = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(landed.TryLandTroop(Target) && landed.LandedThisTurn, "setup: it landed this turn");
        Assert.IsNotNull(landed.Launch(forceLaunch: true), "setup: a forced launch takes it off at once");
        Assert.IsFalse(landed.LandedThisTurn || landed.MovedThisTurn, "it carries no landing wait aboard");

        Troop moved = Place(Player, Tile(0, 0));
        NextTurn();
        Assert.IsTrue(moved.MovedThisTurn, "setup: it moved this turn");
        Assert.IsNotNull(Target.LaunchIfStillHere(moved), "setup: it launches");
        Assert.IsFalse(moved.LandedThisTurn || moved.MovedThisTurn, "it carries no move wait aboard");
    }

    [TestMethod]
    public void ABombPrefersATroopAtWarWithTheBomberEvenIfOnlyTheBomberDeclaredIt()
    {
        Player.GetRelations(ThirdMajor).AtWar = true;
        ThirdMajor.GetRelations(Player).AtWar = false;
        PlanetGridSquare tile = Tile(4, 3);
        Place(ThirdMajor, tile);

        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "Owlwok Antidote", 20, 1f);
        for (int i = 0; i < 30; ++i)
            Assert.AreSame(tile, Target.GeodeticManager.SelectTargetTile(bomb),
                           "the troop the bomb would hit is the one it aims for");
    }

    [TestMethod]
    public void TheCombatScreenTintsTilesInTheirHoldersColorsWhileAnEmpireAtWarWithTheOwnerIsOnTheGround()
    {
        PlanetGridSquare owners = Tile(3, 2);
        Place(Enemy, owners);
        Place(ThirdMajor, Tile(6, 4));
        Assert.IsFalse(Target.Troops.GroundBattle, "the owner's troops and a visitor at peace with it are no battle");

        Troop invader = Place(Player, Tile(0, 0));
        Assert.IsTrue(Target.Troops.GroundBattle, "an empire at war with the owner on the ground starts one");
        Assert.AreEqual(Enemy.EmpireColor.Alpha(CombatScreen.TileTintAlpha), CombatScreen.TileTint(Target, owners, 0f, out _),
                        "the owner's tiles in the owner's color");
        Assert.AreEqual(Player.EmpireColor.Alpha(CombatScreen.TileTintAlpha), CombatScreen.TileTint(Target, Tile(0, 0), 0f, out _),
                        "a taken tile in the taker's");

        Assert.IsTrue(Target.Troops.TryRemoveTroop(Tile(0, 0), invader), "setup: the invader leaves");
        Assert.IsFalse(Target.Troops.GroundBattle, "the battle ends with no enemy of the owner left");

        ThirdMajor.GetRelations(Enemy).AtWar = true;
        Assert.IsTrue(Target.Troops.GroundBattle, "a war only one side declared is a battle too");

        Target.SetOwner(null);
        Assert.IsFalse(Target.Troops.GroundBattle, "on a planet with no owner no one holds tiles");
    }

    [TestMethod]
    public void AFightKeepsTheOwnersColorAsAFrameWhileTheInvadersColorPulsesInside()
    {
        PlanetGridSquare ownersFight = Tile(3, 2);
        Place(Enemy, ownersFight);
        Place(Player, ownersFight);
        Assert.IsTrue(TileFight.HasFight(ownersFight, Target), "setup: they fight on the owner's tile");

        PlanetGridSquare takenFight = Tile(5, 2);
        Place(Player, takenFight);
        Place(Enemy, takenFight);
        Assert.IsTrue(TileFight.HasFight(takenFight, Target) && takenFight.Holder == Player,
                      "setup: the owner fights to win back a tile the invader took");

        PlanetGridSquare taken = Tile(0, 0);
        Place(Player, taken);
        float period = CombatScreen.FightTintPeriod;

        foreach (PlanetGridSquare fight in new[] { ownersFight, takenFight })
        {
            AssertTint(Player, CombatScreen.FightTintLowAlpha, CombatScreen.TileTint(Target, fight, 0f, out Color frame),
                       "inside, the invader's color at the start of a beat");
            AssertTint(Enemy, CombatScreen.FightFrameAlpha, frame, "framed in the owner's color");
            AssertTint(Player, CombatScreen.FightTintHighAlpha, CombatScreen.TileTint(Target, fight, period / 2f, out frame),
                       "brightest half a beat later");
            AssertTint(Enemy, CombatScreen.FightFrameAlpha, frame, "the frame does not pulse");
            AssertTint(Player, CombatScreen.FightTintHighAlpha, CombatScreen.TileTint(Target, fight, 2.5f * period, out _),
                       "and again every beat");
        }

        AssertTint(Player, CombatScreen.TileTintAlpha, CombatScreen.TileTint(Target, taken, period / 2f, out Color calm),
                   "a taken tile with no fight stays even in the taker's color");
        AssertEqual(0, calm.A, "and has no frame");
        AssertTint(Enemy, CombatScreen.TileTintAlpha, CombatScreen.TileTint(Target, Tile(6, 4), period / 2f, out calm),
                   "an owner's tile with no fight stays even");
        AssertEqual(0, calm.A, "and has no frame either");
    }

    [TestMethod]
    public void TheInsideOfAFightTakesTheColorOfTheInvaderAttackingTheTileNotOfItsHolder()
    {
        SetWar(ThirdMajor, Enemy, true);
        PlanetGridSquare passedOver = Tile(1, 4);
        passedOver.Holder = Player;
        Place(ThirdMajor, passedOver);
        Place(Enemy, passedOver);
        Assert.IsTrue(TileFight.HasFight(passedOver, Target) && passedOver.Holder == Player,
                      "setup: the owner fights a third empire on a tile the player took, the third at peace with the player");
        AssertTint(ThirdMajor, CombatScreen.FightTintLowAlpha, CombatScreen.TileTint(Target, passedOver, 0f, out Color frame),
                   "inside, the invader on the tile");
        AssertTint(Enemy, CombatScreen.FightFrameAlpha, frame, "framed in the owner's color");

        SetWar(ThirdMajor, Player, true);
        PlanetGridSquare contested = Tile(5, 4);
        Place(ThirdMajor, contested);
        Place(Player, contested);
        Assert.IsTrue(TileFight.HasFight(contested, Target) && contested.Holder == ThirdMajor,
                      "setup: the player attacks a tile the third empire took");
        AssertTint(Player, CombatScreen.FightTintLowAlpha, CombatScreen.TileTint(Target, contested, 0f, out frame),
                   "inside, the invader attacking it rather than the one holding it");
        AssertTint(Enemy, CombatScreen.FightFrameAlpha, frame, "still framed in the owner's color");
    }

    static void AssertTint(Empire empire, float alpha, Color tint, string what)
    {
        AssertEqual(1.5f, alpha * 255f, tint.A, $"{what}: its strength");
        AssertEqual(1.5f, empire.EmpireColor.R * alpha, tint.R, $"{what}: red");
        AssertEqual(1.5f, empire.EmpireColor.G * alpha, tint.G, $"{what}: green");
        AssertEqual(1.5f, empire.EmpireColor.B * alpha, tint.B, $"{what}: blue");
    }

    [TestMethod]
    public void TheTileColorsFillTheCellsOfTheGridPictureAndLeaveItsLinesUntinted()
    {
        string file = ResourceManager.GetModOrVanillaFile(CombatScreen.GridPicture).FullName;
        Color[] pixels = ImageUtils.LoadPngPixels(file, out int width, out int height);
        GridCells cells = GridCells.Find(pixels, width, height, CombatScreen.GridLineAlpha);
        Assert.IsNotNull(cells, "the picture's 7 x 5 cells are found");

        int[] rowLines = { 0, 58, 126, 208, 309, 437 };
        for (int row = 0; row < GridCells.Rows; ++row)
        {
            AssertEqual(4f, rowLines[row], cells.Top(row), $"row {row} starts just under the line the screen puts above it");
            AssertEqual(4f, rowLines[row + 1], cells.Bottom(row), $"row {row} ends just over the line below it");
        }

        int lastRow = -1;
        for (int y = 0; y < height; ++y)
        {
            int row = cells.RowAt(y);
            if (row < 0)
            {
                Assert.IsTrue(lastRow < 0 || y >= cells.Bottom(lastRow), $"{y} lies on a line between rows");
                continue;
            }
            Assert.IsTrue(row == lastRow || row == lastRow + 1, $"rows run from the far edge to the near one, {row} at {y}");
            Assert.IsTrue(y >= cells.Top(row) && y < cells.Bottom(row), $"{y} lies inside row {row}");
            lastRow = row;

            int previousEnd = 0;
            for (int col = 0; col < GridCells.Columns; ++col)
            {
                cells.Span(y, col, out int start, out int end);
                Assert.IsTrue(start > previousEnd && end - start > 100, $"cell {col},{row} at {y} is the next tile to the right");
                Assert.IsTrue(pixels[start - 1 + y * width].A >= 32 && pixels[end + y * width].A >= 32,
                              $"cell {col},{row} at {y} reaches the lines on both sides");
                for (int x = start; x < end; ++x)
                    if (pixels[x + y * width].A >= 32)
                        Assert.Fail($"cell {col},{row} at {y} would tint a line at {x}");
                previousEnd = end;
            }
        }
        AssertEqual(GridCells.Rows - 1, lastRow, "every row is found");

        Assert.IsNull(GridCells.Find(new Color[100 * 10], 100, 10, CombatScreen.GridLineAlpha), "a picture with no grid has no cells");
    }
}
