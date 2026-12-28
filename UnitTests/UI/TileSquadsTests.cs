using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using UnitTests.Troops;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// While the planet has no fight the colony screen and the combat screen draw the squads on their tiles, as in Jupiter
/// (3313): the owner's side one squad to a tile, any other squad in a tile's second spot, none beyond that, and no
/// squad on a tile with a combat building (3316). The tile is for the screens only: a squad keeps its tile while it
/// stays, on either screen, and forgets it when it leaves. A click on a squad selects it and a right click launches
/// it. During a fight no squad is drawn on the tiles.
/// </summary>
[TestClass]
public class TileSquadsTests : StarDriveTest
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly Planet Homeworld;

    public TileSquadsTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
    }

    Troop Place(Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: a squad of {owner.Name} is on the planet");
        return troop;
    }

    TileSquads Shown()
    {
        var squads = new TileSquads(Homeworld);
        squads.Update();
        return squads;
    }

    void AssertAtPeaceAndNotAllied()
    {
        Assert.IsFalse(GroundFight.AtWar(ThirdMajor, Player), "setup: the other empire is at peace with the owner");
        Assert.IsFalse(GroundFight.OnOwnersSide(ThirdMajor, Homeworld), "setup: and not on its side");
    }

    static void ShowOn(Troop troop, PlanetGridSquare tile, bool second)
    {
        troop.ShownTile = tile;
        troop.ShownSecond = second;
    }

    static TileSquads SquadsOf(object screen)
        => (TileSquads)screen.GetType().GetField("Squads", Private).GetValue(screen);

    int Count(TileSquads squads, int tile, Empire side)
    {
        int count = 0;
        squads.On(tile, out Troop a, out Troop b);
        if (a != null && GroundFight.OnOwnersSide(a, Homeworld) == (side == Player))
            ++count;
        if (b != null && GroundFight.OnOwnersSide(b, Homeworld) == (side == Player))
            ++count;
        return count;
    }

    void Input() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void ClickAt(GameScreen screen, Vector2 at, bool right = false)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Input();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Input();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Input();
        }
    }

    [TestMethod]
    public void TheOwnersSquadsStandOneToATileWithoutACombatBuilding()
    {
        FieldSetup.PlaceArmedBuilding(Homeworld, FieldSetup.EmptyTile(Homeworld));
        FieldSetup.Ally(Player, ThirdMajor);
        Place(ThirdMajor);
        while (Homeworld.RoomForSquads(Player) > 0)
            Place(Player);
        int tiles = Homeworld.TilesList.Count;
        Assert.AreEqual(tiles - GroundFight.CombatBuildings(Homeworld), Homeworld.Troops.Count,
                        "setup: the owner's side, an ally among it, has a squad for each tile without a combat building");
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: no fight");

        TileSquads squads = Shown();
        Assert.IsTrue(squads.Shown, "at peace the squads are drawn on the tiles");
        for (int i = 0; i < tiles; ++i)
        {
            int owners = Count(squads, i, Player);
            if (GroundFight.StandsInFight(Homeworld.TilesList[i].Building))
                Assert.AreEqual(0, owners, "no squad of the owner's side stands on a combat building's tile");
            else
                Assert.AreEqual(1, owners, "and one stands on every other tile, so each of them has its own");
        }
    }

    [TestMethod]
    public void AnyOtherSquadStandsInASecondSpotOfATileWithoutACombatBuildingAndNoneBeyondThat()
    {
        FieldSetup.PlaceArmedBuilding(Homeworld, FieldSetup.EmptyTile(Homeworld));
        Troop ours = Place(Player);
        int tiles = Homeworld.TilesList.Count;
        var theirs = new Array<Troop>();
        for (int i = 0; i <= tiles; ++i)
            theirs.Add(Place(ThirdMajor));
        AssertAtPeaceAndNotAllied();
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: no fight");
        int open = tiles - GroundFight.CombatBuildings(Homeworld);
        Assert.IsTrue(open < tiles, "setup: a combat building");

        TileSquads squads = Shown();
        Assert.IsNotNull(squads.TileOf(ours), "the owner's squad stands on a tile");
        int shown = 0;
        for (int i = 0; i < tiles; ++i)
        {
            int others = Count(squads, i, ThirdMajor);
            if (GroundFight.StandsInFight(Homeworld.TilesList[i].Building))
                Assert.AreEqual(0, others, "no other squad stands on a combat building's tile either");
            else
                Assert.IsTrue(others <= 1, "another empire's squads stand one to a tile, in its second spot");
            shown += others;
        }
        Assert.AreEqual(open, shown, "every second spot of a tile without a combat building is taken");
        int unseen = 0;
        foreach (Troop troop in theirs)
            if (squads.TileOf(troop) == null)
                ++unseen;
        Assert.AreEqual(theirs.Count - open, unseen, "and the squads beyond them are not drawn");
    }

    [TestMethod]
    public void ASquadOnATileWhereACombatBuildingIsFinishedMovesToAnotherTile()
    {
        PlanetGridSquare tile = FieldSetup.EmptyTile(Homeworld);
        Troop ours = Place(Player);
        Troop guest = Place(ThirdMajor);
        AssertAtPeaceAndNotAllied();
        ShowOn(ours, tile, second: false);
        ShowOn(guest, tile, second: true);
        TileSquads squads = Shown();
        Assert.AreSame(tile, squads.TileOf(ours), "setup: the owner's squad on the tile");
        Assert.AreSame(tile, squads.TileOf(guest), "setup: another empire's squad in its second spot");

        FieldSetup.PlaceArmedBuilding(Homeworld, tile);
        squads.Update();
        Assert.IsNotNull(squads.TileOf(ours), "once a combat building is finished on its tile the owner's squad stands on another");
        Assert.AreNotSame(tile, squads.TileOf(ours), "not on the building's");
        Assert.IsNotNull(squads.TileOf(guest), "and so does the other squad");
        Assert.AreNotSame(tile, squads.TileOf(guest), "no squad stands on a combat building's tile");
    }

    [TestMethod]
    public void ASquadKeepsItsTileWhileItStaysOnEitherScreen()
    {
        var squads = new Array<Troop>();
        for (int i = 0; i < 10; ++i)
            squads.Add(Place(Player));
        TileSquads first = Shown();
        var tiles = new PlanetGridSquare[squads.Count];
        for (int i = 0; i < squads.Count; ++i)
            tiles[i] = first.TileOf(squads[i]);

        squads[0].KillTroop(Homeworld);
        for (int i = 0; i < 5; ++i)
            Place(Player);
        first.Update();
        first.Update();
        TileSquads other = Shown();
        for (int i = 1; i < squads.Count; ++i)
        {
            Assert.AreSame(tiles[i], first.TileOf(squads[i]), "a squad keeps its tile while it stays, as others leave and land");
            Assert.AreSame(tiles[i], other.TileOf(squads[i]), "and on the other screen, or the same one opened again");
        }
    }

    [TestMethod]
    public void ASquadSeenTwiceWhileAnotherLeavesKeepsItsOneTile()
    {
        Troop ours = Place(Player);
        Place(Player);
        TileSquads squads = Shown();
        PlanetGridSquare tile = squads.TileOf(ours);
        Assert.IsNotNull(tile, "setup: the squad stands on a tile");

        Homeworld.Troops.FieldTroops.Add(ours);
        squads.Update();
        Homeworld.Troops.FieldTroops.RemoveAt(Homeworld.Troops.FieldTroops.Count - 1);
        Assert.AreSame(tile, ours.ShownTile, "a squad read twice, as the list shifts when another leaves, keeps its tile");
        int holding = 0;
        for (int i = 0; i < Homeworld.TilesList.Count; ++i)
        {
            squads.On(i, out Troop a, out Troop b);
            if (a == ours || b == ours)
                ++holding;
        }
        Assert.AreEqual(1, holding, "and is drawn on that tile alone");
    }

    [TestMethod]
    public void ASquadKeepsItsTileWhenAnotherThereComesOverToTheOwnersSide()
    {
        PlanetGridSquare tile = FieldSetup.EmptyTile(Homeworld);
        Troop guest = Place(ThirdMajor);
        Troop ours = Place(Player);
        AssertAtPeaceAndNotAllied();
        ShowOn(guest, tile, second: true);
        ShowOn(ours, tile, second: false);
        TileSquads squads = Shown();
        Assert.AreSame(tile, squads.TileOf(guest), "setup: another empire's squad, landed first, in the tile's second spot");
        Assert.AreSame(tile, squads.TileOf(ours), "setup: the owner's squad on the tile");

        FieldSetup.Ally(Player, ThirdMajor);
        squads.Update();
        Assert.AreSame(tile, squads.TileOf(ours), "the owner's squad keeps its tile when the other empire becomes an ally");
        Assert.IsNotNull(squads.TileOf(guest), "the ally's squad, now of the owner's side, takes a tile of its own");
        Assert.AreNotSame(tile, squads.TileOf(guest), "another one, though it landed first");
    }

    [TestMethod]
    public void DuringAFightNoSquadIsDrawnOnTheTiles()
    {
        Troop ours = Place(Player);
        Assert.IsTrue(Shown().Shown, "setup: at peace the squads are drawn");
        Troop raider = Place(Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight starts");
        Assert.IsFalse(Shown().Shown, "during a fight no squad is drawn on the tiles");

        var screen = new CombatScreen(Universe, Homeworld);
        screen.Update(1 / 60f);
        PlanetGridSquare tile = SquadsOf(screen).TileOf(ours);
        Assert.IsNotNull(tile, "setup: the squad has its tile");
        Assert.AreEqual(0, SquadsOf(screen).On(Homeworld.TilesList.IndexOf(tile), out _, out _), "the screens draw none on its tile");
        Assert.IsNull(screen.SquadAt(tile.ClickRect.CenterF, out _), "and the combat screen's grid has none to point at");

        raider.KillTroop(Homeworld);
        Homeworld.Troops.UpdateFight(new FixedSimTime(0.01f), out _);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: the fight is over");
        screen.Update(1 / 60f);
        Assert.AreSame(ours, screen.SquadAt(tile.ClickRect.CenterF, out _), "once it is over the squad is back on its tile");
    }

    [TestMethod]
    public void OnTheCombatScreensGridAClickOnASquadSelectsItAndARightClickLaunchesIt()
    {
        var screen = new CombatScreen(Universe, Homeworld);
        Troop marine = Place(Player);
        screen.Update(1 / 60f);
        PlanetGridSquare tile = SquadsOf(screen).TileOf(marine);
        Assert.IsNotNull(tile, "setup: the squad stands on a tile");
        Vector2 at = tile.ClickRect.CenterF;
        Assert.AreSame(marine, screen.SquadAt(at, out _), "setup: alone on its tile the squad is drawn over its middle");

        ClickAt(screen, at);
        var info = (TroopInfoUIElement)typeof(CombatScreen).GetField("TInfo", Private).GetValue(screen);
        Assert.AreSame(tile, screen.ActiveTile, "a click on the squad selects its tile");
        Assert.AreSame(marine, info.DescribedTroop, "and the squad, for the left panel");
        Assert.IsFalse(info.ShowsBuilding, "not the tile's building");

        ClickAt(screen, at, right: true);
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(marine), "a right click on the squad launches it");
        Assert.IsNotNull(marine.HostShip, "into orbit");
        Assert.IsNull(marine.ShownTile, "and it forgets its tile, to take a free spot at random when it lands again");
        Assert.IsFalse(screen.IsExiting, "and the combat screen stays open, as a right click elsewhere on it closes it");
    }

    [TestMethod]
    public void OnTheColonyScreenASquadUnderTheCursorShowsItsDetailsAndARightClickLaunchesIt()
    {
        var screen = new ColonyScreen(Universe, Homeworld, Universe.EmpireUI);
        Troop marine = Place(Player);
        screen.Update(1 / 60f);
        PlanetGridSquare tile = SquadsOf(screen).TileOf(marine);
        Assert.IsNotNull(tile, "setup: the squad stands on a tile");
        var at = new Vector2(tile.ClickRect.Right - 24, tile.ClickRect.Y + 24);

        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Input();
            screen.HandleInput(Universe.Input);
            Assert.AreSame(marine, typeof(ColonyScreen).GetField("DetailInfo", Private).GetValue(screen),
                           "a squad alone on its tile is drawn in its top right corner, and pointing at it shows its details");
        }
        finally
        {
            MockInput.MousePos = mouseBefore;
            Input();
        }

        ClickAt(screen, at, right: true);
        Assert.IsTrue(screen.ClickedTroop, "the right click is the colony screen's, so it does not close");
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(marine), "a right click on the squad launches it");
        Assert.IsNotNull(marine.HostShip, "into orbit");
    }
}
