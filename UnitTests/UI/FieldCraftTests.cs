using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.Data.Mesh;
using Ship_Game.Ships;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.UI;

/// <summary>
/// What the field shows of air defense (3701-3704, 3708, 3717, 3722-3724, 3729, 3733-3735, 3743, 3744): a craft comes
/// in from high above, an attacker's from the right and a defender's from the left, easing down onto its spot and turning
/// toward the camera, and takes off straight up; the interceptors fire flak into the sky at an attacker's craft while it
/// comes in; a craft hit in the sky drops from where it was hit onto its fall spot, carried on its way by a share of its
/// speed (3898), or blows up into burning pieces that fade away; one that crashed leaves its wreck where it fell, at its
/// own angle, burning and then smoking heavily until the fight ends (3792, 3793). Each craft is its empire's race's, else
/// its design's race's (3896), else the Terran's, painted in its empire's hull color as its model is in space. A
/// craft's engine winds down as it comes in and roars up as it lifts off, crafts moving together sounding once (3762).
/// </summary>
[TestClass]
public class FieldCraftTests : StarDriveTest
{
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    readonly Building Interceptor;
    readonly Building Radar;
    ZoomedTileView View => Screen.ZoomedTile;
    ZoomedTileCrafts Crafts => View.Crafts;
    GroundField Field => Homeworld.Troops.Field;
    string EnemyShuttle => Enemy.data.DefaultAssaultShuttle;
    string EnemyTroopShip => Enemy.data.DefaultTroopShip;

    public FieldCraftTests()
    {
        Interceptor = TestTemplate("TEST_FieldInterceptor", "Gun Emplacement");
        Interceptor.InterceptChance = 20f;
        Radar = TestTemplate("TEST_FieldRadar", PlainBuilding());
        Radar.Attackable = true;
        Radar.InterceptChance = 50f;
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(EnemyShuttle, EnemyTroopShip, Player.data.DefaultTroopShip);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    [TestCleanup]
    public void RemoveTestBuildings()
    {
        ResourceManager.RemoveBuildingForTesting(Radar);
        ResourceManager.RemoveBuildingForTesting(Interceptor);
    }

    static Building TestTemplate(string name, string from)
    {
        Building template = ResourceManager.GetBuildingTemplate(from).Clone();
        template.Name = name;
        return ResourceManager.AddBuildingForTesting(template);
    }

    Building Put(Building template)
    {
        PlanetGridSquare tile = EmptyTile(Homeworld);
        tile.PlaceBuilding(ResourceManager.CreateBuilding(Homeworld, template.Name), Homeworld);
        return tile.Building;
    }

    Troop Raid()
    {
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(raiders);
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        return raiders;
    }

    FieldApproach Approach(Empire empire, string design, bool hostile, Vector2 spot, float seconds,
                           float hitAt = 0f, bool blownUp = false, Vector2 fall = default)
    {
        Ship craft = SpawnShip(design, empire, Homeworld.Position + new Vector2(5000f, 0f));
        var approach = new FieldApproach(craft, ResourceManager.CreateTroop("Space Marine", empire), hostile, spot, hitAt, blownUp, fall)
        {
            Seconds = seconds,
        };
        Field.AddApproach(approach);
        return approach;
    }

    static readonly Vector2 Staging = new(30f, 55f);

    [TestMethod]
    public void AnApproachKnowsItsCraftsEmpireTheRaceOfItsDesignAndWhetherItIsAShuttle()
    {
        Assert.AreNotEqual(Player.data.ShipType, Enemy.data.ShipType, "setup: two races");
        FieldApproach shuttle = Approach(Enemy, EnemyShuttle, true, Staging, 0f);
        Assert.AreSame(Enemy, shuttle.Loyalty, "its craft's empire");
        AssertEqual(Enemy.data.ShipType, shuttle.Style, "the race of its craft's design");
        Assert.IsTrue(shuttle.Shuttle, "an assault shuttle is drawn as one");
        FieldApproach troopShip = Approach(Enemy, EnemyTroopShip, true, Staging, 0f);
        Assert.IsFalse(troopShip.Shuttle, "a single troop ship as a troop ship");

        FieldApproach flown = Approach(Player, EnemyShuttle, true, Staging, 0f);
        Assert.AreSame(Player, flown.Loyalty, "setup: flown by another empire");
        AssertEqual(Enemy.data.ShipType, flown.Style, "another race's assault shuttle keeps its design's race");
        Assert.IsTrue(flown.Shuttle, "and is drawn as a shuttle, whoever flies it");
    }

    [TestMethod]
    public void AnAttackersCraftComesInFromHighOnTheRightEasesDownOntoItsSpotAndTakesOffStraightUp()
    {
        FieldApproach approach = Approach(Enemy, EnemyShuttle, true, Staging, 0f);
        Vector3 start = AirDefense.CourseAt(approach, 0f);
        AssertEqual(0.001f, GroundFight.FieldWidth + AirDefense.EntryOut, start.X, "it comes in from beyond the field's right edge");
        AssertEqual(0.001f, AirDefense.EntryHeight, start.Z, "from high above");
        Assert.IsFalse(ZoomedTileCrafts.FacesRight(approach), "facing its way, to the left");

        Vector3 before = start;
        for (float s = 0.25f; s <= AirDefense.FlightSeconds; s += 0.25f)
        {
            Vector3 at = AirDefense.CourseAt(approach, s);
            Assert.IsTrue(at.X <= before.X && at.Z <= before.Z, $"flying ever lower toward its spot at {s} s");
            AssertEqual(0.001f, Staging.Y, at.Y, "in its spot's lane");
            before = at;
        }
        Vector3 landed = AirDefense.CourseAt(approach, AirDefense.FlightSeconds);
        AssertEqual(0.001f, Staging.X, landed.X, "it lands on its spot, where its squad lands");
        AssertEqual(0.001f, 0f, landed.Z);
        float early = AirDefense.CourseAt(approach, 0f).X - AirDefense.CourseAt(approach, 0.1f).X;
        float late = AirDefense.CourseAt(approach, AirDefense.FlightSeconds - 0.1f).X - landed.X;
        AssertGreaterThan(early, 10f * late, "slowing down as it comes in");

        AssertEqual(0, ZoomedTileCrafts.FrameAt(0f), "seen from the side in flight");
        for (float s = 0.25f; s <= AirDefense.FlightSeconds; s += 0.25f)
            Assert.IsTrue(ZoomedTileCrafts.FrameAt(s) >= ZoomedTileCrafts.FrameAt(s - 0.25f), "turning only toward the camera");
        AssertEqual(FieldCraftArt.Frames - 1, ZoomedTileCrafts.FrameAt(AirDefense.FlightSeconds), "its front toward the camera as it lands");

        float liftOff = AirDefense.FlightSeconds + AirDefense.GroundSeconds;
        AssertEqual(0.001f, 0f, AirDefense.CourseAt(approach, liftOff).Z, "on the ground for a second");
        Vector3 rising = AirDefense.CourseAt(approach, liftOff + 1f);
        Assert.IsTrue(rising.X == Staging.X && rising.Z > 0f, "then straight up");
        float end = liftOff + AirDefense.TakeOffSeconds;
        Assert.IsTrue(AirDefense.CourseAt(approach, end).Z > rising.Z, "climbing faster");
        AssertEqual(0.001f, 1f, ZoomedTileCrafts.AlphaAt(liftOff + 1f), "shown as it climbs");
        AssertEqual(0.001f, 0f, ZoomedTileCrafts.AlphaAt(end), "and gone as its approach ends");
    }

    [TestMethod]
    public void ADefendersCraftComesInFromTheLeftFacingRight()
    {
        var spot = new Vector2(GroundFight.FieldWidth - GroundFight.EntrySpread / 2f, 70f);
        FieldApproach approach = Approach(Player, Player.data.DefaultTroopShip, false, spot, 0f);
        AssertEqual(0.001f, -AirDefense.EntryOut, AirDefense.CourseAt(approach, 0f).X, "from beyond the field's left edge");
        Assert.IsTrue(ZoomedTileCrafts.FacesRight(approach), "facing right, its way");
        AssertEqual(0.001f, spot.X, AirDefense.CourseAt(approach, AirDefense.FlightSeconds).X, "to land behind the buildings");
    }

    [TestMethod]
    public void TheFieldDrawsEachCraftWhereItsApproachIsAndNoneOnceItIsOver()
    {
        Raid();
        FieldApproach approach = Approach(Enemy, EnemyShuttle, true, Staging, 2f);
        View.Open();
        View.StepFigures(10.0);
        AssertEqual(1, Crafts.Drawn.Count, "the craft coming in is drawn");
        Assert.AreSame(approach, Crafts.Drawn[0].Approach);
        Vector3 at = AirDefense.FlightAt(approach, 2f);
        Assert.IsTrue(Crafts.Drawn[0].At.X == at.X && Crafts.Drawn[0].At.Z == at.Z, "where its approach is");
        AssertEqual(ZoomedTileCrafts.FrameAt(2f), Crafts.Drawn[0].Frame, "in the frame of that moment");

        Field.RemoveApproach(approach);
        View.StepFigures(10.1);
        AssertEqual(0, Crafts.Drawn.Count, "and none once its approach is over");
    }

    [TestMethod]
    public void AShotDownCraftFallsTippingFromWhereItWasHitStraightDownOntoItsFallSpotCarriedOnByItsSpeed()
    {
        Raid();
        const float hitAt = 1.5f;
        var fall = new Vector2(AirDefense.FallX(Staging, hitAt), 80f);
        FieldApproach approach = Approach(Enemy, EnemyTroopShip, true, Staging, hitAt + 0.2f, hitAt: hitAt, fall: fall);
        Vector3 hit = AirDefense.CourseAt(approach, hitAt);
        Vector3 from = AirDefense.FlightAt(approach, hitAt);
        Assert.IsTrue(from.X == hit.X && from.Z == hit.Z, "it falls from where it was hit");
        Assert.IsTrue(fall.X < hit.X, "setup: its fall spot lies further on its way, to the left");

        Vector3 before = from;
        for (int i = 1; i <= 15; ++i)
        {
            Vector3 at = AirDefense.FlightAt(approach, hitAt + i * AirDefense.FallSeconds / 15f);
            Assert.IsTrue(at.Z < before.Z, $"dropping all the way, never rising, at step {i}");
            Assert.IsTrue(at.X < before.X, $"and going on its way, never back, at step {i}");
            before = at;
        }
        Vector3 down = AirDefense.FlightAt(approach, hitAt + AirDefense.FallSeconds);
        Assert.IsTrue(Math.Abs(down.X - fall.X) < 0.001f && Math.Abs(down.Y - fall.Y) < 0.001f && down.Z == 0f,
                      "onto its fall spot, where it crashes");
        float flying = hit.X - AirDefense.CourseAt(approach, hitAt + 0.01f).X;
        float falling = hit.X - AirDefense.FlightAt(approach, hitAt + 0.01f).X;
        AssertEqual(0.05f * flying, AirDefense.FallCarry * flying, falling, "starting its fall at a share of the speed it flew at");

        View.Open();
        View.StepFigures(10.0);
        float tipped = Crafts.Drawn[0].Tilt;
        approach.Seconds = hitAt + 1.2f;
        View.StepFigures(10.1);
        Assert.IsTrue(tipped < 0f && Crafts.Drawn[0].Tilt < tipped, "tipping nose down, its way, as it falls");
    }

    [TestMethod]
    public void ACraftBlownUpInTheSkyBreaksIntoBurningPiecesThatFadeAway()
    {
        Raid();
        FieldApproach approach = Approach(Enemy, EnemyTroopShip, true, Staging, 1.9f, hitAt: 2f, blownUp: true, fall: new Vector2(150f, 80f));
        Vector3 hit = AirDefense.CourseAt(approach, 2f), burst = AirDefense.FlightAt(approach, 2.2f);
        Assert.IsTrue(burst.X == hit.X && burst.Y == hit.Y && burst.Z == hit.Z, "it bursts where it was hit, falling nowhere");
        View.Open();
        View.StepFigures(10.0);
        AssertEqual(0, Crafts.Debris.Count, "setup: whole before the hit");
        approach.Seconds = 2.05f;
        View.StepFigures(10.05);
        AssertEqual(0, Crafts.Drawn.Count, "the craft is gone");
        Assert.IsTrue(Crafts.Debris.Count > 1 && Crafts.Debris.Count <= ZoomedTileCrafts.DebrisColumns * ZoomedTileCrafts.DebrisRows,
                      "broken into pieces of its picture");
        AssertEqual(0.001f, 1f, ZoomedTileCrafts.DebrisAlpha(0.0), "which fade");
        AssertEqual(0.001f, 0f, ZoomedTileCrafts.DebrisAlpha(ZoomedTileCrafts.DebrisTime));
        View.StepFigures(10.05 + ZoomedTileCrafts.DebrisTime);
        AssertEqual(0, Crafts.Debris.Count, "away");

        Approach(Enemy, EnemyTroopShip, true, Staging, 2.5f, hitAt: 2f, blownUp: true, fall: new Vector2(150f, 80f));
        View.StepFigures(12.0);
        AssertEqual(0, Crafts.Debris.Count, "a blast seen only after it happened breaks nothing up late");
    }

    [TestMethod]
    public void ACrashedCraftLeavesItsWreckBurningWhereItFellUntilTheFightEnds()
    {
        Troop raiders = Raid();
        var fall = new Vector2(150f, 80f);
        FieldApproach crashed = Approach(Enemy, EnemyTroopShip, true, Staging, 3.4f, hitAt: 2f, fall: fall);
        Approach(Enemy, EnemyShuttle, true, Staging, 3.4f, hitAt: 2f, blownUp: true, fall: new Vector2(200f, 30f));
        AirDefense.Update(Homeworld, 0.2f);
        Assert.IsNull(Field.Approaches, "setup: both crafts came down");

        AssertEqual(1, Field.Ruins.Length, "the crashed craft leaves a wreck, the one blown up in the sky none");
        FieldRuin wreck = Field.Ruins[0];
        Assert.IsTrue(wreck.Wreck && !wreck.Rubble, "a wreck, not rubble");
        Assert.IsTrue(wreck.X == fall.X && wreck.Y == fall.Y, "where it fell");
        Assert.IsTrue(wreck.WreckOf == Enemy && wreck.Style == crashed.Style && !wreck.Shuttle,
                      "of its craft, a troop ship of its empire and its design's race");

        View.Open();
        View.StepFigures(10.0);
        ZoomedTileView.StandingBuilding shown = View.Standing.First(s => s.Ruin.Wreck);
        Assert.IsTrue(shown.X == fall.X && shown.Y == fall.Y && shown.Building == null, "the field draws it there");
        Assert.IsTrue(shown.Tilt != 0f && shown.Tilt == ZoomedTileCrafts.WreckTilt(wreck.Id), "at its own angle");
        View.Shots.Update(10.0);
        AssertEqual(1, View.Shots.Fires.Count, "burning");
        ZoomedTileShots.Fire fire = View.Shots.Fires[0];
        Assert.IsTrue(fire.Wreck && fire.At.X == fall.X, "as a wreck burns, then smokes");
        AssertEqual(0.0001f, 10f * fire.Size, ZoomedTileShots.SmokePerSecond(fire, 10.0 + 600.0),
                    "its smoke staying heavy while the fight lasts, where a vehicle's wreck thins to a wisp");

        Assert.IsTrue(Homeworld.Troops.TryRemoveTroop(raiders), "setup: the raiders leave");
        Assert.IsFalse(GroundFight.Update(Homeworld, 0.1f), "setup: the fight is over");
        View.StepFigures(11.0);
        Assert.IsFalse(View.Standing.Any(s => s.Ruin.Wreck), "the wreck goes when the fight ends");
        AssertEqual(0, Field.Ruins.Length, "from the field too");
    }

    [TestMethod]
    public void EachWreckLiesAtItsOwnAngleUpTo45DegreesEitherWay()
    {
        float most = ZoomedTileCrafts.WreckMostTiltDegrees * MathF.PI / 180f;
        bool left = false, right = false;
        for (int id = 1; id <= 100; ++id)
        {
            float tilt = ZoomedTileCrafts.WreckTilt(id);
            Assert.IsTrue(Math.Abs(tilt) <= most, $"wreck {id} leans {tilt} radians, within 45 degrees");
            Assert.AreNotEqual(ZoomedTileCrafts.WreckTilt(id + 1), tilt, $"wreck {id} lies at another angle than the next");
            left |= tilt < -most / 2f;
            right |= tilt > most / 2f;
        }
        Assert.IsTrue(left && right, "leaning either way, some far over");
    }

    [TestMethod]
    public void InterceptorsFireFlakIntoTheSkyAtAnAttackersCraftWhileItComesIn()
    {
        Building interceptor = Put(Interceptor);
        DisarmBuildings(Homeworld, except: interceptor);
        Building radar = Put(Radar);
        Assert.IsTrue(AirDefense.Intercepts(interceptor) && GroundFight.StandsInFight(radar) && !AirDefense.Intercepts(radar),
                      "setup: one armed interceptor and an unarmed building with a chance");
        Raid();
        View.Open();

        FieldApproach ours = Approach(Player, Player.data.DefaultTroopShip, false, new Vector2(245f, 70f), 2f);
        Step(10.0, 1.0, interceptor, ours);
        AssertEqual(0, Crafts.FlakFired, "none at a defender's craft");
        Field.RemoveApproach(ours);

        FieldApproach theirs = Approach(Enemy, EnemyShuttle, true, Staging, 2f);
        Step(11.0, 1.0, interceptor, theirs);
        AssertGreaterThan(Crafts.FlakFired, 1, "the interceptor fires at an attacker's craft coming in, again and again");

        theirs.Seconds = 4.9f;
        AssertEqual(0.001f, ZoomedTileCrafts.FlakLeastHeight, ZoomedTileCrafts.FlakAim(theirs, 0f, 0f).Z,
                    "bursting high in the sky over a craft about to land");
        theirs.Seconds = AirDefense.FlightSeconds + 0.1f;
        Step(12.0, 0.5, interceptor, theirs);
        int fired = Crafts.FlakFired;
        Step(12.55, 1.0, interceptor, theirs);
        AssertEqual(fired, Crafts.FlakFired, "and none once it landed");
        AssertEqual(0, Crafts.FlakShells.Count, "its last shells burst");
    }

    [TestMethod]
    public void APausedGameFiresNoNewFlakAndItsCraftsMakeNoSmoke()
    {
        Building interceptor = Put(Interceptor);
        DisarmBuildings(Homeworld, except: interceptor);
        Raid();
        View.Open();
        FieldApproach theirs = Approach(Enemy, EnemyShuttle, true, Staging, 1f);
        Step(10.0, 1.0, interceptor, theirs);
        Assert.IsTrue(Crafts.FlakFired > 0 && Crafts.SmokePuffs > 0, "setup: flak and engine smoke while the game runs");

        int fired = Crafts.FlakFired, puffs = Crafts.SmokePuffs;
        Step(11.05, 1.0, interceptor);
        AssertEqual(fired, Crafts.FlakFired, "a paused game, its craft standing still in the air, fires no new shell");
        AssertEqual(puffs, Crafts.SmokePuffs, "and its craft makes no smoke");
        AssertEqual(0, Crafts.FlakShells.Count, "while the shells already in the air burst");
    }

    [TestMethod]
    public void ACraftsEngineWindsDownAsItComesInAndRoarsUpAsItLiftsOff()
    {
        Raid();
        View.Open();
        FieldApproach first = Approach(Enemy, EnemyShuttle, true, Staging, 0f);
        FieldApproach second = Approach(Enemy, EnemyShuttle, true, new Vector2(30f, 80f), 0f);
        View.StepFigures(10.0);
        AssertEqual(1, Crafts.ComingInSounds, "an engine winding down as the crafts come in, once for two coming together (3762)");
        Approach(Enemy, EnemyShuttle, true, Staging, 2f);
        View.StepFigures(10.0 + ZoomedTileCrafts.EngineSoundGap + 0.1);
        AssertEqual(1, Crafts.ComingInSounds, "none for a craft first seen partway in");
        Approach(Enemy, EnemyShuttle, true, Staging, 0f);
        View.StepFigures(10.0 + ZoomedTileCrafts.EngineSoundGap + 0.15);
        AssertEqual(2, Crafts.ComingInSounds, "one for a craft coming in later");

        float liftOff = AirDefense.FlightSeconds + AirDefense.GroundSeconds;
        first.Seconds = second.Seconds = liftOff - 0.05f;
        View.StepFigures(12.0);
        AssertEqual(0, Crafts.LiftOffSounds, "setup: still on the ground");
        first.Seconds = second.Seconds = liftOff + 0.05f;
        View.StepFigures(12.05);
        AssertEqual(1, Crafts.LiftOffSounds, "an engine roaring up as they lift off, once for the two");
    }

    void Step(double from, double seconds, Building interceptor, FieldApproach moving = null)
    {
        for (double t = from; t <= from + seconds; t += 0.05)
        {
            if (moving != null)
                moving.Seconds += 0.05f;
            View.StepFigures(t);
            foreach (ZoomedTileCrafts.Flak shell in Crafts.FlakShells)
                Assert.IsTrue(shell.From.X == interceptor.FieldX && shell.From.Y == interceptor.FieldY, "every shell from the armed interceptor");
        }
    }

    [TestMethod]
    public void TheShadersPaintTakesTheHullColorWhereTheMaskMarksIt()
    {
        var gray = new Color(128, 128, 128, 200);
        Vector3 red = HullPaint.OklabOf(1f, 0f, 0f);
        float lift = HullPaint.Lift(red.X, 0.5f, HullPaintLift.DefaultShare);
        Color painted = HullPaint.Painted(gray, 1f, red, lift);
        Assert.IsTrue(painted.R > painted.G + 40 && painted.R > painted.B + 40, "a texel the mask paints takes the color");
        AssertEqual(200, painted.A, "keeping its alpha");
        Assert.AreEqual(gray, HullPaint.Painted(gray, 0f, red, lift), "one it does not paint keeps its own");
    }

    [TestMethod]
    public void ACraftOfAnEmpireWearingItsColorsIsPaintedInItsHullColor()
    {
        using var art = new FieldCraftArt(Content.Device);
        UState.P.PlayerHullColors = false;
        Texture2D plain = art.Frame(Player.data.ShipType, Player, shuttle: true, 0);
        Assert.IsNotNull(plain, "setup: the Terran shuttle's picture");
        AssertGreaterThan(plain.LevelCount, 1, "with smaller copies for when it is drawn small");

        UState.P.PlayerHullColors = true;
        Assert.IsTrue(Player.HullTint.W > 0f, "setup: the player wears its color");
        Texture2D painted = art.Frame(Player.data.ShipType, Player, shuttle: true, 0);
        Assert.AreNotSame(plain, painted, "an empire wearing its colors gets its craft painted");
        Assert.AreSame(painted, art.Frame(Player.data.ShipType, Player, shuttle: true, 0), "once");

        var before = new Color[plain.Width * plain.Height];
        var after = new Color[before.Length];
        plain.GetData(before);
        painted.GetData(after);
        Vector3 color = HullPaint.OklabOf(Player.EmpireColor.R / 255f, Player.EmpireColor.G / 255f, Player.EmpireColor.B / 255f);
        float a = 0f, b = 0f;
        int changed = 0;
        for (int i = 0; i < before.Length; ++i)
        {
            if (before[i] == after[i] || after[i].A < 255)
                continue;
            ++changed;
            Vector3 lab = HullPaint.OklabOf(after[i].R / 255f, after[i].G / 255f, after[i].B / 255f);
            a += lab.Y;
            b += lab.Z;
        }
        AssertGreaterThan(changed, 100, "its paint changes");
        float cos = (a * color.Y + b * color.Z) / (MathF.Sqrt(a * a + b * b) * MathF.Sqrt(color.Y * color.Y + color.Z * color.Z));
        AssertGreaterThan(cos, 0.9f, "toward its empire's hue");
    }

    [TestMethod]
    public void ACraftIsDrawnAsItsEmpiresRaceThenItsDesignsRaceThenTheTerrans()
    {
        using var art = new FieldCraftArt(Content.Device);
        string race = Enemy.data.ShipType;
        Assert.AreNotEqual(FieldCraftArt.FallbackStyle, race, "setup: a race with crafts of its own, not the Terran's");
        AssertEqual($"{race}_shuttle", art.CraftOf(race, Enemy, shuttle: true), "a race's own crafts");
        AssertEqual($"{race}_troop", art.CraftOf(race, Enemy, shuttle: false));
        AssertEqual($"{Player.data.ShipType}_troop", art.CraftOf(race, Player, shuttle: false), "a captured design flies its new owner's craft");
        string shipType = Enemy.data.Traits.ShipType;
        try
        {
            Enemy.data.Traits.ShipType = "TEST_NoCrafts";
            AssertEqual($"{race}_shuttle", art.CraftOf(race, Enemy, shuttle: true),
                        "an empire whose race has none flies its design's race's, as the Remnant on debug V");
            AssertEqual($"{FieldCraftArt.FallbackStyle}_troop", art.CraftOf("TEST_NoCrafts", Enemy, shuttle: false),
                        "the Terran's when neither has any");
            Assert.IsNotNull(art.Wreck("TEST_NoCrafts", Enemy, shuttle: false), "with the Terran wreck");
        }
        finally
        {
            Enemy.data.Traits.ShipType = shipType;
        }
    }
}
