using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Ships;
using static UnitTests.Troops.FieldSetup;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// The combat screen's assets panel, at the top left over the grid and over the field alike, with no bar, has three
/// tabs: Surface, our squads on the planet, Space, our squads in orbit that can land, and Bombers, our bombers that can
/// bomb it, each tab's title giving its count; it opens on Space when squads of ours are in orbit, else on Surface
/// (3395). A squad's row gives its name, its level and strength, and its ship's name on the Space tab (3396), and a
/// button, Launch on the surface and Land in space, in place of the double click, grayed out while the squad cannot
/// (3397). Land sends down a lone troop ship or a ship with no troop bays itself, as Land All does (3398). Under each
/// tab's list, inside its border, is its button for all: Launch All, Land All and Bombard All (3399). A bomber's row
/// has a Bombard button that turns to Cancel while it bombs the planet (3400). A Space row whose squad's craft the planet's
/// air defense would roll gives the squad's chance after its level in red, as its Land tooltip does, and Land All's tooltip
/// the chances of the squads listed (3705, 3736, 3737). On the planet of an empire we are not at war with, ally or not,
/// Land and Land All are grayed out, their tooltip saying where troops land (3924).
/// </summary>
[TestClass]
public class CombatAssetPanelTests : StarDriveTest
{
    const string BomberName = "Maggot Bomber mk1-a";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;
    readonly Planet EnemyPlanet;
    readonly Building Interceptor;

    public CombatAssetPanelTests()
    {
        LoadStarterShips(BomberName, Carrier);
        Interceptor = ResourceManager.GetBuildingTemplate("Gun Emplacement").Clone();
        Interceptor.Name = "TEST_Interceptor";
        ResourceManager.AddBuildingForTesting(Interceptor);
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip);
        UState.Objects.EnableParallelUpdate = false;
        Player.GetRelations(Enemy).TurnsAtWar = 5;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player, new Vector2(205_000), explored: true);
        EnemyPlanet = AddHomeWorldToEmpire(new Vector2(400_000), Enemy, new Vector2(405_000), explored: true);
        EnemyPlanet.HasSpacePort = false;
        GlobalStats.TakingInput = false;
    }

    [TestCleanup]
    public void RemoveTestBuildings() => ResourceManager.RemoveBuildingForTesting(Interceptor);

    void PutInterceptor(Planet planet, float chance)
    {
        Interceptor.InterceptChance = chance;
        PlanetGridSquare tile = EmptyTile(planet);
        tile.PlaceBuilding(ResourceManager.CreateBuilding(planet, Interceptor.Name), planet);
        AssertEqual(0.001f, chance, planet.InterceptChance, "setup: the planet's air defense");
    }

    Troop OnSurface(Planet planet, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop("Wyvern", owner);
        planet.AddTroop(troop);
        return troop;
    }

    Ship TroopShipOver(Planet planet)
    {
        Ship troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, planet.Position + new Vector2(planet.Radius + 1000, 0));
        ResourceManager.CreateTroop("Wyvern", Player).LandOnShip(troopShip);
        troopShip.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        return troopShip;
    }

    Ship BomberOver(Planet planet)
    {
        Ship bomber = SpawnShip(BomberName, Player, planet.Position + new Vector2(planet.Radius + 3000, 0));
        bomber.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        return bomber;
    }

    CombatScreen Open(Planet planet)
    {
        UState.Objects.Update(TestSimStep);
        UState.Objects.Update(TestSimStep);
        var screen = new CombatScreen(Universe, planet);
        Step(screen);
        return screen;
    }

    static void Step(CombatScreen screen)
    {
        for (int i = 0; i < 2; ++i)
            screen.Update(1f / 60f);
    }

    static void Refresh(CombatScreen screen)
    {
        screen.Update(1.1f);
        screen.Update(1f / 60f);
    }

    void InputUpdate() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void ClickAt(CombatScreen screen, Vector2 at, bool twice = false)
    {
        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            MockInput.MousePos = at;
            InputUpdate();
            for (int i = 0; i < (twice ? 2 : 1); ++i)
            {
                MockInput.LeftMouse = ButtonState.Pressed;
                InputUpdate();
                screen.HandleInput(Universe.Input);
                MockInput.LeftMouse = ButtonState.Released;
                InputUpdate();
                screen.HandleInput(Universe.Input);
            }
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            MockInput.MousePos = mouseBefore;
            InputUpdate();
        }
    }

    static CombatAssetListItem Row(CombatScreen screen, object asset)
    {
        var rows = screen.AssetListForTesting.AllEntries;
        for (int i = 0; i < rows.Count; ++i)
            if (rows[i].Asset == asset)
                return rows[i];
        return null;
    }

    static void ShowTab(CombatScreen screen, int tab)
    {
        screen.AssetPanelForTesting.SelectedIndex = tab;
        Step(screen);
    }

    [TestMethod]
    public void TheSurfaceTabListsOurSquadsOnThePlanetAndTheSpaceTabOurSquadsInOrbitEachTitleWithItsCount()
    {
        Troop first = OnSurface(Homeworld, Player);
        Troop second = OnSurface(Homeworld, Player);
        Ship troopShip = TroopShipOver(Homeworld);
        Assert.IsTrue(troopShip.GetOurFirstTroop(out Troop aboard), "setup: a squad aboard a troop ship in orbit");
        CombatScreen screen = Open(Homeworld);

        Submenu panel = screen.AssetPanelForTesting;
        Assert.AreEqual(3, panel.NumTabs, "the panel has three tabs");
        Assert.AreEqual($"{Localizer.Token(GameText.SquadsOnSurface)} (2)", panel.Tabs[CombatScreen.SurfaceTab].Title, "Surface first, with its count");
        Assert.AreEqual($"{Localizer.Token(GameText.SquadsInSpace)} (1)", panel.Tabs[CombatScreen.SpaceTab].Title, "then Space, with its count");
        Assert.AreEqual($"{Localizer.Token(GameText.SquadsTabBombers)} (0)", panel.Tabs[CombatScreen.BombersTab].Title, "then Bombers");

        Assert.AreEqual(CombatScreen.SpaceTab, panel.SelectedIndex, "with squads in orbit it opens on Space");
        var inSpace = (CombatSquadListItem)Row(screen, aboard);
        Assert.IsNotNull(inSpace, "the squad in orbit is on the Space tab");
        Assert.AreEqual(1, screen.AssetListForTesting.NumEntries, "and only it");
        Assert.AreEqual(troopShip.VanityName, inSpace.Note, "its row names its ship");
        Assert.AreEqual($"{Localizer.Token(GameText.Level)} {aboard.Level}   {Localizer.Token(GameText.Strength)} {aboard.Strength.String(1)}",
                        inSpace.Details, "and gives its level and strength");
        Assert.AreEqual(Localizer.Token(GameText.LandSquad), inSpace.Action.Text.Text, "and its button lands it");

        ShowTab(screen, CombatScreen.SurfaceTab);
        Assert.AreEqual(2, screen.AssetListForTesting.NumEntries, "the Surface tab lists both squads on the planet");
        var onSurface = (CombatSquadListItem)Row(screen, first);
        Assert.IsNotNull(onSurface, "the first squad");
        Assert.IsNotNull(Row(screen, second), "and the second");
        Assert.AreEqual("", onSurface.Note, "a squad on the ground has no ship");
        Assert.AreEqual(Localizer.Token(GameText.LaunchSquad), onSurface.Action.Text.Text, "and its button launches it");
    }

    [TestMethod]
    public void TheSurfaceTabLeavesOutOtherEmpiresSquads()
    {
        Troop ours = OnSurface(EnemyPlanet, Player);
        OnSurface(EnemyPlanet, Enemy);
        CombatScreen screen = Open(EnemyPlanet);
        Assert.AreEqual(1, screen.SurfaceItemsForTesting.Count, "only our squad is listed");
        Assert.AreEqual(ours, screen.SurfaceItemsForTesting[0].Troop, "the one we landed");
    }

    [TestMethod]
    public void WithNoSquadInOrbitThePanelOpensOnTheSurfaceTabAndKeepsTheTabThePlayerPicks()
    {
        OnSurface(Homeworld, Player);
        CombatScreen screen = Open(Homeworld);
        Assert.AreEqual(CombatScreen.SurfaceTab, screen.AssetPanelForTesting.SelectedIndex, "no squad in orbit: Surface");

        TroopShipOver(Homeworld);
        UState.Objects.Update(TestSimStep);
        Refresh(screen);
        Assert.AreEqual(1, screen.SpaceItemsForTesting.Count, "setup: a squad comes into orbit");
        Assert.AreEqual(CombatScreen.SurfaceTab, screen.AssetPanelForTesting.SelectedIndex, "the tab stays where it was");
    }

    [TestMethod]
    public void EachTabsButtonForAllStandsUnderItsListInsideItsBorderAndOnlyOnItsTab()
    {
        OnSurface(Homeworld, Player);
        CombatScreen screen = Open(Homeworld);
        Submenu panel = screen.AssetPanelForTesting;
        var list = screen.AssetListForTesting;
        string[] names = { "Launch All", "Land All", "Bombard All" };
        for (int tab = 0; tab < 3; ++tab)
        {
            ShowTab(screen, tab);
            UIButton button = screen.TabButtonForTesting(tab);
            Assert.IsTrue(button.Visible, $"{names[tab]} shows on its tab");
            for (int other = 0; other < 3; ++other)
                if (other != tab)
                    Assert.IsFalse(screen.TabButtonForTesting(other).Visible, $"and {names[other]} does not");
            Assert.IsTrue(button.Y >= list.Bottom, $"{names[tab]} stands under the list");
            Assert.IsTrue(panel.ClientArea.X <= button.X && button.Right <= panel.ClientArea.Right
                          && button.Bottom <= panel.ClientArea.Bottom, $"{names[tab]} is inside the tab's border");
        }
    }

    [TestMethod]
    public void TheListHoldsFiveRowsOnScreensUpTo1200HighAndSevenOnTallerOnes()
    {
        Assert.AreEqual(5, CombatScreen.RowsFor(1050), "five rows at 1680 x 1050");
        Assert.AreEqual(5, CombatScreen.RowsFor(1080), "and at 1920 x 1080");
        Assert.AreEqual(7, CombatScreen.RowsFor(1440), "seven at 2560 x 1440");

        CombatScreen screen = Open(Homeworld);
        float row = CombatScreen.RowHeight + screen.AssetListForTesting.ItemPadding.Y;
        float housing = screen.AssetListForTesting.ItemsHousing.H;
        int rows = CombatScreen.RowsFor(screen.ScreenHeight);
        Assert.IsTrue(housing >= rows * row && housing < (rows + 1) * row,
                      $"the list has room for {rows} rows and no more: {housing} px at {row} px a row");
    }

    [TestMethod]
    public void OverTheFieldAnArrowFoldsThePanelToItsTabsAndTheOtherArrowOrATabOpensIt()
    {
        OnSurface(Homeworld, Player);
        CombatScreen screen = Open(Homeworld);
        Submenu panel = screen.AssetPanelForTesting;
        float open = panel.Height;
        RectF openList = screen.AssetListForTesting.RectF;
        Assert.IsTrue(screen.AssetListForTesting.Visible, "setup: the list shows our squad");
        Assert.IsFalse(screen.FoldButtonForTesting.Visible || screen.UnfoldButtonForTesting.Visible, "on the grid there is no arrow");

        screen.ZoomedTile.Open();
        Step(screen);
        Assert.IsTrue(screen.ShowsField, "setup: the field is open");
        Assert.IsTrue(screen.FoldButtonForTesting.Visible, "over the field an arrow folds the panel");
        Assert.IsTrue(panel.Rect.HitTest(screen.FoldButtonForTesting.Center), "on the panel's tab row");

        ClickAt(screen, screen.FoldButtonForTesting.Center);
        Assert.AreEqual(CombatScreen.FoldedHeight, panel.Height, 0.01f, "a click folds it to its tabs");
        Assert.IsFalse(screen.AssetListForTesting.Visible, "its list hidden");
        Assert.IsFalse(screen.TabButtonForTesting(panel.SelectedIndex).Visible, "and its button for all");
        Assert.IsTrue(screen.UnfoldButtonForTesting.Visible && !screen.FoldButtonForTesting.Visible, "the other arrow opens it");

        ClickAt(screen, screen.UnfoldButtonForTesting.Center);
        Assert.AreEqual(open, panel.Height, 0.01f, "which it does");
        Assert.IsTrue(screen.TabButtonForTesting(panel.SelectedIndex).Visible, "with its button for all");
        Step(screen);
        Assert.AreEqual(openList, screen.AssetListForTesting.RectF, "and its list at its full size again");

        ClickAt(screen, screen.FoldButtonForTesting.Center);
        int other = panel.SelectedIndex == CombatScreen.BombersTab ? CombatScreen.SpaceTab : CombatScreen.BombersTab;
        ClickAt(screen, panel.Tabs[other].Rect.Center);
        Assert.AreEqual(other, panel.SelectedIndex, "a click on another tab picks it");
        Assert.AreEqual(open, panel.Height, 0.01f, "and opens the panel");
        Step(screen);
        Assert.AreEqual(openList, screen.AssetListForTesting.RectF, "its list at its full size");

        ClickAt(screen, screen.FoldButtonForTesting.Center);
        screen.ZoomedTile.Close();
        Step(screen);
        Assert.AreEqual(open, panel.Height, 0.01f, "back on the grid the panel is open");
        Assert.AreEqual(openList, screen.AssetListForTesting.RectF, "its list at its full size");
        Assert.IsFalse(screen.FoldButtonForTesting.Visible || screen.UnfoldButtonForTesting.Visible, "with no arrow");
        screen.ZoomedTile.Open();
        Step(screen);
        Assert.AreEqual(CombatScreen.FoldedHeight, panel.Height, 0.01f, "and over the field again it is folded as it was left");
    }

    [TestMethod]
    public void TheLaunchButtonLaunchesItsSquadAndIsGrayedOutWhileItCannotLaunch()
    {
        Troop troop = OnSurface(Homeworld, Player);
        troop.LandedThisTurn = true;
        CombatScreen screen = Open(Homeworld);
        CombatAssetListItem row = Row(screen, troop);
        Assert.IsNotNull(row, "setup: the squad's row");
        Assert.IsFalse(row.Action.Enabled, "a squad that landed this turn cannot launch: its button is grayed out");
        Assert.IsTrue(row.Action.Visible, "but stays in place");

        troop.LandedThisTurn = false;
        Step(screen);
        Assert.IsTrue(row.Action.Enabled, "once it can launch, the button takes a click");
        Assert.IsTrue(screen.AssetPanelForTesting.Rect.HitTest(row.Action.Center), "setup: the button is in the panel");

        ClickAt(screen, row.Action.Center);
        Assert.IsNull(Row(screen, troop), "a click takes the row off the list at once");
        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(troop), "and the squad leaves the planet");
        Assert.IsNotNull(troop.HostShip, "aboard a troop ship");
    }

    [TestMethod]
    public void TheLandButtonSendsDownALoneTroopShipAndIsGrayedOutDuringTheWarmup()
    {
        Ship troopShip = TroopShipOver(EnemyPlanet);
        troopShip.GetOurFirstTroop(out Troop troop);
        Player.GetRelations(Enemy).TurnsAtWar = 2;
        CombatScreen screen = Open(EnemyPlanet);
        CombatAssetListItem row = Row(screen, troop);
        Assert.IsNotNull(row, "setup: the squad in orbit has its row");
        Assert.IsFalse(row.Action.Enabled, "in a war less than 5 turns old it cannot land: the button is grayed out");

        Player.GetRelations(Enemy).TurnsAtWar = 5;
        Step(screen);
        Assert.IsTrue(row.Action.Enabled, "after the warmup it can");
        ClickAt(screen, row.Action.Center);
        Assert.AreEqual(AIState.AssaultPlanet, troopShip.AI.State, "a lone troop ship has no bay to launch a shuttle from, so it goes down itself");
        Assert.AreEqual(EnemyPlanet, troopShip.AI.OrderQueue.PeekFirst?.TargetPlanet, "to the planet on the screen");
        Assert.IsNull(Row(screen, troop), "and its row leaves the list");
    }

    [TestMethod]
    public void TheLandButtonIsGrayedOutWhileThePlanetHasNoRoomForAnotherSquad()
    {
        Ship troopShip = TroopShipOver(Homeworld);
        troopShip.GetOurFirstTroop(out Troop troop);
        CombatScreen screen = Open(Homeworld);
        CombatAssetListItem row = Row(screen, troop);
        Assert.IsTrue(row.Action.Enabled, "setup: the squad can land");

        while (Homeworld.RoomForSquads(Player) > 0)
            OnSurface(Homeworld, Player);
        Step(screen);
        Assert.IsFalse(row.Action.Enabled, "with no room left for another of our squads it cannot");
    }

    void WoundBelowItsShare(Troop troop)
    {
        float share = Player.FallBackShare(troop, defending: false) - 0.05f;
        foreach (TroopUnit unit in troop.Units)
            unit.HP = troop.UnitMaxHP * share;
        Assert.IsTrue(troop.BelowFallBackShare(defending: false), "setup: the squad is below its Attacking share");
    }

    [TestMethod]
    public void TheLandButtonIsGrayedOutForASquadBelowItsAttackingShareOverAnEnemyPlanetButNotOverOurOwn()
    {
        Ship troopShip = TroopShipOver(EnemyPlanet);
        troopShip.GetOurFirstTroop(out Troop troop);
        WoundBelowItsShare(troop);
        CombatScreen screen = Open(EnemyPlanet);
        CombatAssetListItem row = Row(screen, troop);
        Assert.IsNotNull(row, "setup: the squad in orbit has its row");
        Assert.IsFalse(row.Action.Enabled, "below its Attacking share it cannot land as an attacker: the button is grayed out");

        troopShip.Position = Homeworld.Position + new Vector2(Homeworld.Radius + 1000, 0);
        CombatScreen ours = Open(Homeworld);
        Assert.IsTrue(Row(ours, troop).Action.Enabled, "over our own planet it may land");
    }

    [TestMethod]
    public void LandAllSendsOnlyTheSquadsThatMayLandAndCountsOnlyThem()
    {
        Ship healthy = TroopShipOver(EnemyPlanet);
        Ship wounded = TroopShipOver(EnemyPlanet);
        wounded.GetOurFirstTroop(out Troop woundedTroop);
        WoundBelowItsShare(woundedTroop);
        CombatScreen screen = Open(EnemyPlanet);
        UIButton landAll = screen.TabButtonForTesting(CombatScreen.SpaceTab);
        Assert.IsTrue(landAll.Text.Text.Contains("(1)"), $"Land All counts only the squad that may land, got '{landAll.Text.Text}'");

        ShowTab(screen, CombatScreen.SpaceTab);
        ClickAt(screen, landAll.Center);

        Assert.AreEqual(AIState.AssaultPlanet, healthy.AI.State, "the squad that may land goes down");
        Assert.AreNotEqual(AIState.AssaultPlanet, wounded.AI.State, "the wounded one is skipped");
        Assert.IsNotNull(Row(screen, woundedTroop), "and keeps its row");

        Refresh(screen);
        Assert.IsFalse(landAll.Enabled, "with only the wounded squad left in orbit Land All is grayed out");
    }

    [TestMethod]
    public void OnAnAllysPlanetLandAndLandAllAreGrayedOutAndSayWhereTroopsLand()
    {
        TroopShipOver(EnemyPlanet).GetOurFirstTroop(out Troop troop);
        CombatScreen atWar = Open(EnemyPlanet);
        Assert.IsTrue(Row(atWar, troop).Action.Enabled, "setup: at war the squad can land");
        Assert.IsTrue(atWar.TabButtonForTesting(CombatScreen.SpaceTab).Enabled, "setup: and so can Land All");

        Enemy.AI.EndWarFromEvent(Player);
        Player.SignAllianceWith(Enemy);
        Assert.IsTrue(Player.IsAlliedWith(Enemy), "setup: an ally");
        CombatScreen allied = Open(EnemyPlanet);
        CombatAssetListItem row = Row(allied, troop);
        Assert.IsNotNull(row, "the squad in orbit keeps its row");
        Assert.IsFalse(row.Action.Enabled, "no craft lands on an ally's planet, so Land is grayed out (3924)");
        var whereTroopsLand = new LocalizedText(GameText.TroopsLandOnlyWhereAtWar);
        Assert.AreEqual(whereTroopsLand, row.Action.Tooltip, "and its tooltip says where troops land");
        UIButton landAll = allied.TabButtonForTesting(CombatScreen.SpaceTab);
        ShowTab(allied, CombatScreen.SpaceTab);
        Assert.IsTrue(landAll.Visible && !landAll.Enabled, "Land All is grayed out too");
        Assert.AreEqual(whereTroopsLand, landAll.Tooltip, "with the same tooltip");

        Vector2 mouseBefore = MockInput.MousePos;
        try
        {
            ToolTip.Clear();
            MockInput.MousePos = landAll.Center;
            InputUpdate();
            allied.HandleInput(Universe.Input);
            Assert.AreEqual(1, ToolTip.ActiveTipCount, "which shows while it is grayed out");
        }
        finally
        {
            ToolTip.Clear();
            MockInput.MousePos = mouseBefore;
            InputUpdate();
        }
    }

    static string ChanceLine(string percent) => $"{Localizer.Token(GameText.InterceptChance)}: {percent}%";

    static string Percent(Planet planet, Troop troop) => AirDefense.ChanceAgainst(planet, troop, troop.HostShip).String(0);

    [TestMethod]
    public void ASpaceRowGivesItsSquadsInterceptChanceAfterItsLevelOnlyWhereItsCraftWouldBeRolled()
    {
        PutInterceptor(EnemyPlanet, 30f);
        PutInterceptor(Homeworld, 30f);
        Ship troopShip = TroopShipOver(EnemyPlanet);
        troopShip.GetOurFirstTroop(out Troop troop);
        troop.Level = 0;
        float fresh = AirDefense.ChanceAgainst(EnemyPlanet, troop, troopShip);
        troop.Level = 2;
        Assert.IsTrue(AirDefense.ChanceAgainst(EnemyPlanet, troop, troopShip) < fresh, "setup: its level cuts the chance");
        string percent = Percent(EnemyPlanet, troop);

        CombatScreen screen = Open(EnemyPlanet);
        CombatAssetListItem row = Row(screen, troop);
        Assert.AreEqual($"{Localizer.Token(GameText.InterceptChance)} {percent}%", row.Warning, "the row gives the squad's chance");
        Assert.IsTrue(row.Action.Tooltip.Text.EndsWith(ChanceLine(percent)), $"and so does its Land tooltip, got '{row.Action.Tooltip.Text}'");

        troopShip.Position = Homeworld.Position + new Vector2(Homeworld.Radius + 1000, 0);
        CombatScreen ours = Open(Homeworld);
        CombatAssetListItem ourRow = Row(ours, troop);
        Assert.AreEqual("", ourRow.Warning, "over our own planet its craft is never rolled");
        Assert.AreEqual(new LocalizedText(GameText.LandSquadTip), ourRow.Action.Tooltip, "and the tooltip is the plain one");
        Assert.AreEqual(new LocalizedText(GameText.LandAllTroopsListedIn), ours.TabButtonForTesting(CombatScreen.SpaceTab).Tooltip,
                        "as is Land All's");
    }

    [TestMethod]
    public void ACarriersRowGivesTheChanceOfTheShuttleItsSquadWouldLandIn()
    {
        PutInterceptor(EnemyPlanet, 30f);
        Ship carrier = SpawnShip(Carrier, Player, EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 1000, 0));
        carrier.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        carrier.KillAllTroops();
        foreach (ShipModule bay in carrier.Carrier.AllActiveTroopBays)
            bay.HangarTimer = 0f;
        Troop troop = ResourceManager.CreateTroop("Wyvern", Player);
        troop.LandOnShip(carrier);
        Assert.IsTrue(carrier.Carrier.HasActiveTroopBays, "setup: the carrier lands its squads in assault shuttles");

        CombatScreen screen = Open(EnemyPlanet);
        CombatAssetListItem row = Row(screen, troop);
        Assert.AreEqual($"{Localizer.Token(GameText.InterceptChance)} {Percent(EnemyPlanet, troop)}%", row.Warning,
                        "its shuttle would be rolled");
    }

    [TestMethod]
    public void LandAllsTooltipGivesTheChancesOfTheSquadsListedAndKeepsItsCodexEntry()
    {
        PutInterceptor(EnemyPlanet, 30f);
        TroopShipOver(EnemyPlanet).GetOurFirstTroop(out Troop rookie);
        CombatScreen screen = Open(EnemyPlanet);
        UIButton landAll = screen.TabButtonForTesting(CombatScreen.SpaceTab);
        string most = Percent(EnemyPlanet, rookie);
        Assert.IsTrue(landAll.Tooltip.Text.EndsWith(ChanceLine(most)), $"one squad, one chance, got '{landAll.Tooltip.Text}'");

        TroopShipOver(EnemyPlanet).GetOurFirstTroop(out Troop veteran);
        veteran.Level = 4;
        string least = Percent(EnemyPlanet, veteran);
        Assert.AreNotEqual(most, least, "setup: the veteran's level cuts its chance");
        UState.Objects.Update(TestSimStep);
        Refresh(screen);
        Assert.IsTrue(landAll.Tooltip.Text.EndsWith(ChanceLine($"{least}-{most}")), $"squads of different levels, the range, got '{landAll.Tooltip.Text}'");

        string entry = Ship_Game.Codex.CodexHooks.Find(GameText.LandAllTroopsListedIn);
        Assert.IsNotNull(entry, "setup: Land All's tooltip has a Codex entry");
        Assert.AreEqual(entry, Ship_Game.Codex.CodexHooks.Find(landAll.Tooltip), "it keeps it");
    }

    [TestMethod]
    public void ACarrierListsItsSquadsThatMayLandFirst()
    {
        Ship carrier = SpawnShip(Carrier, Player, EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 1000, 0));
        carrier.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        carrier.KillAllTroops();
        ShipModule[] bays = carrier.Carrier.AllActiveTroopBays;
        foreach (ShipModule bay in bays)
        {
            bay.HangarTimer = 0f;
            Troop wounded = ResourceManager.CreateTroop("Wyvern", Player);
            wounded.LandOnShip(carrier);
            WoundBelowItsShare(wounded);
        }
        Troop healthy = ResourceManager.CreateTroop("Wyvern", Player);
        healthy.LandOnShip(carrier);
        AssertGreaterThan(bays.Length, 0, "setup: the carrier's bays launch as many squads as they are, the wounded first aboard");

        CombatScreen screen = Open(EnemyPlanet);

        CombatAssetListItem row = Row(screen, healthy);
        Assert.IsNotNull(row, "the squad that may land is listed though it is last aboard");
        Assert.IsTrue(row.Action.Enabled, "and can land");
        UIButton landAll = screen.TabButtonForTesting(CombatScreen.SpaceTab);
        Assert.IsTrue(landAll.Enabled && landAll.Text.Text.Contains("(1)"), $"Land All counts it, got '{landAll.Text.Text}'");
    }

    [TestMethod]
    public void AtOurColonyWithASpacePortTheLandButtonBringsTheSquadDownAtOnce()
    {
        Ship troopShip = TroopShipOver(Homeworld);
        troopShip.GetOurFirstTroop(out Troop troop);
        Assert.IsTrue(Homeworld.HasSpacePort, "setup: our homeworld has a space port");
        CombatScreen screen = Open(Homeworld);
        CombatAssetListItem row = Row(screen, troop);

        ClickAt(screen, row.Action.Center);
        Universe.InvokePendingSimThreadActions();
        Assert.IsTrue(Homeworld.Troops.Contains(troop), "the squad lands through the port");
    }

    [TestMethod]
    public void ADoubleClickOnARowNoLongerLandsItsSquadAndARowIsNotDraggedOutOfTheList()
    {
        Ship troopShip = TroopShipOver(EnemyPlanet);
        troopShip.GetOurFirstTroop(out Troop troop);
        CombatScreen screen = Open(EnemyPlanet);
        CombatAssetListItem row = Row(screen, troop);

        ClickAt(screen, new Vector2(row.X + row.Height + 10f, row.CenterY), twice: true);
        Assert.AreNotEqual(AIState.AssaultPlanet, troopShip.AI.State, "the row's button lands a squad, a double click on the row does not");
        Assert.IsNotNull(Row(screen, troop), "it stays on the list");
        Assert.IsFalse(screen.AssetListForTesting.EnableDragOutEvents, "nor is a row dragged out of the list");
    }

    [TestMethod]
    public void TheBombersTabListsOurBombersAtAnotherEmpiresPlanetEachWithABombardButtonThatTurnsToCancel()
    {
        Ship bomber = BomberOver(EnemyPlanet);
        CombatScreen screen = Open(EnemyPlanet);
        ShowTab(screen, CombatScreen.BombersTab);
        var row = (CombatBomberListItem)Row(screen, bomber);
        Assert.IsNotNull(row, "our bomber near the planet is listed");
        Assert.AreEqual(bomber.VanityName, row.Title, "by its name");
        Assert.AreEqual(Localizer.Token(GameText.Bombard), row.Action.Text.Text, "with a Bombard button");
        Assert.IsTrue(screen.TabButtonForTesting(CombatScreen.BombersTab).Enabled, "and Bombard All takes a click");

        ClickAt(screen, row.Action.Center);
        Assert.IsTrue(screen.IsBombing(bomber), "the button orders it to bomb the planet");
        Step(screen);
        Assert.AreEqual(Localizer.Token(GameText.Cancel), row.Action.Text.Text, "while it does, the button reads Cancel");
        StringAssert.Contains(row.Details, Localizer.Token(GameText.Bombarding), "and its row says it is bombarding");

        ClickAt(screen, row.Action.Center);
        Assert.IsFalse(screen.IsBombing(bomber), "Cancel calls it off");
        Step(screen);
        Assert.AreEqual(Localizer.Token(GameText.Bombard), row.Action.Text.Text, "and the button reads Bombard again");
    }

    [TestMethod]
    public void AtOurOwnPlanetNoBomberIsListedAndBombardAllIsGrayedOut()
    {
        BomberOver(Homeworld);
        CombatScreen screen = Open(Homeworld);
        ShowTab(screen, CombatScreen.BombersTab);
        Assert.AreEqual(0, screen.BomberItemsForTesting.Count, "our own planet is not ours to bomb");
        Assert.IsFalse(screen.TabButtonForTesting(CombatScreen.BombersTab).Enabled, "Bombard All is grayed out");
        Assert.IsTrue(screen.TabButtonForTesting(CombatScreen.BombersTab).Visible, "but stays in place");
    }
}
