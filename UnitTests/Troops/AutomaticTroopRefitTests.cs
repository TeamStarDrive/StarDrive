using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// AI empires refit their squads to their automatic design, or the premade design they build instead (3188,
/// PremadeAITroopDesignTests), once a fresh squad of it, at the same level, is at least a
/// quarter stronger (3129 A, 3157), checked from each change of that design until no squad left qualifies (3162): squads on their safe colonies that train squads leave for the colony's queue
/// (3159), and idle ships take theirs to such a colony (3135 B). At most a tenth of an empire's squads, at least one, are
/// refitting at once (3158). A refitting squad still counts in its system's garrison, and refits never fill a colony's
/// room for new troops in its queue (3161). The player's squads refit only when the player marks them.
/// </summary>
[TestClass]
public class AutomaticTroopRefitTests : StarDriveTest
{
    const string Weak = "TEST_AutoRefitWeak";
    const string Better = "TEST_AutoRefitBetter";
    const string Strong = "TEST_AutoRefitStrong";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Draug = "Draug Asteroid Base";
    readonly Planet Home;
    readonly TroopDesign Weaklings;

    public AutomaticTroopRefitTests()
    {
        LoadStarterShips(Carrier, "Human Troop", "Assault Shuttle", Draug);
        CreateUniverseAndPlayerEmpire();
        AddWeapon(Weak, 100f);
        AddWeapon(Better, 140f);
        AddWeapon(Strong, 200f);
        Home = AddHomeWorldToEmpire(new Vector2(-400_000), Enemy);
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Weak);
        Enemy.SetHeavyTeamsForTesting(0);
        Weaklings = TroopDesign.Parse("x", $"Version=4\nName=TEST_AutoWeaklings\nTroop=Space Marine\nWeapons={Weak}\n");
        Assert.IsTrue(Home.CanBuildInfantry && Home.Safe, "setup: a safe AI colony that trains squads");
        Assert.IsFalse(Home.Troops.WeHaveTroopsHere(Enemy), "setup: no squads on it yet");
        Assert.IsNull(Enemy.AutomaticTroopDesign("Space Marine").ArmorOf(0), "setup: the AI has no armor, which would change every rating here");
    }

    [TestCleanup]
    public void RestoreContent()
    {
        foreach (string uid in new[] { Weak, Better, Strong })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, float damage)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = 50f, FireDelay = 1f, GroundCost = 2f,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Any,
        });
    }

    Troop Squad(Empire owner, Planet planet, int level = 0)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Weaklings, owner, out Troop squad), "setup: the squad");
        squad.Level = level;
        planet.AddTroop(squad, planet.TilesList.First(t => t.CanLandOn(owner)));
        Assert.AreSame(planet, squad.HostPlanet, "setup: the squad stands on the planet");
        return squad;
    }

    Troop Aboard(Ship ship)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Weaklings, Enemy, out Troop squad), "setup: the squad");
        squad.LandOnShip(ship);
        return squad;
    }

    static QueueItem[] RefitItems(Planet planet) => planet.ConstructionQueue.Where(q => q.RefitTroop != null).ToArray();

    static bool OnTiles(Planet planet, Troop squad) => planet.TilesList.Any(t => t.TroopsHere.ContainsRef(squad));

    void FinishQueue(Planet planet)
    {
        UState.Debug = true;
        for (int i = 0; i < 10 && planet.ConstructionQueue.Count > 0; ++i)
            planet.Construction.RushProduction(0, 100_000, rushButton: true);
        UState.Debug = false;
    }

    [TestMethod]
    public void AnAISquadRefitsOnceItsAutomaticDesignIsAQuarterStrongerAndComesBackInItAtItsLevel()
    {
        Troop squad = Squad(Enemy, Home, level: 5);
        Enemy.UnlockEmpireGroundWeapon(Better);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(OnTiles(Home, squad) && RefitItems(Home).Length == 0, "a design 18% stronger is not enough (3157)");

        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.StartMarkedRefits();
        Assert.IsFalse(OnTiles(Home, squad), "a quarter stronger or more: the squad leaves its tile (3129 A)");
        QueueItem item = RefitItems(Home).Single();
        Assert.AreSame(squad, item.RefitTroop, "for its colony's queue");

        FinishQueue(Home);
        Troop back = Home.Troops.GetTroopsOf(Enemy).Single();
        TroopDesign automatic = Enemy.AutomaticTroopDesign("Space Marine");
        Assert.IsTrue(back.Wears(automatic) && back.Units.All(u => u.Weapon == Strong), "it comes back in the automatic design");
        AssertEqual(5, back.Level, "at its level");
        Enemy.StartMarkedRefits();
        AssertEqual(0, RefitItems(Home).Length, "and refits no more");
    }

    [TestMethod]
    public void TheCheckStartsWhenTheAutomaticDesignChangesAndRestsOnceNoSquadLeftQualifies()
    {
        Squad(Enemy, Home);
        Enemy.StartMarkedRefits();
        Assert.IsFalse(Enemy.SquadRefitCheckDueForTesting, "with nothing better to refit to, the check rests");

        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(Enemy.SquadRefitCheckDueForTesting && RefitItems(Home).Length == 1, "a new weapon starts it (3162)");
        FinishQueue(Home);
        Enemy.StartMarkedRefits();
        Assert.IsFalse(Enemy.SquadRefitCheckDueForTesting, "once no squad qualifies it rests again");

        Troop late = Squad(Enemy, Home);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(OnTiles(Home, late), "a squad that would qualify waits while it rests");
        Enemy.SetHeavyTeamsForTesting(1);
        Enemy.StartMarkedRefits();
        Assert.IsFalse(OnTiles(Home, late), "until the automatic design changes again");
    }

    [TestMethod]
    public void AColonyThatStartsTrainingSquadsStartsTheCheckAgainForTheSquadsOnIt()
    {
        Planet outpost = AddHomeWorldToEmpire(new Vector2(-800_000), Enemy);
        foreach (Building b in outpost.Buildings.ToArray())
            if (b.AllowInfantry)
                outpost.ScrapBuilding(b);
        Assert.IsTrue(!outpost.CanBuildInfantry && outpost.Safe, "setup: a safe colony that cannot train squads");
        Troop squad = Squad(Enemy, outpost);
        Enemy.UnlockEmpireGroundWeapon(Strong);

        Enemy.StartMarkedRefits();
        Assert.IsTrue(OnTiles(outpost, squad) && RefitItems(outpost).Length == 0, "it cannot refit where it stands");
        Assert.IsFalse(Enemy.SquadRefitCheckDueForTesting, "and does not keep the check going (3162)");

        Building barracks = ResourceManager.CreateBuilding(outpost, "Military Outpost");
        outpost.TilesList.First(t => t.CanPlaceBuildingHere(barracks)).PlaceBuilding(barracks, outpost);
        Assert.IsTrue(outpost.CanBuildInfantry, "setup: now the colony trains squads");
        Enemy.StartMarkedRefits();
        Assert.IsFalse(OnTiles(outpost, squad), "the check starts again, and the squad refits there (3295)");
    }

    [TestMethod]
    public void ARefitThatRaisesASquadToItsEmpiresMinimumLevelCountsThatToo()
    {
        Squad(Enemy, Home);
        Enemy.UnlockEmpireGroundWeapon(Better);
        Enemy.data.MinimumTroopLevel = 2;
        Enemy.StartMarkedRefits();
        AssertEqual(1, RefitItems(Home).Length, "18% better gear and two levels more is a quarter stronger");
    }

    [TestMethod]
    public void AShipWaitsUntilThereIsRoomForAllItsSquadsUnlessTheyAreMoreThanTheRoomEverHolds()
    {
        Ship carrier = SpawnShip(Carrier, Enemy, Home.Position + new Vector2(40_000));
        carrier.KillAllTroops();
        Troop[] aboard = { Aboard(carrier), Aboard(carrier), Aboard(carrier) };
        Squad(Enemy, Home);
        for (int i = 0; i < 16; ++i)
            foreach (TroopUnit unit in Squad(Enemy, Home).Units)
                unit.Weapon = Strong;
        UState.Objects.UpdateLists();
        Enemy.UnlockEmpireGroundWeapon(Strong);

        carrier.AI.OrderMoveTo(Home.Position + new Vector2(80_000), Vector2.Up);
        Enemy.StartMarkedRefits();
        AssertEqual(1, RefitItems(Home).Length, "setup: the colony's squad refits while the ship is busy");
        carrier.AI.ClearOrders();
        Assert.IsTrue(Empire.ShipTakesSquadsNow(carrier), "setup: the ship is idle again");

        Enemy.StartMarkedRefits();
        Assert.IsTrue(!Enemy.AI.HasGoal(GoalType.RefitShipSquads, carrier) && aboard.All(s => s.RefitTo == null),
                      "with room for 1 of its 3 squads it waits, rather than make a trip for each");
        FinishQueue(Home);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(Enemy.AI.HasGoal(GoalType.RefitShipSquads, carrier), "with the whole room free it goes");
        AssertEqual(2, aboard.Count(s => s.RefitTo != null), "with as many as the room holds, 2 of 20 squads");
    }

    [TestMethod]
    public void AnAIColonyInDangerKeepsItsSquadsAndThePlayersSquadsWaitForTheirMark()
    {
        Planet playerHome = AddHomeWorldToEmpire(new Vector2(400_000), Player);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireGroundWeapon(Weak);
        Player.UnlockEmpireGroundWeapon(Strong);
        Troop mine = Squad(Player, playerHome);
        Troop theirs = Squad(Enemy, Home);
        Enemy.UnlockEmpireGroundWeapon(Strong);

        Home.Quarantine = true;
        Enemy.StartMarkedRefits();
        Assert.IsTrue(OnTiles(Home, theirs) && theirs.RefitTo == null, "a colony that is not safe gives up no squad (3159)");
        Ship away = SpawnShip("Human Troop", Enemy, Home.Position + new Vector2(-40_000));
        UState.Objects.UpdateLists();
        theirs.RefitHome = away;
        theirs.RefitTo = "x";
        Enemy.StartMarkedRefits();
        Assert.IsTrue(OnTiles(Home, theirs), "not even one landed there for a refit, from a station");
        theirs.RefitHome = null;
        theirs.RefitTo = null;
        Home.Quarantine = false;
        Enemy.StartMarkedRefits();
        Assert.IsFalse(OnTiles(Home, theirs), "a safe one does");

        Player.StartMarkedRefits();
        Assert.IsTrue(OnTiles(playerHome, mine) && RefitItems(playerHome).Length == 0, "the player's squads refit only when marked");
    }

    [TestMethod]
    public void AtMostATenthOfAnAIEmpiresSquadsRefitAtOnceAndTheyStillCountInTheGarrison()
    {
        Assert.IsTrue(Home.TilesList.Count(t => t.CanLandOn(Enemy)) >= 20, "setup: room for 20 squads");
        for (int i = 0; i < 20; ++i)
            Squad(Enemy, Home);
        var commander = new SystemCommander(Enemy.AI.DefensiveCoordinator, Home.ParentSystem, Enemy);
        commander.UpdatePlanetTracker();
        commander.CalculateTroopNeeds();
        int garrison = commander.TroopCount;
        Assert.IsTrue(Home.TurnsUntilQueueComplete(10f, 1f) < 9999, "setup: the colony has room for new troops in its queue");

        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.StartMarkedRefits();
        AssertEqual(2, RefitItems(Home).Length, "a tenth of 20 squads (3158)");
        Troop[] first = RefitItems(Home).Select(q => q.RefitTroop).ToArray();
        Enemy.StartMarkedRefits();
        AssertEqual(2, RefitItems(Home).Length, "and no more while they are refitting");

        commander.CalculateTroopNeeds();
        AssertEqual(garrison, commander.TroopCount, "the refitting squads still count in the system's garrison (3161)");
        Assert.IsTrue(Home.TurnsUntilQueueComplete(10f, 1f) < 9999, "and leave the queue's room for new troops (3161)");

        FinishQueue(Home);
        AssertEqual(2, Home.Troops.GetTroopsOf(Enemy).Count(t => t.Wears(Enemy.AutomaticTroopDesign("Space Marine"))), "setup: two are back refit");
        Enemy.StartMarkedRefits();
        QueueItem[] next = RefitItems(Home);
        Assert.IsTrue(next.Length == 2 && next.All(q => !first.Contains(q.RefitTroop)), "once they are back, the next ones go");
    }

    [TestMethod]
    public void AnAIStationTetheredToAColonyInDangerKeepsItsSquadsAndATripToOneHandsNoneThere()
    {
        Ship station = SpawnShip(Draug, Enemy, Home.Position + new Vector2(2000, 0));
        station.TetherToPlanet(Home);
        station.KillAllTroops();
        Troop onStation = Aboard(station);
        UState.Objects.UpdateLists();
        Enemy.UnlockEmpireGroundWeapon(Strong);

        Home.Quarantine = true;
        Enemy.StartMarkedRefits();
        Assert.IsTrue(!Enemy.AI.HasGoal(GoalType.RefitShipSquads, station) && onStation.HostShip == station && onStation.RefitTo == null,
                      "a station keeps its squads while its colony is not safe (3159)");

        Home.Quarantine = false;
        Enemy.StartMarkedRefits();
        RefitShipSquads trip = Enemy.AI.FindGoals<RefitShipSquads>().Single();
        Assert.AreSame(station, trip.OldShip, "safe again, it refits them there");
        Home.Quarantine = true;
        trip.Evaluate();
        Assert.IsTrue(onStation.HostShip == station && RefitItems(Home).Length == 0, "but hands none over while the colony is not safe");
    }

    [TestMethod]
    public void AnIdleAIShipTakesItsSquadsToRefitAndALoneTroopShipLandsItsSquadThere()
    {
        Ship carrier = SpawnShip(Carrier, Enemy, Home.Position + new Vector2(40_000));
        carrier.KillAllTroops();
        Troop aboard = Aboard(carrier);
        Ship lone = SpawnShip("Human Troop", Enemy, Home.Position + new Vector2(-40_000));
        lone.KillAllTroops();
        Troop alone = Aboard(lone);
        for (int i = 0; i < 18; ++i)
            foreach (TroopUnit unit in Squad(Enemy, Home).Units)
                unit.Weapon = Strong;
        UState.Objects.UpdateLists();
        Assert.IsTrue(Empire.ShipTakesSquadsNow(carrier) && Empire.ShipTakesSquadsNow(lone), "setup: both ships are idle");

        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(Enemy.AI.HasGoal(GoalType.RefitShipSquads, carrier) && aboard.RefitTo != null,
                      "the idle ship sets off with its squad marked (3135 B)");
        Assert.IsTrue(lone.AI.State == AIState.Rebase && alone.RefitTo != null, "the lone troop ship flies its squad to the colony");

        Troop late = Squad(Enemy, Home);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(aboard.RefitTo != null && alone.RefitTo != null, "both keep their marks on the way");
        Assert.IsTrue(OnTiles(Home, late), "and, 2 of 21 squads, fill the room (3158)");

        var commander = new SystemCommander(Enemy.AI.DefensiveCoordinator, Home.ParentSystem, Enemy);
        commander.UpdatePlanetTracker();
        commander.CalculateTroopNeeds();
        int garrison = commander.TroopCount;
        RefitShipSquads trip = Enemy.AI.FindGoals<RefitShipSquads>().Single();
        AssertEqual(1, Enemy.HandSquadsForRefit(carrier, Home, trip), "setup: the ship hands its squad over");
        commander.CalculateTroopNeeds();
        AssertEqual(garrison, commander.TroopCount, "a ship's squad refitting at the colony is not its garrison (3161)");

        lone.RemoveAnyTroop(alone);
        alone.SetShip(null);
        Home.AddTroop(alone, Home.TilesList.First(t => t.CanLandOn(Enemy)));
        Troop latest = Squad(Enemy, Home);
        Enemy.StartMarkedRefits();
        Assert.IsTrue(RefitItems(Home).Any(q => q.RefitTroop == alone), "the lone ship's squad, landed, refits with its mark");
        Assert.IsTrue(OnTiles(Home, late) && OnTiles(Home, latest), "in the room it held, which no other squad takes");
    }
}
