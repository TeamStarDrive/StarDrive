using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using Ship_Game;
using Ship_Game.Universe.SolarBodies;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// The colony screen: a right-click anywhere on a building's icon offers to scrap it and does not close the screen.
/// The tile under the cursor goes first, its building's icon and then its biosphere corner, and an icon reaching in
/// from the next tile counts where neither does. A confirmed scrap runs on the sim thread and pays half the building's
/// cost, and nothing for a building that fell before it was confirmed; biospheres terraformed away before the
/// confirmation stay gone. Nothing is scrapped during ground combat, or on a colony that changed hands after the offer.
/// A planet view moved on to another colony with the arrow keys or buttons, or opened from the
/// colonies list, closes on the colony it shows, even when a ship was followed; one opened from the map goes back to
/// where the camera was, or to the followed ship. While a planet view is open, the colony or the combat screen, the
/// camera stays over its planet as the planet moves along its orbit, whatever is selected (3393).
/// </summary>
[TestClass]
public class PlanetViewTests : StarDriveTest
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly Planet First, Second;

    const string Frigate = "TEST_Spearhead mk1-a";

    public PlanetViewTests()
    {
        LoadStarterShips(Frigate);
        CreateUniverseAndPlayerEmpire();
        Universe.EmpireUI ??= new EmpireUIOverlay(Player, null, Universe);
        Universe.pInfoUI ??= new PlanetInfoUIElement(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        First = AddHomeWorldToEmpire(new Vector2(200_000f), Player, new Vector2(205_000f), explored: true);
        Second = AddHomeWorldToEmpire(new Vector2(-300_000f), Player, new Vector2(-305_000f), explored: true);
        GlobalStats.TakingInput = false;
    }

    [TestCleanup]
    public void RemoveTheScrapDialogsAndTips()
    {
        Game.Tick(); // a screen added waits for the next frame
        var screens = Game.Manager.Screens;
        for (int i = screens.Count - 1; i >= 0; --i)
            Game.Manager.RemoveScreen(screens[i]);
        ToolTip.Clear();
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void RightClickAt(GameScreen screen, Vector2 at)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            Update();
            MockInput.RightMouse = ButtonState.Pressed; // a click is the press
            Update();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.RightMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            Update();
        }
    }

    void PressKey(Keys key, System.Action handle)
    {
        try
        {
            MockInput.KeysDown.Add(key);
            Update();
            handle();
        }
        finally
        {
            MockInput.KeysDown.Clear();
            Update();
        }
    }

    // a scrappable building on the first free tile whose right-hand neighbor is free too
    PlanetGridSquare TileWithBuilding()
    {
        PlanetGridSquare tile = First.TilesList.First(t => t.Habitable && t.NoBuildingOnTile && t.X < 6
            && First.GetTileByCoordinates(t.X + 1, t.Y) is { NoBuildingOnTile: true, Biosphere: false });
        string name = ResourceManager.BuildingsDict.Values.First(b => b.Scrappable && !b.IsBiospheres).Name;
        tile.PlaceBuilding(ResourceManager.CreateBuilding(First, name), First);
        return tile;
    }

    static Rectangle IconRect(PlanetGridSquare tile)
        => new(tile.ClickRect.X + tile.ClickRect.Width / 2 - 32, tile.ClickRect.Y + tile.ClickRect.Height / 2 - 32, 64, 64);

    Building OfferedForScrap(ColonyScreen screen, Vector2 at)
    {
        RightClickAt(screen, at);
        Assert.IsTrue(screen.ClickedTroop, "the right-click is taken by the colony screen, so it does not close");
        return (Building)typeof(ColonyScreen).GetField("ToScrap", Private).GetValue(screen);
    }

    [TestMethod]
    public void ARightClickAnywhereOnABuildingsIconOffersToScrapIt()
    {
        PlanetGridSquare tile = TileWithBuilding();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        Rectangle icon = IconRect(tile);
        var lowerPart = new Vector2(tile.ClickRect.X + tile.ClickRect.Width / 2, icon.Y + 58);
        Assert.IsTrue(tile.ClickRect.HitTest(lowerPart), "setup: the lower part of the icon lies on its own tile");

        AssertEqual(tile.Building, OfferedForScrap(screen, lowerPart), "a right-click low on the icon offers the building for scrap");
    }

    [TestMethod]
    public void AnIconThatReachesIntoTheNextTileIsScrappedThere()
    {
        PlanetGridSquare tile = TileWithBuilding();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        Rectangle icon = IconRect(tile);
        var edge = new Vector2(icon.Right - 3, icon.Y + 32);
        if (tile.ClickRect.HitTest(edge))
            Assert.Inconclusive("the tiles are as wide as the icon at this screen size");

        AssertEqual(tile.Building, OfferedForScrap(screen, edge), "the part of the icon over the next tile still offers the building for scrap");
    }

    [TestMethod]
    public void WhereTwoIconsOverlapTheTileUnderTheCursorWins()
    {
        PlanetGridSquare left = TileWithBuilding();
        PlanetGridSquare right = First.GetTileByCoordinates(left.X + 1, left.Y);
        string name = ResourceManager.BuildingsDict.Values.First(b => b.Scrappable && !b.IsBiospheres).Name;
        right.PlaceBuilding(ResourceManager.CreateBuilding(First, name), First);
        Assert.IsTrue(First.TilesList.IndexOf(right) > First.TilesList.IndexOf(left), "setup: the right-hand icon is drawn on top of the left-hand one");
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        var overlap = new Vector2(IconRect(right).X + 1, IconRect(right).Y + 32);
        var rightStrip = new Vector2(right.ClickRect.X + 3, IconRect(right).Y + 32);
        if (!left.ClickRect.HitTest(overlap) || !IconRect(left).HitTest(overlap) || !IconRect(left).HitTest(rightStrip))
            Assert.Inconclusive("the tiles are as wide as the icon at this screen size");

        AssertEqual(left.Building, OfferedForScrap(screen, overlap), "on the left-hand tile its own building is offered, as its details show");
        AssertEqual(right.Building, OfferedForScrap(screen, rightStrip), "on the right-hand tile its own building, though the left-hand icon reaches over it");
    }

    [TestMethod]
    public void ABiosphereCornerUnderANeighborsIconScrapsTheBiospheres()
    {
        PlanetGridSquare left = TileWithBuilding();
        PlanetGridSquare right = First.GetTileByCoordinates(left.X + 1, left.Y);
        right.Biosphere = true;
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        var corner = new Vector2(right.ClickRect.X + 4, right.ClickRect.Y + 15);
        if (!IconRect(left).HitTest(corner))
            Assert.Inconclusive("the tiles are as wide as the icon at this screen size");

        RightClickAt(screen, corner);
        Assert.AreSame(right, typeof(ColonyScreen).GetField("BioToScrap", Private).GetValue(screen), "the biospheres in the corner are offered for scrap");
        Assert.IsNull(typeof(ColonyScreen).GetField("ToScrap", Private).GetValue(screen), "not the neighbor's building");
    }

    [TestMethod]
    public void AScrapConfirmedAfterTheBuildingFellPaysNothing()
    {
        PlanetGridSquare tile = TileWithBuilding();
        Building building = tile.Building;
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        AssertEqual(building, OfferedForScrap(screen, BuildingCenter(tile)), "setup: the building is offered for scrap");
        First.DestroyBuilding(building);
        First.ProdHere = 0f;

        typeof(ColonyScreen).GetMethod("ScrapAccepted", Private).Invoke(screen, null);
        Universe.InvokePendingSimThreadActions();
        AssertEqual(0f, First.ProdHere, "the building fell before the scrap was confirmed, so nothing is paid for it");
    }

    [TestMethod]
    public void AConfirmedScrapPaysHalfTheBuildingsCost()
    {
        PlanetGridSquare tile = TileWithBuilding();
        Building building = tile.Building;
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        AssertEqual(building, OfferedForScrap(screen, BuildingCenter(tile)), "setup: the building is offered for scrap");
        First.ProdHere = 0f;
        float half = building.ActualCost(Player) / 2f;
        AssertLessThan(half, First.Storage.Max, "setup: the colony has room for it");

        typeof(ColonyScreen).GetMethod("ScrapAccepted", Private).Invoke(screen, null);
        Assert.AreSame(building, tile.Building, "the scrap waits for the sim thread");
        Universe.InvokePendingSimThreadActions();
        AssertEqual(half, First.ProdHere, "half the building's cost goes to the colony's production storage");
        Assert.IsNull(tile.Building, "and the building is gone");
    }

    [TestMethod]
    public void ConfirmedBiospheresScrapLeavesTheTileUninhabitable()
    {
        PlanetGridSquare tile = TileWithBiospheres();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        RightClickAt(screen, BiosphereCorner(tile));
        Assert.AreSame(tile, typeof(ColonyScreen).GetField("BioToScrap", Private).GetValue(screen), "setup: the biospheres are offered for scrap");

        typeof(ColonyScreen).GetMethod("ScrapBioAccepted", Private).Invoke(screen, null);
        Assert.IsTrue(tile.Biosphere, "the scrap waits for the sim thread");
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(tile.Biosphere || tile.Habitable, "the biospheres are gone and the tile is uninhabitable again");
    }

    [TestMethod]
    public void BiospheresTerraformedAwayBeforeTheScrapIsConfirmedLeaveTheTileHabitable()
    {
        PlanetGridSquare tile = TileWithBiospheres();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        RightClickAt(screen, BiosphereCorner(tile));
        Assert.AreSame(tile, typeof(ColonyScreen).GetField("BioToScrap", Private).GetValue(screen), "setup: the biospheres are offered for scrap");
        First.MakeTileHabitable(tile);

        typeof(ColonyScreen).GetMethod("ScrapBioAccepted", Private).Invoke(screen, null);
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(tile.Habitable, "terraforming replaced the biospheres before the scrap was confirmed, so the tile stays habitable");
    }

    static Vector2 BuildingCenter(PlanetGridSquare tile) => new(tile.ClickRect.X + tile.ClickRect.Width / 2, tile.ClickRect.Y + tile.ClickRect.Height / 2);

    void StartGroundCombat()
    {
        Universe.NotificationManager ??= new NotificationManager(Universe.ScreenManager, Universe);
        Assert.IsTrue(ResourceManager.CreateTroop("Wyvern", Enemy).TryLandTroop(First), "setup: an enemy troop lands");
        First.SetInGroundCombat(Enemy);
        Assert.IsTrue(First.RecentCombat, "setup: the colony is in ground combat");
    }

    PlanetGridSquare TileWithBiospheres()
    {
        PlanetGridSquare tile = First.TilesList.First(t => t.Habitable && t.NoBuildingOnTile && !t.Biosphere);
        tile.Biosphere = true;
        return tile;
    }

    static Vector2 BiosphereCorner(PlanetGridSquare tile) => new(tile.ClickRect.X + 4, tile.ClickRect.Y + 4);

    [TestMethod]
    public void NothingIsOfferedForScrapDuringGroundCombat()
    {
        PlanetGridSquare tile = TileWithBuilding();
        PlanetGridSquare biospheres = TileWithBiospheres();
        StartGroundCombat();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        screen.GridTabsForTesting.SelectedIndex = ColonyScreen.ColonyTab;

        Assert.IsNull(OfferedForScrap(screen, BuildingCenter(tile)), "no building is offered for scrap while troops fight on the planet");
        RightClickAt(screen, BiosphereCorner(biospheres));
        Assert.IsTrue(screen.ClickedTroop, "the right-click on the biospheres is taken too, so the screen stays open");
        Assert.IsNull(typeof(ColonyScreen).GetField("BioToScrap", Private).GetValue(screen), "nor are the biospheres");
    }

    [TestMethod]
    [DataRow("captured")]
    [DataRow("wiped out")]
    [DataRow("fought over")]
    public void AScrapOfferedBeforeTheColonyWasLostOrFoughtOverLeavesItsBuildings(string colony)
    {
        PlanetGridSquare tile = TileWithBuilding();
        Building building = tile.Building;
        PlanetGridSquare biospheres = TileWithBiospheres();
        var screen = new ColonyScreen(Universe, First, Universe.EmpireUI);
        AssertEqual(building, OfferedForScrap(screen, BuildingCenter(tile)), "setup: the building is offered for scrap");
        RightClickAt(screen, BiosphereCorner(biospheres));
        Assert.AreSame(biospheres, typeof(ColonyScreen).GetField("BioToScrap", Private).GetValue(screen), "setup: so are the biospheres");

        if (colony == "fought over") StartGroundCombat();
        else First.SetOwner(colony == "captured" ? Enemy : null);
        First.ProdHere = 0f;
        typeof(ColonyScreen).GetMethod("ScrapAccepted", Private).Invoke(screen, null);
        typeof(ColonyScreen).GetMethod("ScrapBioAccepted", Private).Invoke(screen, null);
        Universe.InvokePendingSimThreadActions();

        Assert.AreSame(building, tile.Building, $"the colony was {colony} after the scrap was offered, so its building stands");
        AssertEqual(0f, First.ProdHere, "and nothing is paid for it");
        Assert.IsTrue(biospheres.Biosphere, "its biospheres stand too");
    }

    void OpenFromMap(Planet planet)
    {
        Universe.SnapViewColony(planet, combatView: false);
        Assert.IsTrue(Universe.LookingAtPlanet && Universe.workersPanel.P == planet, "setup: the planet view is open");
    }

    void Close()
    {
        PressKey(Keys.Escape, () => typeof(UniverseScreen).GetMethod("HandleInputLookingAtPlanet", Private).Invoke(Universe, new object[] { Universe.Input }));
        Assert.IsFalse(Universe.LookingAtPlanet, "setup: Escape closed the planet view");
    }

    void AssertCameraOver(Planet planet, string message)
    {
        AssertEqual(planet.Position.X, (float)Universe.CamDestination.X, message);
        AssertEqual(planet.Position.Y + 400f, (float)Universe.CamDestination.Y, message);
    }

    [TestMethod]
    public void AViewOpenedFromTheMapClosesWhereTheCameraWas()
    {
        Vector3d before = Universe.CamPos;
        OpenFromMap(First);
        Close();
        AssertEqual((float)before.X, (float)Universe.CamDestination.X, "the camera goes back to where it was");
        AssertEqual((float)before.Y, (float)Universe.CamDestination.Y, "the camera goes back to where it was");
    }

    [TestMethod]
    public void AViewMovedOnToTheNextColonyClosesOnIt()
    {
        OpenFromMap(First);
        PressKey(Keys.Right, () => Universe.workersPanel.HandleInput(Universe.Input));
        Assert.AreSame(Second, Universe.workersPanel.P, "setup: the right arrow moved the view on to the next colony");

        Close();
        AssertCameraOver(Second, "closing the view leaves the camera over the colony it showed");
    }

    [TestMethod]
    public void AViewOpenedFromTheColoniesListClosesOnTheColony()
    {
        var list = new EmpireManagementScreen(Universe, Universe.EmpireUI);
        var item = new ColoniesListItem(list, Second);
        typeof(EmpireManagementScreen).GetMethod("OnColonyListItemDoubleClicked", Private).Invoke(list, new object[] { item });
        Assert.IsTrue(Universe.LookingAtPlanet && Universe.workersPanel.P == Second, "setup: a double-click in the colonies list opened the colony");

        Close();
        AssertCameraOver(Second, "closing the view leaves the camera over that colony");
    }

    void MoveCamera(float seconds)
    {
        MethodInfo adjust = typeof(UniverseScreen).GetMethod("AdjustCamera", Private);
        for (float t = 0f; t < seconds; t += 1 / 60f)
            adjust.Invoke(Universe, new object[] { 1 / 60f });
    }

    void AssertCameraFollows(Planet planet, string message)
    {
        AssertEqual(1f, planet.Position.X, (float)Universe.CamPos.X, message);
        AssertEqual(1f, planet.Position.Y + 400f, (float)Universe.CamPos.Y, message);
    }

    [TestMethod]
    public void AnOpenPlanetViewKeepsTheCameraOverItsPlanetAsItOrbitsWhateverIsSelected()
    {
        OpenFromMap(First);
        MoveCamera(0.5f);
        First.Position += new Vector2(1500f, -800f);
        MoveCamera(0.05f);
        AssertCameraOver(First, "while the camera glides in, it glides to where the planet is now (3393)");
        MoveCamera(3f);
        AssertCameraFollows(First, "and once there the colony screen's camera stays over it");
        First.Position += new Vector2(3000f, -2000f);
        MoveCamera(2f);
        AssertCameraFollows(First, "as the planet moves along its orbit");
        Close();

        Universe.OpenCombatMenu(Second);
        MoveCamera(3f);
        Universe.ClearSelectedItems();
        Second.Position += new Vector2(-2500f, 1800f);
        MoveCamera(2f);
        AssertCameraFollows(Second, "the combat screen's camera follows its planet too, even with nothing selected");
    }

    void FollowAShip()
    {
        var ship = SpawnShip(Frigate, Player, new Vector2(50_000f));
        Universe.ShipInfoUIElement ??= new(new Rectangle(0, 0, 407, 242), Universe.ScreenManager, Universe);
        Universe.ViewToShip(ship);
        Assert.IsTrue(Universe.ViewingShip, "setup: the camera follows a ship");
    }

    [TestMethod]
    public void AViewMovedOnToTheNextColonyClosesOnItEvenWhenAShipWasFollowed()
    {
        FollowAShip();
        OpenFromMap(First);
        PressKey(Keys.Right, () => Universe.workersPanel.HandleInput(Universe.Input));
        Assert.AreSame(Second, Universe.workersPanel.P, "setup: the right arrow moved the view on to the next colony");

        Close();
        AssertCameraOver(Second, "closing the view leaves the camera over the colony it showed");
        Assert.IsFalse(Universe.ViewingShip, "rather than following the ship again");
    }

    [TestMethod]
    public void AViewOpenedFromTheMapWhileAShipWasFollowedFollowsItAgain()
    {
        FollowAShip();
        OpenFromMap(First);
        Close();
        Assert.IsTrue(Universe.ViewingShip, "closing the view follows the ship again");
    }
}
