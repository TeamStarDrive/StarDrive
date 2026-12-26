using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon with an ExplosionRadius bursts where its shot lands (3807): every other enemy unit within the radius takes
/// the shot's damage, soft against a soldier and hard against a vehicle, with no falloff, 7% less for each level of its squad,
/// through its own shield and armor and never as a critical hit, while the target takes the full damage; the shooter's own
/// side takes none of it (3820). A hit on an airborne vehicle bursts on airborne units only, any other shot on ground units
/// only (3809). A burst that finishes off a squad levels the shooter up (3810). A shot at a combat building bursts at the
/// building's edge, also when the building fell while the shot flew, and no building takes a burst (3811). A miss bursts on
/// the ground beside its target, on the side the fight picked, just beyond its burst's reach of the target (3812, 3818).
/// The empire's explosion radius technologies widen the burst (3819). Units in the staging area are spared, and a weapon with
/// no radius bursts nothing. The reference fight counts a burst on the share of the target's squad its area covers (3813).
/// </summary>
[TestClass]
public class GroundBurstTests : StarDriveTest
{
    const string Blast = "TEST_BurstBlast";
    const string Small = "TEST_BurstSmall";
    const string Plain = "TEST_BurstPlain";
    const string Shield = "TEST_BurstShield";
    const string Misser = "TEST_BurstMisser";
    const string Rocket = "TEST_BurstRocket";
    const string Lobber = "TEST_BurstLobber";
    const float Full = 1000f;
    const float Radius = 10f;
    const float SmallRadius = 4f;
    const float Soft = 50f;
    const float Hard = 80f;
    const float Away = 200f;
    readonly Planet Homeworld;

    public GroundBurstTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        AddWeapon(Blast, Radius);
        AddWeapon(Small, SmallRadius);
        AddWeapon(Plain, 0f);
    }

    [TestCleanup]
    public void RemoveTestContent()
    {
        foreach (string uid in new[] { Blast, Small, Plain, Misser, Rocket, Lobber })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveGroundGearForTesting(Shield);
    }

    static WeaponTemplate NewWeapon(string uid, float radius, float hitChance = 100f, GroundMount hits = GroundMount.Any) => new()
    {
        UID = uid, Name = uid, GroundDamageSoft = Soft, GroundDamageHard = Hard, HitChance = hitChance, FireDelay = 100f,
        GroundEffectiveRange = 200f, GroundMaxRange = 200f, ProjectileSpeed = 40f, ProjectileTexturePath = "superlong_yellow",
        GroundMount = GroundMount.Any, Hits = hits, ExplosionRadius = radius,
    };

    static void AddWeapon(string uid, float radius) => ResourceManager.AddGroundWeaponForTesting(NewWeapon(uid, radius));

    Troop Place(string body, Empire owner, float x = Away, float y = 110f)
    {
        Troop troop = ResourceManager.CreateTroop(body, owner);
        troop.UnitSpeed = 0f;
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = null;
            unit.MoreWeapons = null;
            TakeOffPieces(unit);
            unit.HP = Full;
            At(unit, x, y);
        }
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: the {body} squad of {owner.Name} is on the planet");
        return troop;
    }

    static void At(TroopUnit unit, float x, float y)
    {
        unit.X = x;
        unit.Y = y;
    }

    float Damage(string weapon, bool hard) => GroundFight.ShotDamage(ResourceManager.GetGroundWeaponOrNull(weapon), Enemy, 1f, hard);

    // lands one shot of the shooters' first unit at the target, as the fight lands a shot in flight
    void Land(Troop shooters, Troop targets, TroopUnit target, bool hit, string weapon = Blast, bool missLeft = false,
              Building building = null, bool critical = false)
    {
        TroopUnit from = shooters.Units[0];
        bool hard = building != null || targets.IsVehicle;
        Homeworld.Troops.Field.ShotsInFlight = new Array<GroundShotInFlight>
        {
            new()
            {
                Owner = shooters.Loyalty, ShooterTroop = shooters, ShooterUnit = from, TargetUnit = building == null ? target : null,
                TargetBuilding = building, Weapon = weapon, Damage = hit ? Damage(weapon, hard) : 0f, Hit = hit, Critical = critical,
                FlightTime = 1f, TimeLeft = 0.001f, FromX = from.X, FromY = from.Y, DamageMultiplier = 1f, MissLeft = missLeft,
            },
        };
        GroundFight.Update(Homeworld, 0.01f);
        Assert.IsNull(Homeworld.Troops.Field.ShotsInFlight, "setup: the shot landed");
    }

    Troop Shooters() => Place("Space Marine", Enemy, 60f, 50f);

    [TestMethod]
    public void AHitBurstsOnEveryOtherEnemyUnitWithinItsRadiusAtTheSameDamageLessItsSquadsLevelNoneOnTheShootersSide()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        Troop veterans = Place("Space Marine", Player);
        Troop tanks = Place("Spider Tank", Player);
        Troop own = Place("Space Marine", Enemy);
        veterans.Level = 3;
        TroopUnit target = marines.Units[0], near = marines.Units[1], far = marines.Units[2];
        TroopUnit veteran = veterans.Units[0], tank = tanks.Units[0], friend = own.Units[0];
        At(target, 110f, 50f);
        At(near, 116f, 50f);
        At(far, 121f, 50f);
        At(veteran, 110f, 58f);
        At(tank, 104f, 50f);
        At(friend, 110f, 41f);

        Land(shooters, marines, target, hit: true);
        float soft = Damage(Blast, hard: false), hard = Damage(Blast, hard: true);
        AssertEqual(0.001f, Full - (soft - marines.ArmorOf(target)), target.HP, "its target takes the shot's full damage");
        AssertEqual(0.001f, Full - (soft - marines.ArmorOf(near)), near.HP, "a soldier 6 away the same, the burst reaching 10 with no falloff (3807)");
        AssertEqual(0.001f, Full, far.HP, "one 11 away nothing");
        AssertEqual(0.001f, Full - (soft * (1f - 3 * GroundFight.BurstCutPerLevel) - veterans.ArmorOf(veteran)), veteran.HP,
                    "a soldier of a level 3 squad 21% less");
        AssertEqual(0.001f, Full - (hard - tanks.ArmorOf(tank)), tank.HP, "a vehicle its hard damage");
        AssertEqual(0.001f, Full, friend.HP, "and a soldier of the shooter's own side nothing (3820)");
    }

    [TestMethod]
    public void AHitOnAnAirborneVehicleBurstsOnAirborneUnitsOnlyAndOneOnTheGroundOnGroundUnitsOnly()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Shooters();
        Troop gunships = Place("Federation Gunship", Player);
        Troop marines = Place("Space Marine", Player);
        TroopUnit flying = gunships.Units[0], wingman = gunships.Units[1], below = marines.Units[0], beside = marines.Units[1];
        At(flying, 110f, 50f);
        At(wingman, 114f, 50f);
        At(below, 110f, 53f);
        At(beside, 106f, 53f);

        Land(shooters, gunships, flying, hit: true);
        AssertEqual(0.001f, Full - (Damage(Blast, hard: true) - gunships.ArmorOf(wingman)), wingman.HP,
                    "an airborne vehicle beside the airborne one it hits takes the burst (3809)");
        AssertEqual(0.001f, Full, below.HP, "a soldier on the ground under it nothing");
        AssertEqual(0.001f, Full, beside.HP, "nor one beside him");

        float flyingHP = flying.HP, wingmanHP = wingman.HP;
        Land(shooters, marines, below, hit: true);
        AssertEqual(0.001f, Full - (Damage(Blast, hard: false) - marines.ArmorOf(beside)), beside.HP, "a hit on the ground bursts on the ground");
        AssertEqual(0.001f, flyingHP, flying.HP, "and spares the airborne vehicles over it");
        AssertEqual(0.001f, wingmanHP, wingman.HP, "every one of them");
    }

    [TestMethod]
    public void AMissBurstsOnTheGroundBesideItsTargetOnTheSideTheFightPickedBeyondItsReachOfTheTarget()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        Troop gunships = Place("Federation Gunship", Player);
        TroopUnit target = marines.Units[0], right = marines.Units[1], left = marines.Units[2], flying = gunships.Units[0];
        At(target, 110f, 50f);
        At(right, 110f, 57f);
        At(left, 110f, 43f);
        At(flying, 110f, 56f);
        float offset = GroundFight.MissOffsetOf(ResourceManager.GetGroundWeaponOrNull(Small), Enemy);
        GroundFight.MissSpot(60f, 50f, 110f, 50f, left: false, offset, out float x, out float y);
        Assert.IsTrue(x == 110f && y == 55f, "setup: a miss lands beside its target, across the line it came along");

        Land(shooters, marines, target, hit: false, Small);
        AssertEqual(0.001f, Full - (Damage(Small, hard: false) - marines.ArmorOf(right)), right.HP,
                    "a miss bursts where it lands, 2 from this soldier (3812)");
        AssertEqual(0.001f, Full, target.HP, "its target 5 away untouched, the burst reaching 4");
        AssertEqual(0.001f, Full, left.HP, "nothing on the other side");
        AssertEqual(0.001f, Full, flying.HP, "and nothing in the air over the spot, the miss bursting on the ground (3809)");

        float rightHP = right.HP;
        Land(shooters, marines, target, hit: false, Small, missLeft: true);
        AssertEqual(0.001f, Full - (Damage(Small, hard: false) - marines.ArmorOf(left)), left.HP, "a miss picked to fall on the other side bursts there");
        AssertEqual(0.001f, rightHP, right.HP, "and not here");

        Land(shooters, marines, target, hit: false);
        AssertEqual(0.001f, Full, target.HP, "a miss whose burst reaches 10 lands 11 beside its target, beyond its reach (3818)");
    }

    [TestMethod]
    public void AMissFallsOnEitherSideOfItsTargetByChance()
    {
        DisarmBuildings(Homeworld);
        WeaponTemplate misser = NewWeapon(Misser, SmallRadius, hitChance: 0f);
        misser.FireDelay = 0.5f;
        ResourceManager.AddGroundWeaponForTesting(misser);
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        foreach (TroopUnit unit in shooters.Units)
        {
            unit.Weapon = Misser;
            unit.Cooldown = 0f;
        }
        int left = 0, right = 0;
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop != shooters || shot.Hit)
                return;
            if (shot.MissLeft)
                ++left;
            else
                ++right;
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < 100 && left + right < 40; ++i)
            GroundFight.Update(Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;
        Assert.IsTrue(left + right >= 20, $"setup: the squad missed {left + right} times");
        Assert.IsTrue(left > 0 && right > 0, $"its misses fall on both sides of their targets, not {left} left and {right} right (3812)");
    }

    [TestMethod]
    public void AHitPicksASideForItsBurstTooShouldItsTargetFallBeforeItLands()
    {
        DisarmBuildings(Homeworld);
        WeaponTemplate lobber = NewWeapon(Lobber, SmallRadius);
        lobber.FireDelay = 0.5f;
        ResourceManager.AddGroundWeaponForTesting(lobber);
        Troop shooters = Shooters();
        Place("Space Marine", Player, 240f, 110f);
        foreach (TroopUnit unit in shooters.Units)
        {
            unit.Weapon = Lobber;
            unit.Cooldown = 0f;
        }
        int left = 0, right = 0;
        for (int i = 0; i < 40 && left + right < 20; ++i)
        {
            GroundFight.Update(Homeworld, 0.1f);
            left = right = 0;
            foreach (GroundShotInFlight shot in Homeworld.Troops.Field.ShotsInFlight ?? new Array<GroundShotInFlight>())
            {
                if (!shot.Hit)
                    continue;
                if (shot.MissLeft)
                    ++left;
                else
                    ++right;
            }
        }
        Assert.IsTrue(left + right >= 10, $"setup: {left + right} hits in flight");
        Assert.IsTrue(left > 0 && right > 0, $"hits in flight carry either side for a burst beside a fallen target, not {left} left and {right} right");
    }

    [TestMethod]
    public void AShotTellsTheFieldViewTheSideItsMissFellOnAndHowFarItBurst()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        TroopUnit target = marines.Units[0];
        At(target, 110f, 50f);
        GroundShot landed = default;
        void Heard(GroundShot shot) => landed = shot;
        UState.EvtOnGroundShot += Heard;
        Land(shooters, marines, target, hit: false, missLeft: true);
        Assert.IsTrue(landed.MissLeft, "the view hears the side the fight picked for a miss");
        AssertEqual(0.001f, Radius, landed.BurstRadius, "and how far its shot burst");
        Land(shooters, marines, target, hit: false, missLeft: false);
        UState.EvtOnGroundShot -= Heard;
        Assert.IsFalse(landed.MissLeft, "either side");
    }

    [TestMethod]
    public void AShotAtABuildingBurstsAtItsEdgeOnTheUnitsThereAndNoBuildingTakesIt()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop shooters = Place("Space Marine", Enemy, 60f, 50f);
        Troop marines = Place("Space Marine", Player);
        GroundFight.Update(Homeworld, 0.01f);
        foreach (TroopUnit unit in shooters.Units)
            At(unit, 60f, b.FieldY);
        GroundFight.BuildingEdgeToward(b, 60f, b.FieldY, out float edgeX, out float edgeY);
        TroopUnit there = marines.Units[0];
        At(there, edgeX, edgeY + 3f);
        float hp = b.GroundHP;

        Land(shooters, marines, null, hit: true, Small, building: b);
        AssertEqual(0.001f, Damage(Small, hard: true) - b.ActualGroundArmor, hp - b.GroundHP,
                    "the building takes its hit once, no burst on top of it (3811)");
        AssertEqual(0.001f, Full - (Damage(Small, hard: false) - marines.ArmorOf(there)), there.HP,
                    "a soldier 3 from where it hit the building's edge takes the burst reaching 4, farther from the building's middle");

        b.ApplyGroundDamage(Homeworld, b.GroundHP);
        Assert.IsTrue(b.IsDestroyed, "setup: the building fell");
        float thereHP = there.HP;
        Land(shooters, marines, null, hit: true, Small, building: b);
        Assert.IsTrue(there.HP < thereHP, "a shot at a building that fell while it flew still bursts beside where it stood");
    }

    [TestMethod]
    public void ABurstGoesThroughEachUnitsShieldAndArmorNeverCriticalAndAKillLevelsUpTheShooter()
    {
        DisarmBuildings(Homeworld);
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Shield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 1000f, ShieldRechargeDelay = 4f,
        });
        Troop shooters = Shooters();
        Troop armored = Place("Space Marine", Player);
        Troop shielded = Place("Space Marine", Player);
        Troop dying = Place("Space Marine", Player);
        armored.UnitArmor = 20;
        PutPiece(shielded.Units[0], 0, Shield);
        for (int i = 1; i < dying.Units.Count; ++i)
            dying.Units[i].HP = 0f;
        dying.Units[0].HP = 1f;
        TroopUnit target = armored.Units[0], beside = armored.Units[1], guarded = shielded.Units[0], last = dying.Units[0];
        At(target, 110f, 50f);
        At(beside, 114f, 50f);
        At(guarded, 110f, 56f);
        At(last, 106f, 50f);
        Assert.IsTrue(armored.ArmorOf(beside) >= 20f && shooters.Level == 0, "setup: armor 20 and a fresh shooter");

        Land(shooters, armored, target, hit: true, critical: true);
        float soft = Damage(Blast, hard: false);
        AssertEqual(0.001f, Full - soft, target.HP, "a critical hit's target takes it past its armor");
        AssertEqual(0.001f, Full - (soft - armored.ArmorOf(beside)), beside.HP, "the burst is never critical: its armor takes its part (3810)");
        AssertEqual(0.001f, Full, guarded.HP, "a shield soaks the burst");
        Assert.IsTrue(shielded.ShieldOf(guarded) < 1000f, "and is spent by it");
        Assert.IsTrue(dying.IsDead, "setup: the burst finished off the last soldier of a squad");
        AssertEqual(1, shooters.Level, "which levels up the shooter as a kill by its shot would");
    }

    [TestMethod]
    public void AWeaponWithNoRadiusBurstsNothingAndUnitsInTheStagingAreaAreSpared()
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        TroopUnit target = marines.Units[0], near = marines.Units[1], staged = marines.Units[2];
        At(target, 110f, 50f);
        At(near, 113f, 50f);
        Land(shooters, marines, target, hit: true, Plain);
        AssertEqual(0.001f, Full, near.HP, "a weapon with no explosion radius bursts nothing");

        At(target, GroundFight.StagingWidth + 3f, 50f);
        At(near, GroundFight.StagingWidth + 7f, 50f);
        At(staged, GroundFight.StagingWidth - 2f, 50f);
        float nearHP = near.HP;
        Land(shooters, marines, target, hit: true);
        Assert.IsTrue(near.HP < nearHP, "setup: the burst reaches a soldier 4 away on the battlefield");
        AssertEqual(0.001f, Full, staged.HP, "but not one 5 away in the staging area");
    }

    [TestMethod]
    public void TheArmoryAndTheResearchScreenShowAWeaponsExplosionRadius()
    {
        var rows = new Map<GameText, string>();
        ArmoryScreen.WeaponStatRows(ResourceManager.GetGroundWeaponOrNull(Blast), Player, (label, value, _) => rows[label] = value, forBuilding: false);
        Assert.IsTrue(rows.TryGetValue(GameText.ItemExplosionRadius, out string radius) && radius == "10",
                      $"the Armory lists a bursting weapon's explosion radius, 10, not {radius} (3814)");
        rows.Clear();
        ArmoryScreen.WeaponStatRows(ResourceManager.GetGroundWeaponOrNull(Plain), Player, (label, value, _) => rows[label] = value, forBuilding: false);
        Assert.IsFalse(rows.ContainsKey(GameText.ItemExplosionRadius), "and none for a weapon with no radius");

        string burst = string.Format(Localizer.Token(GameText.GroundWeaponBursts), "10");
        Assert.IsTrue(UnlockItem.GroundWeaponStats(ResourceManager.GetGroundWeaponOrNull(Blast)).Contains(burst),
                      "the research screen's tooltip says how far its shots burst");
        Assert.IsFalse(UnlockItem.GroundWeaponStats(ResourceManager.GetGroundWeaponOrNull(Plain)).Contains(burst), "and says nothing of it for one that does not");

        AssertEqual(0.001f, ArmoryScreen.WeaponRowHeight, ArmoryScreen.WeaponRowStep(10, 333f), "the Armory's rows keep their height while they fit");
        Assert.IsTrue(ArmoryScreen.WeaponRowStep(16, 333f) * 16 <= 333f, "and close up to fit when a weapon has more, as at 1680x1050");
    }

    [TestMethod]
    public void TheEmpiresExplosionRadiusTechnologiesWidenTheBurstAndItsMissesLandBeyondIt()
    {
        DisarmBuildings(Homeworld);
        WeaponTemplate rocket = NewWeapon(Rocket, 5f);
        rocket.Tag_Missile = true;
        ResourceManager.AddGroundWeaponForTesting(rocket);
        Enemy.data.WeaponTags[WeaponTag.Missile].ExplosionRadius = 1f;
        Troop shooters = Shooters();
        Troop marines = Place("Space Marine", Player);
        TroopUnit target = marines.Units[0], wide = marines.Units[1];
        At(target, 110f, 50f);
        At(wide, 119f, 50f);
        GroundShot landed = default;
        void Heard(GroundShot shot) => landed = shot;
        UState.EvtOnGroundShot += Heard;

        Land(shooters, marines, target, hit: true, Rocket);
        AssertEqual(0.001f, Full - (Damage(Rocket, hard: false) - marines.ArmorOf(wide)), wide.HP,
                    "missiles' explosions twice as wide make a burst of 5 reach a soldier 9 away (3819)");
        AssertEqual(0.001f, 10f, landed.BurstRadius, "and the field view hears it burst 10 wide");

        float targetHP = target.HP;
        Land(shooters, marines, target, hit: false, Rocket);
        UState.EvtOnGroundShot -= Heard;
        AssertEqual(0.001f, targetHP, target.HP, "its miss lands 11 beside its target, beyond the wider reach");

        var team = new FightTeam { Units = 1, UnitHP = 1f, Weapons = new IWeaponTemplate[] { rocket }, Kind = GroundMount.Infantry };
        ReferenceFight.Prepare(new FightSide { Teams = new[] { team }, Owner = Enemy, Data = Enemy.data });
        Assert.IsTrue(team.Guns[0].Burst > GroundFight.BurstReachShare(rocket, null),
                      "and the strength rating's fight counts the wider burst on more of a squad");

        string shown = null;
        Microsoft.Xna.Framework.Color color = default;
        ArmoryScreen.WeaponStatRows(rocket, Enemy, (label, value, c) =>
        {
            if (label == GameText.ItemExplosionRadius)
            {
                shown = value;
                color = c;
            }
        }, forBuilding: false);
        Assert.IsTrue(shown == "10" && color == Microsoft.Xna.Framework.Color.Gold, $"the Armory shows the wider radius in gold, not {shown}");
    }

    // a shot of 1 damage each step
    static WeaponTemplate ReferenceWeapon(float radius, float hitChance = 100f, GroundMount hits = GroundMount.Any) => new()
    {
        UID = "TEST_BurstReference", Name = "TEST_BurstReference", GroundDamageSoft = 1f, GroundDamageHard = 1f, HitChance = hitChance,
        FireDelay = ReferenceFight.Step, GroundEffectiveRange = 200f, GroundMaxRange = 200f, ProjectileSpeed = 40f,
        ProjectileTexturePath = "superlong_yellow", GroundMount = GroundMount.Any, Hits = hits, ExplosionRadius = radius,
    };

    // the damage the soldiers suffered, out of soldiers enough that the fight leaves them about as many as they started with
    static float LostInReferenceFight(WeaponTemplate weapon, int level = 0, bool withAirborne = false)
    {
        const float unitHP = 1e6f;
        var shooter = new FightTeam { Units = 1, UnitHP = 1e6f, Weapons = new IWeaponTemplate[] { weapon }, Kind = GroundMount.Infantry };
        var soldiers = new FightTeam { Units = 20, UnitHP = unitHP, Kind = GroundMount.Infantry };
        var side = new FightSide { Teams = new[] { shooter } };
        var enemy = new FightSide
        {
            Teams = withAirborne ? new[] { soldiers, new FightTeam { Units = 3, UnitHP = unitHP, Kind = GroundMount.Airborne } } : new[] { soldiers },
            Level = level,
        };
        ReferenceFight.Prepare(side);
        ReferenceFight.Prepare(enemy);
        ReferenceFight.Run(side, enemy, out _, out _);
        return withAirborne ? soldiers.MaxHP - soldiers.HP : enemy.Suffered;
    }

    [TestMethod]
    public void TheReferenceFightCountsABurstOnTheShareOfTheTargetsSquadItsAreaCovers()
    {
        float plain = LostInReferenceFight(ReferenceWeapon(0f));
        float half = LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread * System.MathF.Sqrt(0.5f)));
        float whole = LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread));
        AssertEqual(1.5f, ReferenceFight.Longest / ReferenceFight.Step, plain, "setup: the soldiers take a damage a step from the shots alone");
        AssertEqual(0.05f, 1f + 0.5f * 19f, half / plain,
                    "a burst covering half the area a squad stands in also hits half its 19 other soldiers (3813)");
        AssertEqual(0.05f, 20f, whole / plain, "one covering all of it every one of them");
        AssertEqual(0.05f, 1f + 19f * (1f - 5 * GroundFight.BurstCutPerLevel), LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread), level: 5) / plain,
                    "each 35% less in a level 5 squad");
        AssertEqual(0.05f, 0.5f + 19f, LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread, hitChance: 50f)) / plain,
                    "a miss bursts on the soldiers around its target but not on him, landing beyond its reach (3818)");

        AssertEqual(0.001f, 0f, LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread, hits: GroundMount.Airborne), withAirborne: true),
                    "hits on airborne vehicles burst on none of the soldiers below");
        Assert.IsTrue(LostInReferenceFight(ReferenceWeapon(GroundFight.StartSpread, hitChance: 50f, hits: GroundMount.Airborne), withAirborne: true) > 0f,
                      "but its misses burst on the ground among them (3812)");
    }
}
