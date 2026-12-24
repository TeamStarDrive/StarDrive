using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// The planet falls when no squad that can fight the invaders is left on the owner's side and no combat building
/// stands, and holds when no invader is left. Invaders at war with each other fight on; invaders at peace with each
/// other are one side, and the one with the most squads gets the planet, the first to land on a tie. Each side has
/// room for 35 squads, the owner's side 35 less its combat buildings; when a combat building leaves the owner's side
/// over its room, its last squads launch into space at the next ground turn with no fight, the owner's own before an
/// ally's (3317). A squad landing on another empire's planet takes
/// the damage of its landing defenses, and waits for the next ground turn to launch. Events and crash sites wait until
/// the fight is over. Until bombing on the field: a bomb on a combat building's tile hits no squad, any other tile
/// hits one squad at war with the bomber, picked at random. A ship that crashes on a building leaves a crash site there
/// to recover, and one that crashes on a combat building leaves its wreck in that building's place among the combat
/// buildings, also during a fight, where a combat building finished later does not take it (3302).
/// </summary>
[TestClass]
public class PlanetFieldTests : StarDriveTest
{
    readonly Planet Target;

    public PlanetFieldTests()
    {
        LoadStarterShips("Rocket Scout");
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        DisarmBuildings(Target);
    }

    static Troop Place(Planet p, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        p.AddTroop(troop);
        Assert.IsTrue(p.Troops.Contains(troop), $"setup: a squad of {owner.Name} is on the planet");
        return troop;
    }

    Troop Place(Empire owner) => Place(Target, owner);

    void Tick() => Target.Troops.Update(new FixedSimTime(0.01f));
    void NextTurn() => Target.Troops.Update(new FixedSimTime(Target.Troops.SecondsToNextTurn + 0.01f));

    [TestMethod]
    public void ThePlanetFallsOnlyWhenNoDefendingSquadIsLeft()
    {
        Place(Player);
        Troop lastDefender = Place(Enemy);
        Tick();
        Assert.AreSame(Enemy, Target.Owner, "a defending squad is still on the planet");

        lastDefender.KillTroop(Target);
        Tick();
        Assert.AreSame(Player, Target.Owner, "with the last defender gone the planet changes hands");
    }

    [TestMethod]
    public void AStandingCombatBuildingHoldsThePlanet()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Building b = OnlyArmedBuilding(home);
        Troop invaders = Place(home, Player);
        foreach (TroopUnit unit in invaders.Units)
            unit.HP = 1000f;
        home.Troops.Update(new FixedSimTime(0.01f));
        Assert.AreSame(Enemy, home.Owner, "a combat building still stands");

        b.Attackable = false;
        home.Troops.Update(new FixedSimTime(0.01f));
        Assert.AreSame(Player, home.Owner, "with no squad or combat building left to hold it the planet changes hands");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerAtPeaceWithTheInvadersDoesNotBlockTheWinAndLeaves()
    {
        Ally(ThirdMajor, Enemy);
        Place(Player);
        Troop guest = Place(ThirdMajor);
        Tick();
        Assert.AreSame(Player, Target.Owner, "a squad that cannot fight the invaders does not hold the planet");
        Assert.IsFalse(Target.Troops.Contains(guest), "it launches, as squads not at war with the new owner do");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerAtWarWithTheInvadersHoldsThePlanet()
    {
        Ally(ThirdMajor, Enemy);
        SetWar(ThirdMajor, Player, true);
        Place(Player);
        Place(ThirdMajor);
        Tick();
        Assert.AreSame(Enemy, Target.Owner, "the ally's squad fights for the owner");
    }

    [TestMethod]
    public void AmongAlliedInvadersTheOneWithTheMostSquadsGetsThePlanet()
    {
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Troop theirs = Place(ThirdMajor);
        Place(Player);
        Place(Player);
        Tick();
        Assert.AreSame(Player, Target.Owner, "2 squads against 1, though the ally landed first");
        Assert.IsFalse(Target.Troops.Contains(theirs), "the ally's squads launch");
    }

    [TestMethod]
    public void InvadersAtWarWithEachOtherFightOnAndInvadersAtPeaceCountAsOneSide()
    {
        SetWar(ThirdMajor, Enemy, true);
        SetWar(Player, ThirdMajor, true);
        Troop ours = Place(Player);
        Place(ThirdMajor);
        Place(ThirdMajor);
        Tick();
        Assert.AreSame(Enemy, Target.Owner, "invaders at war with each other are not one side");

        SetWar(Player, ThirdMajor, false);
        Tick();
        Assert.AreSame(ThirdMajor, Target.Owner, "at peace they are: 2 squads against 1");
        Assert.IsFalse(Target.Troops.Contains(ours), "the other's squads launch");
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

        Place(ThirdMajor);
        Place(Player);
        Place(fourth);
        Tick();
        Assert.AreSame(ThirdMajor, Target.Owner, "a squad each: the one that landed first");
    }

    [TestMethod]
    public void InvadersAtWarOnlyFromOneSideAreNotOneSide()
    {
        SetWar(ThirdMajor, Enemy, true);
        Player.GetRelations(ThirdMajor).AtWar = true;
        ThirdMajor.GetRelations(Player).AtWar = false;
        Place(ThirdMajor);
        Place(Player);
        Tick();
        Assert.AreSame(Enemy, Target.Owner, "a war declared by either of them keeps them apart");
    }

    [TestMethod]
    public void OnAPlanetWithNoOwnerNoOneTakesItByInvasion()
    {
        Target.SetOwner(null);
        Place(Player);
        Tick();
        Assert.IsNull(Target.Owner, "no one takes the planet by invasion");
    }

    [TestMethod]
    public void NoEmpireWithoutASquadThereTakesThePlanetEvenIfThePlanetsCacheSaysItHasOne()
    {
        Troop troop = Place(Player);
        troop.SetOwner(ThirdMajor);
        Assert.IsTrue(Target.Troops.WeHaveTroopsHere(Player), "setup: the cached flag is stale");

        Tick();
        Assert.AreSame(Enemy, Target.Owner, "no empire without a squad there takes the planet");
    }

    [TestMethod]
    public void ATroopThatLandedOnAnEnemyPlanetLaunchesOnlyFromTheNextTurn()
    {
        Place(Enemy);
        Tick();
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(Target), "setup: it lands");
        Assert.IsFalse(troop.CanLaunch || troop.CanLaunchWounded, "a squad that landed waits for the next turn");
        Assert.IsNull(Target.LaunchIfStillHere(troop), "so a launch does nothing");

        Target.Troops.FieldTroops.First(t => t.Loyalty == Enemy).KillTroop(Target);
        NextTurn();
        Assert.IsTrue(troop.CanLaunch, "from the next turn it can launch");
    }

    [TestMethod]
    public void ALandedTroopWaitsForTheNextTurnToLaunch()
    {
        Planet own = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        own.Troops.Update(new FixedSimTime(0.01f));
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(own), "setup: it lands on its own planet");
        Assert.IsFalse(troop.CanLaunch, "it waits for the next turn");

        own.Troops.Update(new FixedSimTime(1f));
        Assert.IsFalse(troop.CanLaunch, "still the same turn");

        own.Troops.Update(new FixedSimTime(own.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsTrue(troop.CanLaunch, "a peaceful planet's turn still comes, so a rebased squad can launch");
    }

    [TestMethod]
    public void ATroopLeavesItsLandingWaitBehindWhenItLaunches()
    {
        Tick();
        Troop landed = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(landed.TryLandTroop(Target) && landed.LandedThisTurn, "setup: it landed this turn");
        Assert.IsNotNull(landed.Launch(forceLaunch: true), "setup: a forced launch takes it off at once");
        Assert.IsFalse(landed.LandedThisTurn, "it carries no landing wait aboard");
    }

    [TestMethod]
    public void TheTurnAndALandedSquadsWaitAreSaved()
    {
        Place(Enemy);
        Tick();
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(Target) && troop.LandedThisTurn, "setup: it landed this turn");
        float toNextTurn = Target.Troops.SecondsToNextTurn;
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.PlanetField", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Target.Id);
        AssertEqual(0.001f, toNextTurn, planet.Troops.SecondsToNextTurn, "the time to the next turn");
        Troop loadedTroop = planet.Troops.GetTroopsOf(loaded.UState.Player).First();
        Assert.IsTrue(loadedTroop.LandedThisTurn, "a squad that landed this turn still waits");
    }

    [TestMethod]
    public void ASquadLandingOnAnotherEmpiresPlanetTakesItsLandingDefensesDamage()
    {
        Place(Enemy);
        Building injurer = Target.Buildings[0];
        injurer.InvadeInjurePoints = 1000;
        Target.UpdatePlanetStatsByRecalculation();
        Troop doomed = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(doomed.TryLandTroop(Target), "setup: it tries to land");
        Assert.IsFalse(Target.Troops.Contains(doomed), "the injury killed it, so it never lands");

        injurer.InvadeInjurePoints = 1;
        Target.UpdatePlanetStatsByRecalculation();
        Troop wounded = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(wounded.TryLandTroop(Target), "setup: it lands");
        Assert.IsTrue(!wounded.IsDead && wounded.IsWounded, "it survived the injury, wounded");
        Assert.IsTrue(Target.Troops.Contains(wounded), "and is on the planet");

        Troop owners = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(owners.TryLandTroop(Target), "setup: the owner's squad lands");
        Assert.IsFalse(owners.IsWounded, "the owner's own squads are not injured");
    }

    [TestMethod]
    public void EachSideHasRoomFor35SquadsTheOwnersLessItsCombatBuildings()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        int buildings = GroundFight.CombatBuildings(home);
        Assert.IsTrue(buildings > 0, "setup: the planet has combat buildings");
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        AssertEqual(35 - buildings, home.RoomForSquads(Player), "the owner's side: 35 less its combat buildings");
        AssertEqual(35, home.RoomForSquads(Enemy), "the invaders' side: 35");

        Place(home, Player);
        Place(home, ThirdMajor);
        Place(home, Enemy);
        AssertEqual(35 - buildings - 2, home.RoomForSquads(Player), "an ally's squads count in its side's");
        AssertEqual(35 - buildings - 2, home.RoomForSquads(ThirdMajor), "for the ally too");
        AssertEqual(34, home.RoomForSquads(Enemy), "the other side's squads do not");

        while (home.RoomForSquads(Player) > 0)
            Place(home, Player);
        Troop late = ResourceManager.CreateTroop("Space Marine", ThirdMajor);
        Assert.IsFalse(late.TryLandTroop(home), "a full side takes no more squads");
        Assert.IsFalse(home.Troops.Contains(late), "it stays aboard");
        Troop invader = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(invader.TryLandTroop(home), "the other side still has room");
        AssertEqual(0, home.RoomForSquadsWithRebaseOnTheWay(Player), "never below none");

        Planet bare = AddDummyPlanetToEmpire(new Vector2(900_000), Player);
        AssertEqual(0, bare.TilesList.Count, "setup: a planet with no tiles");
        AssertEqual(0, bare.RoomForSquads(Player), "has no room, as before the field");
    }

    [TestMethod]
    public void TwoAlliesOfTheOwnerNotAlliedWithEachOtherShareTheOwnersRoom()
    {
        IEmpireData data = ResourceManager.MajorRaces.First(e => UState.GetEmpireByName(e.Name) == null);
        Empire fourth = UState.CreateEmpire(data, isPlayer: false);
        foreach (Empire e in new[] { Player, Enemy, ThirdMajor })
            Empire.SetRelationsAsKnown(fourth, e);
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        int buildings = GroundFight.CombatBuildings(home);
        Ally(Player, ThirdMajor);
        Ally(Player, fourth);
        Assert.IsFalse(ThirdMajor.IsAlliedWith(fourth), "setup: the owner's two allies are not allied with each other");

        Place(home, ThirdMajor);
        Place(home, fourth);
        AssertEqual(35 - buildings - 2, home.RoomForSquads(ThirdMajor), "one ally counts the other's squads in the owner's side");
        AssertEqual(35 - buildings - 2, home.RoomForSquads(fourth), "and the other the first's");
    }

    [TestMethod]
    public void ACombatBuildingThatLeavesTheOwnersSideOverItsRoomLaunchesItsLastSquadsAtTheNextGroundTurn()
    {
        Ally(Enemy, ThirdMajor);
        SetWar(ThirdMajor, Player, false);
        var owners = new Array<Troop>();
        while (Target.RoomForSquads(Enemy) > 1)
            owners.Add(Place(Enemy));
        Troop ally = Place(ThirdMajor);
        AssertEqual(0, Target.RoomForSquads(Enemy), "setup: the owner's side is full, the ally's squad the last to land");
        NextTurn();
        Assert.IsTrue(Target.Troops.Contains(owners[owners.Count - 1]) && Target.Troops.Contains(ally), "a full side launches no squad");

        AddUnarmedCombatBuildings(Target, 1);
        NextTurn();
        Troop last = owners[owners.Count - 1];
        Assert.IsFalse(Target.Troops.Contains(last), "a combat building finished on a full side launches the owner's last squad");
        Assert.IsNotNull(last.HostShip, "into space");
        Assert.IsTrue(Target.Troops.Contains(ally), "the owner's own squads go before an ally's, though the ally's landed last");
        AssertEqual(35 - GroundFight.CombatBuildings(Target), Target.Troops.Count,
                    "the side is back within its room");

        AddUnarmedCombatBuildings(Target, 1);
        Place(Player);
        Assert.IsTrue(GroundFight.HasFight(Target), "setup: a fight");
        NextTurn();
        foreach (Troop troop in owners)
            Assert.IsTrue(troop == last || troop.HostShip == null, "while the planet has a fight none of the owner's squads launches");
        Assert.IsNull(ally.HostShip, "nor the ally's, though it is at peace with the invaders and stays out of the fight");
    }

    PlanetGridSquare CrashSite(Planet p, int survivors, int skip = 0)
    {
        PlanetGridSquare tile = p.TilesList.Where(t => t.CanCrashHere && !t.BuildingOnTile).Skip(skip).First();
        tile.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: survivors, p, shipSize: 100);
        Assert.IsTrue(tile.IsCrashSiteActive, "setup: a crash site");
        Assert.IsNotNull(ResourceManager.GetShipTemplate("Rocket Scout", false), "setup: the crashed ship's design");
        typeof(Ship_Game.Universe.SolarBodies.DynamicCrashSite).GetProperty("RecoverShip")!.SetValue(tile.CrashSite, true);
        return tile;
    }

    [TestMethod]
    public void AShipCrashingOnACombatBuildingLeavesItsWreckInThatBuildingsPlaceAmongTheCombatBuildings()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        AddUnarmedCombatBuildings(home, 3);
        PlanetGridSquare hit = PlaceArmedBuilding(home, EmptyTile(home));
        AddUnarmedCombatBuildings(home, 1);
        var buildings = new Array<Building>();
        var spots = new Array<Vector2>();
        GroundField.Layout(home, buildings, spots);
        int place = buildings.IndexOfRef(hit.Building);
        Assert.IsTrue(buildings.Take(place).Count(b => b.GroundSlots == 0) >= 4, "setup: the unarmed combat buildings stand behind the armed one");
        Vector2 spot = spots[place];
        int count = buildings.Count;

        hit.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, home, shipSize: 100);
        Assert.IsTrue(hit.IsCrashSiteActive, "setup: the ship crashed on the building");
        Assert.IsFalse(GroundFight.StandsInFight(hit.Building), "setup: the building is gone, the wreck on its tile");

        GroundField.Layout(home, buildings, spots);
        AssertEqual(count, buildings.Count, "the wreck stays among the combat buildings");
        Assert.AreSame(hit.Building, buildings[place], "in the building's place, among the armed ones");
        Assert.AreEqual(spot, spots[place], "at its spot");
    }

    [TestMethod]
    public void AShipCrashingOnACombatBuildingDuringAFightLeavesItsWreckWhereTheBuildingStood()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        AddUnarmedCombatBuildings(home, 3);
        PlanetGridSquare hit = PlaceArmedBuilding(home, EmptyTile(home));
        Place(home, Player);
        Place(home, Enemy);
        Assert.IsTrue(home.Troops.Field.Fighting, "setup: a fight, with the combat buildings at their spots");
        float x = hit.Building.FieldX;
        float y = hit.Building.FieldY;
        Assert.IsTrue(x > GroundFight.StagingWidth, "setup: the building has its spot");

        hit.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, home, shipSize: 100);
        Assert.IsTrue(hit.IsCrashSiteActive, "setup: the ship crashed on the building");
        Assert.AreEqual(x, hit.Building.FieldX, "the wreck lies where the building stood");
        Assert.AreEqual(y, hit.Building.FieldY, "at the same depth");
    }

    [TestMethod]
    public void AShipCrashingOnABuildingStillLeavesACrashSiteToRecover()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        PlanetGridSquare tile = PlaceBuilding(home, EmptyTile(home));
        tile.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, home, shipSize: 100);
        Assert.IsTrue(tile.IsCrashSiteActive, "the crash destroys the building and leaves its site on the tile");

        tile.CheckAndTriggerEvent(home, Player);
        Assert.IsFalse(tile.IsCrashSiteActive, "a squad of the planet's owner recovers it");
        Assert.IsFalse(tile.BuildingOnTile, "and the wreck is cleared");
    }

    [TestMethod]
    public void ACombatBuildingFinishedDuringAFightDoesNotTakeAWrecksPlace()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        AddUnarmedCombatBuildings(home, 3);
        PlanetGridSquare hit = PlaceArmedBuilding(home, EmptyTile(home));
        Place(home, Player);
        Place(home, Enemy);
        Assert.IsTrue(home.Troops.Field.Fighting, "setup: a fight, with the combat buildings at their spots");
        hit.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, home, shipSize: 100);
        Building wreck = hit.Building;
        Assert.IsTrue(hit.IsCrashSiteActive && wreck.FieldX > 0f, "setup: the wreck lies among the combat buildings");

        Building late = PlaceArmedBuilding(home, EmptyTile(home)).Building;
        home.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Assert.IsTrue(late.FieldX > 0f, "setup: the new building takes a place among the others");
        bool samePlace = System.Math.Abs(late.FieldX - wreck.FieldX) < 1f
                      && System.Math.Abs(late.FieldY - wreck.FieldY) <= 2f * GroundField.BuildingScatter;
        Assert.IsFalse(samePlace, "but not the wreck's");
    }

    [TestMethod]
    public void ACrashsSurvivorsTakeNoLandingDamage()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        DisarmBuildings(home);
        home.Buildings[0].InvadeInjurePoints = 1000;
        home.UpdatePlanetStatsByRecalculation();
        PlanetGridSquare tile = CrashSite(home, survivors: 1);
        tile.CheckAndTriggerEvent(home, Player);
        Assert.IsFalse(tile.IsCrashSiteActive, "setup: the site is recovered");
        Troop survivor = home.Troops.GetTroopsOf(Enemy).FirstOrDefault();
        Assert.IsNotNull(survivor, "the crash's survivor is on the planet, not killed by its landing defenses");
        Assert.IsFalse(survivor.IsWounded, "and unhurt, as it never landed through them");
    }

    [TestMethod]
    public void EventsStopForTheTurnOnceOneStartsAFight()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        DisarmBuildings(home);
        PlanetGridSquare first = CrashSite(home, survivors: 1);
        PlanetGridSquare second = CrashSite(home, survivors: 1, skip: 1);
        Place(home, Player);
        Assert.IsFalse(home.HasGroundFight, "setup: no fight");

        home.Troops.Update(new FixedSimTime(home.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsTrue(home.HasGroundFight, "setup: the first site's survivors start a fight");
        Assert.IsTrue(first.IsCrashSiteActive != second.IsCrashSiteActive, "the other site waits until the fight is over");
    }

    [TestMethod]
    public void ACrashSiteWaitsUntilTheFightIsOver()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        DisarmBuildings(home);
        PlanetGridSquare tile = home.TilesList.Find(t => t.CanCrashHere && !t.BuildingOnTile);
        tile.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, home, shipSize: 100);
        Assert.IsTrue(tile.IsCrashSiteActive, "setup: a crash site");
        Place(home, Player);
        Troop raiders = Place(home, Enemy);
        Assert.IsTrue(home.HasGroundFight, "setup: a fight on the planet");

        home.Troops.Update(new FixedSimTime(home.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsTrue(tile.IsCrashSiteActive, "a ground turn during the fight leaves the site for later");

        raiders.KillTroop(home);
        home.Troops.Update(new FixedSimTime(home.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsFalse(tile.IsCrashSiteActive, "the first ground turn after the fight recovers it, with the squad anywhere on the planet");
    }

    [TestMethod]
    public void ABombHitsOneSquadAtWarWithTheBomberAnywhereOnThePlanet()
    {
        Ally(Player, ThirdMajor);
        Troop own = Place(Player);
        Troop ally = Place(ThirdMajor);
        Troop first = Place(Enemy);
        Troop second = Place(Enemy);

        var drop = new OrbitalDrop { TargetTile = EmptyTile(Target), Surface = Target };
        drop.DamageTroops(5f, 5f, GroundFight.StartSpread, Player);
        AssertEqual(1, new[] { first, second }.Count(t => t.HP < t.MaxHP), "one enemy squad is hit, wherever it stands");

        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1000f, 1000f, GroundFight.StartSpread, Player);
        AssertEqual(0.001f, own.MaxHP, own.HP, "the bomber's own squads are spared");
        AssertEqual(0.001f, ally.MaxHP, ally.HP, "its ally's too");
        Assert.IsFalse(Target.Troops.Contains(first) || Target.Troops.Contains(second), "the enemy's squads are hit until they are gone");

        Player.GetRelations(ThirdMajor).Treaty_Alliance = false;
        ThirdMajor.GetRelations(Player).Treaty_Alliance = false;
        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1000f, 1000f, GroundFight.StartSpread, Player);
        AssertEqual(0.001f, ally.MaxHP, ally.HP, "and those of an empire at peace with it");
    }

    [TestMethod]
    public void ABombOnACombatBuildingsTileHitsNoSquad()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        Troop defenders = Place(home, Enemy);
        var drop = new OrbitalDrop { TargetTile = TileOf(home, ArmedBuilding(home)), Surface = home };
        for (int i = 0; i < 30; ++i)
            drop.DamageTroops(1000f, 1000f, GroundFight.StartSpread, Player);
        AssertEqual(0.001f, defenders.MaxHP, defenders.HP, "the building takes the bomb");
    }

    [TestMethod]
    public void ABomberAimsAtTheSquadsWhenAnyAreAtWarWithItAndAtTheCombatBuildingsOtherwise()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(600_000), ThirdMajor);
        Assert.IsTrue(home.TilesList.Any(t => t.CombatBuildingOnTile), "setup: combat buildings stand");
        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "Owlwok Antidote", 20, 1f);
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(home.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: true }, "with no squad to hit it aims at a combat building");

        Player.GetRelations(ThirdMajor).AtWar = true;
        ThirdMajor.GetRelations(Player).AtWar = false;
        Place(home, ThirdMajor);
        for (int i = 0; i < 30; ++i)
            Assert.IsTrue(home.GeodeticManager.SelectTargetTile(bomb) is { CombatBuildingOnTile: false },
                          "a squad of an empire it declared war on draws its bombs off the buildings, where they would hit no squad");
    }
}
