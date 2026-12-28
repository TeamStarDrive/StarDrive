using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Graphics;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.UI;

/// <summary>
/// The soldiers in the field view. Each living soldier is drawn where the fight put him, back to front, at his troop
/// type's draw size; at peace a squad stands scattered where a fight would start it, the owner's side in front of the
/// combat buildings and the others past the staging area. A unit faces its target, or the enemy's side without one. It
/// shows its troop's idle frames while it fires as at any other time, here and on the combat screen's grid, the shots
/// showing the firing (3326); on the grid a squad cycles through its idle frames and no further. A health bar in its
/// empire's color shows how hurt it is once it has lost HP, and a shield bar under it once its shield is not full, neither
/// at full (3526); in a fight a combat building that has lost HP shows a health bar under it too (3527). Every living unit has a black outline, its sprite drawn in black 1 px off on
/// each of the four diagonals behind it (3306). An event's building, or a crashed
/// ship's wreck, stands at its tile's spot on the battlefield; a wreck on a combat building stands in that building's
/// place among the combat buildings, at peace and in a fight, and at its tile's spot on a planet with no owner, which
/// has no combat buildings on its field (3302, 3303, 3312).
/// </summary>
[TestClass]
public class ZoomedTileUnitsTests : StarDriveTest
{
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;

    public ZoomedTileUnitsTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Screen = new CombatScreen(Universe, Homeworld);
    }

    Troop Place(string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    [TestMethod]
    public void EachLivingUnitIsDrawnWhereTheFightPutItBackToFrontWithTheStandingBuildings()
    {
        AddUnarmedCombatBuildings(Homeworld, 4);
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");
        float[] ys = { 80f, 10f, 66f, 116f, 42f, 24f, 94f, 54f, 104f, 4f };
        for (int u = 0; u < invaders.Units.Count; ++u)
        {
            float lift = u < ys.Length ? 0f : 0.5f;
            invaders.Units[u].X = 60f + u;
            invaders.Units[u].Y = ys[u % ys.Length] + lift;
            defenders.Units[u].X = 140f - u;
            defenders.Units[u].Y = ys[ys.Length - 1 - u % ys.Length] + 1f + lift;
        }
        TroopUnit dead = defenders.Units[2];
        dead.HP = 0f;

        View.CollectFigures(fighting: true);
        Assert.AreEqual(23, View.Figures.Count, "every living soldier of both squads of 12, and not the dead one");
        for (int i = 0; i < View.Figures.Count; ++i)
        {
            ZoomedTileView.Figure figure = View.Figures[i];
            Assert.AreNotSame(dead, figure.Unit, "the dead unit is left out");
            Assert.AreEqual(figure.Unit.X, figure.X, "at the unit's own place across the field");
            Assert.AreEqual(figure.Unit.Y, figure.Y, "and in depth");
            Assert.AreSame(figure.Unit.X < 100f ? invaders : defenders, figure.Troop, "with its own squad");
            if (i > 0)
                Assert.IsTrue(View.Figures[i - 1].Y <= figure.Y, "drawn back to front");
        }

        int standing = 0;
        foreach (Building b in Homeworld.Buildings)
            if (GroundFight.StandsInFight(b))
                ++standing;
        Assert.IsTrue(standing > 1, "setup: combat buildings stand");
        AssertEqual(standing, View.Standing.Count, "every standing combat building is drawn");
        for (int i = 1; i < View.Standing.Count; ++i)
            Assert.IsTrue(View.Standing[i - 1].Y <= View.Standing[i].Y, "back to front");
    }

    static bool White(XnaColor c) => c.R >= 250 && c.G >= 250 && c.B >= 250;
    static bool Darkened(XnaColor c) => c.R <= 200 && c.G <= 200 && c.B <= 200;

    static bool NextToTheUnit(XnaColor[] bare, int width, int x, int y)
    {
        for (int dy = -1; dy <= 1; ++dy)
            for (int dx = -1; dx <= 1; ++dx)
                if (!White(bare[(y + dy) * width + x + dx]))
                    return true;
        return false;
    }

    [TestMethod]
    public void EveryLivingUnitIsOutlinedInBlackOnePixelOutOnEachDiagonal()
    {
        Place("Space Marine", Player);
        View.CollectFigures(fighting: false);
        ZoomedTileView.Figure figure = View.Figures[0];
        Troop troop = figure.Troop;
        int width = Screen.ScreenWidth;
        int height = Screen.ScreenHeight;
        XnaColor[] drawn = RenderSprites(width, height, batch => View.DrawUnit(batch, figure, fighting: false, clock: 0.0));

        SubTexture frame = troop.UnitFrame(Homeworld.Universe, ZoomedTileView.IdleShare(0.0, figure.Order));
        float zoom = ZoomedTileView.FrameSize * View.UnitSizeAt(troop, figure.Y) / ZoomedTileView.FramePixels;
        bool right = View.FacesRight(troop, figure.Unit, figure.X, fighting: false);
        Vector2 feet = View.FieldToScreen(figure.X, figure.Y);
        XnaVector2 at = ZoomedTileView.FrameCorner(frame, feet, zoom, right);
        XnaColor? paint = troop.SquadColor;
        XnaColor[] bare = RenderSprites(width, height, batch => ZoomedTileView.DrawPainted(batch, frame,
            paint != null ? troop.PaintOf(Homeworld.Universe, frame) : null, paint, at, 1f, 0f, XnaVector2.Zero, zoom,
            right ? SpriteEffects.None : SpriteEffects.FlipHorizontally));

        int outline = 0;
        int upperLeft = 0;
        int lowerRight = 0;
        int bottom = Math.Min(height - 1, (int)feet.Y);
        for (int y = 1; y < bottom; ++y)
        {
            for (int x = 1; x < width - 1; ++x)
            {
                XnaColor c = drawn[y * width + x];
                if (!White(bare[y * width + x]) || !Darkened(c))
                    continue;
                ++outline;
                Assert.IsTrue(NextToTheUnit(bare, width, x, y), $"the black at ({x},{y}) is only right around the unit");
                Assert.IsTrue(Math.Abs(c.R - c.G) <= 12 && Math.Abs(c.G - c.B) <= 12,
                              $"the outline at ({x},{y}) is black, gray where the unit's edge is soft, not a color: {c}");
                if (!White(bare[(y + 1) * width + x + 1]))
                    ++upperLeft;
                if (!White(bare[(y - 1) * width + x - 1]))
                    ++lowerRight;
            }
        }
        Assert.IsTrue(outline >= 20, $"the unit is outlined in black: {outline} pixels around it");
        Assert.IsTrue(upperLeft >= 5 && lowerRight >= 5,
                      $"on every side, not a shadow on one: {upperLeft} pixels up and left of its edge, {lowerRight} down and right");
    }

    [TestMethod]
    public void AnEventsBuildingOrAWreckStandsAtItsTilesSpotAndAWreckOnACombatBuildingInThatBuildingsPlace()
    {
        PlanetGridSquare corner = Homeworld.TilesList.First(t => t.X == 0 && t.Y == 0);
        Assert.AreEqual(GroundFight.StagingWidth + 150f / 14f, GroundField.TileSpot(corner).X, 0.001f,
                        "the first column's spot is at the battlefield's left");
        Assert.AreEqual(12f, GroundField.TileSpot(corner).Y, 0.001f, "the first row's at its back");
        PlanetGridSquare last = Homeworld.TilesList.First(t => t.X == 6 && t.Y == 4);
        Assert.AreEqual(GroundFight.StagingWidth + 150f * 13f / 14f, GroundField.TileSpot(last).X, 0.001f,
                        "the tiles spread over the battlefield's left three quarters, clear of the combat buildings' quarter");
        Assert.AreEqual(108f, GroundField.TileSpot(last).Y, 0.001f, "and over its whole depth");

        PlanetGridSquare ruins = PlaceBuilding(Homeworld, EmptyTile(Homeworld));
        ruins.Building.EventTriggerUID = "TEST_Ruins";
        PlanetGridSquare wreck = EmptyTile(Homeworld);
        wreck.CrashShip(Enemy, "TEST_Spearhead mk1-a", "Wyvern", numTroopsSurvived: 0, Homeworld, shipSize: 100);
        Assert.IsTrue(wreck.IsCrashSiteActive, "setup: a ship crashed on an empty tile");
        AddUnarmedCombatBuildings(Homeworld, 1);
        PlanetGridSquare onBuilding = Homeworld.TilesList.Last(t => GroundFight.StandsInFight(t.Building) && t.CanCrashHere);
        onBuilding.CrashShip(Enemy, "TEST_Spearhead mk1-a", "Wyvern", numTroopsSurvived: 0, Homeworld, shipSize: 100);
        Assert.IsTrue(onBuilding.IsCrashSiteActive, "setup: a ship crashed on a combat building");

        View.CollectFigures(fighting: false);
        foreach (PlanetGridSquare tile in new[] { ruins, wreck })
        {
            ZoomedTileView.StandingBuilding drawn = View.Standing.First(s => s.Building == tile.Building);
            Assert.AreEqual(GroundField.TileSpot(tile), new Vector2(drawn.X, drawn.Y), "at its tile's spot on the battlefield");
            Assert.IsFalse(drawn.InBlock || drawn.Pad, "not among the combat buildings, and on no pad");
        }

        var buildings = new Array<Building>();
        var spots = new Array<Vector2>();
        GroundField.Layout(Homeworld, buildings, spots);
        int place = buildings.IndexOfRef(onBuilding.Building);
        Assert.IsTrue(place >= 0, "the wreck on the combat building is among the combat buildings");
        ZoomedTileView.StandingBuilding inBlock = View.Standing.First(s => s.Building == onBuilding.Building);
        Assert.AreEqual(spots[place], new Vector2(inBlock.X, inBlock.Y), "drawn in that building's place");
        Assert.IsTrue(inBlock.InBlock && !inBlock.Pad, "among the combat buildings, on no pad");
        AssertEqual(1, View.Standing.Count(s => s.Building == onBuilding.Building), "and only there");

        Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight, with the combat buildings at their spots");
        View.CollectFigures(fighting: true);
        inBlock = View.Standing.First(s => s.Building == onBuilding.Building);
        Assert.AreEqual(new Vector2(onBuilding.Building.FieldX, onBuilding.Building.FieldY), new Vector2(inBlock.X, inBlock.Y),
                        "in a fight the wreck stands where the fight placed it among the combat buildings");
        Assert.IsTrue(inBlock.InBlock && !inBlock.Pad, "still on no pad");
        ZoomedTileView.StandingBuilding ruinsInFight = View.Standing.First(s => s.Building == ruins.Building);
        Assert.AreEqual(GroundField.TileSpot(ruins), new Vector2(ruinsInFight.X, ruinsInFight.Y), "and the event's building at its tile's spot");
    }

    [TestMethod]
    public void OnAPlanetWithNoOwnerAWreckFromACombatBuildingStandsAtItsTilesSpot()
    {
        AddUnarmedCombatBuildings(Homeworld, 1);
        PlanetGridSquare onBuilding = Homeworld.TilesList.Last(t => GroundFight.StandsInFight(t.Building) && t.CanCrashHere);
        onBuilding.CrashShip(Enemy, "TEST_Spearhead mk1-a", "Wyvern", numTroopsSurvived: 0, Homeworld, shipSize: 100);
        Assert.IsTrue(onBuilding.IsCrashSiteActive, "setup: a ship crashed on a combat building");
        Homeworld.SetOwner(null);

        View.CollectFigures(fighting: false);
        Assert.IsTrue(View.Standing.Any(s => s.Building == onBuilding.Building), "with no owner there is no block of combat buildings, but the wreck is drawn");
        ZoomedTileView.StandingBuilding drawn = View.Standing.First(s => s.Building == onBuilding.Building);
        Assert.AreEqual(GroundField.TileSpot(onBuilding), new Vector2(drawn.X, drawn.Y), "at its tile's spot");
    }

    [TestMethod]
    public void AtPeaceASquadStandsScatteredWhereAFightWouldStartIt()
    {
        Place("Space Marine", Player);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: no fight");
        View.CollectFigures(fighting: false);
        AssertEqual(12, View.Figures.Count);
        foreach (Building b in Homeworld.Buildings)
            Assert.AreEqual(0f, b.FieldX, "the view leaves the buildings' spots to the fight, on the sim thread");
        GroundField.PlaceBuildings(Homeworld);
        float front = GroundField.FrontOfBuildings(Homeworld);
        Assert.IsTrue(front < GroundFight.FieldWidth, "setup: the planet's combat buildings have their spots");
        Vector2 garrison = GroundFight.GarrisonSpot(front, 0, 1);
        Assert.IsTrue(View.Figures.All(f => new Vector2(f.X, f.Y).Distance(garrison) <= GroundFight.StartSpread + 0.001f),
                      "the owner's squad stands in front of the combat buildings, where its fight starts");
        Assert.IsTrue(View.Figures.All(f => f.X < front - GroundFight.BuildingClearance + 0.001f), "clear of them");
        AssertEqual(12, View.Figures.Select(f => (f.X, f.Y)).Distinct().ToArray().Length, "each at his own spot");

        SetWar(Player, Enemy, false);
        Troop guests = Place("Space Marine", Enemy);
        View.CollectFigures(fighting: false);
        Vector2 invaders = GroundFight.InvaderSpot(0, 1);
        Assert.IsTrue(View.Figures.Where(f => f.Troop == guests).All(f => new Vector2(f.X, f.Y).Distance(invaders) <= GroundFight.StartSpread + 0.001f),
                      "another empire's squad stands past the staging area, where invaders start");
    }

    [TestMethod]
    public void InAFullFieldAKilledUnitStillFalls()
    {
        DisarmBuildings(Homeworld);
        for (int i = 0; i < TroopManager.MaxSquadsASide; ++i)
        {
            Place("Space Marine", Player);
            Place("Space Marine", Enemy);
        }
        Troop invaders = Homeworld.Troops.FieldTroops.First(t => t.Loyalty == Enemy);
        View.StepFigures(10.0);
        AssertEqual(2 * TroopManager.MaxSquadsASide * 12, View.Figures.Count, "setup: a full field, 35 squads of 12 a side");
        View.StepFigures(10.02);
        invaders.Units[3].HP = 0f;
        View.StepFigures(10.04);
        AssertEqual(1, View.Falls.Count, "the view still tracks every unit, so the killed one falls");
    }

    [TestMethod]
    public void AUnitFacesItsTargetAndWithoutOneTheEnemysSide()
    {
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        TroopUnit invader = invaders.Units[0];
        TroopUnit defender = defenders.Units[0];

        invader.ClearTarget();
        defender.ClearTarget();
        Assert.IsTrue(View.FacesRight(invaders, invader, 80f, fighting: true), "an invader with no target faces the defenders' side");
        Assert.IsFalse(View.FacesRight(defenders, defender, 80f, fighting: true), "a defender with no target faces the invaders' side");

        defender.Target = invader;
        invader.X = 130f;
        Assert.IsTrue(View.FacesRight(defenders, defender, 80f, fighting: true), "a unit faces its target, here to its right");
        invader.X = 80.2f;
        Assert.IsFalse(View.FacesRight(defenders, defender, 80f, fighting: true), "a target almost straight ahead leaves it facing its enemy's side");

        GroundField.PlaceBuildings(Homeworld);
        Building b = ArmedBuilding(Homeworld);
        invader.Target = null;
        invader.TargetBuilding = b;
        Assert.IsFalse(View.FacesRight(invaders, invader, b.FieldX + 10f, fighting: true), "a soldier past the building faces back at it when he targets it");
        Assert.IsTrue(View.FacesRight(invaders, invader, b.FieldX - 40f, fighting: true), "and one short of it faces forward to it");

        Assert.IsFalse(View.FacesRight(defenders, defender, 60f, fighting: false), "at peace the owner's side faces the staging area");
        Assert.IsTrue(View.FacesRight(invaders, invader, 200f, fighting: false), "and the others face the owner's side");
    }

    [TestMethod]
    public void AnAttackerFallingBackTurnsItsBackAndADefenderKeepsFacingItsTarget()
    {
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        TroopUnit invader = invaders.Units[0];
        TroopUnit defender = defenders.Units[0];
        invader.Target = defender;
        defender.X = 200f;
        Assert.IsTrue(View.FacesRight(invaders, invader, 80f, fighting: true), "setup: it faces its target to its right");

        invaders.FallingBack = true;
        Assert.IsFalse(View.FacesRight(invaders, invader, 80f, fighting: true), "falling back, an attacker faces the staging area");

        defender.Target = invader;
        invader.X = 130f;
        defenders.FallingBack = true;
        Assert.IsTrue(View.FacesRight(defenders, defender, 80f, fighting: true), "a defender backing away keeps facing its target");
    }

    [TestMethod]
    public void AUnitThatFiresShowsItsIdleFramesOnTheFieldAndOnTheGrid()
    {
        DisarmBuildings(Homeworld);
        Troop marines = Place("Space Marine", Player);
        Troop enemies = Place("Space Marine", Enemy);
        foreach (TroopUnit unit in enemies.Units)
            unit.Cooldown = 1000f;
        UState.EvtOnGroundShot += shot => Screen.PlayGroundShot(shot);
        View.CollectFigures(fighting: true);
        ZoomedTileView.Figure figure = View.Figures.First(f => f.Troop == marines);
        XnaColor[] OnTheField() => RenderSprites(Screen.ScreenWidth, Screen.ScreenHeight,
                                                 batch => View.DrawUnit(batch, figure, fighting: true, clock: 10.0));
        XnaColor[] before = OnTheField();
        int drawn = before.Count(c => !White(c));
        Assert.IsTrue(drawn > 100, $"setup: the unit is drawn ({drawn} pixels)");
        string onTheGrid = marines.CurrentFrame(UState).Name;

        bool fired = false;
        UState.EvtOnGroundShot += shot => fired |= shot.ShooterUnit == figure.Unit;
        for (int frame = 0; frame < 3600 && !fired; ++frame)
            GroundFight.Update(Homeworld, 1f / 60f);
        Assert.IsTrue(fired, "setup: the unit fired");
        AssertEqual(marines.UnitMaxHP, figure.Unit.HP, "setup: and nothing hit it");

        XnaColor[] after = OnTheField();
        int changed = 0;
        for (int i = 0; i < before.Length; ++i)
            if (after[i] != before[i])
                ++changed;
        AssertEqual(0, changed, "on the field it is drawn in the idle frame it showed before it fired");
        Assert.AreEqual(onTheGrid, marines.CurrentFrame(UState).Name, "and on the grid its squad keeps its idle frame");
    }

    [TestMethod]
    public void OnTheGridASquadCyclesThroughItsIdleFramesAndNoFurther()
    {
        foreach (string type in new[] { "Space Marine", "Spider Tank" })
        {
            Troop troop = ResourceManager.CreateTroop(type, Player);
            int lowest = int.MaxValue, highest = int.MinValue;
            for (int i = 0; i < 3 * troop.num_idle_frames; ++i)
            {
                troop.Update(1f);
                lowest = Math.Min(lowest, troop.WhichFrame);
                highest = Math.Max(highest, troop.WhichFrame);
            }
            AssertEqual(troop.first_frame, lowest, $"{type}: from its first frame");
            AssertEqual(troop.first_frame + troop.num_idle_frames - 1, highest, $"{type}: to its last, and no further");
        }
    }

    [TestMethod]
    public void AUnitsFramesRunFromItsTroopsFirstFrameThroughItsIdleFrames()
    {
        Troop marine = Place("Space Marine", Player);
        Assert.AreEqual("marine_idle0000", marine.UnitFrame(UState, 0f).Name);
        Assert.AreEqual("marine_idle0003", marine.UnitFrame(UState, 0.99f).Name, "4 idle frames from frame 0");

        Troop tank = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.AreEqual("tank_idle02", tank.UnitFrame(UState, 0.99f).Name, "2 idle frames from frame 1");

        Universe.TransientContent.Unload();
        SubTexture frame = marine.UnitFrame(UState, 0.5f);
        Assert.AreEqual("marine_idle0002", frame.Name, "after a load from the game unloads the troop art");
        Assert.IsFalse(frame.Texture.IsDisposed, "the frames come from the art loaded again");
    }

    [TestMethod]
    public void TheDrone_TheAntlionAndTheWyvernAreDrawnLargerFromTheirTroopXml()
    {
        foreach (string large in new[] { "Ancient Assault Drone", "Antlion", "Wyvern" })
        {
            Troop troop = ResourceManager.CreateTroop(large, Player);
            troop.UnitDrawSize = 1f;
            Assert.AreEqual(1.5f, ZoomedTileView.DrawSizeOf(troop), $"{large}: its template's draw size, even on a troop loaded from a save");
        }
        Assert.AreEqual(1f, ZoomedTileView.DrawSizeOf(ResourceManager.CreateTroop("Space Marine", Player)), "1 when the XML leaves it out");
    }

    [TestMethod]
    public void AUnitsHealthBarShowsOnceItHasLostHPAndItsShieldBarOnceItsShieldIsNotFull()
    {
        const string barShield = "TEST_BarShield";
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = barShield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f,
            ShieldRechargeRate = 1f, ShieldRechargeDelay = 1000f,
        });
        try
        {
            Place("Space Marine", Player);
            View.CollectFigures(fighting: false);
            ZoomedTileView.Figure figure = View.Figures[0];
            Troop troop = figure.Troop;
            TroopUnit unit = figure.Unit;
            int width = Screen.ScreenWidth;
            int height = Screen.ScreenHeight;
            SubTexture frame = troop.UnitFrame(Homeworld.Universe, ZoomedTileView.IdleShare(0.0, figure.Order));
            float zoom = ZoomedTileView.FrameSize * View.UnitSizeAt(troop, figure.Y) / ZoomedTileView.FramePixels;
            bool right = View.FacesRight(troop, unit, figure.X, fighting: false);
            Vector2 feet = View.FieldToScreen(figure.X, figure.Y);
            XnaColor? paint = troop.SquadColor;
            XnaColor[] bare = RenderSprites(width, height, batch => ZoomedTileView.DrawPainted(batch, frame,
                paint != null ? troop.PaintOf(Homeworld.Universe, frame) : null, paint, ZoomedTileView.FrameCorner(frame, feet, zoom, right),
                1f, 0f, XnaVector2.Zero, zoom, right ? SpriteEffects.None : SpriteEffects.FlipHorizontally));
            float half = ZoomedTileView.BarWidth * View.UnitSizeAt(troop, figure.Y) / 2f + 2f;
            int top = (int)ZoomedTileView.BarTop(false, feet, frame.Height * zoom) - 1;
            int BarPixels()
            {
                XnaColor[] drawn = RenderSprites(width, height, batch => View.DrawUnit(batch, figure, fighting: false, clock: 0.0));
                int count = 0;
                for (int y = top; y < top + 9 && y < height - 1; ++y)
                    for (int x = (int)(feet.X - half); x <= (int)(feet.X + half); ++x)
                        if (!White(drawn[y * width + x]) && White(bare[y * width + x]) && !NextToTheUnit(bare, width, x, y))
                            ++count;
                return count;
            }

            unit.HP = troop.UnitMaxHP;
            AssertEqual(0, BarPixels(), "no health bar at full health (3526)");
            unit.HP = troop.UnitMaxHP / 2f;
            int hurt = BarPixels();
            Assert.IsTrue(hurt > 10, $"a health bar once it has lost HP: {hurt} pixels");
            unit.HP = troop.UnitMaxHP;
            unit.Equipment = barShield;
            Assert.IsTrue(troop.ShieldLeftOf(unit, out _, out _), "setup: the unit has a shield");
            AssertEqual(0, BarPixels(), "nor a shield bar while the shield is full");
            troop.SoakWithShield(unit, 2f);
            int soaked = BarPixels();
            Assert.IsTrue(soaked > 5, $"a shield bar once it is not full: {soaked} pixels");
        }
        finally
        {
            ResourceManager.RemoveGroundGearForTesting(barShield);
        }
    }

    [TestMethod]
    public void InAFightACombatBuildingThatHasLostHPShowsAHealthBarUnderIt()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        var standing = new ZoomedTileView.StandingBuilding { Building = b, X = 150f, Y = 60f, InBlock = true, Pad = true };
        int width = Screen.ScreenWidth;
        int height = Screen.ScreenHeight;
        XnaColor[] Draw(bool fighting) => RenderSprites(width, height, batch => View.DrawBuilding(batch, standing, fighting));

        b.GroundHP = b.GroundHPMax;
        XnaColor[] calm = Draw(fighting: false);
        Assert.IsTrue(Draw(fighting: true).SequenceEqual(calm), "no bar on a building at full HP (3526)");
        b.GroundHP = b.GroundHPMax / 2f;
        Assert.IsTrue(Draw(fighting: false).SequenceEqual(calm), "nor at peace");
        XnaColor[] hurt = Draw(fighting: true);
        Vector2 center = View.FieldToScreen(standing.X, standing.Y);
        int below = 0, above = 0;
        for (int i = 0; i < hurt.Length; ++i)
        {
            if (hurt[i] == calm[i])
                continue;
            if (i / width > center.Y)
                ++below;
            else
                ++above;
        }
        Assert.IsTrue(below > 10 && above == 0, $"in a fight one that has lost HP shows a health bar under it (3527): {below} pixels below, {above} above");
    }

    [TestMethod]
    public void AUnitsHealthBarShowsItsShareOfItsFullHealth()
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit unit = troop.Units[0];
        unit.HP = troop.UnitMaxHP / 2f;
        Assert.AreEqual(0.5f, ZoomedTileView.HealthShare(troop, unit), 0.0001f);
        unit.HP = troop.UnitMaxHP * 2f;
        Assert.AreEqual(1f, ZoomedTileView.HealthShare(troop, unit), 0.0001f, "never past full");
    }
}
