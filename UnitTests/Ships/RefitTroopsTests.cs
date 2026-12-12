using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A refit keeps the troops aboard: they come aboard the new ship as they were, in place of new ones and the most
/// experienced first, and those the new design has no room for leave in assault shuttles to rebase. A refit that ends
/// without its new ship lands those above level 0 on its port, and a station refitted in place hands them to the new one.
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

    [TestMethod]
    public void ARefittedShipKeepsItsTroopsAndTheirLevels()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);

        Ship built = BuildAndTakeOff(refit);

        Troop[] aboard = TroopsAboard(built);
        AssertEqual(veterans.Length, aboard.Length, "the new carrier has as many troops as the old one");
        for (int i = 0; i < veterans.Length; i++)
        {
            Assert.IsTrue(aboard.ContainsRef(veterans[i]), $"the level {veterans[i].Level} troop came back aboard");
            Assert.AreSame(built, veterans[i].HostShip, "aboard the new carrier");
        }
    }

    [TestMethod]
    public void ARefitRemovedFromTheQueueLandsItsTroopsAboveLevelZeroOnThePort()
    {
        QueueItem refit = CarrierRefitQueued(out Troop[] veterans);
        Assert.IsTrue(veterans.Length >= 2, "setup: the carrier had a recruit and veterans aboard");
        Assert.IsTrue(Homeworld.GetFreeTiles(Player) >= veterans.Length, "setup: the homeworld has room for every troop");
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
        while (Homeworld.GetFreeTiles(Player) > 0)
            Assert.IsTrue(ResourceManager.CreateTroop("Wyvern", Player).PlaceNewTroop(Homeworld), "setup: a troop fills a free tile");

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
        float maxBefore = wounded.ActualStrengthMax;
        Assert.IsTrue(wounded.UnitMaxHP > 1f, "setup: a unit can take a wound of 1");
        wounded.DamageUnits(1f);
        float before = wounded.Strength;
        AssertEqual(0.001f, maxBefore - 1f, before, "setup: the troop is wounded");

        Player.AddGroundCombatModifier(0.5f);
        Assert.IsTrue(wounded.ActualStrengthMax > maxBefore, "setup: the bonus raised the troop's max");
        BuildAndTakeOff(refit);

        AssertEqual(0.001f, before + wounded.ActualStrengthMax - maxBefore, wounded.Strength,
                    "the wounded troop's strength moved by exactly as much as its max");
        for (int i = 1; i < veterans.Length; i++)
            Assert.IsTrue(veterans[i].IsHealthFull, $"the level {veterans[i].Level} troop is still at full strength");
    }

    [TestMethod]
    public void TheMostExperiencedTroopsGoAboardAndTheRestLeaveToRebase()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        int room = replacement.TroopCapacity;
        Veteran(0).LandOnShip(old);
        Veteran(0).LandOnShip(old);
        Troop[] troops = Veterans(old);
        Assert.IsTrue(troops.Length == room + 2, "setup: the old ship carries two troops more than the new one has room for");

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        AssertEqual(0, old.TroopCount, "the old ship is left with none");
        AssertEqual(room, replacement.TroopCount, "the new ship is full");
        for (int i = 0; i < troops.Length; i++)
        {
            Troop troop = troops[i];
            if (troop.Level > 2)
                Assert.AreSame(replacement, troop.HostShip, $"the level {troop.Level} troop is aboard");
            else
                Assert.IsTrue(troop.HostShip is { IsDefaultAssaultShuttle: true, Active: true },
                              $"the level {troop.Level} troop left in an assault shuttle");
        }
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
    public void NewTroopsFillThePlacesTheOldShipsTroopsLeaveFree()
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
        AssertEqual(fresh.Length, aboard.Length, "the new ship stays full");
        Assert.IsTrue(aboard.ContainsRef(veteran), "with the veteran aboard");
        Assert.IsTrue(aboard.ContainsRef(fresh[0]), "and new troops in the rest of its places");
    }

    [TestMethod]
    public void AVeteranTakesAnEmptyPlaceBeforeANewTroopsPlace()
    {
        TestShip old = SpawnShip(Carrier, Player, new Vector2(-200_000));
        TestShip replacement = SpawnShip(Carrier, Player, new Vector2(-200_000));
        Troop[] fresh = TroopsAboard(replacement);
        Assert.IsTrue(fresh.Length >= 2, "setup: the new ship has new troops aboard");
        replacement.RemoveAnyTroop(fresh[fresh.Length - 1]);
        old.KillAllTroops();
        Veteran(5).LandOnShip(old);

        replacement.TakeOverTroopsAfterRefit(old.TakeOurTroopsForRefit());

        AssertEqual(fresh.Length, replacement.TroopCount, "the veteran takes the empty place");
        Assert.IsTrue(TroopsAboard(replacement).ContainsRef(fresh[0]), "and every new troop stays");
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
        for (int i = 0; i < veterans.Length; i++)
        {
            Ship host = veterans[i].HostShip;
            Assert.IsTrue(host is { Active: true } && host != station && host.Name == Station,
                          $"the level {veterans[i].Level} troop is aboard the new station");
            Assert.IsTrue(TroopsAboard(host).ContainsRef(veterans[i]), "counted among its troops");
        }
    }
}
