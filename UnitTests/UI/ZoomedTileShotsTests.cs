using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.UI;

/// <summary>
/// The shots in the field view. The fight tells each shot in flight where it left, from which unit, and how long
/// it flies, and its landing event names the shot, its shooter and target units and where they stood. The view draws
/// each weapon in its own look and lands every shot on the fight's landing event, with the fight's own result: a hit
/// at the target's chest, a miss or a wasted shot on the ground beside it, the weapon's hit, an explosion for critical
/// hits, kills and explosive weapons, as big as its weapon's explosion radius makes it (3803), dust for misses, or a
/// melee strike. A shot stops following a target that falls,
/// and one that vanishes with no landing event is dropped quietly. Explosions and flamers leave fires for a few
/// seconds, and a combat building destroyed in the fight burns until it ends. A killed unit's body, one of its body's
/// fallen pictures picked at random, lies there until the fight ends, then fades; a soldier tips over first, a vehicle
/// turns to its wreck at once (3278-3280), which burns, then smokes until the fight ends (3283); an airborne one crashes
/// nose-down trailing smoke, keeping its speed, and bursts into its wreck where it lands (3291). While the field is open,
/// the combat screen shows the planet's shots in the view, and only its own planet's shots are queued for it. A hit a
/// unit's shield took flashes its shield bubble for a moment (3180), and a unit healed in a fight has green plus signs
/// rise off it (3185).
/// </summary>
[TestClass]
public class ZoomedTileShotsTests : StarDriveTest
{
    const string Gun = "TEST_ZoomGun";
    const string Ray = "TEST_ZoomBeam";
    const string Flamer = "TEST_ZoomFlamer";
    const string Blast = "TEST_ZoomBlast";
    const string Rocket = "TEST_ZoomRocket";
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;
    ZoomedTileShots Shots => Screen.ZoomedTile.Shots;
    GroundField Field => Homeworld.Troops.Field;
    const float ShooterX = 60f;
    const float TargetX = 110f;

    public ZoomedTileShotsTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(Ray);
        ResourceManager.RemoveGroundWeaponForTesting(Flamer);
        ResourceManager.RemoveGroundWeaponForTesting(Blast);
        ResourceManager.RemoveGroundWeaponForTesting(Rocket);
    }

    static IWeaponTemplate AddFlamer()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Flamer, Name = Flamer, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 100f,
            GroundEffectiveRange = 100f, GroundMaxRange = 200f, ProjectileSpeed = 40f, ProjectileTexturePath = "blank",
        });
        return Weapon(Flamer);
    }

    static IWeaponTemplate Weapon(string uid) => ResourceManager.GetGroundWeaponOrNull(uid);

    static void AddGun(float speed)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 100f, GroundMaxRange = 200f,
            ProjectileSpeed = speed, ProjectileTexturePath = "superlong_yellow",
        });
    }

    Troop Place(string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    (Troop, Troop) Lanes()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Place("Space Marine", Enemy);
        Troop targets = Place("Space Marine", Player);
        for (int i = 0; i < shooters.Units.Count; ++i)
        {
            shooters.Units[i].X = ShooterX;
            shooters.Units[i].Y = 5f * (i + 1);
            targets.Units[i].X = TargetX;
            targets.Units[i].Y = 5f * (i + 1);
        }
        return (shooters, targets);
    }

    (Troop, Troop) TankLanes()
    {
        DisarmBuildings(Homeworld);
        Troop soldiers = Place("Space Marine", Enemy);
        Troop tanks = Place("Spider Tank", Player);
        for (int i = 0; i < soldiers.Units.Count; ++i)
        {
            soldiers.Units[i].X = ShooterX;
            soldiers.Units[i].Y = 5f * (i + 1);
        }
        for (int i = 0; i < tanks.Units.Count; ++i)
        {
            tanks.Units[i].X = TargetX;
            tanks.Units[i].Y = 10f * (i + 1);
        }
        return (soldiers, tanks);
    }

    static void Arm(Troop troop, string weapon)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = 0f;
        }
    }

    GroundShotInFlight InFlight(Troop shooters, int lane, Troop targets, string weapon, bool hit, bool critical = false)
    {
        TroopUnit from = shooters.Units[lane];
        return new GroundShotInFlight
        {
            Owner = shooters.Loyalty, ShooterTroop = shooters, ShooterUnit = from, TargetUnit = targets.Units[lane],
            Weapon = weapon, Hit = hit, Critical = critical, FlightTime = 1f, TimeLeft = 0.5f, FromX = from.X, FromY = from.Y,
        };
    }

    void Track(double clock, params GroundShotInFlight[] shots)
    {
        View.Open();
        Field.ShotsInFlight = new Array<GroundShotInFlight>();
        foreach (GroundShotInFlight shot in shots)
            Field.ShotsInFlight.Add(shot);
        Shots.Update(clock);
        AssertEqual(shots.Length, Shots.InFlight, "setup: the view sees the shots in flight");
        Field.ShotsInFlight = null;
    }

    GroundShot Landing(GroundShotInFlight flight, bool hit, bool critical = false, bool killed = false,
                       bool wasted = false)
    {
        TroopUnit target = flight.TargetUnit;
        Troop targets = Homeworld.Troops.FieldTroops.First(t => t.Units.ContainsRef(target));
        return new GroundShot(Homeworld, flight.ShooterTroop, flight.ShooterUnit, null, wasted ? null : targets, target, null,
                              Weapon(flight.Weapon), hit, critical, killed, flight, flight.FromX, flight.FromY, target.X, target.Y,
                              missLeft: flight.MissLeft, burstRadius: GroundFight.BurstRadiusOf(Weapon(flight.Weapon), flight.Owner));
    }

    void LandAll(double clock, params GroundShotInFlight[] shots)
    {
        Track(clock, shots);
        foreach (GroundShotInFlight shot in shots)
            View.OnShotLanded(Landing(shot, shot.Hit), clock + 0.02);
        Shots.Update(clock + 0.02);
    }

    [TestMethod]
    public void AShotAShieldTookFlashesItsTargetsShieldBubbleForAMoment()
    {
        AddGun(speed: 0f);
        (Troop shooters, Troop targets) = Lanes();
        View.Open();
        Shots.Update(10.0);
        GroundShot Shot(TroopUnit target, bool shielded)
            => new(Homeworld, shooters, shooters.Units[0], null, targets, target, null, Weapon(Gun), hit: true, critical: false, killed: false,
                   shooterX: ShooterX, shooterY: 5f, targetX: target.X, targetY: target.Y, shielded: shielded);
        View.OnShotLanded(Shot(targets.Units[0], shielded: true), 10.0);
        View.OnShotLanded(Shot(targets.Units[1], shielded: false), 10.0);
        Assert.IsTrue(Shots.ShieldHits.TryGetValue(targets.Units[0], out double at) && at == 10.0,
                      "a hit a shield took starts its unit's bubble (3180)");
        Assert.IsFalse(Shots.ShieldHits.ContainsKey(targets.Units[1]), "a hit no shield took does not");
        Shots.Update(10.0 + ZoomedTileView.ShieldFlashTime / 2.0);
        Assert.IsTrue(Shots.ShieldHits.ContainsKey(targets.Units[0]), "the bubble lasts its flash");
        Shots.Update(10.0 + ZoomedTileView.ShieldFlashTime + 0.05);
        AssertEqual(0, Shots.ShieldHits.Count, "and is forgotten after it");
    }

    static void AddRay()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Ray, Name = Ray, GroundDamageSoft = 1f, GroundDamageHard = 1f, HitChance = 100f, FireDelay = 100f, IsBeam = true, BeamDuration = 2f,
            BeamThickness = 40, BeamTexture = "beam_red", GroundEffectiveRange = 100f, GroundMaxRange = 200f,
        });
    }

    [TestMethod]
    public void ABeamSoundsWhenItStartsLandsOnlyTheKillItMakesAndFlashesTheShieldItBurns()
    {
        AddRay();
        (Troop shooters, Troop targets) = Lanes();
        View.Open();
        Shots.Update(10.0);
        GroundShot Event(bool killed)
            => new(Homeworld, shooters, shooters.Units[0], null, targets, targets.Units[0], null, Weapon(Ray), hit: true, critical: false,
                   killed: killed, shooterX: ShooterX, shooterY: 5f, targetX: TargetX, targetY: 5f);
        View.OnShotLanded(Event(killed: false), 10.0);
        AssertEqual(0, Shots.Impacts.Count, "a beam's start lands nothing: it burns while it runs");
        View.OnShotLanded(Event(killed: true), 10.5);
        AssertEqual(1, Shots.Impacts.Count, "the kill it makes lands as a hit");

        Field.Beams = new()
        {
            new GroundBeam
            {
                ShooterTroop = shooters, ShooterUnit = shooters.Units[0], TargetUnit = targets.Units[1], Weapon = Ray,
                Hit = true, Shielded = true, TimeLeft = 1f, Duration = 2f,
            },
        };
        Shots.Update(11.0);
        Assert.IsTrue(Shots.ShieldHits.ContainsKey(targets.Units[1]), "a running beam a shield takes flashes its bubble");
        Field.Beams = null;

        AssertEqual(0.001f, 0f, ZoomedTileShots.RunningBeamAlpha(2f, 2f, 0.0), "a beam fades in");
        AssertEqual(0.001f, 0f, ZoomedTileShots.RunningBeamAlpha(2f, 0f, 0.0), "and out");
        Assert.IsTrue(ZoomedTileShots.RunningBeamAlpha(2f, 1f, 0.0) > 0.79f, "and burns bright between, with a flicker");
        AssertEqual(0.001f, 2f * ZoomedTileShots.BeamWidth, ZoomedTileShots.RunningBeamWidth(Weapon(Ray)),
                    "twice as thick as a flash for a BeamThickness of 40, twice a ship beam's 20");
    }

    [TestMethod]
    public void EachShotInFlightKnowsItsShooterUnitWhereItLeftAndHowLongItFlies()
    {
        AddGun(speed: 100f);
        (Troop shooters, Troop targets) = Lanes();
        Arm(shooters, Gun);
        Arm(targets, null);
        GroundFight.Update(Homeworld, 0.02f);

        Assert.IsNotNull(Field.ShotsInFlight, "setup: the shooters fired");
        AssertEqual(shooters.Units.Count, Field.ShotsInFlight.Count, "setup: one shot from each unit");
        foreach (GroundShotInFlight shot in Field.ShotsInFlight)
        {
            Assert.IsTrue(shooters.Units.ContainsRef(shot.ShooterUnit), "the unit that fired it");
            AssertEqual(0.001f, shot.ShooterUnit.X, shot.FromX, "where it left");
            AssertEqual(0.001f, shot.ShooterUnit.Y, shot.FromY);
            float distance = new Vector2(shot.FromX, shot.FromY).Distance(new Vector2(shot.TargetUnit.X, shot.TargetUnit.Y));
            AssertEqual(0.001f, distance / 100f, shot.FlightTime, "its distance at 100 a second");
        }
    }

    [TestMethod]
    public void ALandingShotNamesItsShooterAndTargetUnits()
    {
        AddGun(speed: 0f);
        (Troop shooters, Troop targets) = Lanes();
        Arm(shooters, Gun);
        Arm(targets, null);
        var landed = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => landed.Add(shot);
        GroundFight.Update(Homeworld, 0.02f);

        AssertEqual(shooters.Units.Count, landed.Count, "setup: an instant shot from each unit landed");
        foreach (GroundShot shot in landed)
        {
            Assert.IsTrue(shooters.Units.ContainsRef(shot.ShooterUnit), "the unit that fired it");
            Assert.IsTrue(targets.Units.ContainsRef(shot.TargetUnit), "and the unit it was fired at");
            Assert.AreSame(shot.ShooterUnit.Target, shot.TargetUnit, "its target");
            AssertEqual(0.001f, shot.ShooterUnit.X, shot.ShooterX, "where the shooter stood");
            AssertEqual(0.001f, shot.TargetUnit.Y, shot.TargetY, "and where its target stood");
            Assert.IsNull(shot.Flight, "a shot that never flew");
        }
    }

    [TestMethod]
    public void AFlyingShotsLandingNamesTheShotItself()
    {
        AddGun(speed: 1000f);
        (Troop shooters, Troop targets) = Lanes();
        Arm(shooters, Gun);
        Arm(targets, null);
        GroundFight.Update(Homeworld, 0.02f);
        GroundShotInFlight[] flying = Field.ShotsInFlight.ToArray();
        var landed = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => landed.Add(shot);
        GroundFight.Update(Homeworld, 0.2f);

        AssertEqual(shooters.Units.Count, landed.Count, "setup: every shot landed");
        foreach (GroundShot shot in landed)
            Assert.IsTrue(flying.ContainsRef(shot.Flight), "each names the shot that flew");
    }

    [TestMethod]
    public void ABuildingsShotLeavesFromItsEdgeTowardItsTarget()
    {
        GroundField.PlaceBuildings(Homeworld);
        Building b = ArmedBuilding(Homeworld);
        var target = new TroopUnit { X = b.FieldX - 20f, Y = b.FieldY };
        GroundFight.ShotStart(null, b, target, out float x, out float y);
        AssertEqual(0.001f, b.FieldX - GroundFight.BuildingRadius, x, "from the edge on the target's side");
        AssertEqual(0.001f, b.FieldY, y);

        var shooter = new TroopUnit { X = 12f, Y = 34f };
        GroundFight.ShotStart(shooter, null, target, out x, out y);
        AssertEqual(0.001f, 12f, x, "a unit's shot leaves from the unit");
        AssertEqual(0.001f, 34f, y);
    }

    [TestMethod]
    public void ParticlesAreDrawnWhereTheFieldIsSeenInPerspective()
    {
        void Check(float x, float y, string where)
        {
            Vector3 world = Shots.World(new Vector2(x, y));
            Vector2 drawn = View.FieldToScreen(x, y);
            float pixels = View.Scale / ZoomedTileShots.WorldPerUnit;
            Assert.AreEqual(drawn.X, View.Field.X + world.X * pixels, 0.01f, where + ": across");
            Assert.AreEqual(drawn.Y, View.Field.Y + world.Y * pixels, 0.01f, where + ": down");
        }
        Check(0f, 0f, "the far edge's left corner");
        Check(GroundFight.FieldWidth, 0f, "the far edge's right corner");
        Check(0f, GroundFight.FieldDepth, "the near edge's left corner");
        Check(GroundFight.MiddleX + 30f, GroundFight.MiddleY - 20f, "a point in the field");
    }

    [TestMethod]
    public void EachKindOfWeaponHasItsOwnLook()
    {
        Assert.AreEqual(ZoomedTileShots.Look.Tracer, ZoomedTileShots.LookOf(Weapon("Basic Rifle")));
        Assert.AreEqual(ZoomedTileShots.Look.Ball, ZoomedTileShots.LookOf(Weapon("Photon Rifle")));
        Assert.AreEqual(ZoomedTileShots.Look.Rocket, ZoomedTileShots.LookOf(Weapon("Rocket Launcher")));
        Assert.AreEqual(ZoomedTileShots.Look.Flame, ZoomedTileShots.LookOf(AddFlamer()), "a flying shot with no projectile picture");
        Assert.AreEqual(ZoomedTileShots.Look.Tracer, ZoomedTileShots.LookOf(Weapon("Plasma Thrower")), "the plasma weapons' green ball (3513)");
        Assert.AreEqual(ZoomedTileShots.Look.Beam, ZoomedTileShots.LookOf(Weapon("Fusion Beam Rifle")));
        Assert.AreEqual(ZoomedTileShots.Look.Strike, ZoomedTileShots.LookOf(Weapon("Antlion Mandibles")));
    }

    [TestMethod]
    public void AHitShowsTheWeaponsHitAMissDustAndCriticalHitsKillsAndExplosiveWeaponsExplode()
    {
        IWeaponTemplate rifle = Weapon("Basic Rifle");
        Assert.AreEqual(ZoomedTileShots.Impact.Hit, ZoomedTileShots.ImpactOf(rifle, hit: true, big: false));
        Assert.AreEqual(ZoomedTileShots.Impact.Dust, ZoomedTileShots.ImpactOf(rifle, hit: false, big: false));
        Assert.AreEqual(ZoomedTileShots.Impact.Explosion, ZoomedTileShots.ImpactOf(rifle, hit: true, big: true), "a critical hit or a kill");
        Assert.AreEqual(ZoomedTileShots.Impact.Explosion, ZoomedTileShots.ImpactOf(Weapon("Rocket Launcher"), hit: true, big: false), "a rocket");
        Assert.AreEqual(ZoomedTileShots.Impact.Explosion, ZoomedTileShots.ImpactOf(Weapon("Mass Driver"), hit: true, big: false), "a cannon");
        Assert.AreEqual(ZoomedTileShots.Impact.Strike, ZoomedTileShots.ImpactOf(Weapon("Antlion Mandibles"), hit: true, big: true), "a melee kill strikes");
    }

    [TestMethod]
    public void AHitSoundsTheWeaponsOwnImpactAnExplosiveWeaponsCriticalHitAlsoExplodesAndAMissIsSilent()
    {
        void Check(string weapon, ZoomedTileShots.Impact kind, bool big, string sound, string explosion, string why)
        {
            ZoomedTileShots.ImpactSounds(Weapon(weapon), kind, big, out string played, out string exploded);
            Assert.AreEqual(sound, played, why);
            Assert.AreEqual(explosion, exploded, why);
        }
        string rifleHit = Weapon("Basic Rifle").DieCue;
        Assert.IsTrue(rifleHit.NotEmpty() && rifleHit != "Explo1", $"setup: the Basic Rifle has an impact of its own ({rifleHit})");
        Check("Basic Rifle", ZoomedTileShots.Impact.Hit, false, rifleHit, null, "a rifle hit, its own impact");
        Check("Basic Rifle", ZoomedTileShots.Impact.Explosion, true, rifleHit, null, "a rifle kill, still its own");
        Check("Mass Driver", ZoomedTileShots.Impact.Explosion, false, "sd_weapon_flakcannon_explode_01", null, "a cannon hit");
        Check("Mass Driver", ZoomedTileShots.Impact.Explosion, true, "sd_weapon_flakcannon_explode_01", "Explo1", "a cannon kill also explodes");
        Check("Rocket Launcher", ZoomedTileShots.Impact.Explosion, true, "Explo1", null, "a rocket's own impact is the explosion, once");
        string laserHit = Weapon("Laser Rifle").DieCue;
        Assert.IsTrue(laserHit.NotEmpty(), "setup: the Laser Rifle has an impact of its own");
        Check("Laser Rifle", ZoomedTileShots.Impact.Hit, false, laserHit, null, "a laser's impact from its XML");
        Check("Antlion Mandibles", ZoomedTileShots.Impact.Strike, true, "sd_troop_attack_hit", null, "melee keeps the troop hit");
        Check("Basic Rifle", ZoomedTileShots.Impact.Dust, false, null, null, "a miss makes no sound");
    }

    [TestMethod]
    public void AHitLandsAtTheTargetsChestAndAMissOnTheGroundBesideIt()
    {
        (Troop shooters, Troop targets) = Lanes();
        TroopUnit target = targets.Units[2];

        Shots.ShotPath(InFlight(shooters, 2, targets, "Basic Rifle", hit: true), out Vector2 from, out Vector2 to);
        AssertEqual(0.001f, ShooterX, from.X, "it leaves from the shooter");
        AssertEqual(0.001f, 15f - ZoomedTileShots.ShotHeight, from.Y, "at its chest");
        AssertEqual(0.001f, target.X, to.X, "a hit reaches the target");
        AssertEqual(0.001f, target.Y - ZoomedTileShots.ShotHeight, to.Y, "at its chest");

        Shots.ShotPath(InFlight(shooters, 2, targets, "Basic Rifle", hit: false), out _, out to);
        AssertEqual(0.001f, target.X, to.X, "a miss across the field lands level with the target");
        AssertEqual(0.001f, ZoomedTileShots.MissOffset, System.Math.Abs(to.Y - target.Y), "beside it, on the ground");
    }

    [TestMethod]
    public void AShotLandsOnTheFightsLandingEventAndAnExplosionLeavesAFire()
    {
        (Troop shooters, Troop targets) = Lanes();
        LandAll(10.0, InFlight(shooters, 0, targets, "Basic Rifle", hit: true),
                            InFlight(shooters, 1, targets, "Basic Rifle", hit: false),
                            InFlight(shooters, 2, targets, "Rocket Launcher", hit: true));

        AssertEqual(0, Shots.InFlight, "the shots landed");
        Assert.IsTrue(Shots.Impacts.All(i => i.At.X > ShooterX + 40f), "where their targets stood");
        var kinds = Shots.Impacts.Select(i => i.Kind).ToArray();
        AssertEqual(3, kinds.Length, "an impact for each");
        Assert.IsTrue(kinds.Contains(ZoomedTileShots.Impact.Hit), "the rifle's hit");
        Assert.IsTrue(kinds.Contains(ZoomedTileShots.Impact.Dust), "the rifle's miss");
        Assert.IsTrue(kinds.Contains(ZoomedTileShots.Impact.Explosion), "the rocket's explosion");
        AssertEqual(1, Shots.Fires.Count, "only the explosion leaves a fire");
        AssertEqual(0.001, 10.02 + ZoomedTileShots.ExplosionFireTime, Shots.Fires[0].Until, "for a few seconds");

        Shots.Update(10.02 + ZoomedTileShots.ExplosionFireTime + 0.1);
        AssertEqual(0, Shots.Fires.Count, "then it goes out");
    }

    static void AddBlast(string uid, float radius) => ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
    {
        UID = uid, Name = uid, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 100f,
        GroundEffectiveRange = 100f, GroundMaxRange = 200f, ProjectileSpeed = 40f, ProjectileTexturePath = "superlong_yellow",
        ExplosionRadius = radius,
    });

    [TestMethod]
    public void AMissOfABurstingWeaponExplodesBesideItsTargetOnTheSideTheFightPicked()
    {
        const float radius = 8f;
        AddBlast(Blast, radius);
        (Troop shooters, Troop targets) = Lanes();
        var shots = new GroundShotInFlight[8];
        for (int i = 0; i < shots.Length; ++i)
        {
            shots[i] = InFlight(shooters, i, targets, Blast, hit: false);
            shots[i].MissLeft = i % 2 == 0;
        }
        shooters.Loyalty.data.WeaponTags[WeaponTag.Ground].ExplosionRadius = 0.5f;
        float offset = GroundFight.MissOffsetOf(Weapon(Blast), shooters.Loyalty);
        AssertEqual(0.001f, radius * 1.5f + GroundFight.BurstMissClearance, offset,
                    "setup: a burst's miss lands just beyond its reach of its target, as the shooter's technologies widen it (3818, 3819)");
        foreach (GroundShotInFlight shot in shots)
        {
            Shots.ShotPath(shot, out _, out Vector2 to);
            GroundFight.MissSpot(shot.FromX, shot.FromY, shot.TargetUnit.X, shot.TargetUnit.Y, shot.MissLeft, offset, out float x, out float y);
            Assert.IsTrue(System.Math.Abs(to.X - x) < 0.001f && System.Math.Abs(to.Y - y) < 0.001f,
                          $"a burst's miss flies to where the fight bursts it, ({x}, {y}), not ({to.X}, {to.Y}) (3812)");
        }

        LandAll(10.0, shots);
        AssertEqual(shots.Length, Shots.Impacts.Count, "setup: every one lands");
        foreach (GroundShotInFlight shot in shots)
        {
            GroundFight.MissSpot(shot.FromX, shot.FromY, shot.TargetUnit.X, shot.TargetUnit.Y, shot.MissLeft, offset, out float x, out float y);
            Assert.IsTrue(Shots.Impacts.Any(i => i.Kind == ZoomedTileShots.Impact.Explosion
                                                 && System.Math.Abs(i.At.X - x) < 0.001f && System.Math.Abs(i.At.Y - y) < 0.001f),
                          "and explodes where the fight burst it, on the side it picked");
        }
        AssertEqual(shots.Length, Shots.Fires.Count, "each leaving its fire");
        Assert.IsTrue(Shots.Fires.All(f => System.Math.Abs(f.Size - radius * 1.5f / ZoomedTileShots.ShotExplosionRadius) < 0.001f),
                      "as big as the widened radius makes it");
    }

    [TestMethod]
    public void AShotsExplosionGrowsWithItsWeaponsExplosionRadius()
    {
        AddBlast(Gun, ZoomedTileShots.ShotExplosionRadius * 2f);
        AddBlast(Blast, ZoomedTileShots.ShotExplosionRadius / 2f);
        (Troop shooters, Troop targets) = Lanes();
        LandAll(10.0, InFlight(shooters, 0, targets, Gun, hit: true), InFlight(shooters, 1, targets, Blast, hit: true));

        AssertEqual(2, Shots.Fires.Count, "setup: both explode and leave a fire");
        float[] sizes = Shots.Fires.Select(f => f.Size).OrderBy(s => s).ToArray();
        AssertEqual(0.001f, 0.5f, sizes[0], "half the radius of today's explosion, half its size (3803)");
        AssertEqual(0.001f, 2f, sizes[1], "twice the radius, twice the size");
        AssertEqual(0.001f, 1f, ZoomedTileShots.ExplosionSizeOf(0f), "a rocket with no radius explodes at today's size");
    }

    [TestMethod]
    public void AFlamerSetsTheGroundAlightWhereItLands()
    {
        (Troop shooters, Troop targets) = Lanes();
        AddFlamer();
        LandAll(10.0, InFlight(shooters, 3, targets, Flamer, hit: false));
        AssertEqual(1, Shots.Fires.Count, "even a miss sets the ground alight");
        AssertEqual(0.001, 10.02 + ZoomedTileShots.FlameFireTime, Shots.Fires[0].Until);
    }

    [TestMethod]
    public void ACombatBuildingDestroyedInTheFightBurnsUntilTheFightEnds()
    {
        Building fort = OnlyArmedBuilding(Homeworld);
        Place("Space Marine", Enemy);
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        View.Open();
        Shots.Update(10.0);
        AssertEqual(0, Shots.Fires.Count, "setup: it stands");

        fort.ApplyGroundDamage(Homeworld, fort.GroundHP);
        Assert.IsFalse(Homeworld.HoldsBuilding(fort), "setup: destroyed");
        Shots.Update(10.1);
        AssertEqual(1, Shots.Fires.Count, "it burns once it is down");
        AssertEqual(0.001f, fort.FieldX, Shots.Fires[0].At.X, "where it stands in the buildings' block");
        AssertEqual(0.001f, fort.FieldY, Shots.Fires[0].At.Y);
        Shots.Update(100.0);
        AssertEqual(1, Shots.Fires.Count, "while the fight goes on");

        Field.Fighting = false;
        Shots.Update(100.1);
        AssertEqual(0, Shots.Fires.Count, "and goes out when it ends");
    }

    [TestMethod]
    public void AShotLandsOnceOnItsEventEvenIfTheViewNeverSawItFly()
    {
        (Troop shooters, Troop targets) = Lanes();
        View.Open();
        Shots.Update(10.0);
        var laser = new GroundShot(Homeworld, shooters, shooters.Units[4], null, targets, targets.Units[4], null,
                                   Weapon("Laser Rifle"), hit: true, critical: false, killed: false, null, ShooterX, 50f, TargetX, 50f);
        View.OnShotLanded(laser, 10.0);
        AssertEqual(1, Shots.Impacts.Count, "a laser lands at once");

        GroundShotInFlight seen = InFlight(shooters, 1, targets, "Basic Rifle", hit: true);
        Track(10.1, seen);
        View.OnShotLanded(Landing(seen, hit: true), 10.12);
        AssertEqual(2, Shots.Impacts.Count, "a rifle shot the view saw lands on its event");
        AssertEqual(0, Shots.InFlight, "and only once");

        GroundShotInFlight unseen = InFlight(shooters, 2, targets, "Basic Rifle", hit: true);
        View.OnShotLanded(Landing(unseen, hit: true), 10.2);
        AssertEqual(3, Shots.Impacts.Count, "a shot too quick for the view to see still lands");
        AssertEqual(0.001f, TargetX, Shots.Impacts[2].At.X, "at its target");
    }

    static GroundShot RifleHit(Planet at, Troop shooters, Troop targets)
        => new(at, shooters, shooters.Units[0], null, targets, targets.Units[0], null, Weapon("Basic Rifle"),
               hit: true, critical: false, killed: false, null, ShooterX, 10f, TargetX, 10f);

    [TestMethod]
    public void EveryShotSoundsItsFireCueEvenManyAtOnce()
    {
        (Troop shooters, Troop targets) = Lanes();
        View.Open();
        Shots.Update(10.0);
        for (int i = 0; i < 5; ++i)
            Shots.OnShotLanded(RifleHit(Homeworld, shooters, targets), 10.0);
        AssertEqual(5, Shots.FireCuesPlayed, "five shots at the same moment on the field, five fire sounds (3388)");

        View.Close();
        for (int i = 0; i < 5; ++i)
            Screen.PlayGroundShot(RifleHit(Homeworld, shooters, targets));
        AssertEqual(5, Screen.FireCuesPlayed, "and on the grid too");
    }

    [TestMethod]
    public void ASalvoSoundsItsFireCueOnItsFirstShotThenEveryNthAsShipsDo()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 1f,
            SalvoCount = 4, SalvoDuration = 0.4f, SalvoSoundInterval = 4, GroundEffectiveRange = 100f, GroundMaxRange = 200f,
            ProjectileSpeed = 1f, ProjectileTexturePath = "superlong_yellow",
        });
        (Troop shooters, Troop targets) = Lanes();
        Arm(targets, null);
        Arm(shooters, null);
        shooters.Units[0].Weapon = Gun;
        shooters.Units[0].Target = targets.Units[0];
        for (int i = 0; i < 30; ++i)
            GroundFight.Update(Homeworld, 0.05f);
        bool[] silent = Field.ShotsInFlight.Select(s => s.Silent).ToArray();
        CollectionAssert.AreEqual(new[] { false, true, true, true, false }, silent,
                                  "a salvo's first shot sounds its fire cue, the rest of the 4 not, and the next salvo's first again, "
                                  + "a shot at a time across the salvo (3514)");
        Assert.IsTrue(GroundFight.SilentShot(Weapon(Gun), 4) == false && GroundFight.SilentShot(Weapon(Gun), 7),
                      "a salvo's shots count from its first");

        View.Open();
        Shots.Update(10.0);
        AssertEqual(5, Shots.InFlight, "setup: the view sees the five shots");
        AssertEqual(2, Shots.FireCuesPlayed, "the view plays the cue only for the shots that sound it");
        Screen.PlayGroundShot(new GroundShot(Homeworld, shooters, shooters.Units[0], null, targets, targets.Units[0], null, Weapon(Gun),
                                             hit: true, critical: false, killed: false, null, ShooterX, 5f, TargetX, 5f, silent: true));
        AssertEqual(2, Shots.FireCuesPlayed, "nor for a quiet shot that lands at once");
        View.Close();
        Screen.PlayGroundShot(new GroundShot(Homeworld, shooters, shooters.Units[0], null, targets, targets.Units[0], null, Weapon(Gun),
                                             hit: true, critical: false, killed: false, null, ShooterX, 5f, TargetX, 5f, silent: true));
        AssertEqual(0, Screen.FireCuesPlayed, "nor the grid");

        var everyOther = new WeaponTemplate { UID = "TEST_EveryOther", SalvoCount = 4, SalvoSoundInterval = 2 };
        Assert.IsTrue(!GroundFight.SilentShot(everyOther, 0) && GroundFight.SilentShot(everyOther, 1)
                      && !GroundFight.SilentShot(everyOther, 2) && GroundFight.SilentShot(everyOther, 3),
                      "an interval of 2 sounds every other shot");
        Assert.IsFalse(GroundFight.SilentShot(new WeaponTemplate { UID = "TEST_Plain", SalvoCount = 4 }, 3),
                       "and with none set every shot sounds, as before (3388)");
    }

    [TestMethod]
    public void WithTheFieldOpenAShotLandsInTheViewAndABombIsHeardButNeitherShowsOnTheGrid()
    {
        (Troop shooters, Troop targets) = Lanes();
        PlanetGridSquare tile = EmptyTile(Homeworld);

        View.Open();
        Shots.Update(10.0);
        Screen.PlayGroundShot(RifleHit(Homeworld, shooters, targets));
        AssertEqual(1, Shots.Impacts.Count, "the shot lands in the view");
        Assert.IsFalse(Screen.ShotSounded, "which sounds it itself");
        Screen.PlayBombImpact(tile);
        AssertEqual(0, Screen.GridExplosions, "neither a shot nor a bomb shows on the grid under the view");

        View.Close();
        Screen.PlayGroundShot(RifleHit(Homeworld, shooters, targets));
        Assert.IsTrue(Screen.ShotSounded, "with the field closed the screen sounds the shot");
        AssertEqual(0, Screen.GridExplosions, "but the grid has no troops to show it on");
        Screen.PlayBombImpact(tile);
        AssertEqual(1, Screen.GridExplosions, "a bomb shows on its tile");
    }

    [TestMethod]
    public void WhileTheFieldIsOpenABombShowsNothingOnTheGrid()
    {
        Lanes();
        PlanetGridSquare tile = EmptyTile(Homeworld);
        Universe.LookingAtPlanet = true;
        Universe.workersPanel = Screen;
        var bomb = new Bomb(new Vector3(0f, 0f, 0f), Player, "NuclearBomb", 1, 1f);

        View.Open();
        bomb.PlayCombatScreenEffects(Homeworld, new OrbitalDrop { TargetTile = tile });
        Universe.PreUpdate(new UpdateTimes(1f / 60f, 0f), false, false);
        AssertEqual(0, Screen.GridExplosions, "a bomb shows nothing under the open field");

        View.Close();
        bomb.PlayCombatScreenEffects(Homeworld, new OrbitalDrop { TargetTile = tile });
        AssertEqual(0, Screen.GridExplosions, "the bomb's impact is queued for the screen, not added from the sim thread");
        Universe.PreUpdate(new UpdateTimes(1f / 60f, 0f), false, false);
        AssertEqual(1, Screen.GridExplosions, "with the field closed, it shows on the grid");
    }

    [TestMethod]
    public void OnlyTheViewedPlanetsShotsAreQueuedForTheScreen()
    {
        (Troop shooters, Troop targets) = Lanes();
        Planet other = AddHomeWorldToEmpire(new Vector2(600_000f), Player);
        Universe.LookingAtPlanet = true;
        Universe.workersPanel = Screen;
        AssertEqual(0, Universe.GroundShotsQueued, "setup: nothing queued");

        View.Open();
        other.RaiseGroundShot(RifleHit(other, shooters, targets));
        AssertEqual(0, Universe.GroundShotsQueued, "a shot on another planet is dropped, so it cannot crowd out the viewed planet's");
        Homeworld.RaiseGroundShot(RifleHit(Homeworld, shooters, targets));
        AssertEqual(1, Universe.GroundShotsQueued, "the viewed planet's own shot is queued for the screen");

        View.Close();
        Homeworld.RaiseGroundShot(RifleHit(Homeworld, shooters, targets));
        AssertEqual(2, Universe.GroundShotsQueued, "with the field closed too");
    }

    [TestMethod]
    public void AWholePlanetsFightQueuesUpTo512ShotsForTheScreenBetweenTwoFrames()
    {
        (Troop shooters, Troop targets) = Lanes();
        Universe.LookingAtPlanet = true;
        Universe.workersPanel = Screen;
        View.Open();
        for (int i = 0; i < 600; ++i)
            Homeworld.RaiseGroundShot(RifleHit(Homeworld, shooters, targets));
        AssertEqual(512, Universe.GroundShotsQueued, "the screen takes up to 512 shots before its next frame draws them, and drops the rest");
    }

    [TestMethod]
    public void AShotStopsFollowingATargetThatFallsAndAWastedShotLandsAsAMiss()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Rocket, Name = Rocket, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 100f,
            GroundEffectiveRange = 100f, GroundMaxRange = 200f, ProjectileSpeed = 40f, ProjectileTexturePath = "superlong_yellow",
            Tag_Missile = true,
        });
        (Troop shooters, Troop targets) = Lanes();
        GroundShotInFlight shot = InFlight(shooters, 1, targets, Rocket, hit: true);
        Track(10.0, shot);
        TroopUnit target = shot.TargetUnit;
        target.HP = 0f;
        target.X = 0f;
        target.Y = 0f;
        Field.ShotsInFlight = new Array<GroundShotInFlight> { shot };
        Shots.Update(10.05);
        Field.ShotsInFlight = null;

        View.OnShotLanded(Landing(shot, hit: false, wasted: true), 10.1);
        AssertEqual(1, Shots.Impacts.Count, "the wasted shot lands");
        ZoomedTileShots.ImpactRecord impact = Shots.Impacts[0];
        Assert.AreEqual(ZoomedTileShots.Impact.Dust, impact.Kind, "as the fight's miss, not the hit it was fired as");
        AssertEqual(0.001f, TargetX, impact.At.X, "where its target fell, not where the fight moves the dead");
        AssertEqual(0, Shots.Fires.Count, "with no explosion and no fire");
    }

    [TestMethod]
    public void AShotThatVanishesWithNoLandingIsDroppedQuietly()
    {
        (Troop shooters, Troop targets) = Lanes();
        Track(10.0, InFlight(shooters, 0, targets, "Rocket Launcher", hit: true));
        Shots.Update(10.5);
        AssertEqual(1, Shots.InFlight, "a shot missing for a moment is kept");
        Shots.Update(10.0 + ZoomedTileShots.LostTime + 0.1);
        AssertEqual(0, Shots.InFlight, "one gone for good is dropped");
        AssertEqual(0, Shots.Impacts.Count, "with no impact");
        AssertEqual(0, Shots.Fires.Count, "and no fire");
    }

    [TestMethod]
    public void AKilledUnitsBodyLiesThereUntilTheFightEndsThenFades()
    {
        (Troop shooters, Troop targets) = Lanes();
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        View.Open();
        View.StepFigures(10.0);
        TroopUnit killed = targets.Units[3];
        killed.HP = 0f;
        View.StepFigures(10.02);
        AssertEqual(1, View.Falls.Count, "the killed unit falls");
        AssertEqual(0.001f, TargetX, View.Falls[0].X, "where it stood");
        AssertEqual(0.001f, 20f, View.Falls[0].Y);
        Assert.AreSame(targets, View.Falls[0].Troop, "the fallen soldier's squad, whose color his body keeps");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop body), "setup: the body");
        CollectionAssert.Contains(body.UnitBodyPictures, View.Falls[0].Picture, "with one of his body's fallen pictures");

        View.StepFigures(100.0);
        AssertEqual(1, View.Falls.Count, "and lies there while the fight goes on");

        Field.Fighting = false;
        View.StepFigures(100.1);
        AssertEqual(1, View.Falls.Count, "it starts to fade when the fight ends");
        View.StepFigures(100.1 + ZoomedTileView.FallFadeTime + 0.05);
        AssertEqual(0, View.Falls.Count, "and is gone once it has faded");
    }

    [TestMethod]
    public void EachFallenUnitGetsOneOfItsBodysPicturesAtRandomAndOnesThatDoNotLoadAreSkipped()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop body), "setup: the body");
        string[] pictures = body.UnitBodyPictures;
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        const string first = "Troops/Fallen/SpaceMarine1";
        const string second = "Troops/Human/marine_idle0003";
        try
        {
            body.UnitBodyPictures = new[] { first, "Troops/Fallen/NoSuchPicture", "", second };
            var random = new System.Random(7);
            int firsts = 0, seconds = 0;
            for (int i = 0; i < 200; ++i)
            {
                string picked = ZoomedTileView.PickBodyPicture(marine, random);
                if (picked == first)
                    ++firsts;
                else if (picked == second)
                    ++seconds;
                else
                    Assert.Fail($"only a picture that loads is picked, not '{picked}'");
            }
            Assert.IsTrue(firsts > 60 && seconds > 60, $"each about half the time: {firsts} and {seconds} of 200");

            body.UnitBodyPictures = new[] { "Troops/Fallen/NoSuchPicture" };
            Assert.IsNull(ZoomedTileView.PickBodyPicture(marine, random), "none when no picture loads, so the tipped-over frame lies there");
            body.UnitBodyPictures = null;
            Assert.IsNull(ZoomedTileView.PickBodyPicture(marine, random), "and none when the body names none");
        }
        finally
        {
            body.UnitBodyPictures = pictures;
        }
    }

    [TestMethod]
    public void EveryVanillaBodyHasFallenPicturesAndEachLoads()
    {
        int bodies = 0;
        foreach (string type in ResourceManager.TroopTypes)
        {
            Assert.IsTrue(ResourceManager.GetTroopTemplate(type, out Troop body), $"setup: {type}");
            Assert.IsTrue(body.UnitBodyPictures?.Length > 0, $"{type} has fallen pictures");
            foreach (string picture in body.UnitBodyPictures)
                Assert.IsNotNull(ResourceManager.TextureOrNull(picture), $"{type}'s fallen picture '{picture}' loads");
            ++bodies;
        }
        AssertEqual(28, bodies, "setup: the 28 vanilla bodies");
    }

    [TestMethod]
    public void AKilledVehicleTurnsToItsWreckAtOnceAndASoldierLiesAsHisBodyOnceHeHasTippedOver()
    {
        var tank = new ZoomedTileView.Fall
        {
            Troop = ResourceManager.CreateTroop("Spider Tank", Player), Picture = "Troops/Fallen/SpiderTank1", Start = 10.0,
        };
        var soldier = new ZoomedTileView.Fall
        {
            Troop = ResourceManager.CreateTroop("Space Marine", Player), Picture = "Troops/Fallen/SpaceMarine1", Start = 10.0,
        };
        Assert.AreEqual(tank.Picture, ZoomedTileView.BodyPictureShown(tank, 10.0), "a vehicle shows its wreck the moment it dies");
        Assert.IsNull(ZoomedTileView.BodyPictureShown(soldier, 10.0 + ZoomedTileView.FallTipTime * 0.5), "a soldier first tips over");
        Assert.AreEqual(soldier.Picture, ZoomedTileView.BodyPictureShown(soldier, 10.0 + ZoomedTileView.FallTipTime),
                        "and lies as his body once he has");
        tank.Picture = null;
        Assert.IsNull(ZoomedTileView.BodyPictureShown(tank, 10.0), "a vehicle without a picture tips over as a soldier does");
        AssertEqual(0.0001f, 0.2f, ZoomedTileView.FallTipTime, "which takes 0.2 s (3278)");
    }

    [TestMethod]
    public void AKilledVehiclesWreckBurnsAndSmokesUntilTheFightEndsButAFallenSoldierDoesNot()
    {
        (Troop soldiers, Troop tanks) = TankLanes();
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        View.Open();
        Shots.Update(10.0);
        View.StepFigures(10.0);
        soldiers.Units[0].HP = 0f;
        tanks.Units[1].HP = 0f;
        Shots.Update(10.02);
        View.StepFigures(10.02);
        AssertEqual(2, View.Falls.Count, "setup: a soldier and a tank fall");
        AssertEqual(1, Shots.Fires.Count, "only the tank's wreck burns");
        ZoomedTileShots.Fire fire = Shots.Fires[0];
        Assert.IsTrue(fire.Wreck, "as a wreck");
        AssertEqual(0.001f, TargetX, fire.At.X, "on the wreck");
        AssertEqual(0.001f, 20f - ZoomedTileShots.WreckLift, fire.At.Y, "a little above where it stood");
        Assert.AreEqual(10.02, fire.Start, 0.0001, "from when it fell");

        Shots.Update(300.0);
        AssertEqual(1, Shots.Fires.Count, "it smokes while the fight goes on");
        Field.Fighting = false;
        Shots.Update(300.1);
        AssertEqual(0, Shots.Fires.Count, "and stops when the fight ends, as its wreck starts to fade");
    }

    [TestMethod]
    public void AnAirborneUnitCrashesNoseDownOverSixTenthsOfASecondKeepingItsSpeedOrSlidingForward()
    {
        AssertEqual(0.0001f, ZoomedTileView.AirLift, ZoomedTileView.CrashLiftShare(0.0), "it falls from where it flew");
        AssertEqual(0.0001f, ZoomedTileView.AirLift * 0.75f, ZoomedTileView.CrashLiftShare(0.3), "faster and faster");
        AssertEqual(0.0001f, 0f, ZoomedTileView.CrashLiftShare(ZoomedTileView.CrashTime), "down in 0.6 s");
        AssertEqual(0.6f, ZoomedTileView.CrashTime);
        AssertEqual(0.0001f, 35f * System.MathF.PI / 180f, ZoomedTileView.CrashTiltOf(1.0, right: true), "nose-down by 35 degrees");
        AssertEqual(0.0001f, -35f * System.MathF.PI / 180f, ZoomedTileView.CrashTiltOf(1.0, right: false), "whichever way it faces");

        var standing = new ZoomedTileView.Fall { X = 100f, Y = 60f, Right = true };
        AssertEqual(0.0001f, 102f, ZoomedTileView.CrashSpot(standing, 1.0).X, "a unit standing still slides 2 forward");
        standing.Right = false;
        AssertEqual(0.0001f, 98f, ZoomedTileView.CrashSpot(standing, 1.0).X);
        var moving = new ZoomedTileView.Fall { X = 100f, Y = 60f, VX = 10f, VY = -5f, Right = false };
        Vector2 landed = ZoomedTileView.CrashSpot(moving, 1.0);
        AssertEqual(0.0001f, 106f, landed.X, "a moving one keeps its speed while it falls");
        AssertEqual(0.0001f, 57f, landed.Y);
        moving.X = GroundFight.FieldWidth - 1f;
        AssertEqual(0.0001f, GroundFight.FieldWidth, ZoomedTileView.CrashSpot(moving, 1.0).X, "and stays on the field");
    }

    [TestMethod]
    public void AKilledAirborneUnitCrashesWhereItsSpeedTakesItThenBurstsIntoItsWreck()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = true;
            (Troop soldiers, Troop tanks) = TankLanes();
            TroopUnit flier = tanks.Units[1];
            float speed = tanks.SpeedOf(flier) * 0.9f;
            Assert.IsTrue(speed > 1f, $"setup: the tank moves at {speed}");
            View.Open();
            double clock = 10.0;
            const double frame = 1.0 / 60.0;
            for (int f = 0; f < 90; ++f)
            {
                flier.X += speed / 60f;
                clock += frame;
                Shots.Update(clock);
                View.StepFigures(clock);
            }
            float deathX = flier.X;
            flier.HP = 0f;
            clock += frame;
            Shots.Update(clock);
            View.StepFigures(clock);
            AssertEqual(1, View.Falls.Count, "setup: it falls");
            double died = View.Falls[0].Start;
            Assert.IsTrue(View.Falls[0].Crash, "an airborne unit crashes");
            AssertEqual(speed * 0.1f, speed, View.Falls[0].VX, "at the speed it flew");
            Assert.IsNull(ZoomedTileView.BodyPictureShown(View.Falls[0], clock), "showing no wreck while it falls");
            AssertEqual(0, Shots.Fires.Count(fire => fire.Wreck), "and no wreck fire yet");

            while (clock < died + ZoomedTileView.CrashTime + 0.05)
            {
                clock += frame;
                Shots.Update(clock);
                View.StepFigures(clock);
            }
            ZoomedTileView.Fall fall = View.Falls[0];
            Assert.IsTrue(fall.Landed, "down after 0.6 s");
            AssertEqual(0.3f, deathX + speed * ZoomedTileView.CrashTime, fall.X, "where its speed took it");
            Assert.IsNotNull(ZoomedTileView.BodyPictureShown(fall, clock), "now its wreck");
            ZoomedTileShots.Fire[] wrecks = Shots.Fires.Where(f => f.Wreck).ToArray();
            AssertEqual(1, wrecks.Length, "burning");
            AssertEqual(0.001f, fall.X, wrecks[0].At.X, "where it lands");
            Assert.IsTrue(Shots.Impacts.Any(i => i.Kind == ZoomedTileShots.Impact.Explosion && System.Math.Abs(i.At.X - fall.X) < 0.01f),
                          "and bursts there");
        }
        finally
        {
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void ACrashNeverGoesFasterThanTheUnitCouldMoveAndOneMissedWhileTheViewWasAwayLandsQuietly()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = true;
            (Troop soldiers, Troop tanks) = TankLanes();
            TroopUnit flier = tanks.Units[1];
            View.Open();
            double clock = 10.0;
            const double frame = 1.0 / 60.0;
            for (int f = 0; f < 30; ++f)
            {
                clock += frame;
                Shots.Update(clock);
                View.StepFigures(clock);
            }
            flier.X += 30f;
            clock += frame;
            Shots.Update(clock);
            View.StepFigures(clock);
            flier.HP = 0f;
            clock += frame;
            Shots.Update(clock);
            View.StepFigures(clock);
            AssertEqual(1, View.Falls.Count, "setup: it falls");
            float fastest = tanks.SpeedOf(flier);
            float speed = System.MathF.Sqrt(View.Falls[0].VX * View.Falls[0].VX + View.Falls[0].VY * View.Falls[0].VY);
            Assert.IsTrue(speed <= fastest + 0.001f, $"a unit set down 30 away in one frame crashes no faster than it moves: {speed} > {fastest}");

            double died = View.Falls[0].Start;
            int blasts = Shots.Impacts.Count(i => i.Kind == ZoomedTileShots.Impact.Explosion);
            clock = died + 5.0;
            Shots.Update(clock);
            View.StepFigures(clock);
            Assert.IsTrue(View.Falls[0].Landed, "seen again long after, it is down");
            AssertEqual(blasts, Shots.Impacts.Count(i => i.Kind == ZoomedTileShots.Impact.Explosion), "with no burst heard so late");
            ZoomedTileShots.Fire wreck = Shots.Fires.First(f => f.Wreck);
            Assert.AreEqual(died + ZoomedTileView.CrashTime, wreck.Start, 0.0001, "its wreck burning as long as it has been down");
        }
        finally
        {
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void AFireAHitOnAnAirborneUnitLeavesBurnsOnTheGroundBelowIt()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = true;
            (Troop soldiers, Troop tanks) = TankLanes();
            View.Open();
            View.StepFigures(9.98);
            Assert.IsTrue(View.LiftOf(tanks.Units[1]) > 1f, "setup: the view sees the tank fly");
            GroundShotInFlight rocket = InFlight(soldiers, 1, tanks, "Rocket Launcher", hit: true);
            Track(10.0, rocket);
            View.OnShotLanded(Landing(rocket, hit: true, critical: true), 10.02);
            Shots.Update(10.02);
            AssertEqual(1, Shots.Fires.Count, "setup: the rocket's explosion leaves a fire");
            AssertEqual(0.001f, tanks.Units[1].Y, Shots.Fires[0].At.Y, "on the ground under the tank, not up where it flies");

            AddFlamer();
            GroundShotInFlight flame = InFlight(soldiers, 2, tanks, Flamer, hit: true);
            Track(11.0, flame);
            View.OnShotLanded(Landing(flame, hit: true), 11.02);
            Shots.Update(11.02);
            AssertEqual(2, Shots.Fires.Count, "setup: the flamer sets it alight");
            AssertEqual(0.001f, tanks.Units[2].Y, Shots.Fires[1].At.Y, "a flamer's fire too");
        }
        finally
        {
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void ShotsAtAndFromAnAirborneUnitLeaveAndLandOnItsRaisedPicture()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = true;
            (Troop soldiers, Troop tanks) = TankLanes();
            Assert.IsTrue(tanks.IsAirborne, "setup: the tanks fly");
            View.Open();
            View.StepFigures(10.0);
            float lift = ZoomedTileView.AirLiftOf(tanks, tanks.Units[1].Y);
            Assert.IsTrue(lift > 1f, $"setup: a lift of {lift} field units");

            Shots.ShotPath(InFlight(soldiers, 1, tanks, "Basic Rifle", hit: true), out Vector2 from, out Vector2 to);
            AssertEqual(0.001f, soldiers.Units[1].Y - ZoomedTileShots.ShotHeight, from.Y, "a soldier fires from his chest");
            AssertEqual(0.001f, tanks.Units[1].Y - ZoomedTileShots.ShotHeight - lift, to.Y, "at the raised tank");

            Shots.ShotPath(InFlight(tanks, 1, soldiers, "Basic Rifle", hit: true), out from, out to);
            AssertEqual(0.001f, tanks.Units[1].Y - ZoomedTileShots.ShotHeight * ZoomedTileView.DrawSizeOf(tanks) - lift, from.Y,
                        "and the tank fires from its raised picture");
            AssertEqual(0.001f, soldiers.Units[1].Y - ZoomedTileShots.ShotHeight, to.Y, "at the soldier on the ground");
        }
        finally
        {
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void TheFightsLastVehicleBurnsItsFirstFiveSecondsEvenAfterTheFightEnds()
    {
        (Troop soldiers, Troop tanks) = TankLanes();
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        View.Open();
        Shots.Update(10.0);
        View.StepFigures(10.0);
        tanks.Units[0].HP = 0f;
        Shots.Update(10.02);
        View.StepFigures(10.02);
        AssertEqual(1, Shots.Fires.Count, "setup: the tank's wreck burns");

        Field.Fighting = false;
        Shots.Update(10.1);
        AssertEqual(1, Shots.Fires.Count, "the fight is over, but its wreck burns on");
        Shots.Update(10.02 + 4.9);
        AssertEqual(1, Shots.Fires.Count, "for its first 5 s");
        Shots.Update(10.02 + 5.05);
        AssertEqual(0, Shots.Fires.Count, "then goes out, with no smoke after it");
    }

    [TestMethod]
    public void AWreckLiesThereUntilItsFlamesAreOutEvenWhenItsDeathEndsTheFight()
    {
        (Troop soldiers, Troop tanks) = TankLanes();
        View.Open();
        Shots.Update(10.0);
        View.StepFigures(10.0);
        tanks.Units[0].HP = 0f;
        Field.Fighting = false;
        Shots.Update(10.02);
        View.StepFigures(10.02);
        AssertEqual(1, View.Falls.Count, "setup: the tank falls as the fight ends");

        View.StepFigures(10.02 + 4.9);
        AssertEqual(1, View.Falls.Count, "its wreck lies there while it burns (3294)");
        Assert.AreEqual(10.02 + ZoomedTileShots.WreckBurnTime, View.Falls[0].FadeFrom, 0.0001, "and starts to fade as its flames go out");
        View.StepFigures(10.02 + ZoomedTileShots.WreckBurnTime + ZoomedTileView.FallFadeTime + 0.05);
        AssertEqual(0, View.Falls.Count, "then it is gone");
    }

    [TestMethod]
    public void ACrashThatEndsTheFightFallsUnfadedAndItsWreckLiesThereUntilItsFlamesAreOut()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        try
        {
            body.Airborne = true;
            (Troop soldiers, Troop tanks) = TankLanes();
            View.Open();
            Shots.Update(10.0);
            View.StepFigures(10.0);
            tanks.Units[1].HP = 0f;
            Field.Fighting = false;
            Shots.Update(10.02);
            View.StepFigures(10.02);
            AssertEqual(1, View.Falls.Count, "setup: it falls as the fight ends");
            Assert.IsTrue(View.Falls[0].Crash, "setup: it crashes");
            Assert.AreEqual(10.02 + ZoomedTileView.CrashTime + ZoomedTileShots.WreckBurnTime, View.Falls[0].FadeFrom, 0.0001,
                            "it fades only once its wreck has burned 5 s where it landed, not while it falls (3294)");
        }
        finally
        {
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void AtAFasterGameSpeedACrashKeepsTheSpeedItFlewAtOnScreen()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop body), "setup: the Spider Tank");
        bool was = body.Airborne;
        float gameSpeed = UState.GameSpeed;
        try
        {
            body.Airborne = true;
            UState.GameSpeed = 4f;
            (Troop soldiers, Troop tanks) = TankLanes();
            TroopUnit flier = tanks.Units[1];
            float speed = tanks.SpeedOf(flier) * 3f;
            View.Open();
            double clock = 10.0;
            const double frame = 1.0 / 60.0;
            for (int f = 0; f < 90; ++f)
            {
                flier.X += speed / 60f;
                clock += frame;
                Shots.Update(clock);
                View.StepFigures(clock);
            }
            flier.HP = 0f;
            clock += frame;
            Shots.Update(clock);
            View.StepFigures(clock);
            AssertEqual(1, View.Falls.Count, "setup: it falls");
            AssertEqual(speed * 0.1f, speed, View.Falls[0].VX, "at 4x it crossed the screen at three times its speed, and so it crashes");
        }
        finally
        {
            UState.GameSpeed = gameSpeed;
            body.Airborne = was;
        }
    }

    [TestMethod]
    public void AShotThatKillsAVehicleLeavesNoFireOfItsOwnForItsWreckBurnsInstead()
    {
        (Troop soldiers, Troop tanks) = TankLanes();
        GroundShotInFlight atTank = InFlight(soldiers, 0, tanks, "Rocket Launcher", hit: true);
        Track(10.0, atTank);
        View.OnShotLanded(Landing(atTank, hit: true, killed: true), 10.02);
        Shots.Update(10.02);
        Assert.IsTrue(Shots.Impacts.Any(i => i.Kind == ZoomedTileShots.Impact.Explosion), "the rocket still explodes");
        AssertEqual(0, Shots.Fires.Count, "but leaves no fire of its own on the tank it killed");

        GroundShotInFlight atSoldier = InFlight(tanks, 1, soldiers, "Rocket Launcher", hit: true);
        Track(11.0, atSoldier);
        View.OnShotLanded(Landing(atSoldier, hit: true, killed: true), 11.02);
        Shots.Update(11.02);
        AssertEqual(1, Shots.Fires.Count, "a rocket that kills a soldier leaves its fire as before");
    }

    [TestMethod]
    public void AWreckBurnsFiveSecondsThenItsFlamesDieDownIntoHeavySmokeThatThinsToAQuarter()
    {
        AssertEqual(0.0001f, 1f, ZoomedTileShots.WreckFlameShare(0.0), "full flames the moment it dies");
        AssertEqual(0.0001f, 1f, ZoomedTileShots.WreckFlameShare(5.0), "for 5 s");
        AssertEqual(0.0001f, 0.5f, ZoomedTileShots.WreckFlameShare(6.0), "then they die down over 2 s");
        AssertEqual(0.0001f, 0f, ZoomedTileShots.WreckFlameShare(7.0));
        AssertEqual(0.0001f, 6f, ZoomedTileShots.WreckSmokePerSecond(0.0), "burning, it smokes as an explosion's fire does");
        AssertEqual(0.0001f, 0.6f, ZoomedTileShots.WreckSmokeSize(0.0));
        AssertEqual(0.0001f, 10f, ZoomedTileShots.WreckSmokePerSecond(7.0), "then heavy smoke once the flames are gone");
        AssertEqual(0.0001f, 0.9f, ZoomedTileShots.WreckSmokeSize(7.0), "in larger puffs");
        AssertEqual(0.0001f, 6.25f, ZoomedTileShots.WreckSmokePerSecond(12.0), "thinning");
        AssertEqual(0.0001f, 2.5f, ZoomedTileShots.WreckSmokePerSecond(17.0), "to a quarter over 10 s");
        AssertEqual(0.0001f, 2.5f, ZoomedTileShots.WreckSmokePerSecond(600.0), "a wisp from then on");

        var wreck = new ZoomedTileShots.Fire { Size = 1.5f, Wreck = true, Start = 100.0 };
        var explosion = new ZoomedTileShots.Fire { Size = 1.5f, Until = 106.0 };
        AssertEqual(0.0001f, 15f, ZoomedTileShots.FlamesPerSecond(wreck, 100.0), "a wreck's fire burns by its curve, as large as its body");
        AssertEqual(0.0001f, 0f, ZoomedTileShots.FlamesPerSecond(wreck, 110.0), "none once they have died down");
        AssertEqual(0.0001f, 15f, ZoomedTileShots.SmokePerSecond(wreck, 107.0));
        AssertEqual(0.0001f, 1.35f, ZoomedTileShots.SmokeSizeOf(wreck, 107.0));
        AssertEqual(0.0001f, 15f, ZoomedTileShots.FlamesPerSecond(explosion, 105.0), "an explosion's fire burns as before");
        AssertEqual(0.0001f, 9f, ZoomedTileShots.SmokePerSecond(explosion, 105.0));
        AssertEqual(0.0001f, 0.9f, ZoomedTileShots.SmokeSizeOf(explosion, 105.0));
    }

    [TestMethod]
    public void AUnitHealedInAFightHasGreenPlusSignsRiseOffIt()
    {
        (Troop shooters, Troop targets) = Lanes();
        Assert.IsTrue(Field.Fighting, "setup: the fight started");
        View.Open();
        TroopUnit healed = targets.Units[2];
        healed.HP = targets.UnitMaxHP / 2f;
        View.StepFigures(0.0);
        AssertEqual(0, View.HealMarks.Count, "units seen for the first time, as the screen opens, have none");
        View.StepFigures(10.0);
        View.StepFigures(10.02);
        AssertEqual(0, View.HealMarks.Count, "a wounded unit no one heals has none");

        healed.HP += 0.01f;
        View.StepFigures(10.04);
        AssertEqual(1, View.HealMarks.Count, "a unit whose HP rises in a fight gets a plus sign (3185)");
        Assert.AreSame(healed, View.HealMarks[0].Unit, "on the unit healed");
        healed.HP += 0.01f;
        View.StepFigures(10.06);
        AssertEqual(1, View.HealMarks.Count, "the next waits a moment");
        healed.HP += 0.01f;
        View.StepFigures(10.05 + ZoomedTileView.HealMarkGap);
        AssertEqual(2, View.HealMarks.Count, "while the healing goes on another follows");
        Assert.AreNotEqual(View.HealMarks[0].Side, View.HealMarks[1].Side, "a little to the side of the last");
        View.StepFigures(10.04 + ZoomedTileView.HealMarkTime + 0.01);
        AssertEqual(1, View.HealMarks.Count, "each is gone once it has risen");
        View.StepFigures(12.0);
        AssertEqual(0, View.HealMarks.Count);

        healed.HP += 0.01f;
        View.StepFigures(20.0);
        AssertEqual(0, View.HealMarks.Count, "healing while the view was away shows nothing when it comes back");

        Field.Fighting = false;
        View.StepFigures(20.06);
        healed.HP += 0.01f;
        View.StepFigures(30.0);
        View.StepFigures(30.02);
        healed.HP += 0.01f;
        View.StepFigures(30.04);
        AssertEqual(0, View.HealMarks.Count, "HP rising outside a fight shows none");

        Field.Fighting = true;
        healed.HP += 0.01f;
        View.StepFigures(30.06);
        AssertEqual(1, View.HealMarks.Count, "a plus sign again once the fight is back on");
    }

    [TestMethod]
    public void APlusSignRisesFromTheChestToAboveTheHeadAndFades()
    {
        var feet = new Vector2(100f, 200f);
        Vector2 start = ZoomedTileView.HealMarkCenter(feet, 80f, 0.1f, 0.0);
        Vector2 end = ZoomedTileView.HealMarkCenter(feet, 80f, 0.1f, ZoomedTileView.HealMarkTime);
        AssertEqual(0.01f, 200f - ZoomedTileView.HealMarkFrom * 80f, start.Y, "it starts at the chest of the drawn frame");
        AssertEqual(0.01f, 200f - (ZoomedTileView.HealMarkFrom + ZoomedTileView.HealMarkRise) * 80f, end.Y, "and rises above the head");
        AssertEqual(0.01f, 108f, start.X, "off to its side");
        AssertEqual(0.01f, start.X, end.X, "straight up");
        AssertEqual(0.001f, 1f, ZoomedTileView.HealMarkAlpha(0.0), "it starts bright");
        AssertEqual(0.001f, 0.5f, ZoomedTileView.HealMarkAlpha(ZoomedTileView.HealMarkTime / 2.0), "and fades as it rises");
        AssertEqual(0f, ZoomedTileView.HealMarkAlpha(ZoomedTileView.HealMarkTime), "gone at the top");
    }

    [TestMethod]
    public void ASquadThatLeavesAliveDoesNotFall()
    {
        (Troop shooters, Troop targets) = Lanes();
        View.Open();
        View.StepFigures(10.0);
        Homeworld.Troops.TryRemoveTroop(targets, quiet: true);
        View.StepFigures(10.02);
        AssertEqual(0, View.Falls.Count, "a unit gone from the planet alive is not a body");
    }
}
