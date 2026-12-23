using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A refit gives the troops aboard new loadouts and keeps their levels (3107): the new ship comes with new squads, as
/// any new ship does, and they take over the old squads' levels, the most experienced first, each to a new squad of its
/// own body while one is left, else to any. Old squads no new squad takes over fill any free room, and the rest leave in
/// assault shuttles to rebase. A refit that ends without its new ship lands the old squads above level 0 on its port,
/// and a station refitted in place hands their levels to the new one.
/// </summary>
[TestClass]
public class RefitTroopsTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Station = "Draylok Station mk1-a";
    const string Constructor = "Terran Constructor";
    readonly Planet Homeworld;
    RefitShip Refit;

    public RefitTroopsTests()
    {
        LoadStarterShips(Carrier, Station, Constructor);
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultAssaultShuttle, Player.data.DefaultTroopShip);
        UState.Objects.EnableParallelUpdate = false;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player, new Vector2(205_000), explored: true);
        Player.UpdateRallyPoints();
    }

    static Troop[] TroopsAboard(Ship ship)
    {
        IReadOnlyList<Troop> troops = ship.GetOurTroops();
        var copy = new Troop[troops.Count];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = troops[i];
        return copy;
    }

    // the ship's troops, the first at level 1, the next at level 2 and so on, each at full strength
    static Troop[] Veterans(Ship ship)
    {
        Troop[] troops = TroopsAboard(ship);
        Assert.IsTrue(troops.Length > 0, "setup: the ship has troops aboard");
        for (int i = 0; i < troops.Length; i++)
        {
            troops[i].Level = i + 1;
            troops[i].HealTroop(troops[i].ActualStrengthMax);
        }
        return troops;
    }

    Troop Veteran(int level)
    {
        Troop troop = ResourceManager.CreateTroop("Wyvern", Player);
        troop.Level = level;
        return troop;
    }

    // a carrier with veterans aboard, landed at the homeworld with its refit queued
    QueueItem CarrierRefitQueued(out Troop[] veterans)
    {
        TestShip old = SpawnShip(Carrier, Player, Homeworld.Position + new Vector2(3000, 0));
        veterans = Veterans(old);
        Refit = new RefitShip(old, ResourceManager.Ships.GetDesign(Carrier), Player);
        Player.AI.AddGoalAndEvaluate(Refit);
        Assert.AreSame(Homeworld, Refit.PlanetBuildingAt, "setup: the carrier is sent to the homeworld");

        int frame = 0;
        RunSimWhile((simTimeout: 120, fatal: true), () => old.Active, () =>
        {
            if (++frame % 60 == 0)
                Refit.Evaluate();
        });
        foreach (QueueItem q in Homeworld.ConstructionQueue)
            if (q.Goal == Refit)
                return q;
        Assert.Fail("setup: the refit is queued once the carrier has landed");
        return null;
    }

    Ship Build(QueueItem refit)
    {
        int index = 0;
        while (Homeworld.ConstructionQueue[index] != refit)
            ++index;
        refit.ProductionSpent = refit.ActualCost;
        Homeworld.ProdHere = 10f;
        Player.AddMoney(1000f);
        Homeworld.Construction.RushProduction(index, 1f, rushButton: true);
        Ship built = Refit.FinishedShip;
        Assert.IsNotNull(built, "setup: the refit is built");
        return built;
    }

    Ship BuildAndTakeOff(QueueItem refit)
    {
        Ship built = Build(refit);
        Refit.Evaluate();
        return built;
    }

    List<Troop> OnHomeworld() => new(Homeworld.Troops.GetTroopsOf(Player));

    [TestCleanup]
    public void RemoveTheTestDesign() => ResourceManager.RemoveTroopDesignForTesting("TEST_RefitMarines");

    static int[] Levels(IEnumerable<Troop> troops) => troops.Select(t => t.Level).OrderBy(l => l).ToArray();

    [TestMethod]
    public void ARefittedShipsNewSquadsTakeTheOldSquadsLevelsWithTheNewLoadout()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        string body = veterans[0].Name;
        var newLoadout = new TroopDesign
        {
            Name = "TEST_RefitMarines", Troop = body, Weapons = ResourceManager.PremadeTroopDesign(body).Weapons,
            IsPlayerDesign = true,
        };
        ResourceManager.AddTroopDesignForTesting(newLoadout);
        Player.SetDoctrineForTesting(new TroopDoctrine { Infantry = Enumerable.Repeat(newLoadout.Name, TroopDoctrine.Slots).ToArray() });

        Ship built = BuildAndTakeOff(refit);

        Troop[] aboard = TroopsAboard(built);
        AssertEqual(veterans.Length, aboard.Length, "the new carrier has as many troops as the old one");
        CollectionAssert.AreEqual(Levels(veterans), Levels(aboard), "at the old squads' levels");
        Assert.IsTrue(aboard.All(t => t.Design == newLoadout.Name), "with the loadout the Troop Doctrine gives the new carrier");
        Assert.IsTrue(aboard.All(t => t.IsHealthFull), "at full strength for their levels");
        for (int i = 0; i < veterans.Length; i++)
            Assert.IsTrue(!aboard.ContainsRef(veterans[i]) && veterans[i].HostShip == null && veterans[i].HostPlanet == null,
                          $"the level {veterans[i].Level} squad itself is not kept");
    }

    [TestMethod]
    public void ARefitRemovedFromTheQueueLandsItsTroopsAboveLevelZeroOnThePort()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        Assert.IsTrue(veterans.Length >= 2, "setup: the carrier had a recruit and veterans aboard");
        Assert.IsTrue(Homeworld.RoomForSquads(Player) >= veterans.Length, "setup: the homeworld has room for every troop");
        Troop recruit = veterans[0];
        recruit.Level = 0;
        veterans[1].Level = 1;

        Homeworld.Construction.Cancel(refit);

        List<Troop> onPlanet = OnHomeworld();
        Assert.IsFalse(onPlanet.ContainsRef(recruit), "the level 0 troop is lost with the ship");
        Assert.IsNull(recruit.HostShip, "and is not launched either");
        for (int i = 1; i < veterans.Length; i++)
            Assert.IsTrue(onPlanet.ContainsRef(veterans[i]), $"the level {veterans[i].Level} troop landed on the homeworld");
    }

    [TestMethod]
    public void ARefitRemovedFromTheQueueAtAFullPortLaunchesItsTroops()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        while (Homeworld.RoomForSquads(Player) > 0)
            Assert.IsTrue(ResourceManager.CreateTroop("Wyvern", Player).PlaceNewTroop(Homeworld), "setup: a troop takes up room");

        Homeworld.Construction.Cancel(refit);

        for (int i = 0; i < veterans.Length; i++)
            Assert.IsTrue(veterans[i].HostShip is { IsDefaultTroopShip: true, Active: true },
                          $"the level {veterans[i].Level} troop launched from the homeworld in a troop ship");
    }

    [TestMethod]
    public void ARefitDroppedAfterItsPortWasLostLandsNoTroopsThere()
    {
        CarrierRefitQueued(out Troop[] veterans);
        Homeworld.SetOwner(Enemy);

        Refit.Evaluate();

        Assert.IsFalse(Player.AI.HasGoal(g => g == Refit), "setup: with no port left, the refit is dropped");
        for (int i = 0; i < veterans.Length; i++)
            Assert.IsTrue(veterans[i].HostPlanet == null && veterans[i].HostShip == null,
                          $"the level {veterans[i].Level} troop does not land on the lost port");
    }

    [TestMethod]
    public void TroopsOfARefitCapturedBeforeTakingThemLandOnThePort()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        Ship built = Build(refit);
        built.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep);

        Refit.Evaluate();

        List<Troop> onPlanet = OnHomeworld();
        for (int i = 0; i < veterans.Length; i++)
            Assert.IsTrue(onPlanet.ContainsRef(veterans[i]), $"the level {veterans[i].Level} troop landed on the homeworld");
    }

    [TestMethod]
    public void TroopsWaitingForTheirRefitMoveWithTheStrengthBonus()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        Troop wounded = veterans[0];
        float maxBefore = wounded.MaxHP;
        Assert.IsTrue(wounded.UnitMaxHP > 1f, "setup: a unit can take a wound of 1");
        wounded.DamageUnits(1f);
        float before = wounded.HP;
        AssertEqual(0.001f, maxBefore - 1f, before, "setup: the troop is wounded");

        Player.AddGroundCombatModifier(0.5f);
        Assert.IsTrue(wounded.MaxHP > maxBefore, "setup: the bonus raised the troop's max");
        BuildAndTakeOff(refit);

        AssertEqual(0.001f, before + wounded.MaxHP - maxBefore, wounded.HP,
                    "the wounded troop's HP moved by exactly as much as its max");
        for (int i = 1; i < veterans.Length; i++)
            Assert.IsTrue(veterans[i].IsHealthFull, $"the level {veterans[i].Level} troop is still at full strength");
    }

    [TestMethod]
    public void TheMostExperiencedLevelsGoToTheNewSquadsAndTheRestLeaveToRebase()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        int room = replacement.TroopCapacity;
        Veteran(0).LandOnShip(old);
        Veteran(0).LandOnShip(old);
        Troop[] troops = Veterans(old);
        Assert.IsTrue(troops.Length == room + 2 && replacement.TroopCount == room,
                      "setup: the old ship carries two troops more than the new one, full of new squads, has room for");

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        AssertEqual(0, old.TroopCount, "the old ship is left with none");
        AssertEqual(room, replacement.TroopCount, "the new ship is full");
        CollectionAssert.AreEqual(Levels(troops.Where(t => t.Level > 2)), Levels(TroopsAboard(replacement)),
                                  "its squads took the highest levels, the Wyverns' among them though no Wyvern is aboard");
        for (int i = 0; i < troops.Length; i++)
        {
            Troop troop = troops[i];
            if (troop.Level > 2)
                Assert.IsNull(troop.HostShip, $"the level {troop.Level} squad passed its level on");
            else
                Assert.IsTrue(troop.HostShip is { IsDefaultAssaultShuttle: true, Active: true },
                              $"the level {troop.Level} troop left in an assault shuttle");
        }
    }

    [TestMethod]
    public void ALevelGoesToANewSquadOfItsOwnBodyFirst()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        Troop[] oldSquads = TroopsAboard(old);
        Troop tank = oldSquads.First(t => t.IsVehicle);
        Troop marine = oldSquads.First(t => !t.IsVehicle);
        Assert.IsTrue(TroopsAboard(replacement).Count(t => t.IsVehicle) == 2, "setup: both carriers have infantry and two tanks");
        tank.Level = 7;
        marine.Level = 5;

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        Troop[] aboard = TroopsAboard(replacement);
        AssertEqual(7, aboard.Where(t => t.IsVehicle).Max(t => t.Level), "the veteran tank's level went to a tank");
        AssertEqual(5, aboard.Where(t => !t.IsVehicle).Max(t => t.Level), "and the veteran marine's to a marine");
    }

    [TestMethod]
    public void ATroopShipTakingOverMoreTroopsThanItHasRoomForStays()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, new Vector2(-200_000));
        Troop[] troops = Veterans(old);
        Assert.IsTrue(troopShip.IsDefaultTroopShip && troopShip.TroopCapacity >= 1 && troops.Length > troopShip.TroopCapacity,
                      "setup: the new ship is the default troop ship, with room for fewer troops than the old one carried");

        troopShip.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        Assert.IsTrue(troopShip.Active, "the troop ship is not removed as a troop leaves it");
        Assert.AreSame(troopShip, troops[troops.Length - 1].HostShip, "and keeps the most experienced troop aboard");
        Assert.IsTrue(troops[0].HostShip is { IsDefaultAssaultShuttle: true, Active: true }, "the least experienced troop left in an assault shuttle");
    }

    [TestMethod]
    public void AVeteranWhoseBodyIsNotAboardLeavesTheOwnBodySquadsToTheVeteransOfThatBody()
    {
        Player.UnlockEmpireTroop("Spider Tank");
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        Troop[] fresh = TroopsAboard(replacement);
        Assert.IsTrue(fresh.Length == 8 && fresh.Count(t => t.IsVehicle) == 2, "setup: six marines and two tanks");
        string marine = fresh.First(t => !t.IsVehicle).Name;
        var veterans = new Array<Troop>();
        for (int level = 9; level >= 4; --level)
            veterans.Add(Veteran(level));
        Troop marineVeteran = ResourceManager.CreateTroop(marine, Player);
        marineVeteran.Level = 3;
        veterans.Add(marineVeteran);

        replacement.TakeOverTroopsAfterRefit(veterans);

        Assert.IsTrue(TroopsAboard(replacement).Any(t => t.Name == marine && t.Level == 3),
                      "the six Wyverns, more experienced, took other squads and left a marine squad to the marine veteran");
    }

    [TestMethod]
    public void AVeteranOfABodyNotAboardPassesItsLevelToANewSquad()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        Troop[] fresh = TroopsAboard(replacement);
        Assert.IsTrue(fresh.Length >= 2 && fresh.Length == replacement.TroopCapacity, "setup: the new ship came with a full load of new troops");
        old.KillAllTroops();
        Troop veteran = Veteran(5);
        veteran.LandOnShip(old);

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        Troop[] aboard = TroopsAboard(replacement);
        CollectionAssert.AreEquivalent(fresh, aboard, "the new ship keeps its new squads");
        AssertEqual(5, aboard.Max(t => t.Level), "one of them at the veteran's level");
        Assert.IsNull(veteran.HostShip, "the Wyvern squad itself is not kept");
    }

    [TestMethod]
    public void OnlyAVeteranNoNewSquadTakesOverFillsAFreePlace()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        Troop[] fresh = TroopsAboard(replacement);
        Assert.IsTrue(fresh.Length >= 2, "setup: the new ship has new troops aboard");
        replacement.RemoveAnyTroop(fresh[fresh.Length - 1]);
        old.KillAllTroops();
        Troop[] veterans = { Veteran(5), Veteran(6) };
        for (int i = 0; i < fresh.Length - 1; ++i)
            Veteran(1).LandOnShip(old);
        veterans[0].LandOnShip(old);
        veterans[1].LandOnShip(old);

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        Troop[] aboard = TroopsAboard(replacement);
        AssertEqual(fresh.Length, aboard.Length, "the new squads took the highest levels, and the one left over the free place");
        Assert.IsTrue(aboard.Count(t => !fresh.ContainsRef(t)) == 1 && aboard.Single(t => !fresh.ContainsRef(t)).Level == 1,
                      "a level 1 squad came aboard as it was");
        Assert.IsTrue(aboard.Any(t => t.Level == 6) && aboard.Any(t => t.Level == 5) && !aboard.Any(t => veterans.ContainsRef(t)),
                      "the new squads have the levels 6 and 5, and those squads are not kept");
    }

    [TestMethod]
    public void AStationRefittedInDeepSpaceHandsItsTroopsToTheNewOne()
    {
        TestShip station = SpawnShip(Station, Player, new Vector2(100_000));
        AssertTroopsHandedOverInPlace(station);
    }

    [TestMethod]
    public void AStationRefittedInOrbitHandsItsTroopsToTheNewOne()
    {
        TestShip station = SpawnShip(Station, Player, Homeworld.Position + new Vector2(Homeworld.Radius + 1000f, 0));
        station.TetherToPlanet(Homeworld);
        AssertTroopsHandedOverInPlace(station);
    }

    void AssertTroopsHandedOverInPlace(TestShip station)
    {
        Troop[] veterans = Veterans(station);
        var refit = new RefitOrbital(station, ResourceManager.Ships.GetDesign(Station), Player);
        TestShip constructor = SpawnShip(Constructor, Player, refit.BuildPosition);
        refit.FinishedShip = constructor;
        constructor.AI.OrderDeepSpaceBuild(refit, 1f, station.Radius);
        constructor.Construction.TryConstruct(refit.BuildPosition);
        Assert.IsTrue(constructor.Construction.ConsturctionCompleted, "setup: the constructor is about to deploy the new station");

        RunObjectsSim(1f);

        Assert.IsFalse(station.Active, "setup: the new station replaced the old one");
        UState.Objects.UpdateLists(true);
        Ship replacement = Player.OwnedShips.FirstOrDefault(s => s.Active && s != station && s.Name == Station);
        Assert.IsNotNull(replacement, "setup: the new station is in service");
        CollectionAssert.AreEqual(Levels(veterans), Levels(TroopsAboard(replacement)), "the new station's squads have the old ones' levels");
        Assert.IsFalse(TroopsAboard(replacement).Any(t => veterans.ContainsRef(t)), "the old squads themselves are not kept");
    }
}
