using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using UnitTests.UI;
using Rectangle = SDGraphics.Rectangle;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Universe;

/// <summary>
/// A carrier's troop orders: Troops launches its assault shuttles and a right-click recalls them, Allow Boarding allows
/// or forbids boarding and, turned off, turns back the shuttles on their way, and the two sit with Send Troops on the top row of the order panel, after the column of Resupply
/// and Explore, on the panel of one ship as on that of several. The buttons after them fill the row below first.
/// </summary>
[TestClass]
public class TroopOrderButtonsTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Frigate = "TEST_Spearhead mk1-a";

    public TroopOrderButtonsTests()
    {
        LoadStarterShips(Carrier, Frigate, "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
        Universe.ShipInfoUIElement ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Universe.shipListInfoUI ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
    }

    Ship SpawnCarrier(float x)
    {
        Ship ship = SpawnShip(Carrier, Player, new Vector2(x, 0f));
        Assert.IsTrue(ship.Carrier.HasTroopBays, "setup: the carrier has troop bays");
        return ship;
    }

    Array<OrdersButton> OneShipOrders(Ship ship)
    {
        Universe.ShipInfoUIElement.SetShip(ship);
        return Universe.ShipInfoUIElement.Orders;
    }

    Array<OrdersButton> SeveralShipsOrders(params Ship[] ships)
    {
        Universe.shipListInfoUI.SetShipList(ships, isFleet: false);
        return Universe.shipListInfoUI.Orders;
    }

    static OrdersButton Find(Array<OrdersButton> orders, GameText tooltip) => orders.First(b => b.Tooltip == tooltip);

    static void Click(OrdersButton button, bool right)
    {
        var mouse = new MockInputProvider { MousePos = new Vector2(button.ClickRect.X + 24, button.ClickRect.Y + 24) };
        var input = new InputState { Provider = mouse };
        input.Update(new UpdateTimes(1 / 60f, 0f));
        if (right) mouse.RightMouse = ButtonState.Pressed;
        else mouse.LeftMouse = ButtonState.Pressed; // a click is the press
        input.Update(new UpdateTimes(1 / 60f, 0f));
        Assert.IsTrue(button.HandleInput(input), "setup: the click reaches the button");
    }

    static void AssertTroopRow(Array<OrdersButton> orders, GameText troopsTip, GameText boardingTip, string panel)
    {
        OrdersButton troops = Find(orders, troopsTip), boarding = Find(orders, boardingTip);
        OrdersButton sendTroops = Find(orders, GameText.SendTroopsToThisShip);
        OrdersButton resupply = Find(orders, GameText.OrdersSelectedShipOrShips), explore = Find(orders, GameText.OrdersThisShipToExplore);
        int top = orders.Min(o => o.ClickRect.Y);
        Assert.AreEqual(top, troops.ClickRect.Y, $"{panel}: Troops is on the top row");
        Assert.AreEqual(top, boarding.ClickRect.Y, $"{panel}: so is Allow Boarding");
        Assert.AreEqual(top, sendTroops.ClickRect.Y, $"{panel}: and Send Troops");
        Assert.AreEqual(troops.ClickRect.X + 52, boarding.ClickRect.X, $"{panel}: Allow Boarding is next to Troops");
        Assert.AreEqual(boarding.ClickRect.X + 52, sendTroops.ClickRect.X, $"{panel}: and Send Troops next to it");
        Assert.AreEqual(resupply.ClickRect.X, explore.ClickRect.X, $"{panel}: Resupply and Explore share the first column");
        Assert.AreEqual(resupply.ClickRect.X + 52, troops.ClickRect.X, $"{panel}: the troop row starts in the next one");
    }

    [TestMethod]
    public void TroopsAllowBoardingAndSendTroopsShareTheTopRow()
    {
        Ship carrier = SpawnCarrier(0f);
        AssertTroopRow(OneShipOrders(carrier), GameText.TogglesWhetherThisShipsAssault, GameText.AllowBoardingTip, "one ship");
        AssertTroopRow(SeveralShipsOrders(carrier, SpawnCarrier(5000f)), GameText.GroupAssaultShuttlesTip, GameText.GroupAllowBoardingTip, "several ships");
    }

    [TestMethod]
    public void ARightClickOnTroopsRecallsTheShuttlesAndLeavesBoardingAlone()
    {
        Ship carrier = SpawnCarrier(0f);
        carrier.Carrier.TroopsOut = true;
        Assert.IsTrue(carrier.Carrier.TroopsOut, "setup: the shuttles are out");
        Click(Find(OneShipOrders(carrier), GameText.TogglesWhetherThisShipsAssault), right: true);
        Assert.IsFalse(carrier.Carrier.TroopsOut, "a right-click on Troops recalls the shuttles");
        Assert.IsTrue(carrier.Carrier.AllowBoardShip, "and boarding stays allowed");
    }

    [TestMethod]
    public void AllowBoardingAllowsOrForbidsBoardingOnly()
    {
        Ship carrier = SpawnCarrier(0f);
        Assert.IsTrue(carrier.Carrier.AllowBoardShip, "setup: a new carrier may board");
        OrdersButton allowBoarding = Find(OneShipOrders(carrier), GameText.AllowBoardingTip);

        Click(allowBoarding, right: false);
        Assert.IsFalse(carrier.Carrier.AllowBoardShip, "a click on Allow Boarding forbids boarding");
        Assert.IsFalse(carrier.Carrier.TroopsOut, "and launches no shuttles");
        Click(allowBoarding, right: false);
        Assert.IsTrue(carrier.Carrier.AllowBoardShip, "a second click allows it again");
        Click(allowBoarding, right: true);
        Assert.IsFalse(carrier.Carrier.AllowBoardShip, "a right-click forbids it");
    }

    // the carrier's shuttles, launched with Troops and sent to board an enemy ship
    Ship[] ShuttlesSentToBoard(Ship carrier)
    {
        for (int i = 0; i < 6; ++i)
            ResourceManager.CreateTroop("Wyvern", Player).LandOnShip(carrier);
        carrier.Carrier.TroopsOut = true;
        Ship enemy = SpawnShip(Frigate, Enemy, carrier.Position + new Vector2(0f, 3000f));
        Ship[] shuttles = carrier.Carrier.AllTroopBays.Select(b => b.HangarShip).Where(s => s != null).ToArray();
        foreach (Ship shuttle in shuttles)
            shuttle.AI.OrderTroopToBoardShip(enemy);
        Assert.IsTrue(shuttles.Length > 0 && shuttles.All(OnTheirWayToBoard), "setup: the shuttles are on their way to board");
        return shuttles;
    }

    static bool OnTheirWayToBoard(Ship shuttle) => shuttle.AI.FindGoal(ShipAI.Plan.BoardShip, out _);

    [TestMethod]
    public void ForbiddingBoardingTurnsBackTheShuttlesOnTheirWay()
    {
        Ship first = SpawnCarrier(0f), second = SpawnCarrier(5000f);
        Ship[] firstShuttles = ShuttlesSentToBoard(first), secondShuttles = ShuttlesSentToBoard(second);
        Ship sentAway = firstShuttles[0];
        sentAway.AI.ClearOrders();
        sentAway.AI.OrderMoveTo(first.Position + new Vector2(-3000f, 0f), new Vector2(0f, -1f));
        Ship[] boarding = firstShuttles.Skip(1).ToArray();
        Assert.IsTrue(boarding.Length > 0 && sentAway.AI.State == AIState.MoveTo, "setup: one shuttle is sent elsewhere, the others to board");

        Click(Find(SeveralShipsOrders(first, second), GameText.GroupAllowBoardingTip), right: false);
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(boarding.All(OnTheirWayToBoard) && secondShuttles.All(OnTheirWayToBoard), "allowing boarding turns back no shuttle");

        Click(Find(OneShipOrders(first), GameText.AllowBoardingTip), right: false);
        Assert.IsTrue(boarding.All(OnTheirWayToBoard), "the shuttles turn back on the sim thread, not in the click");
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(boarding.All(s => !OnTheirWayToBoard(s) && s.AI.EscortTarget == first), "a click forbidding boarding turns them back to escort their carrier, Troops being on");
        Assert.AreEqual(AIState.MoveTo, sentAway.AI.State, "a shuttle sent elsewhere keeps its order");
        Assert.IsTrue(secondShuttles.All(OnTheirWayToBoard), "and only that carrier's shuttles turn back");

        Click(Find(SeveralShipsOrders(first, second), GameText.GroupAllowBoardingTip), right: true);
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(secondShuttles.Any(OnTheirWayToBoard), "so does a right-click on the panel of several ships");
    }

    [TestMethod]
    public void SeveralShipsAreAllowedOrForbiddenToBoardTogether()
    {
        Ship first = SpawnCarrier(0f), second = SpawnCarrier(5000f);
        first.Carrier.AllowBoardShip = false;
        OrdersButton allowBoarding = Find(SeveralShipsOrders(first, second), GameText.GroupAllowBoardingTip);

        Click(allowBoarding, right: false);
        Assert.IsTrue(first.Carrier.AllowBoardShip && second.Carrier.AllowBoardShip, "a click allows every selected ship to board");
        Click(allowBoarding, right: true);
        Assert.IsFalse(first.Carrier.AllowBoardShip || second.Carrier.AllowBoardShip, "a right-click forbids them all");
    }

    [TestMethod]
    public void AllowBoardingLeavesAShipWithoutTroopBaysAlone()
    {
        Ship carrier = SpawnCarrier(0f);
        Ship frigate = SpawnShip(Frigate, Player, new Vector2(5000f, 0f));
        Assert.IsFalse(frigate.Carrier.HasTroopBays, "setup: the frigate has no troop bays");
        try
        {
            Click(Find(SeveralShipsOrders(carrier, frigate), GameText.GroupAllowBoardingTip), right: true);
            Assert.IsFalse(carrier.Carrier.AllowBoardShip, "setup: the carrier is forbidden to board");
            Assert.IsTrue(frigate.Carrier.AllowBoardShip, "a ship without troop bays keeps the setting every such ship shares");
        }
        finally
        {
            frigate.Carrier.AllowBoardShip = true;
        }
    }

    static string Slots(Array<OrdersButton> orders) => string.Join(" ", orders.Select(b => $"{b.ClickRect.X / 52}{b.ClickRect.Y / 52}"));

    [TestMethod]
    public void TheButtonsAfterTheTroopRowFillTheRowBelowItFirst()
    {
        Ship carrier = SpawnCarrier(0f);
        OrdersButton Button(OrderType type) => new(carrier, type, GameText.OrdersSelectedShipOrShips);

        var withExplore = new Array<OrdersButton>
        {
            Button(OrderType.OrderResupply), Button(OrderType.Explore),
            Button(OrderType.TroopToggle), Button(OrderType.AllowBoarding), Button(OrderType.SendTroops),
            Button(OrderType.FighterToggle), Button(OrderType.FighterRecall), Button(OrderType.Refit), Button(OrderType.Scrap),
        };
        Assert.AreEqual(5, OrdersButton.LayOut(withExplore, 0, 0), "nine buttons take five columns");
        Assert.AreEqual("00 01 10 20 30 11 21 31 40", Slots(withExplore), "Fighters, Wait and Refit go under the troop row, Scrap starts the next column");

        var noExplore = new Array<OrdersButton>
        {
            Button(OrderType.OrderResupply),
            Button(OrderType.TroopToggle), Button(OrderType.AllowBoarding), Button(OrderType.SendTroops),
            Button(OrderType.FighterRecall), Button(OrderType.Refit), Button(OrderType.Scrap),
        };
        Assert.AreEqual(4, OrdersButton.LayOut(noExplore, 0, 0), "with no Explore the slot under Resupply stays empty");
        Assert.AreEqual("00 10 20 30 11 21 31", Slots(noExplore), "and the troop row still starts a column");
    }
}
