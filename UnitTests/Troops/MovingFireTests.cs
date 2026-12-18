using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A shot fired on the move, while a unit closes in on its target or while a vehicle drives for its first weapon and
/// its other weapons fire, hits at 15% less of its chance, less 1.5 points for each level of its squad, so a squad at
/// level 10 aims as well on the move as standing still. Guided weapons lose nothing, and neither does a unit wearing a
/// piece that steadies its aim (Stabilized), which the Armory and the research screen show.
/// </summary>
[TestClass]
public class MovingFireTests : StarDriveTest
{
    const string Rifle = "TEST_MFRifle";
    const string Stub = "TEST_MFStub";
    const string Steady = "TEST_MFSteadyGun";
    const string Rocket = "TEST_MFRocket";
    const string Gyro = "TEST_MFGyro";
    const string Beam = "TEST_MFBeam";
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly int TankWeaponSlots, TankGearSlots;

    public MovingFireTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out TankBody), "setup: the Spider Tank");
        TankWeaponSlots = TankBody.WeaponSlots;
        TankGearSlots = TankBody.GearSlots;
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Gyro, Slot = GearSlot.Equipment, GroundMount = GroundMount.Vehicle, Stabilized = true,
        });
    }

    [TestCleanup]
    public void RestoreContent()
    {
        TankBody.WeaponSlots = TankWeaponSlots;
        TankBody.GearSlots = TankGearSlots;
        foreach (string uid in new[] { Rifle, Stub, Steady, Rocket, Beam })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveGroundGearForTesting(Gyro);
    }

    static IWeaponTemplate AddGun(string uid, GroundMount mount, float effective, float max, float delay, bool guided = false)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 0.001f, HitChance = 100f, FireDelay = delay, GroundEffectiveRange = effective,
            GroundMaxRange = max, GroundTarget = GroundTarget.Units, GroundMount = mount, Tag_Guided = guided,
        });
        return ResourceManager.GetGroundWeaponOrNull(uid);
    }

    Troop Targets(PlanetGridSquare tile, float x)
    {
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(marines, tile);
        foreach (TroopUnit unit in marines.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = x;
            unit.Y = TileFight.MiddleY;
        }
        return marines;
    }

    [TestMethod]
    public void AShotOnTheMoveKeeps85PercentOfItsChanceAndEachLevelWinsBack1Point5()
    {
        IWeaponTemplate rifle = AddGun(Rifle, GroundMount.Infantry, 10f, 200f, 1f);
        IWeaponTemplate rocket = AddGun(Rocket, GroundMount.Infantry, 10f, 200f, 1f, guided: true);
        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit unit = squad.Units[0];
        unit.Moving = false;
        AssertEqual(1f, TileFight.MovingFireShare(squad, unit, rifle), "standing, a shot keeps its whole chance");
        unit.Moving = true;
        AssertEqual(0.0001f, 0.85f, TileFight.MovingFireShare(squad, unit, rifle), "on the move, 15% less of it (3230)");
        squad.Level = 4;
        AssertEqual(0.0001f, 0.91f, TileFight.MovingFireShare(squad, unit, rifle), "each level takes 1.5 points off that");
        squad.Level = 10;
        AssertEqual(1f, TileFight.MovingFireShare(squad, unit, rifle), "so at level 10 nothing is lost");
        squad.Level = 0;
        AssertEqual(1f, TileFight.MovingFireShare(squad, unit, rocket), "a guided weapon loses nothing");
        AssertEqual(1f, TileFight.MovingFireShare(null, null, rifle), "nor does a building, which never moves");
    }

    [TestMethod]
    public void AUnitClosingInHitsAt85PercentOfItsChanceAtThatDistance()
    {
        IWeaponTemplate rifle = AddGun(Rifle, GroundMount.Infantry, 10f, 200f, 0.05f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop shooters = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(shooters, tile);
        Targets(tile, 150f);
        foreach (TroopUnit unit in shooters.Units)
        {
            unit.Weapon = Rifle;
            unit.Cooldown = 0f;
            unit.X = 50f;
            unit.Y = TileFight.MiddleY;
            unit.ClearTarget();
        }

        int shots = 0, hits = 0, standing = 0;
        double expected = 0.0, whole = 0.0, variance = 0.0;
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop != shooters)
                return;
            ++shots;
            if (shot.Hit)
                ++hits;
            if (!shot.ShooterUnit.Moving)
                ++standing;
            float distance = new Vector2(shot.ShooterUnit.X, shot.ShooterUnit.Y).Distance(new Vector2(shot.TargetUnit.X, shot.TargetUnit.Y));
            double chance = TileFight.HitChanceAt(rifle, distance) / 100.0;
            whole += chance;
            expected += chance * 0.85;
            variance += chance * 0.85 * (1.0 - chance * 0.85);
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < 60; ++i)
            TileFight.Update(tile, Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;

        Assert.IsTrue(shots >= 600, $"setup: many shots while closing in from 100 toward 10: {shots}");
        AssertEqual(0, standing, "setup: every shot was fired on the move");
        double sigma = Math.Sqrt(variance);
        Assert.IsTrue(Math.Abs(hits - expected) < 5.0 * sigma,
                      $"each hits at 85% of its chance at its distance (3230): {hits} hits, {expected:0} expected");
        Assert.IsTrue(hits < (expected + whole) / 2.0, $"well below its whole chance: {hits} hits of {whole:0}");
    }

    [TestMethod]
    public void AUnitThatHasClosedInAndStandsHitsAtItsWholeChanceAgain()
    {
        AddGun(Rifle, GroundMount.Infantry, 10f, 200f, 0.05f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Troop shooters = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(shooters, tile);
        Targets(tile, 62f);
        foreach (TroopUnit unit in shooters.Units)
        {
            unit.Weapon = Rifle;
            unit.Cooldown = 0f;
            unit.X = 50f;
            unit.Y = TileFight.MiddleY;
            unit.ClearTarget();
        }
        for (int i = 0; i < 10; ++i)
            TileFight.Update(tile, Homeworld, 0.1f);
        Assert.IsTrue(shooters.Units.All(u => !u.Moving), "setup: they closed the 2 units to their full-chance range and stand");

        int shots = 0, hits = 0;
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop != shooters)
                return;
            ++shots;
            if (shot.Hit)
                ++hits;
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < 30; ++i)
            TileFight.Update(tile, Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;
        Assert.IsTrue(shots >= 200, $"setup: many shots standing: {shots}");
        AssertEqual(shots, hits, "standing at their full-chance range, a sure shot never misses again");
    }

    (int hits, int shots) Drive(string weapons, Action<Troop> setup)
    {
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        TroopDesign design = TroopDesign.Parse("x", $"Version=5\nName=TEST_MF\nTroop=Spider Tank\nWeapons={weapons}\n");
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Enemy, out Troop tanks), "setup: the tanks");
        Homeworld.AddTroop(tanks, tile);
        Troop marines = Targets(tile, 150f);
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.X = 20f;
            unit.Y = TileFight.MiddleY;
            unit.Cooldown = 0f;
            unit.ResetMoreWeapons();
            unit.ClearTarget();
        }
        setup(tanks);

        int shots = 0, hits = 0;
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop != tanks || shot.Weapon.UID == Stub)
                return;
            ++shots;
            if (shot.Hit)
                ++hits;
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < 60; ++i)
            TileFight.Update(tile, Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;
        Homeworld.Troops.TryRemoveTroop(tile, tanks, quiet: true);
        Homeworld.Troops.TryRemoveTroop(tile, marines, quiet: true);
        Assert.IsTrue(shots >= 150, $"setup: the second weapon fires many shots: {shots}");
        return (hits, shots);
    }

    [TestMethod]
    public void AVehiclesOtherWeaponMissesWhileItDrivesUnlessItStandsIsTrainedGuidedOrSteadied()
    {
        TankBody.WeaponSlots = 2;
        TankBody.GearSlots = 2;
        AddGun(Stub, GroundMount.Vehicle, 5f, 5f, 1f);
        AddGun(Steady, GroundMount.Vehicle, 200f, 200f, 0.05f);
        AddGun(Rocket, GroundMount.Vehicle, 200f, 200f, 0.05f, guided: true);

        (int hits, int shots) driving = Drive($"{Stub} + {Steady}", _ => { });
        Assert.IsTrue(driving.hits > driving.shots * 0.7f && driving.hits < driving.shots * 0.97f,
                      $"driving for its first weapon, its other one misses some sure shots (3230): {driving.hits} of {driving.shots}");

        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Beam, Name = Beam, DamageAmount = 0.001f, HitChance = 100f, FireDelay = 0.01f, IsBeam = true, BeamDuration = 0.05f,
            GroundEffectiveRange = 200f, GroundMaxRange = 200f, GroundTarget = GroundTarget.Units, GroundMount = GroundMount.Vehicle,
        });
        (int hits, int shots) beams = Drive($"{Stub} + {Beam}", _ => { });
        Assert.IsTrue(beams.hits > beams.shots * 0.7f && beams.hits < beams.shots * 0.97f,
                      $"a beam started on the move misses some too: {beams.hits} of {beams.shots}");

        (int hits, int shots) standing = Drive($"{Stub} + {Steady}", tanks => tanks.UnitSpeed = 0f);
        AssertEqual(standing.shots, standing.hits, "standing still, it misses none");
        (int hits, int shots) trained = Drive($"{Stub} + {Steady}", tanks => tanks.Level = 10);
        AssertEqual(trained.shots, trained.hits, "nor at level 10");
        (int hits, int shots) guided = Drive($"{Stub} + {Rocket}", _ => { });
        AssertEqual(guided.shots, guided.hits, "nor with a guided weapon");
        (int hits, int shots) steadied = Drive($"{Stub} + {Steady}", tanks =>
        {
            foreach (TroopUnit unit in tanks.Units)
                unit.Equipment = Gyro;
        });
        AssertEqual(steadied.shots, steadied.hits, "nor wearing a piece that steadies its aim");
        (int hits, int shots) second = Drive($"{Stub} + {Steady}", tanks =>
        {
            foreach (TroopUnit unit in tanks.Units)
                unit.MoreGear[0] = Gyro;
        });
        AssertEqual(second.shots, second.hits, "in any of its gear slots");
    }

    [TestMethod]
    public void TheArmoryAndTheResearchScreenShowAPieceThatSteadiesItsWearersAim()
    {
        GroundGear gyro = ResourceManager.GetGroundGearOrNull(Gyro);
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.PieceStatRows(gyro, (label, value) => rows.Add(label, value));
            Assert.AreEqual(Localizer.Token(GameText.Yes), rows[GameText.ItemSteadyFire], "the Armory shows it");
            rows.Clear();
            screen.PieceStatRows(ResourceManager.GetGroundGearOrNull("Repair Kit"), (label, value) => rows.Add(label, value));
            Assert.IsFalse(rows.ContainsKey(GameText.ItemSteadyFire), "and no such row for a piece without it");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
        Assert.AreEqual(Localizer.Token(GameText.GroundGearStabilized), UnlockItem.GroundGearStats(gyro), "the research screen says so");
    }

    [TestMethod]
    public void TheArmoryMarksAGuidedWeaponButNotAnUnguidedOneNorABuildings()
    {
        IWeaponTemplate rocket = AddGun(Rocket, GroundMount.Infantry, 100f, 100f, 1f, guided: true);
        IWeaponTemplate rifle = AddGun(Rifle, GroundMount.Infantry, 100f, 100f, 1f);
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.WeaponStatRows(rocket, (label, value, _) => rows.Add(label, value));
            Assert.AreEqual(Localizer.Token(GameText.Yes), rows[GameText.ItemGuided], "the Armory marks a guided weapon");
            rows.Clear();
            screen.WeaponStatRows(rifle, (label, value, _) => rows.Add(label, value));
            Assert.IsFalse(rows.ContainsKey(GameText.ItemGuided), "but not an unguided one");
            rows.Clear();
            screen.WeaponStatRows(rocket, (label, value, _) => rows.Add(label, value), forBuilding: true);
            Assert.IsFalse(rows.ContainsKey(GameText.ItemGuided), "nor a building's, which never moves");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }
}
