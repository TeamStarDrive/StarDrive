using System;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Ship_Game.Universe.SolarBodies;
using Ship_Game.Utils;
using Matrix = SDGraphics.Matrix;
using Vector2 = SDGraphics.Vector2;
using BoundingFrustum = Microsoft.Xna.Framework.BoundingFrustum;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Air defense (3698-3700, 3708, 3709, 3715-3717, 3719, 3733): a planet's armed standing buildings add their intercept
/// chances, at most 75%, and each level of a squad cuts the chance against it by 5% of it. A hostile craft holds its
/// squad aboard after its touchdown for its approach on the field, which starts the fight and holds it while the craft
/// comes in, so the owner's allies stay; the squad lands in the staging area at the craft's spot after 5 s, into that
/// fight and its record, and the craft takes off a second later. A craft with no room left on its side, counting the
/// crafts coming in, takes off with its squad. A craft the roll hits is destroyed with its squad, its carrier counting
/// it lost, and falls onto the battlefield, killing the ground units there, unless it blew up in the sky; one that
/// crashes is hit over the battlefield, when its speed will carry it onto its fall spot (3897, 3898). A defender's
/// craft during a fight is never rolled and lands at the buildings. An approach is saved with its planet.
/// </summary>
[TestClass]
public class AirDefenseTests : StarDriveTest
{
    readonly Planet EnemyPlanet;
    readonly Planet Colony;
    readonly Ship Carrier;
    readonly Building Interceptor;
    readonly Building Radar;
    GroundField Field => EnemyPlanet.Troops.Field;

    public AirDefenseTests()
    {
        LoadStarterShips("TEST_Excalibur-Class Supercarrier", "Assault Shuttle", "Terran Assault Shuttle");
        Interceptor = TestTemplate("TEST_Interceptor", "Gun Emplacement");
        Radar = TestTemplate("TEST_Radar", PlainBuilding());
        Radar.Attackable = true;
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip);
        UnlockAllShipsFor(Player);
        UState.Objects.EnableParallelUpdate = false;
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        CreateThirdMajorEmpire();
        Player.GetRelations(Enemy).TurnsAtWar = 5;
        Colony = AddHomeWorldToEmpire(new Vector2(300_000), Player, new Vector2(305_000), explored: true);
        Colony.HasSpacePort = false;
        EnemyPlanet = AddHomeWorldToEmpire(new Vector2(400_000), Enemy, new Vector2(405_000), explored: true);
        EnemyPlanet.HasSpacePort = false;
        Carrier = SpawnShip("TEST_Excalibur-Class Supercarrier", Player, EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 4000, 0));
        Carrier.Carrier.AllowBoardShip = false;
        Universe.Frustum = new BoundingFrustum(Matrix.CreateOrthographicOffCenter(0, 1_000_000, 1_000_000, 0, -10_000, 10_000));
        UState.ViewState = UniverseScreen.UnivScreenState.PlanetView;
        Assert.IsTrue(GroundFight.AnyCombatBuilding(EnemyPlanet), "setup: the enemy planet has combat buildings to fight a landing squad");
        AssertEqual(0.001f, 0f, EnemyPlanet.InterceptChance, "setup: no interceptor on the enemy planet yet");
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

    static Building Put(Planet p, Building template, float chance)
    {
        template.InterceptChance = chance;
        PlanetGridSquare tile = EmptyTile(p);
        tile.PlaceBuilding(ResourceManager.CreateBuilding(p, template.Name), p);
        return tile.Building;
    }

    sealed class FixedRandom : RandomBase
    {
        public FixedRandom(double value) : base(1) => Rand = new FixedSource(value);
        protected override Random Rand { get; }

        sealed class FixedSource : Random
        {
            readonly double Value;
            public FixedSource(double value) => Value = value;
            protected override double Sample() => Value;
            public override double NextDouble() => Value;
            public override int Next() => (int)(int.MaxValue * Value);
            public override int Next(int maxValue) => (int)(maxValue * Value);
            public override int Next(int minValue, int maxValue) => minValue + (int)((maxValue - minValue) * Value);
        }
    }

    static void RollAlways(Planet p, double value)
        => typeof(SolarSystemBody).GetField(nameof(SolarSystemBody.Random))!.SetValue(p, new FixedRandom(value));

    double StepWhile(Func<bool> condition, double timeout = 30) => StepWhile(Universe, condition, timeout);

    double StepWhile(UniverseScreen universe, Func<bool> condition, double timeout = 30)
    {
        double elapsed = 0;
        for (; condition(); elapsed += TestSimStepD)
        {
            if (elapsed >= timeout)
                throw new TimeoutException("Timed out in StepWhile");
            universe.UState.Objects.Update(TestSimStep);
        }
        return elapsed;
    }

    Ship CarrierShuttle(out Troop squad)
    {
        Assert.IsTrue(Carrier.GetOurFirstTroop(out squad), "setup: the carrier must carry troops");
        UState.P.DebugDisableShipLaunch = true;
        Assert.IsTrue(Carrier.Carrier.TryScrambleSingleAssaultShuttle(squad, out Ship shuttle), "setup: the carrier must launch an assault shuttle");
        UState.P.DebugDisableShipLaunch = false;
        shuttle.Position = EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 2000, 0);
        return shuttle;
    }

    double LandUntilItFliesIn(Ship craft, Planet planet)
    {
        craft.AI.OrderLandAllTroops(planet, clearOrders: true);
        return StepWhile(() => craft.LandShip is not { FliesIn: true }, timeout: 60);
    }

    [TestMethod]
    public void ArmedStandingBuildingsAddTheirInterceptChancesUpToThreeQuarters()
    {
        Building first = Put(EnemyPlanet, Interceptor, 30f);
        AssertEqual(0.001f, 30f, EnemyPlanet.InterceptChance, "an armed building adds its intercept chance to its planet's");
        Put(EnemyPlanet, Interceptor, 30f);
        AssertEqual(0.001f, 60f, EnemyPlanet.InterceptChance, "each one adds its own");
        Building radar = Put(EnemyPlanet, Radar, 50f);
        Assert.IsTrue(GroundFight.StandsInFight(radar) && radar.GroundSlots == 0, "setup: a combat building with no weapons");
        AssertEqual(0.001f, 60f, EnemyPlanet.InterceptChance, "an unarmed building adds nothing, whatever its chance");
        Put(EnemyPlanet, Interceptor, 30f);
        AssertEqual(0.001f, AirDefense.MostChance, EnemyPlanet.InterceptChance, "a planet intercepts 75% at most");

        first.ApplyGroundDamage(EnemyPlanet, first.GroundHP);
        AssertEqual(0.001f, 60f, EnemyPlanet.InterceptChance, "a destroyed building no longer intercepts");
    }

    [TestMethod]
    public void EachLevelOfTheSquadCutsTheChanceAgainstItByAPartOfIt()
    {
        Put(EnemyPlanet, Interceptor, 40f);
        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        squad.Level = 0;
        AssertEqual(0.001f, 40f, AirDefense.ChanceAgainst(EnemyPlanet, squad, craft: null), "a fresh squad faces the planet's whole chance");
        squad.Level = 2;
        AssertEqual(0.001f, 40f * (1f - 2f * AirDefense.CutPerLevel), AirDefense.ChanceAgainst(EnemyPlanet, squad, craft: null), "each level cuts it by a part of it");
        squad.Level = 4;
        AssertEqual(0.001f, 40f * (1f - 4f * AirDefense.CutPerLevel), AirDefense.ChanceAgainst(EnemyPlanet, squad, craft: null));
    }

    Ship LoadedTroopShip(out Troop squad)
    {
        Ship troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, EnemyPlanet.Position + new Vector2(EnemyPlanet.Radius + 2000, 0));
        squad = ResourceManager.CreateTroop("Space Marine", Player);
        squad.Level = 0;
        squad.LandOnShip(troopShip);
        return troopShip;
    }

    [TestMethod]
    public void ATroopShipFacesFivePointsMoreThanAShuttleUpToThreeQuarters()
    {
        Ship troopShip = LoadedTroopShip(out Troop riding);
        AssertEqual(0.001f, 0f, AirDefense.ChanceAgainst(EnemyPlanet, riding, troopShip), "a planet with no air defense shoots no craft down");
        Put(EnemyPlanet, Interceptor, 40f);
        AssertEqual(0.001f, 40f + AirDefense.TroopShipPenalty, AirDefense.ChanceAgainst(EnemyPlanet, riding, troopShip),
                    "a troop ship, slower than an assault shuttle, faces 5 points more (3777)");
        Ship shuttle = CarrierShuttle(out Troop flown);
        flown.Level = 0;
        AssertEqual(0.001f, 40f, AirDefense.ChanceAgainst(EnemyPlanet, flown, shuttle), "an assault shuttle the planet's chance");
        AssertEqual(0.001f, 40f, AirDefense.ChanceAgainst(EnemyPlanet, flown, Carrier), "as does a carrier sending its squads down in its shuttles");
        Put(EnemyPlanet, Interceptor, 40f);
        AssertEqual(0.001f, AirDefense.MostChance, AirDefense.ChanceAgainst(EnemyPlanet, riding, troopShip), "and a troop ship never more than 75%");
    }

    [TestMethod]
    public void TheRollAgainstATroopShipCountsItsPenalty()
    {
        Put(EnemyPlanet, Interceptor, 40f);
        RollAlways(EnemyPlanet, 0.42);
        Ship troopShip = LoadedTroopShip(out _);
        LandUntilItFliesIn(troopShip, EnemyPlanet);
        Assert.IsTrue(Field.ApproachOf(troopShip) is { HitAt: > 0f }, "a roll of 42 downs a troop ship facing 45%, where it would spare a shuttle");
    }

    [TestMethod]
    public void AHostileCraftHoldsItsSquadForItsApproachThenLandsItInTheStagingAreaAndTakesOffASecondLater()
    {
        Ship shuttle = CarrierShuttle(out Troop squad);
        LandUntilItFliesIn(shuttle, EnemyPlanet);
        FieldApproach approach = Field.ApproachOf(shuttle);
        Assert.IsNotNull(approach, "at touchdown the craft starts its approach on the field");
        Assert.IsTrue(approach.Hostile, "an attacker's");
        Assert.IsTrue(Field.Fighting, "which starts the fight with the planet's combat buildings");
        Assert.IsTrue(shuttle.GetOurTroops().Contains(squad) && !EnemyPlanet.Troops.Contains(squad), "its squad held aboard");

        StepWhile(() => approach.Seconds < 2f);
        Assert.IsTrue(Field.Fighting && !EnemyPlanet.Troops.Contains(squad), "the fight holds while the craft comes in");
        GroundFightRecord record = Field.Record;

        double landed = 2.0 + StepWhile(() => !EnemyPlanet.Troops.Contains(squad));
        AssertEqual(0.05f, AirDefense.FlightSeconds, (float)landed, "the squad lands once the approach is over");
        Assert.AreSame(record, Field.Record, "into the fight its approach started, which goes on with its record");
        foreach (TroopUnit unit in squad.Units)
        {
            Assert.IsTrue(GroundFight.InStaging(unit), "in the staging area");
            AssertLessThan(Math.Abs(unit.X - approach.Spot.X), GroundFight.EntrySpread, "around the craft's spot");
        }
        Assert.IsTrue(shuttle is { Active: true, IsLanding: true }, "the craft stays down a while");

        double down = StepWhile(() => shuttle.IsLanding);
        AssertEqual(0.05f, AirDefense.GroundSeconds, (float)down, "a second, then takes off");
        Assert.IsTrue(shuttle.IsLaunching, "and flies off");
    }

    [TestMethod]
    public void AnApproachHoldsTheFightSoTheOwnersAlliesStayOnThePlanet()
    {
        Ally(Enemy, ThirdMajor);
        SetWar(ThirdMajor, Player, atWar: true);
        Troop ally = ResourceManager.CreateTroop("Space Marine", ThirdMajor);
        Assert.IsTrue(ally.TryLandTroop(EnemyPlanet), "setup: an ally of the owner stands on the planet");
        Ship shuttle = CarrierShuttle(out _);
        LandUntilItFliesIn(shuttle, EnemyPlanet);

        StepWhile(() => Field.ApproachOf(shuttle) is { Landed: false });
        Assert.IsTrue(EnemyPlanet.Troops.Contains(ally), "the ally is not sent away while an attacker comes in");
    }

    [TestMethod]
    public void AShotDownCraftDiesWithItsSquadAndKillsTheGroundUnitsWhereItFalls()
    {
        Put(EnemyPlanet, Interceptor, AirDefense.MostChance);
        RollAlways(EnemyPlanet, 0.1);
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(defenders.TryLandTroop(EnemyPlanet), "setup: the owner's squad stands on the planet");
        float ordnanceOut = Carrier.Carrier.OrdnanceInSpace;
        Ship shuttle = CarrierShuttle(out Troop squad);
        AssertGreaterThan(Carrier.Carrier.OrdnanceInSpace, ordnanceOut, "setup: the shuttle's launch took the carrier's ordnance");
        LandUntilItFliesIn(shuttle, EnemyPlanet);
        FieldApproach approach = Field.ApproachOf(shuttle);
        Assert.IsFalse(approach.BlownUp, "setup: a roll under the crash's chance brings the craft down whole");
        float hitX = AirDefense.CourseAt(approach, approach.HitAt).X;
        Assert.IsTrue(hitX <= GroundFight.FieldWidth + 0.01f && hitX > GroundFight.StagingWidth,
                      "the roll under the chance hits the craft over the battlefield, before it reaches the staging area");
        Assert.IsTrue(approach.FallSpot.X >= GroundFight.StagingWidth && approach.FallSpot.X <= AirDefense.FarthestFallX(approach.Spot)
                      && approach.FallSpot.Y >= 0f && approach.FallSpot.Y <= GroundFight.FieldDepth, "to fall onto the battlefield");
        AssertEqual(0.01f, approach.FallSpot.X, AirDefense.FallX(approach.Spot, approach.HitAt),
                    "the hit timed for its speed to carry it onto its fall spot");
        Deploy(defenders, approach.FallSpot.X, approach.FallSpot.Y);

        double hit = StepWhile(() => shuttle.Active);
        AssertEqual(0.05f, approach.HitAt, (float)hit, "the craft is destroyed when hit");
        Assert.IsFalse(EnemyPlanet.Troops.Contains(squad), "with its squad, which never lands");
        AssertEqual(0.001f, ordnanceOut, Carrier.Carrier.OrdnanceInSpace, "and its carrier counts it lost, as a shuttle dying in space");

        double fell = hit + StepWhile(() => Field.ApproachOf(shuttle) != null);
        AssertEqual(0.05f, approach.HitAt + AirDefense.FallSeconds, (float)fell, "it falls onto the battlefield");
        Assert.IsTrue(defenders.IsDead && !EnemyPlanet.Troops.Contains(defenders), "killing the ground units where it falls");
    }

    [TestMethod]
    public void ACrashingCraftIsHitOverTheBattlefieldWhenItsSpeedWillCarryItOntoItsFallSpot()
    {
        var spot = new Vector2(GroundFight.StagingWidth / 2f, 60f);
        float farthest = AirDefense.FarthestFallX(spot);
        AssertEqual(0.01f, GroundFight.FieldWidth, AirDefense.CourseAt(spot, true, AirDefense.CrashHitTime(spot, farthest)).X,
                    "one falling on the far side is hit as it comes over the field");
        for (float share = 0f; share <= 1f; share += 0.25f)
        {
            float fallX = GroundFight.StagingWidth + share * (farthest - GroundFight.StagingWidth);
            float hitAt = AirDefense.CrashHitTime(spot, fallX);
            AssertEqual(0.01f, fallX, AirDefense.FallX(spot, hitAt), $"its speed carries it onto its fall spot, {share} of the way across");
            Assert.IsTrue(AirDefense.CourseAt(spot, true, hitAt).X > GroundFight.StagingWidth, "hit before it reaches the staging area");
        }
    }

    [TestMethod]
    public void ACraftWithNoRoomLeftOnItsSideForItTakesOffWithItsSquad()
    {
        for (int i = 0; i < TroopManager.MaxSquadsASide - 1; ++i)
            EnemyPlanet.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        AssertEqual(1, EnemyPlanet.RoomForSquads(Player), "setup: room for one more of our squads");
        Ship a = CarrierShuttle(out Troop squadA);
        Ship b = CarrierShuttle(out Troop squadB);
        a.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true);
        b.AI.OrderLandAllTroops(EnemyPlanet, clearOrders: true);
        StepWhile(() => Field.ApproachOf(a) == null && Field.ApproachOf(b) == null, timeout: 60);
        RunObjectsSim(1f);

        Assert.IsTrue(Field.Approaches?.Length == 1, "the one room left goes to the first craft coming in");
        (Ship refused, Troop kept) = Field.ApproachOf(a) == null ? (a, squadA) : (b, squadB);
        Assert.IsTrue(refused is { Active: true, IsLanding: false } && refused.GetOurTroops().Contains(kept),
                      "the other takes off with its squad, never rolled against the air defense");
        Assert.IsFalse(EnemyPlanet.Troops.Contains(kept), "which never landed");
    }

    [TestMethod]
    public void ACraftBlownUpInTheSkyKillsNothingOnTheGround()
    {
        Put(EnemyPlanet, Interceptor, AirDefense.MostChance);
        RollAlways(EnemyPlanet, 0.6);
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(defenders.TryLandTroop(EnemyPlanet), "setup: the owner's squad stands on the planet");
        Ship shuttle = CarrierShuttle(out Troop squad);
        LandUntilItFliesIn(shuttle, EnemyPlanet);
        FieldApproach approach = Field.ApproachOf(shuttle);
        Assert.IsTrue(approach is { HitAt: > 0f, BlownUp: true }, "a roll over the crash's chance blows the hit craft up in the sky");
        SDGraphics.Vector3 blast = AirDefense.CourseAt(approach, approach.HitAt);
        Deploy(defenders, Math.Max(blast.X, GroundFight.StagingWidth + GroundFight.EntrySpread), blast.Y);

        StepWhile(() => Field.ApproachOf(shuttle) != null);
        Assert.IsTrue(!shuttle.Active && !EnemyPlanet.Troops.Contains(squad), "the craft and its squad are lost");
        Assert.IsTrue(!defenders.IsDead && EnemyPlanet.Troops.Contains(defenders), "but its debris kills nothing on the ground");
        Assert.IsFalse(Field.Ruins.Any(r => r.Wreck), "and leaves no wreck");
    }

    [TestMethod]
    public void ADefendersCraftDuringAFightIsNeverRolledAndLandsAtTheBuildings()
    {
        Put(Colony, Interceptor, AirDefense.MostChance);
        RollAlways(Colony, 0.5);
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(raiders.TryLandTroop(Colony) && Colony.Troops.Field.Fighting, "setup: a fight on our colony");
        Ship troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, Colony.Position + new Vector2(Colony.Radius + 3000, 0));
        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        squad.LandOnShip(troopShip);

        LandUntilItFliesIn(troopShip, Colony);
        FieldApproach approach = Colony.Troops.Field.ApproachOf(troopShip);
        Assert.IsTrue(approach is { Hostile: false, HitAt: 0f }, "our own craft is never rolled against our air defense");
        StepWhile(() => !Colony.Troops.Contains(squad));
        foreach (TroopUnit unit in squad.Units)
            AssertGreaterThan(unit.X, GroundFight.FieldWidth - GroundFight.EntrySpread - 0.01f, "it lands behind the combat buildings");
    }

    [TestMethod]
    public void AnApproachIsSavedWithItsPlanet()
    {
        Ship shuttle = CarrierShuttle(out Troop squad);
        LandUntilItFliesIn(shuttle, EnemyPlanet);
        StepWhile(() => Field.ApproachOf(shuttle).Seconds < 2f);

        SavedGame save = Universe.Save("UnitTest.AirDefense", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Planet planet = loaded.UState.GetPlanet(EnemyPlanet.Id);
        Ship craft = loaded.UState.Objects.FindShip(shuttle.Id);
        FieldApproach approach = planet.Troops.Field.ApproachOf(craft);
        Assert.IsNotNull(approach, "the approach is saved with its planet");
        Assert.IsTrue(approach.Loyalty == craft.Loyalty && approach.Shuttle, "with its craft's empire and kind, which the field draws");
        Assert.IsTrue(!string.IsNullOrEmpty(approach.Style) && approach.Style == craft.ShipData.ShipStyle, "and its design's race");
        Assert.IsTrue(craft.LandShip.FliesIn, "and the craft still waits on it");
        AssertEqual(0.05f, 2f, approach.Seconds, "two seconds into it");

        Troop loadedSquad = craft.GetOurTroops().First();
        double rest = StepWhile(loaded, () => !planet.Troops.Contains(loadedSquad));
        AssertEqual(0.05f, AirDefense.FlightSeconds - 2f, (float)rest, "it lands its squad when the approach is over");
    }
}
