using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.Utils;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;
using Color = Microsoft.Xna.Framework.Color;

namespace UnitTests.Troops;

/// <summary>
/// A vehicle troop type's XML can mark it Airborne (3233): it carries at most 3 weapons and 2 gear pieces, the Armory
/// says it is airborne, and unguided weapons, a combat building's too, hit it at 25% less of their chance while guided
/// ones hit it as anything else (3234); a weapon with less than 10 range cannot hit it at all, so its wielder never
/// picks it as a target (3287), unless the wielder flies too (3336). An infantry body marked Airborne fights on the ground. In the zoomed fight an
/// airborne unit flies 0.6 of its picture's height above its shadow, bobbing out of step with the others, with two
/// flickering orange jets under its hull that its XML can move and recolor, and its bars above it (3238-3241).
/// </summary>
[TestClass]
public class AirborneTests : StarDriveTest
{
    const string Gun = "TEST_AirborneGun";
    readonly Planet Homeworld;
    readonly Troop Tank;
    bool TankWasAirborne;
    int TankWeaponSlots, TankGearSlots;

    public AirborneTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop("Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Tank), "setup: the Spider Tank");
        TankWasAirborne = Tank.Airborne;
        TankWeaponSlots = Tank.WeaponSlots;
        TankGearSlots = Tank.GearSlots;
    }

    [TestCleanup]
    public void RestoreTheTank()
    {
        Tank.Airborne = TankWasAirborne;
        Tank.WeaponSlots = TankWeaponSlots;
        Tank.GearSlots = TankGearSlots;
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
    }

    static WeaponTemplate Weapon(bool guided)
    {
        return new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = 0.001f, HitChance = 100f, FireDelay = 100f, ProjectileCount = 50,
            ProjectileSpeed = 100f, GroundEffectiveRange = 200f, GroundMaxRange = 200f, GroundTarget = GroundTarget.Units,
            Tag_Guided = guided,
        };
    }

    int Planets;

    Planet QuietPlanet()
    {
        Planet p = AddHomeWorldToEmpire(new Vector2(400_000 + 200_000 * ++Planets), Player);
        DisarmBuildings(p);
        return p;
    }

    (Planet, Troop, Troop) Lanes()
    {
        Planet p = QuietPlanet();
        Troop soldiers = ResourceManager.CreateTroop("Space Marine", Enemy);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        p.AddTroop(soldiers);
        p.AddTroop(tanks);
        Assert.IsTrue(p.Troops.Contains(soldiers) && p.Troops.Contains(tanks), "setup: both on the planet");
        foreach (TroopUnit unit in soldiers.Units)
        {
            unit.X = 60f;
            unit.Y = 30f;
            unit.Weapon = Gun;
            unit.Cooldown = 0f;
        }
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.X = 110f;
            unit.Y = 30f;
            unit.HP = 1_000_000f;
            unit.Cooldown = 1000f;
        }
        return (p, soldiers, tanks);
    }

    float HitShareOfOneVolley(bool airborne, bool guided)
    {
        Tank.Airborne = airborne;
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.AddGroundWeaponForTesting(Weapon(guided));
        (Planet p, Troop soldiers, Troop tanks) = Lanes();
        Assert.AreEqual(airborne, tanks.IsAirborne, "setup: the tanks fly or not");
        GroundShotInFlight[] volley = new GroundShotInFlight[0];
        for (int i = 0; i < 20 && volley.Length < 500; ++i)
        {
            GroundFight.Update(p, 0.02f);
            volley = p.Troops.Field.ShotsInFlight?.Where(s => s.ShooterTroop == soldiers).ToArray() ?? volley;
        }
        Assert.IsTrue(volley.Length >= 500, $"setup: the soldiers fire a volley at the tanks: {volley.Length} shots");
        return volley.Count(s => s.Hit) / (float)volley.Length;
    }

    [TestMethod]
    public void UnguidedWeaponsHitAnAirborneUnitAtAQuarterLessOfTheirChanceAndGuidedOnesAsAnythingElse()
    {
        float ground = HitShareOfOneVolley(airborne: false, guided: false);
        Assert.AreEqual(1f, ground, 0.0001f, "a 100% weapon hits a tank on the ground every time");
        float unguided = HitShareOfOneVolley(airborne: true, guided: false);
        Assert.AreEqual(0.75f, unguided, 0.06f, "but an airborne one only three times in four");
        float guided = HitShareOfOneVolley(airborne: true, guided: true);
        Assert.AreEqual(1f, guided, 0.0001f, "while a guided weapon still hits it every time");
    }

    bool AntlionsGoFor(bool airborne)
    {
        Tank.Airborne = airborne;
        Planet p = QuietPlanet();
        Troop antlions = ResourceManager.CreateTroop("Antlion", Enemy);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        p.AddTroop(antlions);
        p.AddTroop(tanks);
        Assert.IsTrue(p.Troops.Contains(antlions) && p.Troops.Contains(tanks), "setup: both on the planet");
        Assert.IsTrue(antlions.Units.All(u => troopWeaponRange(antlions, u) < GroundFight.LeastAirborneReach), "setup: claws");
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.HP = 1_000_000f;
            unit.Cooldown = 1000f;
        }
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(p, 0.02f);
        return antlions.Units.Any(u => u.Target != null && tanks.Units.ContainsRef(u.Target));

        static float troopWeaponRange(Troop troop, TroopUnit unit) => troop.UnitWeapon(unit).GroundMaxRange;
    }

    [TestMethod]
    public void AWeaponWithLessThanTenRangeCannotHitAnAirborneUnitSoItsWielderNeverPicksIt()
    {
        Assert.IsTrue(AntlionsGoFor(airborne: false), "Antlions go for a tank on the ground");
        Assert.IsFalse(AntlionsGoFor(airborne: true), "but not for one in the air, which their mandibles cannot reach");
        AssertEqual(0.0001f, 10f, GroundFight.LeastAirborneReach, "a range of 10 or more reaches it (3287)");
        Tank.Airborne = true;
        Troop flying = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.IsTrue(GroundFight.CanHit(ResourceManager.GetGroundWeaponOrNull("Basic Rifle"), null, flying), "a rifle can");
        Assert.IsFalse(GroundFight.CanHit(ResourceManager.GetGroundWeaponOrNull("Wyvern Talons"), null, flying), "talons cannot");
    }

    [TestMethod]
    public void AnAirborneUnitReachesAnotherInTheAirWithAWeaponOfLessThanTenRange()
    {
        Tank.Airborne = true;
        Planet p = QuietPlanet();
        Troop attackers = ResourceManager.CreateTroop("Spider Tank", Enemy);
        Troop defenders = ResourceManager.CreateTroop("Spider Tank", Player);
        p.AddTroop(attackers);
        p.AddTroop(defenders);
        Assert.IsTrue(p.Troops.Contains(attackers) && p.Troops.Contains(defenders), "setup: both in the air over the planet");
        foreach (TroopUnit unit in attackers.Units)
            unit.Weapon = "Wyvern Talons";
        foreach (TroopUnit unit in defenders.Units)
        {
            unit.HP = 1_000_000f;
            unit.Cooldown = 1000f;
        }
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(p, 0.02f);
        Assert.IsTrue(attackers.Units.Any(u => u.Target != null && defenders.Units.ContainsRef(u.Target)),
                      "flying units with talons go for the enemy flying beside them (3336)");

        IWeaponTemplate talons = ResourceManager.GetGroundWeaponOrNull("Wyvern Talons");
        Assert.IsTrue(GroundFight.CanHit(talons, attackers, defenders), "an airborne wielder's talons reach an airborne target");
        Assert.IsFalse(GroundFight.CanHit(talons, ResourceManager.CreateTroop("Antlion", Enemy), defenders), "a wielder on the ground's do not");
        Assert.IsFalse(GroundFight.CanHit(talons, null, defenders), "nor a combat building's");
    }

    [TestMethod]
    public void ShortWeaponsTurnToTheCombatBuildingsWhenOnlyAirborneEnemiesAreLeft()
    {
        Tank.Airborne = true;
        ArmedBuilding(Homeworld);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        Troop antlions = ResourceManager.CreateTroop("Antlion", Enemy);
        Homeworld.AddTroop(tanks);
        Homeworld.AddTroop(antlions);
        Deploy(antlions);
        Assert.IsTrue(Homeworld.Troops.Contains(tanks) && Homeworld.Troops.Contains(antlions), "setup: both on the planet");
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = 0.001f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 3f,
            GroundMaxRange = 5f, GroundTarget = GroundTarget.Units,
        });
        foreach (TroopUnit unit in antlions.Units)
            unit.Weapon = Gun;
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.HP = 1_000_000f;
            unit.Cooldown = 1000f;
        }
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        TroopUnit[] aiming = antlions.Units.Where(u => u.Alive && (u.Target != null || u.TargetBuilding != null)).ToArray();
        Assert.IsTrue(aiming.Length > 0, "setup: the Antlions pick targets");
        Assert.IsTrue(aiming.All(u => u.TargetBuilding != null),
                      "weapons for enemy troops first turn to the combat buildings, the tanks above being out of their reach");
    }

    [TestMethod]
    public void ACombatBuildingsSlotWithAShortWeaponLeavesAirborneEnemiesAlone()
    {
        Tank.Airborne = true;
        Building building = OnlyArmedBuilding(Homeworld);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Enemy);
        Homeworld.AddTroop(tanks);
        Deploy(tanks, building.FieldX - GroundFight.BuildingRadius - 3f, building.FieldY);
        Assert.IsTrue(Homeworld.Troops.Contains(tanks), "setup: airborne enemies 3 from the building, in a talon's reach");
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.HP = 1_000_000f;
            unit.Cooldown = 1000f;
            unit.Weapon = null;
        }
        Assert.IsTrue(building.GroundSlots > 0, "setup: the building has weapon slots");
        building.GroundSlotWeapons = Enumerable.Repeat("Wyvern Talons", building.GroundSlots).ToArray();
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(building.GroundSlotTargets == null || building.GroundSlotTargets.All(t => t == null),
                      "talons in its slots cannot reach the tanks above");
        building.GroundSlotWeapons = Enumerable.Repeat("Autocannon", building.GroundSlots).ToArray();
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(building.GroundSlotTargets.Any(t => t != null && tanks.Units.ContainsRef(t)), "an autocannon can");
    }

    [TestMethod]
    public void AnUnguidedBeamSwingingOntoAnAirborneUnitRollsItsMissAndAGuidedOneDoesNot()
    {
        IWeaponTemplate unguided = Weapon(guided: false);
        IWeaponTemplate guided = Weapon(guided: true);
        Troop ground = ResourceManager.CreateTroop("Spider Tank", Player);
        Tank.Airborne = true;
        Troop flying = ResourceManager.CreateTroop("Spider Tank", Player);
        var random = new SeededRandom(11);
        int lands = 0, guidedLands = 0, groundLands = 0;
        const int Tries = 4000;
        for (int i = 0; i < Tries; ++i)
        {
            if (GroundFight.SwingLands(unguided, flying, random)) ++lands;
            if (GroundFight.SwingLands(guided, flying, random)) ++guidedLands;
            Tank.Airborne = false;
            if (GroundFight.SwingLands(unguided, ground, random)) ++groundLands;
            Tank.Airborne = true;
        }
        Assert.AreEqual(0.75, lands / (double)Tries, 0.04, "three swings in four land on an airborne unit");
        AssertEqual(Tries, guidedLands, "every guided one does");
        AssertEqual(Tries, groundLands, "as does every swing onto a unit on the ground");
    }

    [TestMethod]
    public void TheArmorySaysAWeaponWithLessThanTenRangeCannotHitAirborneUnits()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.WeaponStatRows(ResourceManager.GetGroundWeaponOrNull("Wyvern Talons"), (label, value, _) => rows.Add(label, value));
            Assert.AreEqual(Localizer.Token(GameText.No), rows[GameText.ItemHitsAirborne], "talons cannot");
            rows.Clear();
            screen.WeaponStatRows(ResourceManager.GetGroundWeaponOrNull("Basic Rifle"), (label, value, _) => rows.Add(label, value));
            Assert.IsFalse(rows.ContainsKey(GameText.ItemHitsAirborne), "a rifle needs no such row");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void AnAirborneVehicleCarriesAtMostThreeWeaponsAndTwoGearPieces()
    {
        Tank.WeaponSlots = 6;
        Tank.GearSlots = 4;
        Tank.Airborne = false;
        Assert.IsTrue(Tank.WeaponSlotCount == 6 && Tank.GearSlotCount == 4, "setup: a ground vehicle takes 6 weapons and 4 gear pieces");
        Tank.Airborne = true;
        Assert.IsTrue(Tank.IsAirborne, "marked airborne in its XML");
        AssertEqual(Troop.MostAirborneWeaponSlots, Tank.WeaponSlotCount, "an airborne one at most 3 weapons");
        AssertEqual(Troop.MostAirborneGearSlots, Tank.GearSlotCount, "and 2 gear pieces");
        AssertEqual(3, Troop.MostAirborneWeaponSlots);
        AssertEqual(2, Troop.MostAirborneGearSlots);
        Troop squad = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.IsTrue(squad.IsAirborne, "its squads fly");
        Tank.Airborne = false;
        Troop older = ResourceManager.CreateTroop("Spider Tank", Player);
        Tank.Airborne = true;
        Assert.IsTrue(older.IsAirborne, "even one made before its body was airborne, as from an older save");

        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        bool was = marine.Airborne;
        try
        {
            marine.Airborne = true;
            Assert.IsFalse(marine.IsAirborne, "infantry marked airborne fights on the ground");
        }
        finally
        {
            marine.Airborne = was;
        }
    }

    [TestMethod]
    public void AnAirborneUnitBobsOutOfStepAboutSixTenthsOfItsHeightAboveTheGround()
    {
        float least = float.MaxValue, most = float.MinValue;
        for (int order = 0; order < 50; ++order)
        {
            float share = ZoomedTileView.AirLiftShare(3.1, order);
            least = System.Math.Min(least, share);
            most = System.Math.Max(most, share);
            AssertEqual(0.0001f, share, ZoomedTileView.AirLiftShare(3.1 + ZoomedTileView.AirBobCycle, order), "a slow bob, round and round");
        }
        Assert.IsTrue(least >= 0.54f - 0.0001f && most <= 0.66f + 0.0001f, $"0.6 of its height, give or take 0.06: {least} to {most}");
        Assert.IsTrue(most - least > 0.08f, "each unit out of step with the others");
        AssertEqual(0.0001f, 0.6f, ZoomedTileView.AirLift, "0.6 of its height (3238)");
    }

    [TestMethod]
    public void AnAirborneUnitsJetsSitUnderItsHullFlickerAndTurnWithItAndItsXmlCanMoveAndRecolorThem()
    {
        ZoomedTileView.JetsOf(Tank, out Vector2[] points, out Color color);
        Assert.IsTrue(points.Length == 2 && points[0] == new Vector2(48f, 87f) && points[1] == new Vector2(80f, 87f),
                      "two jets under the sides of its hull");
        Assert.AreEqual(new Color(255, 150, 60), color, "orange");

        var feet = new Vector2(100f, 200f);
        Vector2 right = ZoomedTileView.JetRoot(feet, new Vector2(80f, 87f), 128f, 0.5f, right: true);
        Vector2 left = ZoomedTileView.JetRoot(feet, new Vector2(80f, 87f), 128f, 0.5f, right: false);
        AssertEqual(0.001f, 108f, right.X, "where the picture puts it");
        AssertEqual(0.001f, 92f, left.X, "mirrored when the unit faces left");
        AssertEqual(0.001f, 200f + (87f - 128f * ZoomedTileView.FootShare) * 0.5f, right.Y);
        for (int i = 0; i < 100; ++i)
        {
            float flicker = ZoomedTileView.JetFlicker(i * 0.037, 3, i % 2);
            Assert.IsTrue(flicker >= 1f - ZoomedTileView.JetFlickerShare && flicker <= 1f + ZoomedTileView.JetFlickerShare, "flickering in length");
        }

        Vector2[] points0 = Tank.JetPoints;
        Color? tint0 = Tank.JetTint;
        try
        {
            Tank.JetPoints = new[] { new Vector2(60f, 90f) };
            Tank.JetTint = new Color(0, 255, 0);
            ZoomedTileView.JetsOf(Tank, out points, out color);
            Assert.IsTrue(points.Length == 1 && points[0] == new Vector2(60f, 90f), "its XML can place them");
            Assert.AreEqual(new Color(0, 255, 0), color, "and color them");
        }
        finally
        {
            Tank.JetPoints = points0;
            Tank.JetTint = tint0;
        }

        Assert.IsTrue(Troop.TryParseRgb(" 255, 150,60 ", out Color parsed) && parsed == new Color(255, 150, 60), "JetColor is R,G,B");
        Assert.IsFalse(Troop.TryParseRgb("256,0,0", out _) || Troop.TryParseRgb("1,2", out _) || Troop.TryParseRgb(null, out _),
                       "each from 0 to 255");
    }

    [TestMethod]
    public void AnAirborneUnitsBarsAreAboveItWhereAGroundUnitsAreBelowIt()
    {
        var feet = new Vector2(100f, 200f);
        const float frame = 50f;
        Assert.IsTrue(ZoomedTileView.BarTop(false, feet, frame) > feet.Y, "a ground unit's bars below its feet");
        float top = ZoomedTileView.BarTop(true, feet, frame);
        Assert.IsTrue(top < feet.Y - (ZoomedTileView.FootShare - ZoomedTileView.AirBarTop) * frame - 5f,
                      $"an airborne unit's above its hull: {top}");
    }

    [TestMethod]
    public void VanillasAirborneBodiesAreTheDroneAndTheRacesOwn()
    {
        Tank.Airborne = TankWasAirborne;
        string[] airborne = ResourceManager.TroopTypes.Where(t => ResourceManager.GetTroopTemplate(t, out Troop b) && b.IsAirborne)
                                                      .OrderBy(t => t).ToArray();
        Assert.AreEqual("Ancient Assault Drone, Cordrazine War Orb, Draylok Crescent Skimmer, Federation Gunship, Kulrathi Kite Gunship, "
                        + "Opteris Beetle Gunship, Pollop Sky Skrode, Ralyeh Jellyship, Vulfar Howler", string.Join(", ", airborne),
                        "the Remnant's drone (3286) and every race's own (3331)");
        foreach (string name in airborne)
        {
            Troop body = ResourceManager.GetTroopTemplate(name);
            Assert.IsTrue(body.WeaponSlotCount <= Troop.MostAirborneWeaponSlots && body.GearSlotCount <= Troop.MostAirborneGearSlots,
                          $"{name} is within an airborne body's slots");
        }
    }

    [TestMethod]
    public void TheArmorySaysABodyIsAirborneInItsListAndHeader()
    {
        Tank.Airborne = false;
        AssertEqual(string.Format(Localizer.Token(GameText.TroopUnitsCount), Tank.SquadSize), ArmoryBodyItem.UnitsLine(Tank), "a ground vehicle's units");
        Tank.Airborne = true;
        AssertEqual(string.Format(Localizer.Token(GameText.TroopUnitsAirborne), Tank.SquadSize), ArmoryBodyItem.UnitsLine(Tank),
                    "the body list says the airborne one is airborne");
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a design of it");
            StringAssert.StartsWith(screen.HeaderText(), string.Format(Localizer.Token(GameText.TroopAirborneName), Tank.Name),
                                    "and so does the Armory's header");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }
}
