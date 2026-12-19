using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Planets;

/// <summary>
/// A colony that finishes the first item in its queue spends what is left of the turn's production on the items right
/// behind it, up to its infrastructure in items per turn, whatever the items are and whoever owns the colony.
/// </summary>
[TestClass]
public class ItemsFinishedPerTurnTests : StarDriveTest
{
    Planet Home;
    IShipDesign Warship;

    void CreateColony(float infrastructure, bool playerOwned = false)
    {
        LoadStarterShips("Rocket Scout");
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Home = AddHomeWorldToEmpire(new Vector2(200_000), playerOwned ? Player : Enemy);
        Home.CType = Planet.ColonyType.Colony;
        Home.PS = Planet.GoodState.IMPORT; // a colony importing by hand spends all its stored production each turn
        Home.Food.Percent = 0f;
        Home.Res.Percent = 0f;
        Home.Prod.Percent = 1f;
        Home.UpdateIncomes();
        Home.ProdHere = 0;
        typeof(Planet).GetProperty(nameof(Planet.InfraStructure))!.SetValue(Home, infrastructure); // as its buildings would give it
        AssertEqual(0.001f, infrastructure, Home.InfraStructure, "setup: the colony's infrastructure");
        Warship = ResourceManager.Ships.GetDesign("Rocket Scout");
    }

    QueueItem Build(float cost = 2f) => new(Home) { isShip = true, ShipData = Warship, Cost = cost, QType = QueueItemType.CombatShip };

    QueueItem Refit() => new(Home)
    {
        isShip = true, ShipData = Warship, Cost = 2f, QType = QueueItemType.CombatShip, Goal = new RefitShip(Home.Owner)
    };

    QueueItem Troop() => new(Home) { isTroop = true, TroopType = "Test Troop", Cost = 2f, QType = QueueItemType.Troop };

    void LeaveRoomFor(int squads)
    {
        while (Home.Troops.RoomToTrain > squads)
            Home.AddTroop(ResourceManager.CreateTroop("Space Marine", Home.Owner));
        AssertEqual(squads, Home.Troops.RoomToTrain, "setup: the room left to train squads on the colony");
    }

    [TestMethod]
    public void AColonyWhoseSideIsFullStillTrainsATroopAndLaunchesItToOrbit()
    {
        CreateColony(infrastructure: 3f);
        while (Home.RoomForSquads(Home.Owner) > 0)
            Home.AddTroop(ResourceManager.CreateTroop("Space Marine", Home.Owner));
        Assert.IsTrue(Home.Troops.RoomToTrain > 0, "setup: its side is full, but each tile would have held a second squad");
        LoadStarterShips(Home.Owner.data.DefaultTroopShip);
        var troop = new QueueItem(Home) { isTroop = true, TroopType = "Space Marine", Cost = 2f, QType = QueueItemType.Troop };
        QueueItem build = Build();
        QueueInOrder(build, troop);
        int squads = Home.Troops.Count;
        SpendOneTurn((build.ActualCost + troop.ActualCost) * 2);

        Assert.IsTrue(Finished(troop), "the troop is trained, as in Jupiter (3307)");
        AssertEqual(squads, Home.Troops.Count, "and with no room for it on the field it launches to orbit");
    }

    void QueueInOrder(params QueueItem[] items)
    {
        foreach (QueueItem item in items)
            Home.Construction.EnqueueRefitShip(item);
        for (int i = 0; i < items.Length; ++i)
            Home.Construction.Reorder(items[i], i);
        var queue = Home.Construction.GetConstructionQueue();
        for (int i = 0; i < items.Length; ++i)
            Assert.AreSame(items[i], queue[i], "setup: the queue is in the order given");
    }

    void SpendOneTurn(float production)
    {
        Home.Storage.Max = 10_000f;
        Home.ProdHere = production;
        AssertEqual(0.01f, production, Home.ProdHere, "setup: the colony holds the production");
        float budget = Home.LimitedProductionExpenditure(Home.CurrentProductionToQueue);
        AssertEqual(0.01f, production, budget, "setup: the colony spends all it holds this turn");
        Home.Construction.AutoApplyProduction(0f);
    }

    bool Finished(QueueItem item) => item.IsComplete && !Home.Construction.GetConstructionQueue().Contains(item);

    [TestMethod]
    [DataRow(1f,   false, 1)]
    [DataRow(2.5f, true,  2)]
    [DataRow(5f,   false, 5)]
    public void AColonyFinishesUpToItsInfrastructureInItemsEachTurn(float infrastructure, bool playerOwned, int finished)
    {
        CreateColony(infrastructure, playerOwned);
        QueueItem[] items = { Build(), Refit(), Build(), Refit(), Build(), Refit() };
        QueueInOrder(items);
        float cost = items[0].ActualCost;
        SpendOneTurn(cost * (finished + 1)); // enough for one item more than may finish

        for (int i = 0; i < items.Length; ++i)
            Assert.AreEqual(i < finished, Finished(items[i]), $"item {i + 1} of {items.Length} with infrastructure {infrastructure}");
        AssertEqual(0.01f, 0f, items[finished].ProductionSpent, "the item after the last one allowed gets nothing");
        AssertEqual(0.01f, cost, Home.ProdHere, "only the items finished are paid for");
    }

    [TestMethod]
    public void TheLastItemInTheChainTakesWhatIsLeftEvenIfItDoesNotFinish()
    {
        CreateColony(infrastructure: 3f);
        QueueItem first = Build(), second = Build();
        QueueInOrder(first, second);
        float cost = first.ActualCost;
        SpendOneTurn(cost * 1.5f);

        Assert.IsTrue(Finished(first), "the first item finishes");
        AssertEqual(0.01f, cost * 0.5f, second.ProductionSpent, "the next item takes what is left");
        Assert.IsFalse(Finished(second), "setup: what is left does not finish it");
    }

    [TestMethod]
    public void ACancelledItemBehindTheFirstGetsNothing()
    {
        CreateColony(infrastructure: 3f);
        QueueItem first = Build(), cancelled = Build();
        QueueInOrder(first, cancelled);
        cancelled.IsCancelled = true;
        SpendOneTurn(first.ActualCost * 3);

        Assert.IsTrue(Finished(first), "setup: the first item finishes");
        AssertEqual(0.01f, 0f, cancelled.ProductionSpent, "a cancelled item takes no production, of which a cancel would refund only half");
    }

    [TestMethod]
    public void ATroopTheColonyHasNoRoomForGetsNothing()
    {
        CreateColony(infrastructure: 3f);
        LeaveRoomFor(0);
        QueueItem build = Build(), troop = Troop();
        QueueInOrder(build, troop);
        SpendOneTurn(build.ActualCost * 3);

        Assert.IsTrue(Finished(build), "setup: the build finishes");
        AssertEqual(0.01f, 0f, troop.ProductionSpent, "a troop with no room for it is cancelled, so it takes no production, of which the cancel would refund only half");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithRoomForOneTroopTheTurnPaysForOneTroopOnly(bool troopFirst)
    {
        CreateColony(infrastructure: 4f);
        LeaveRoomFor(1);
        QueueItem first = Troop(), second = Troop();
        if (troopFirst)
            QueueInOrder(first, second);
        else
            QueueInOrder(Build(), first, second);
        SpendOneTurn(first.ActualCost * 4);

        AssertEqual(0.01f, first.ActualCost, first.ProductionSpent, "setup: the first troop is paid for");
        AssertEqual(0.01f, 0f, second.ProductionSpent, "the first troop takes the only room, so the second takes no production, of which its cancel would refund only half");
    }

    (QueueItem Building, QueueItem Troop) BuildOnTheLastTroopRoomThenATroop(string buildingName, bool buildingFirst)
    {
        CreateColony(infrastructure: 4f);
        LeaveRoomFor(1);
        var open = Home.TilesList.First(t => t.Habitable && t.NoBuildingOnTile && t.QItem == null);
        Building template = ResourceManager.GetBuildingTemplate(buildingName);
        var building = new QueueItem(Home) { isBuilding = true, Building = template, pgs = open, Cost = 2f, QType = QueueItemType.Building };
        open.SetQueueItem(building);
        QueueItem troop = Troop();
        if (buildingFirst)
            QueueInOrder(building, troop);
        else
            QueueInOrder(Build(), building, troop);
        SpendOneTurn(building.ActualCost * 4);
        Assert.IsTrue(Finished(building) && open.Building?.Name == buildingName, $"setup: the {buildingName} is built");
        return (building, troop);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACombatBuildingFinishedOnTheLastRoomLeavesNoneForTheTroopBehindIt(bool buildingFirst)
    {
        Assert.IsTrue(ResourceManager.GetBuildingTemplate("Bunker").CombatStrength > 0, "setup: a Bunker is a combat building, taking a squad's room");
        (_, QueueItem troop) = BuildOnTheLastTroopRoomThenATroop("Bunker", buildingFirst);

        AssertEqual(0.01f, 0f, troop.ProductionSpent, "the Bunker takes the last room, so the troop behind it takes no production, of which its cancel would refund only half");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABuildingThatDoesNotFightLeavesTheLastRoomToTheTroopBehindIt(bool buildingFirst)
    {
        Assert.AreEqual(0, ResourceManager.GetBuildingTemplate("Nano Mine").CombatStrength, "setup: a Nano Mine is no combat building");
        (_, QueueItem troop) = BuildOnTheLastTroopRoomThenATroop("Nano Mine", buildingFirst);

        Assert.IsTrue(Finished(troop), "the Nano Mine leaves the last room free, so the troop behind it is paid for and finished");
    }

    [TestMethod]
    public void ARushPassesNothingOnToTheItemBehind()
    {
        CreateColony(infrastructure: 3f, playerOwned: true);
        QueueItem first = Build(), second = Build();
        QueueInOrder(first, second);
        Home.Storage.Max = 10_000f;
        Home.ProdHere = first.ActualCost * 3;
        Player.AddMoney(10_000f);
        Assert.IsTrue(Home.Construction.RushProduction(0, first.ActualCost * 3), "setup: the rush goes through");

        Assert.IsTrue(Finished(first), "setup: the rushed item finishes");
        AssertEqual(0.01f, 0f, second.ProductionSpent, "a rush passes nothing on to the item behind");
    }
}
