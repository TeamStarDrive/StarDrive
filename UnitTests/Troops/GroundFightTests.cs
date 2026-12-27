using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Every squad on a planet fights on one field, 250 x 120: a staging area 50 wide at the left and the battlefield.
/// Squads of empires that do not hold the planet enter at the left, in the staging area, where they cannot stop, fire
/// or be fired on; the owner's side enters at the right. Squads already there when a fight starts take the garrison's
/// spots in front of the combat buildings or the invaders' spots past the staging area. The combat buildings stand in a
/// block at the right end. A soldier fires first at an enemy within his weapon's reach and keeps it while it is there,
/// leaving one that the hits on their way will kill for another in reach (3893, 3894); with none in reach he picks one
/// of the 3 enemies nearest to him, or the nearest building, walks into his weapon's max range, closes in to its
/// effective range unless his team keeps its range, and fires when his cooldown is ready, at his weapon's rate times
/// the units his squad weighs over its soldiers. A shot hits on its weapon's hit chance, less with distance past its
/// effective range, and is critical on its critical chance plus one point per level; damage has the empire's weapon
/// techs and 5% per level, armor comes off unless the hit is critical, and a hit no stronger than the armor does
/// nothing. A combat building fires at the units in its weapons' reach with armor 0.75, passing over the doomed as a
/// soldier does; its ground HP is 10 for each point of its Strength, and it carries fractional damage.
/// </summary>
[TestClass]
public class GroundFightTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_FightGun";
    const string Rifle = "TEST_FightRifle";
    const int SquadUnits = 12;
    readonly Planet Homeworld;

    public GroundFightTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
    }

    static void AddWeapon(string uid, float damage, float hit, float crit = 0f, float delay = 10f, float range = 500f)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hit, CritChance = crit, FireDelay = delay, GroundEffectiveRange = range / 2f, GroundMaxRange = range,
            GroundMount = GroundMount.Vehicle,
        });
    }

    static void Arm(Troop troop, string weapon, float cooldown = 0f)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = cooldown;
            unit.KeepsRange = false;
        }
    }

    Troop Place(string troopType, Empire owner) => Place(Homeworld, troopType, owner);

    static Troop Place(Planet planet, string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        foreach (TroopUnit unit in troop.Units)
            TakeOffArmor(unit);
        planet.AddTroop(troop);
        Assert.IsTrue(planet.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    bool Tick(float dt = 0.02f) => GroundFight.Update(Homeworld, dt);

    static float From(TroopUnit unit, Vector2 spot) => new Vector2(unit.X, unit.Y).Distance(spot);

    static float Between(TroopUnit a, TroopUnit b) => new Vector2(a.X, a.Y).Distance(new Vector2(b.X, b.Y));

    [TestMethod]
    public void ArmorComesOffEachHitAndAHitNoStrongerThanTheArmorDoesNothingUnlessItIsCritical()
    {
        DisarmBuildings(Homeworld);
        Troop tank = Place("Spider Tank", Player);
        Troop marines = Place("Space Marine", Enemy);
        Deploy(marines);
        tank.UnitArmor = 1;
        tank.UnitSpeed = 0f;
        AssertEqual(1, tank.ArmorOf(tank.Units[0]), "setup: the tanks' armor");
        Arm(tank, null);
        foreach (TroopUnit unit in tank.Units)
            unit.HP = 100f;

        AddWeapon(Gun, damage: 2f, hit: 100f);
        Arm(marines, Gun);
        float before = tank.Units.Sum(u => u.HP);
        Assert.IsTrue(Tick(), "a fight runs on the planet");
        AssertEqual(0.001f, before - SquadUnits * 1f, tank.Units.Sum(u => u.HP), "twelve hits of 2 less an armor of 1");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 0.5f, hit: 100f);
        Arm(marines, Gun);
        before = tank.Units.Sum(u => u.HP);
        Tick();
        AssertEqual(0.001f, before, tank.Units.Sum(u => u.HP), "a hit no stronger than the armor does nothing");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 0.5f, hit: 100f, crit: 100f);
        Arm(marines, Gun);
        Tick();
        AssertEqual(0.001f, before - SquadUnits * 0.5f, tank.Units.Sum(u => u.HP), "a critical hit ignores the armor");
    }

    [TestMethod]
    public void AMissDoesNoDamageAndEveryShotIsReported()
    {
        DisarmBuildings(Homeworld);
        Troop defenders = Place("Space Marine", Player);
        Troop attackers = Place("Space Marine", Enemy);
        Deploy(attackers);
        Arm(defenders, null);
        foreach (TroopUnit unit in defenders.Units)
            TakeOffPieces(unit);
        AddWeapon(Gun, damage: 2f, hit: 0f);
        Arm(attackers, Gun);

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick();

        AssertEqual(0.001f, defenders.MaxHP - 2f * shots.Count(s => s.Hit), defenders.HP,
                    "only the shots that hit do damage, at 0% one in a hundred (3491)");
        AssertEqual(SquadUnits, shots.Count, "each unit's shot is reported");
        GroundShot first = shots.First(s => !s.Hit);
        Assert.AreSame(Homeworld, first.Planet);
        Assert.AreSame(attackers, first.ShooterTroop);
        Assert.AreSame(defenders, first.TargetTroop);
        Assert.AreEqual(Gun, first.Weapon.UID);
        Assert.IsFalse(first.Hit || first.Critical || first.Killed, "a miss");
    }

    [TestMethod]
    public void EachLevelAddsFivePercentDamageAndAPointOfCriticalChance()
    {
        DisarmBuildings(Homeworld);
        Troop defenders = Place("Space Marine", Player);
        Troop veterans = Place("Space Marine", Enemy);
        Deploy(veterans);
        Arm(defenders, null);
        defenders.UnitSpeed = 0f;
        foreach (TroopUnit unit in defenders.Units)
            unit.HP = 1000f;

        AddWeapon(Gun, damage: 1f, hit: 100f);
        veterans.Level = 2;
        Arm(veterans, Gun);
        float before = defenders.Units.Sum(u => u.HP);
        Tick();
        AssertEqual(0.01f, before - SquadUnits * 1.1f, defenders.Units.Sum(u => u.HP), "level 2 adds 10% damage");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 1f, hit: 100f, crit: 90f, delay: 0.016f);
        veterans.Level = 10;
        Arm(veterans, Gun);
        int hits = 0, criticals = 0;
        UState.EvtOnGroundShot += shot => { if (shot.Hit) ++hits; if (shot.Critical) ++criticals; };
        for (int i = 0; i < 30; ++i)
            Tick();
        Assert.IsTrue(hits >= 100, $"setup: enough shots, {hits}");
        AssertEqual(hits, criticals, "90% critical chance and 10 levels make every hit critical");
    }

    [TestMethod]
    public void InvadersEnterInTheStagingAreaTheOwnersSideAtTheRightAndThoseAlreadyThereTakeTheirSidesSpots()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 8f);
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Player);
        foreach (TroopUnit unit in defenders.Units)
        {
            unit.X = 33f;
            unit.Y = 11f;
            unit.Cooldown = 4f;
            unit.TargetBuilding = Homeworld.Buildings[0];
        }
        Homeworld.AddTroop(defenders);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: no fight yet");
        Assert.IsTrue(defenders.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && u.TargetBuilding == null),
                      "a squad entering a quiet planet has no fight state");

        Troop invaders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Arm(invaders, Gun);
        Homeworld.AddTroop(invaders);

        AssertEqual(SquadUnits, invaders.Units.Count, "setup: a Space Marines squad has twelve soldiers");
        Vector2 garrison = GroundFight.GarrisonSpot(GroundFight.FieldWidth, 0, 1);
        AssertEqual(0.001f, GroundFight.FieldWidth - GroundFight.BuildingClearance - GroundFight.StartSpread, garrison.X,
                    "with no combat building the garrison's spot is near the right end");
        float top = invaders.Units.Min(u => u.Y), bottom = invaders.Units.Max(u => u.Y);
        Assert.IsTrue(bottom - top <= 2f * GroundFight.EntrySpread + 0.001f, $"the invaders come in one lane, {top} to {bottom}");
        foreach (TroopUnit unit in invaders.Units)
        {
            Assert.IsTrue(unit.X >= 0f && unit.X <= GroundFight.EntrySpread, $"an invader enters at the left: {unit.X}");
            Assert.IsTrue(GroundFight.InStaging(unit), "in the staging area");
            Assert.IsTrue(unit.Cooldown >= 0f && unit.Cooldown <= 8f + 0.001f, "a random part of the fire delay");
        }
        Assert.IsTrue(defenders.Units.All(u => From(u, garrison) <= GroundFight.StartSpread + 0.001f), "the squad already there takes the garrison's spot");

        Planet other = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        DisarmBuildings(other);
        Troop raiders = Place(other, "Space Marine", Enemy);
        Assert.IsFalse(other.Troops.Field.Fighting, "setup: raiders alone on a planet with no combat building do not fight");
        Troop guards = Place(other, "Space Marine", Player);
        Assert.IsTrue(guards.Units.All(u => u.X >= GroundFight.FieldWidth - GroundFight.EntrySpread && u.X <= GroundFight.FieldWidth),
                      "the owner's side enters at the right, 250 across");
        Vector2 invaderSpot = GroundFight.InvaderSpot(0, 1);
        AssertEqual(0.001f, GroundFight.StagingWidth + GroundFight.StartSpread, invaderSpot.X, "the invaders' spot is past the staging area");
        Assert.IsTrue(raiders.Units.All(u => From(u, invaderSpot) <= GroundFight.StartSpread + 0.001f && !GroundFight.InStaging(u)),
                      "the invaders already there start at their spot, out of the staging area");
        AssertEqual(SquadUnits, raiders.Units.Select(u => (u.X, u.Y)).Distinct().ToArray().Length, "each at its own random spot");
    }

    [TestMethod]
    public void TheGarrisonStartsInFrontOfTheCombatBuildings()
    {
        Troop guards = Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");
        float front = GroundField.FrontOfBuildings(Homeworld);
        foreach (Building b in Homeworld.Buildings)
            if (GroundFight.StandsInFight(b))
                Assert.IsTrue(b.FieldX - GroundFight.BuildingRadius >= front - 0.001f, "the front is the nearest building's edge");
        Assert.IsTrue(front < GroundFight.FieldWidth, "setup: the planet has combat buildings");

        Vector2 spot = GroundFight.GarrisonSpot(front, 0, 1);
        AssertEqual(0.001f, front - GroundFight.BuildingClearance - GroundFight.StartSpread, spot.X,
                    "the garrison's spot is a start spread short of the buildings' clearance");
        foreach (TroopUnit unit in guards.Units)
        {
            Assert.IsTrue(From(unit, spot) <= GroundFight.StartSpread + 0.001f, $"close to the spot in front of them: {unit.X}, {unit.Y}");
            Assert.IsTrue(unit.X < front - GroundFight.BuildingClearance + 0.001f, $"between them and the invaders: {unit.X}");
        }
    }

    [TestMethod]
    public void AUnitInTheStagingAreaWalksOutOfItAndNobodyFiresFromItOrIntoIt()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 0.1f);
        Troop defenders = Place("Space Marine", Player);
        Troop invaders = Place("Space Marine", Enemy);
        Arm(defenders, Gun);
        Arm(invaders, Gun);
        Assert.IsTrue(invaders.Units.All(GroundFight.InStaging), "setup: the invaders are in the staging area");
        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);

        Tick(dt: 1f);
        AssertEqual(0, shots.Count, "nobody fires into the staging area or out of it");
        Assert.IsTrue(invaders.Units.All(u => u.Target == null) && defenders.Units.All(u => u.Target == null), "nor picks a target there");
        Assert.IsTrue(invaders.Units.All(u => u.X >= invaders.UnitSpeed - 0.001f), "the invaders walk right at their speed");

        for (int i = 0; i < 12 && invaders.Units.Any(GroundFight.InStaging); ++i)
            Tick(dt: 1f);
        Assert.IsFalse(invaders.Units.Any(GroundFight.InStaging), "they cross the staging area, 50 wide, at 5 a second");
        Tick(dt: 0.5f);
        Assert.IsTrue(shots.Any(s => s.ShooterTroop == invaders) && shots.Any(s => s.ShooterTroop == defenders), "out of it, both sides fire");
    }

    [TestMethod]
    public void AnInvaderThatCannotMoveEntersAtTheEdgeOfTheStagingArea()
    {
        DisarmBuildings(Homeworld);
        Place("Space Marine", Player);
        Troop turrets = ResourceManager.CreateTroop("Space Marine", Enemy);
        turrets.UnitSpeed = 0f;
        Homeworld.AddTroop(turrets);
        Assert.IsTrue(turrets.Units.All(u => u.X == GroundFight.StagingWidth), "it stands just past the staging area");
        Assert.IsTrue(turrets.Units.All(u => !GroundFight.InStaging(u)), "so it can fight");
    }

    [TestMethod]
    public void AUnitWithNoEnemyInReachPicksOneOfTheThreeEnemiesNearestToIt()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 5f);
        Troop targets = Place("Space Marine", Enemy);
        Troop shooters = Place("Space Marine", Player);
        Arm(targets, null);
        Arm(shooters, Gun);
        Deploy(shooters, 100f, 60f);
        Deploy(targets, 200f, 60f);
        for (int i = 0; i < 3; ++i)
        {
            targets.Units[i].X = 110f;
            targets.Units[i].Y = 55f + 5f * i;
        }

        Tick();
        TroopUnit[] near = targets.Units.Take(3).ToArray();
        Assert.IsTrue(shooters.Units.All(u => near.Contains(u.Target)), "every soldier, none of them in his reach, picks one of the 3 nearest enemies (3893)");
        Assert.IsTrue(shooters.Units.Select(u => u.Target).Distinct().ToArray().Length > 1, "at random among them, not always the nearest");
    }

    [TestMethod]
    public void AUnitLeavesATargetTheHitsOnTheirWayWillKillForAnotherInItsReach()
    {
        DisarmBuildings(Homeworld);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Rifle, Name = Rifle, GroundDamageSoft = 50f, GroundDamageHard = 50f, HitChance = 100f, FireDelay = 10f,
            GroundEffectiveRange = 50f, GroundMaxRange = 50f, ProjectileSpeed = 10f, GroundMount = GroundMount.Infantry,
        });
        Troop targets = Place("Space Marine", Enemy);
        Troop shooters = Place("Space Marine", Player);
        targets.UnitSpeed = 0f;
        Arm(targets, null);
        Arm(shooters, null);
        foreach (TroopUnit unit in targets.Units)
        {
            TakeOffPieces(unit);
            unit.X = 200f;
            unit.Y = 60f;
        }
        Deploy(shooters, 100f, 60f);
        TroopUnit first = targets.Units[0], second = targets.Units[1];
        first.X = 120f;
        second.X = 125f;
        second.Y = 65f;
        second.HP = 1000f;
        TroopUnit a = shooters.Units[0], b = shooters.Units[1];
        foreach (TroopUnit shooter in new[] { a, b })
        {
            shooter.Weapon = Rifle;
            shooter.Cooldown = 0f;
            shooter.Target = first;
        }
        Assert.IsTrue(first.HP <= 50f, "setup: one hit kills the first enemy");

        Tick();
        Assert.AreSame(first, a.Target, "setup: the first soldier fires at his target");
        Assert.IsTrue(GroundFight.Doomed(first), "and the hit on its way will kill it (3894)");
        Assert.AreSame(second, b.Target, "so the second soldier leaves it for the other enemy in his reach");

        for (int i = 0; i < 150; ++i)
            Tick();
        Assert.IsFalse(first.Alive, "setup: the hit landed");
        AssertEqual(0.001f, 0f, second.Incoming, "and once the hits have landed none is counted as on its way");

        second.HP = 20f;
        shooters.UnitSpeed = 0f;
        a.Cooldown = b.Cooldown = 0f;
        a.Target = b.Target = null;
        Tick();
        Assert.IsTrue(GroundFight.Doomed(second), "setup: the first hit on its way will kill the enemy left in reach");
        Assert.IsTrue(a.Target == second && b.Target == second && a.Cooldown > 0f && b.Cooldown > 0f,
                      "with no other enemy in reach both soldiers, standing, fire at it anyway");
    }

    [TestMethod]
    public void ACombatBuildingsSlotLeavesATargetTheHitsOnTheirWayWillKillForAnotherRaider()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Rifle, Name = Rifle, GroundDamageSoft = 500f, GroundDamageHard = 500f, HitChance = 100f, FireDelay = 10f,
            GroundEffectiveRange = 500f, GroundMaxRange = 500f, ProjectileSpeed = 1f, GroundMount = GroundMount.Vehicle,
        });
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.IsTrue(b.GroundSlots >= 2, "setup: from two slots or more");
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            Assert.AreEqual(Rifle, b.GroundWeapon(slot, Player).UID, $"setup: the building's slot {slot} fires the test weapon");
        Troop raiders = Place("Space Marine", Enemy);
        Deploy(raiders);
        Arm(raiders, null);
        foreach (TroopUnit unit in raiders.Units)
        {
            TakeOffPieces(unit);
            unit.HP = 1000f;
        }
        raiders.UnitSpeed = 0f;
        TroopUnit doomed = raiders.Units[0];
        doomed.HP = 20f;
        for (int slot = 0; slot < b.GroundSlots; ++slot)
        {
            b.GroundSlotCooldowns[slot] = 0f;
            b.GroundSlotTargets[slot] = doomed;
        }

        Tick();
        Assert.AreSame(doomed, b.GroundSlotTargets[0], "setup: the first slot fires at its target");
        Assert.IsTrue(GroundFight.Doomed(doomed), "and the hit on its way will kill it");
        for (int slot = 1; slot < b.GroundSlots; ++slot)
            Assert.IsTrue(b.GroundSlotTargets[slot] != doomed && raiders.Units.ContainsRef(b.GroundSlotTargets[slot]),
                          "so the building's other slots leave it for the other raiders");
    }

    [TestMethod]
    public void AUnitWalksIntoItsWeaponsRangeThenClosesToHalfOfIt()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 10f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, null);
        Arm(walkers, Gun);

        Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
        {
            Assert.IsNotNull(unit.Target, "it picked a target");
            Assert.IsTrue(Between(unit, unit.Target) > 10f, "still out of range after one second");
        }

        for (int i = 0; i < 60; ++i)
            Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
            AssertEqual(0.05f, 5f, Between(unit, unit.Target), "it closes in to its weapon's effective range, where it hits at its full chance, and stops");
    }

    [TestMethod]
    public void AUnitWalkingIntoRangeKeepsGoingAndFiresTheSameStep()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 100f, range: 10f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, null);
        Arm(walkers, Gun);
        TroopUnit walker = walkers.Units[0];
        TroopUnit target = targets.Units[0];
        TakeOffPieces(walker);
        for (int i = 1; i < walkers.Units.Count; ++i)
            walkers.Units[i].Weapon = null;
        target.X = 150f;
        target.Y = 60f;
        walker.X = 150f + 12f;
        walker.Y = 60f;
        walker.Target = target;
        float speed = walkers.SpeedOf(walker);
        Assert.IsTrue(speed > 2f && speed < 7f, "setup: one step of a second takes it past the max range of 10 but not to the 5 where it stops");
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == walker) ++shots; };

        Tick(dt: 1f);
        AssertEqual(0.01f, 12f - speed, Between(walker, target), "it walks its whole step toward where it stops, not halting at its max range (3773)");
        AssertEqual(1, shots, "and fires that same step, once in reach, so a target backing away cannot keep it from ever firing");
    }

    [TestMethod]
    public void AUnitThatKeepsItsRangeStopsAsSoonAsAnEnemyIsInItsReachAndFiresFromThere()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f, range: 10f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, null);
        Arm(walkers, null);
        TroopUnit walker = walkers.Units[0];
        TroopUnit target = targets.Units[0];
        walker.Weapon = Gun;
        walker.KeepsRange = true;
        target.X = 150f;
        target.Y = 60f;
        walker.X = 150f + 12f;
        walker.Y = 60f;
        walker.Target = target;
        Assert.IsTrue(walkers.SpeedOf(walker) > 2f, "setup: one step of a second would take it past the max range of 10");
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == walker) ++shots; };

        for (int i = 0; i < 60; ++i)
            Tick(dt: 1f);
        Assert.AreSame(target, walker.Target, "setup: it went for the one enemy near it");
        AssertEqual(0.05f, 10f, Between(walker, target), "it stops as soon as the enemy is within its weapon's max range");
        float stood = walker.X;
        Tick(dt: 1f);
        AssertEqual(0.001f, stood, walker.X, "and stays there");
        Assert.IsTrue(shots > 0, "and fires from there");
    }

    [TestMethod]
    public void AUnitWhoseTargetCanWalkAndIsNearerThanWhereItStopsBacksAwayAtThreeQuartersOfItsSpeedFiringOnTheMove()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 40f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, Gun);
        Arm(walkers, Gun);
        Deploy(targets, 162f, 60f);
        Deploy(walkers, 150f, 60f);

        Tick(dt: 0.2f);
        float step = walkers.UnitSpeed * 0.75f * 0.2f;
        foreach (TroopUnit unit in walkers.Units)
        {
            AssertEqual(0.001f, 150f - step, unit.X, "it backs away from its target at three quarters of its speed (3386)");
            AssertEqual(0.001f, 60f, unit.Y, "straight away from it");
            Assert.IsTrue(unit.Moving, "and fires on the move as it does");
        }
        foreach (TroopUnit unit in targets.Units)
            AssertEqual(0.001f, 162f + step, unit.X, "and so does its target, as near to the walkers as they are to it");

        for (int i = 0; i < 30; ++i)
            Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
        {
            AssertEqual(0.05f, 20f, Between(unit, unit.Target), "until its target is at its weapon's effective range again");
            Assert.IsFalse(unit.Moving, "where it stands");
        }
    }

    [TestMethod]
    public void AUnitStopsBackingAwayOnceItsTargetIsWithin5InMelee()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 40f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, Gun);
        Arm(walkers, Gun);
        Deploy(targets, 154f, 60f);
        Deploy(walkers, 150f, 60f);

        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
        {
            Assert.IsNotNull(unit.Target, "setup: it fires at a soldier that can walk");
            AssertEqual(0.001f, 150f, unit.X, "a target 4 away is in melee, so it stands and fights (3486)");
            Assert.IsFalse(unit.Moving, "and fires standing");
        }
    }

    [TestMethod]
    public void AUnitDoesNotBackAwayFromATargetThatCannotWalk()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 40f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, null);
        Arm(walkers, Gun);
        Deploy(targets, 162f, 60f);
        Deploy(walkers, 150f, 60f);

        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
        {
            Assert.IsNotNull(unit.Target, "setup: it fires at a soldier");
            AssertEqual(0.001f, 150f, unit.X, "a target with no weapon never walks in, so it stands");
            Assert.IsFalse(unit.Moving, "and fires standing");
        }

        Arm(targets, Gun);
        targets.UnitSpeed = 0f;
        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
            AssertEqual(0.001f, 150f, unit.X, "nor does an armed one at speed 0");
    }

    [TestMethod]
    public void AUnitThatKeepsItsRangeBacksAwayToItsWeaponsMaxRange()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 40f);
        Troop targets = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(targets, Gun);
        Arm(walkers, Gun);
        Deploy(targets, 175f, 60f);
        Deploy(walkers, 150f, 60f);
        foreach (TroopUnit unit in walkers.Units.Concat(targets.Units))
            unit.KeepsRange = true;

        for (int i = 0; i < 30; ++i)
            Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
            AssertEqual(0.05f, 40f, Between(unit, unit.Target), "a target within its max range but nearer backs it away to the max range");
    }

    [TestMethod]
    public void AUnitChasedByAnEnemyThatClosesInFurtherBacksAwayAtThreeQuartersOfItsSpeedUntilTheChaserIsInMelee()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 40f);
        AddWeapon(Rifle, damage: 1f, hit: 0f, range: 2f);
        Troop chasers = Place("Space Marine", Enemy);
        Troop walkers = Place("Space Marine", Player);
        Arm(chasers, Rifle);
        Arm(walkers, Gun);
        Deploy(chasers, 168f, 60f);
        Deploy(walkers, 150f, 60f);
        float speed = walkers.UnitSpeed;
        AssertEqual(0.001f, speed, chasers.UnitSpeed, "setup: both walk as fast");

        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
        {
            float backed = 150f - unit.X;
            Assert.IsTrue(backed > speed * 0.75f * 1.79f && backed < speed * 0.75f * 2.01f,
                          $"it backs away at three quarters of its speed while the chaser closes in: {backed} in 2 s at speed {speed}");
            float apart = Between(unit, unit.Target);
            Assert.IsTrue(apart > 10f && apart < 18f, $"so a chaser as fast as it still gains on it: {apart} apart");
        }

        for (int i = 0; i < 50; ++i)
            Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
        {
            float backed = 150f - unit.X;
            Assert.IsTrue(backed > 36f && backed < 40.5f,
                          $"it backs away until the chaser, gaining a quarter of its speed, is within 5: about 39 in all: {backed}");
            Assert.IsTrue(Between(unit, unit.Target) < 2f, "then the chaser closes in to its own range");
            Assert.IsFalse(unit.Moving, "and the two fight it out in melee, standing");
        }
    }

    [TestMethod]
    public void AUnitBacksAwayNeitherFromABuildingNorIntoTheStagingArea()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Gun, damage: 0.001f, hit: 0f, range: 40f);
        Troop attackers = Place("Space Marine", Enemy);
        Arm(attackers, Gun);
        foreach (TroopUnit unit in attackers.Units)
            unit.HP = 1_000_000f;
        Deploy(attackers, b.FieldX - GroundFight.BuildingRadius - 12f, b.FieldY);
        float x = attackers.Units[0].X;

        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.5f);
        foreach (TroopUnit unit in attackers.Units)
        {
            Assert.AreSame(b, unit.TargetBuilding, "setup: it fires at the building");
            AssertEqual(0.001f, x, unit.X, "a building never walks in, so the unit stands where it is");
            Assert.IsFalse(unit.Moving, "and fires standing");
        }

        DisarmBuildings(Homeworld);
        AddWeapon(Rifle, damage: 0.001f, hit: 0f, range: 15f);
        Troop targets = Place("Space Marine", Player);
        Arm(targets, Rifle);
        foreach (TroopUnit unit in targets.Units)
            unit.KeepsRange = true;
        Deploy(targets, GroundFight.StagingWidth + 16f, 60f);
        Deploy(attackers, GroundFight.StagingWidth + 1f, 60f);
        foreach (TroopUnit unit in attackers.Units)
            unit.ClearTarget();
        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.5f);
        foreach (TroopUnit unit in attackers.Units)
        {
            Assert.IsNotNull(unit.Target, "setup: it fires at a soldier");
            float apart = Between(unit, unit.Target);
            Assert.IsTrue(apart >= 10f && apart < 20f, $"setup: its target has followed it to the edge, near but not in melee: {apart}");
            AssertEqual(0.001f, GroundFight.StagingWidth, unit.X, "it backs away only as far as the staging area's edge");
            Assert.IsFalse(GroundFight.InStaging(unit), "and never into it");
            Assert.IsFalse(unit.Moving, "where, its target still near, it stands and fires standing");
        }
    }

    [TestMethod]
    public void AUnitMovesAtItsSpeed()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 1f);
        Troop target = Place("Space Marine", Enemy);
        Troop walker = Place("Space Marine", Player);
        Arm(target, null);
        Arm(walker, Gun);
        TroopUnit unit = walker.Units[2];
        Tick(dt: 0.5f);
        float x0 = unit.X, y0 = unit.Y;
        Tick(dt: 1f);
        float moved = new Vector2(unit.X, unit.Y).Distance(new Vector2(x0, y0));
        AssertEqual(0.01f, walker.UnitSpeed, moved, "it covers its speed in a second");
    }

    [TestMethod]
    public void ACombatBuildingLosesItsHPLessItsArmor()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Building template = ResourceManager.GetBuildingTemplate(b.BID);
        int armorBefore = template.GroundArmor;
        template.GroundArmor = 1;
        try
        {
            AddWeapon(Gun, damage: 6f, hit: 100f, delay: 0.016f);
            Troop attackers = Place("Space Marine", Enemy);
            Deploy(attackers);
            Arm(attackers, null);
            attackers.Units[0].Weapon = Gun;
            attackers.Units[0].Cooldown = 0f;
            foreach (TroopUnit unit in attackers.Units)
                unit.HP = 1000f;
            for (int slot = 0; slot < b.GroundSlots; ++slot)
                b.GroundSlotCooldowns[slot] = 1000f;

            float hp = b.GroundHP;
            Tick();
            Assert.AreSame(b, attackers.Units[0].TargetBuilding, "setup: the soldier fires at the building");
            AssertEqual(0.001f, hp - 5f, b.GroundHP, "6 less an armor of 1 is 5 HP off its GroundHP (3459)");
            Tick();
            AssertEqual(0.001f, hp - 10f, b.GroundHP, "and the next hit 5 more");
        }
        finally
        {
            template.GroundArmor = armorBefore;
        }
    }

    [TestMethod]
    public void ACombatBuildingFiresEverySlotAtUnitsInItsReach()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Rifle, damage: 1000f, hit: 100f, delay: 5f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Assert.IsTrue(b.GroundSlots >= 1 && b.GroundSlots <= Empire.BuildingSlotSettingCount(), $"setup: the building has {b.GroundSlots} slots");

        Troop attackers = Place("Space Marine", Enemy);
        Deploy(attackers);
        Arm(attackers, null);
        attackers.UnitSpeed = 0f;
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        Tick();
        AssertEqual(SquadUnits - b.GroundSlots, attackers.LivingUnits, "each slot kills a soldier");
    }

    [TestMethod]
    public void ACombatBuildingReachesAsFarAsItsWeaponsMaxRange()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Rifle, damage: 1000f, hit: 100f, delay: 0.1f, range: 30f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop attackers = Place("Space Marine", Enemy);
        Arm(attackers, null);
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterBuilding == b) ++shots; };

        Deploy(attackers, b.FieldX - GroundFight.BuildingRadius - 32f, b.FieldY);
        Tick(dt: 0.5f);
        AssertEqual(0, shots, "a unit 32 from its edge is out of its weapon's 30");
        Deploy(attackers, b.FieldX - GroundFight.BuildingRadius - 28f, b.FieldY);
        Tick(dt: 0.5f);
        Assert.IsTrue(shots > 0, "a unit 28 from its edge is in reach");
    }

    [TestMethod]
    public void TheCombatBuildingsStandInABlockAtTheRightEndWithTheUnarmedOnesAtTheBack()
    {
        AddUnarmedCombatBuildings(Homeworld, 6);
        GroundField.PlaceBuildings(Homeworld);
        Building[] standing = Homeworld.Buildings.ToArray().Where(GroundFight.StandsInFight).ToArray();
        Assert.IsTrue(standing.Length >= 7, $"setup: {standing.Length} combat buildings");
        Assert.IsTrue(standing.Any(b => b.GroundSlots == 0) && standing.Any(b => b.GroundSlots > 0), "setup: armed and unarmed ones");

        float[] columns = standing.Select(b => b.FieldX).Distinct().OrderByDescending(x => x).ToArray();
        AssertEqual(0.001f, GroundFight.FieldWidth - GroundFight.BuildingRadius, columns[0], "the back column touches the right end");
        for (int i = 1; i < columns.Length; ++i)
            AssertEqual(0.001f, columns[0] - GroundField.BuildingColumnGap * i, columns[i], "the columns are 20 apart");
        AssertEqual((standing.Length + GroundField.BuildingRows - 1) / GroundField.BuildingRows, columns.Length, "5 a column");
        foreach (float x in columns)
        {
            float[] ys = standing.Where(b => b.FieldX == x).Select(b => b.FieldY).OrderBy(y => y).ToArray();
            for (int i = 1; i < ys.Length; ++i)
                Assert.IsTrue(ys[i] - ys[i - 1] >= GroundField.BuildingRowGap - 2f * GroundField.BuildingScatter - 0.001f, "rows 24 apart");
        }
        Assert.IsTrue(standing.Any(b => (b.FieldY - 12f) % GroundField.BuildingRowGap is > 0.001f and < 23.999f), "scattered off the rows");
        float unarmedFront = standing.Where(b => b.GroundSlots == 0).Min(b => b.FieldX);
        Assert.IsTrue(standing.Where(b => b.GroundSlots > 0).All(b => b.FieldX <= unarmedFront), "the unarmed ones stand at the back");

        float[] before = standing.Select(b => b.FieldY).ToArray();
        GroundField.PlaceBuildings(Homeworld);
        CollectionAssert.AreEqual(before, standing.Select(b => b.FieldY).ToArray(), "a planet's buildings always stand at the same spots");
    }

    [TestMethod]
    public void ACombatBuildingFinishedDuringAFightTakesTheNextFreeSpotInTheBlock()
    {
        Building first = OnlyArmedBuilding(Homeworld);
        Place("Space Marine", Enemy);
        float x = first.FieldX, y = first.FieldY;
        AssertEqual(0.001f, GroundField.BuildingBackX, x, "setup: the building stands at the back");

        AddUnarmedCombatBuildings(Homeworld, 1);
        Building late = Homeworld.Buildings.ToArray().First(b => GroundFight.StandsInFight(b) && b != first);
        Assert.AreEqual(0f, late.FieldX, "setup: a combat building finished during the fight has no spot yet");
        Tick();
        AssertEqual(0.001f, GroundField.BuildingBackX, late.FieldX, "it takes the next free spot in the block");
        Assert.IsTrue(System.Math.Abs(late.FieldY - GroundField.RowY(1)) <= GroundField.BuildingScatter + 0.001f, "the next row");
        Assert.IsTrue(x == first.FieldX && y == first.FieldY, "and the buildings already fighting stay where they are");
    }

    [TestMethod]
    public void ABuildingRemovedFromThePlanetIsFoughtNoMore()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        PlanetGridSquare tile = TileOf(Homeworld, b);
        AddWeapon(Gun, damage: 0.001f, hit: 100f, delay: 0.1f);
        Troop defenders = Place("Space Marine", Player);
        Troop raiders = Place("Space Marine", Enemy);
        Arm(defenders, null);
        Arm(raiders, Gun);
        Deploy(raiders);
        Deploy(defenders, 200f);
        foreach (TroopUnit unit in raiders.Units)
            unit.TargetBuilding = b;
        Tick();
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == b), "setup: the raiders fire at the building");

        Homeworld.DestroyBuildingOn(tile);
        Assert.IsTrue(GroundFight.StandsInFight(b), "setup: the building is gone from the planet, though not destroyed");
        int atIt = 0;
        UState.EvtOnGroundShot += shot => { if (shot.TargetBuilding == b) ++atIt; };
        Tick(dt: 0.5f);
        AssertEqual(0, atIt, "no shot is fired at it");
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == null && defenders.Units.ContainsRef(u.Target)),
                      "the raiders turn to the defenders");
    }

    [TestMethod]
    public void ASquadThatCameWhileOnlyShotsFlewTakesItsSidesSpotWhenTheFightResumes()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 100f);
        Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Homeworld.Troops.Field.ShotsInFlight = new() { new GroundShotInFlight { Owner = Enemy, Weapon = Gun, TimeLeft = 100f, FlightTime = 100f } };
        SetWar(Player, Enemy, false);
        Assert.IsFalse(Tick(), "setup: at peace, only a shot flies");
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: so the fight has not ended");

        Troop late = Place("Space Marine", Player);
        Assert.IsTrue(late.Units.All(u => u.X == 0f && u.Y == 0f), "setup: it came onto a field with no fight");
        SetWar(Player, Enemy, true);
        Assert.IsTrue(Tick(), "setup: the war starts the fight again");
        Assert.IsTrue(late.Units.All(u => !GroundFight.InStaging(u) && u.X > GroundFight.MiddleX),
                      "it takes the garrison's side, not the staging area");
    }

    [TestMethod]
    public void ASquadWipedOutLeavesThePlanetAndTheSquadThatKilledItGainsALevel()
    {
        DisarmBuildings(Homeworld);
        Troop victims = Place("Space Marine", Enemy);
        Troop killers = Place("Space Marine", Player);
        Arm(victims, null);
        AddWeapon(Gun, damage: 100f, hit: 100f, delay: 0.5f);
        Arm(killers, Gun);
        AssertEqual(0, killers.Level, "setup");

        for (int i = 0; i < 60 && Homeworld.Troops.Contains(victims); ++i)
            Tick(dt: 1f);

        Assert.IsFalse(Homeworld.Troops.Contains(victims), "off the planet");
        AssertEqual(1, killers.Level, "a level 0 squad always levels up on a kill");
        Assert.IsFalse(Tick(), "no fight is left");
    }

    [TestMethod]
    public void ThePanelsShowTheSquadsAndBuildingsDamagePerSecondArmorWeaponsAndUnits()
    {
        AddWeapon(Gun, damage: 2f, hit: 50f);
        AddWeapon(Rifle, damage: 4f, hit: 50f);
        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        squad.Units[0].Weapon = Rifle;
        for (int i = 1; i < squad.Units.Count; ++i)
            squad.Units[i].Weapon = Gun;
        AssertEqual(0.001f, (0.2f + (SquadUnits - 1) * 0.1f), squad.GroundDamagePerSecond(Player, hard: false),
                    "each living soldier's damage after its hit chance, every soldier at his weapon's full rate (3471)");
        Assert.AreEqual($"{Rifle}, {Gun}", squad.WeaponNames(), "each weapon once");

        squad.Level = 2;
        squad.DamageUnit(squad.Units[1], 1000f);
        AssertEqual(0.001f, (0.2f + (SquadUnits - 2) * 0.1f) * 1.1f, squad.GroundDamagePerSecond(Player, hard: false), "dead soldiers do not count, the level does");
        AssertEqual(SquadUnits - 1, squad.LivingUnits, "living units");
        AssertEqual(SquadUnits, squad.TotalUnits, "the squad's size");

        Troop template = ResourceManager.GetTroopTemplate("Space Marine");
        Assert.IsNull(template.Units, "setup: a template has no units");
        Assert.AreEqual(WeaponTemplate.GroundDisplayName(ResourceManager.GetGroundWeaponOrNull(ResourceManager.PremadeTroopDesign("Space Marine").WeaponOf(0))),
                        template.WeaponNames(), "a template shows its premade design");

        Building b = ArmedBuilding(Homeworld);
        IWeaponTemplate slotWeapon = b.GroundWeapon(0, Player);
        float cycle = WeaponTemplate.GroundFiringCycle(slotWeapon);
        AssertEqual(0.001f, b.GroundSlots * WeaponTemplate.GroundDamagePerSecondWithTechs(slotWeapon, Player.data, hard: false)
                            * cycle / (cycle + slotWeapon.FireDelay * Building.GroundFireJitterShare / 2f),
                    b.GroundDamagePerSecond(Player, hard: false, planetLevel: 1), "every slot's weapon, with its random wait on average (3528, 3531)");
        Assert.AreEqual(WeaponTemplate.GroundDisplayName(slotWeapon), b.GroundWeaponNames(Player));
    }

    [TestMethod]
    public void TheTroopPanelShowsACombatBuildingWhenItsIconIsChosenAndASquadWhenTheSquadIs()
    {
        PlanetGridSquare buildingTile = TileOf(Homeworld, ArmedBuilding(Homeworld));
        Troop mine = Place("Space Marine", Player);
        Troop theirs = Place("Space Marine", Enemy);
        PlanetGridSquare emptyTile = EmptyTile(Homeworld);
        var panel = new TroopInfoUIElement(new Rectangle(10, 250, 225, 380), ScreenManager.Instance, Universe);

        panel.SetTile(buildingTile, theirs);
        Assert.AreSame(theirs, panel.DescribedTroop, "choosing the enemy squad describes it");
        Assert.AreSame(theirs, panel.RefreshShown(), "and draws its stats");
        panel.SetTile(buildingTile, mine);
        Assert.AreSame(mine, panel.DescribedTroop, "choosing another squad describes it");
        Assert.AreSame(mine, panel.RefreshShown(), "and draws its stats");

        panel.ShowBuilding(true);
        Assert.IsTrue(panel.ShowsBuilding, "choosing the building's icon shows the building");
        Assert.IsNull(panel.RefreshShown(), "and no squad's stats");
        panel.SetTile(buildingTile);
        Assert.IsTrue(panel.ShowsBuilding, "and it stays while the same tile stays chosen, frame after frame");

        panel.ShowBuilding(false);
        Assert.AreSame(mine, panel.RefreshShown(), "setup: the squad is shown again");
        Homeworld.Troops.TryRemoveTroop(theirs, quiet: true);
        Homeworld.Troops.TryRemoveTroop(mine, quiet: true);
        Assert.IsNull(panel.RefreshShown(), "a squad that left is no longer drawn");
        Assert.IsNull(panel.DescribedTroop, "nor described");
        Homeworld.AddTroop(mine);
        panel.SetTile(buildingTile, mine);
        panel.ShowBuilding(true);

        Homeworld.DestroyBuildingOn(buildingTile);
        Assert.AreSame(mine, panel.RefreshShown(), "a destroyed building gives way to the squad last chosen");
        Assert.IsFalse(panel.ShowsBuilding, "and is no longer shown or described");

        panel.SetTile(emptyTile);
        Assert.IsFalse(panel.ShowsBuilding, "another tile starts with no building shown");
        panel.ShowBuilding(true);
        Assert.IsFalse(panel.ShowsBuilding, "and a tile with no building never shows one");
    }

    [TestMethod]
    public void WeaponNamesAreBuiltAgainOnlyWhenTheWeaponsBehindThemChange()
    {
        AddWeapon(Gun, damage: 2f, hit: 50f);
        AddWeapon(Rifle, damage: 4f, hit: 50f);
        Troop squad = ResourceManager.CreateTroop("Space Marine", Player);
        for (int i = 0; i < squad.Units.Count; ++i)
            squad.Units[i].Weapon = Gun;
        string guns = squad.WeaponNames();
        Assert.AreEqual(Gun, guns, "setup: one weapon");
        Assert.AreSame(guns, squad.WeaponNames(), "unchanged weapons give the names already built");
        squad.Units[0].Weapon = Rifle;
        Assert.AreEqual($"{Rifle}, {Gun}", squad.WeaponNames(), "a unit's new weapon is named at once");

        Building b = ArmedBuilding(Homeworld);
        string before = b.GroundWeaponNames(Player);
        AddWeapon(Gun, damage: 100000f, hit: 100f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.AreEqual(Gun, b.GroundWeaponNames(Player), $"the owner's stronger weapon is named at once, not {before}");
        Assert.AreNotEqual(Gun, b.GroundWeaponNames(Enemy), "and another owner's weapons are named for that owner");
        Assert.AreEqual(Gun, b.GroundWeaponNames(Player), "and back again");
    }

    [TestMethod]
    public void UnlockedGroundWeaponsAreReadFromACopyThatFollowsEveryChange()
    {
        AddWeapon(Gun, damage: 1000f, hit: 100f);
        Player.UnlockEmpireGroundWeapon(Gun);
        Assert.IsTrue(Player.IsGroundWeaponUnlocked(Gun), "unlocked");
        Assert.AreEqual(Gun, Player.AutomaticBuildingWeapon(0).UID, "and picked");

        Enemy.AbsorbEmpire(Player);
        Assert.IsTrue(Enemy.IsGroundWeaponUnlocked(Gun), "a federation gets it");

        Player.ResetAllTechsAndBonuses();
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Gun), "a reset clears it");
    }

    [TestMethod]
    public void EachSoldierFiresAtHisWeaponsOwnRate()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f);
        Troop targets = Place("Space Marine", Player);
        Troop shooters = Place("Space Marine", Enemy);
        Deploy(shooters);
        Arm(targets, null);
        Arm(shooters, Gun);

        Tick(dt: 0.1f);
        Assert.IsTrue(shooters.Units.All(u => u.Cooldown.AlmostEqual(1f, 0.001f)),
                      "after his shot a soldier waits 1 s with a 1 s weapon: all twelve fire at their weapon's rate (3471)");
    }

    [TestMethod]
    public void AUnitKeepsItsTargetUntilItDies()
    {
        DisarmBuildings(Homeworld);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f);
        Troop defenders = Place("Space Marine", Player);
        Troop attackers = Place("Space Marine", Enemy);
        Deploy(attackers);
        Arm(defenders, Gun);
        Arm(attackers, Gun);

        Tick();
        TroopUnit[] targets = attackers.Units.Select(u => u.Target).ToArray();
        Assert.IsTrue(targets.All(t => t != null), "setup: every unit picked a target");
        for (int i = 0; i < 10; ++i)
            Tick(dt: 0.5f);
        CollectionAssert.AreEqual(targets, attackers.Units.Select(u => u.Target).ToArray(), "each keeps its target");

        TroopUnit victim = targets[0];
        defenders.DamageUnit(victim, 1000f);
        Tick();
        for (int i = 0; i < attackers.Units.Count; ++i)
        {
            TroopUnit target = attackers.Units[i].Target;
            if (targets[i] == victim)
                Assert.IsTrue(target != victim && target.Alive, "a unit whose target died picks a living one");
            else
                Assert.AreSame(targets[i], target, "the others keep theirs");
        }
    }

    [TestMethod]
    public void SquadsOfAlliesOnAPlanetDoNotFight()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        SetWar(Player, ThirdMajor, false);
        Place("Space Marine", Player);
        Place("Space Marine", ThirdMajor);

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Assert.IsFalse(Tick(), "no fight between allies");
        Assert.IsFalse(Homeworld.Troops.Field.Fighting);
        AssertEqual(0, shots.Count, "nobody fires");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerEntersFromTheOwnersSide()
    {
        DisarmBuildings(Homeworld);
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        Troop invaders = Place("Space Marine", Enemy);
        Troop allies = Place("Space Marine", ThirdMajor);
        Assert.IsTrue(allies.Units.All(u => u.X >= GroundFight.FieldWidth - GroundFight.EntrySpread), "the owner's ally enters from the right");
        Vector2 spot = GroundFight.InvaderSpot(0, 1);
        Assert.IsTrue(invaders.Units.All(u => From(u, spot) <= GroundFight.StartSpread + 0.001f), "the invaders already there start at their spot");
    }

    [TestMethod]
    public void ABuildingOnAPlanetWithNoOwnerDoesNotFight()
    {
        Planet wild = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        wild.SetOwner(null);
        Building bunker = ArmedBuilding(wild);
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Player);
        wild.AddTroop(raiders);
        Deploy(raiders);
        float hp = bunker.GroundHP;

        Assert.IsFalse(GroundFight.Update(wild, 1f), "no fight");
        AssertEqual(0.001f, hp, bunker.GroundHP, "the building is not attacked");
        AssertEqual(0.001f, raiders.MaxHP, raiders.HP, "and does not attack");
    }

    [TestMethod]
    public void ABuildingDestroyedMidVolleyTakesNoMoreShots()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        PlanetGridSquare tile = TileOf(Homeworld, b);
        b.GroundHP = 10f;
        AddWeapon(Gun, damage: 100f, hit: 100f);
        Troop raiders = Place("Space Marine", Enemy);
        Deploy(raiders);
        Arm(raiders, Gun);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 1000f;

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick();

        Assert.IsNull(tile.Building, "the building is destroyed");
        AssertEqual(1, shots.Count, "the rest of the volley has nothing left to fire at");
        Assert.AreSame(b, shots[0].TargetBuilding);
        Assert.IsTrue(shots[0].Killed, "the shot that destroyed it says so");
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "the fight is over");
    }

    [TestMethod]
    public void BuildingShotsAreReported()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Rifle, damage: 1000f, hit: 1f, delay: 0.5f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop raiders = Place("Space Marine", Enemy);
        Deploy(raiders);
        Arm(raiders, null);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick();

        AssertEqual(b.GroundSlots, shots.Count, "one shot per slot");
        Assert.IsTrue(shots.All(s => s.ShooterBuilding == b && s.ShooterTroop == null && s.TargetTroop == raiders && s.Weapon.UID == Rifle));
    }

    [TestMethod]
    public void AFightStartedByADeclarationOfWarPutsEachSideAtItsSpotWithStaggeredCooldowns()
    {
        DisarmBuildings(Homeworld);
        SetWar(Player, Enemy, false);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 8f);
        Troop ours = Place("Space Marine", Player);
        Troop theirs = Place("Space Marine", Enemy);
        Arm(ours, Gun);
        Arm(theirs, Gun);
        Assert.IsFalse(Tick(), "setup: at peace they do not fight");

        SetWar(Player, Enemy, true);
        Assert.IsTrue(Tick(dt: 0.001f), "war starts the fight");
        Assert.IsTrue(Homeworld.Troops.Field.Fighting);
        Vector2 garrison = GroundFight.GarrisonSpot(GroundFight.FieldWidth, 0, 1);
        Vector2 invaders = GroundFight.InvaderSpot(0, 1);
        Assert.IsTrue(ours.Units.All(u => From(u, garrison) <= GroundFight.StartSpread + 0.001f), "nobody entered: the owner's squad takes the garrison's spot");
        Assert.IsTrue(theirs.Units.All(u => From(u, invaders) <= GroundFight.StartSpread + 0.001f), "and the other the invaders' spot");
        foreach (TroopUnit unit in ours.Units.Concat(theirs.Units))
            Assert.IsTrue(unit.Cooldown >= 0f && unit.Cooldown <= 8.001f, "a random part of the fire delay");
        Assert.IsTrue(ours.Units.Concat(theirs.Units).Select(u => u.Cooldown).Distinct().ToArray().Length > 1, "the cooldowns are staggered");
    }

    [TestMethod]
    public void AFightEndsWhenItsLastEnemyLeavesThePlanet()
    {
        Building b = ArmedBuilding(Homeworld);
        Troop raiders = Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the raiders fight the buildings");

        Assert.IsTrue(Homeworld.Troops.TryRemoveTroop(raiders), "setup: the raiders leave");
        Homeworld.SetInGroundCombat(Player);
        Homeworld.Troops.Update(new FixedSimTime(0.1f));

        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "the planet is quiet again");
        Assert.IsNull(b.GroundSlotCooldowns, "and the buildings' fight state is cleared");
    }

    [TestMethod]
    public void ASquadJoiningAFightEntersFromItsSideAndTheFightersStayWhereTheyAre()
    {
        Troop raiders = Place("Space Marine", Enemy);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the raiders fight the buildings");
        Deploy(raiders, 121f);

        Troop defenders = Place("Space Marine", Player);
        Assert.IsTrue(defenders.Units.All(u => u.X >= GroundFight.FieldWidth - GroundFight.EntrySpread), "the owner's squad enters from the right");
        Assert.IsTrue(raiders.Units.All(u => u.X == 121f), "the raiders already fighting stay where they are");
    }

    [TestMethod]
    public void TheFightStateIsClearedWhenTheFightEnds()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        AddWeapon(Rifle, damage: 1000f, hit: 100f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Troop defenders = Place("Space Marine", Player);
        Troop raiders = Place("Space Marine", Enemy);
        Deploy(raiders);
        Arm(raiders, null);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting && b.GroundSlotCooldowns != null, "setup: the fight started");

        for (int i = 0; i < 100 && !raiders.IsDead; ++i)
            Tick(dt: 0.5f);
        for (int i = 0; i < 10 && Homeworld.Troops.Field.ShotsInFlight != null; ++i)
            Tick(dt: 0.5f);

        Assert.IsFalse(Homeworld.Troops.Contains(raiders), "setup: the raiders are gone");
        Assert.IsNull(Homeworld.Troops.Field.ShotsInFlight, "setup: the last shots in flight landed");
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "the planet is quiet");
        Assert.IsNull(b.GroundSlotCooldowns, "the building's slot cooldowns are cleared");
        Assert.IsNull(b.GroundSlotTargets, "and its slot targets");
        Assert.IsNull(b.GroundSlotSalvoLeft, "and its slot salvos");
        Assert.IsTrue(defenders.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && u.TargetBuilding == null),
                      "the survivors' fight state is cleared, so none of it is saved");
        defenders.Units[0].SalvoLeft = 2;
        GroundFight.ClearFightState(defenders);
        AssertEqual(0, defenders.Units[0].SalvoLeft, "nor a salvo a unit was in the middle of");
    }

    [TestMethod]
    public void ASquadInAFightCannotLaunchWhileOneTheFightLeavesAloneCan()
    {
        CreateThirdMajorEmpire();
        SetWar(Player, ThirdMajor, false);
        SetWar(Enemy, ThirdMajor, true);
        Troop fighter = Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Troop bystander = Place("Space Marine", ThirdMajor);

        Assert.IsTrue(fighter.InGroundFight, "setup: it is in a fight");
        Assert.IsFalse(fighter.CanLaunch || fighter.CanLaunchWounded, "a squad in a fight fights to the end");
        Assert.IsNull(Homeworld.LaunchIfStillHere(fighter), "nor a queued launch");
        Assert.IsNull(fighter.Launch(forceLaunch: true), "nor a forced one");
        foreach (Troop launchable in Homeworld.Troops.GetLaunchableTroops(Player))
            Assert.AreNotSame(fighter, launchable, "the AI does not count it as launchable");
        Assert.IsTrue(Homeworld.Troops.Contains(fighter), "it is still on the planet");

        Assert.IsTrue(bystander.InGroundFight, "setup: the enemy fights the third empire's squad too");
        SetWar(Enemy, ThirdMajor, false);
        Assert.IsFalse(bystander.InGroundFight, "at peace with everyone on the planet a squad is in no fight");
        Assert.IsTrue(bystander.CanLaunch, "so it can launch");
        Assert.IsNotNull(Homeworld.LaunchIfStillHere(bystander), "and leaves in a troop ship");
        Assert.IsFalse(Homeworld.Troops.Contains(bystander), "off the planet");
    }

    [TestMethod]
    public void AQueuedLaunchOnlyLaunchesFromThePlanetItWasQueuedOn()
    {
        Planet other = AddHomeWorldToEmpire(new Vector2(800_000), Player);
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        other.AddTroop(troop);
        Assert.IsTrue(troop.CanLaunch, "setup: it could launch from its own planet");

        Assert.IsNull(Homeworld.LaunchIfStillHere(troop), "a launch queued on another planet does nothing");
        Assert.IsTrue(other.Troops.Contains(troop), "the troop stays where it is");
    }

    [TestMethod]
    public void RecallTroopsIsQueuedAndLaunchesOnlyWhenTheSimRunsIt()
    {
        Troop troop = Place("Space Marine", Player);
        Assert.IsTrue(Homeworld.QueueRecallTroops(Player), "setup: a troop to recall");
        Assert.IsTrue(Homeworld.Troops.Contains(troop), "nothing launches from the UI thread");

        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(troop), "the sim launches it");
    }

    [TestMethod]
    public void SendTroopsIsQueuedAndPicksItsShipOnlyWhenTheSimRunsIt()
    {
        Planet target = AddDummyPlanet(new Vector2(900_000));
        Troop troop = Place("Space Marine", Player);
        Ship sent = null;
        bool noShip = false;
        Player.QueueTroopShipTo(target, ship => sent = ship, () => noShip = true);
        Assert.IsNull(sent, "no troop ship is picked on the UI thread");
        Assert.IsTrue(Homeworld.Troops.Contains(troop), "and nothing launches");

        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(noShip, "a troop could be sent");
        Assert.IsNotNull(sent, "the sim launches the nearest troop for it");
        Assert.IsFalse(Homeworld.Troops.Contains(troop), "off the planet");
    }

    [TestMethod]
    public void AFightBetweenTwoForeignEmpiresOnAnOwnedPlanetStillCounts()
    {
        CreateThirdMajorEmpire();
        SetWar(Player, Enemy, false);
        SetWar(Player, ThirdMajor, false);
        SetWar(Enemy, ThirdMajor, true);
        Place("Space Marine", Player);
        Assert.IsFalse(Homeworld.HasGroundFight, "the owner's squads alone are no fight");

        Troop enemy = Place("Space Marine", Enemy);
        Place("Space Marine", ThirdMajor);
        Assert.IsTrue(enemy.InGroundFight, "two foreign empires fight on the owner's planet");
        Assert.IsTrue(Homeworld.HasGroundFight, "and the planet has a fight");
    }

    [TestMethod]
    public void APlanetWithAGroundFightCannotBeOfferedUntilTheFightEnds()
    {
        Assert.IsTrue(Player.CanOfferColonyTo(Homeworld, Enemy), "setup: a quiet colony can be offered");
        Place("Space Marine", Player);
        Troop raiders = Place("Space Marine", Enemy);
        Assert.IsFalse(Player.CanOfferColonyTo(Homeworld, Enemy), "the player cannot offer it");
        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy), "it is not in the player's list");

        Planet theirs = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        Assert.IsTrue(Enemy.CanOfferColonyInTrade(theirs, Player), "setup: the AI's quiet colony is listed");
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.IsFalse(Enemy.CanOfferColonyInTrade(theirs, Player), "the AI's fighting colony is not listed either");

        raiders.KillTroop(Homeworld);
        Assert.IsTrue(Player.CanOfferColonyTo(Homeworld, Enemy), "offerable again once the fight ends");
    }

    [TestMethod]
    public void ADealCarriedOutWithAFightingPlanetSkipsIt()
    {
        Planet fighting = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        fighting.Name = "TEST_Fighting";
        Planet quiet = AddHomeWorldToEmpire(new Vector2(900_000), Enemy);
        quiet.Name = "TEST_Quiet";
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        fighting.AddTroop(defenders);
        fighting.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.IsTrue(fighting.HasGroundFight, "setup: a fight on it");

        var gift = new Offer();
        gift.ColoniesOffered.Add(fighting.Name);
        gift.ColoniesOffered.Add(quiet.Name);
        Enemy.AI.AcceptOffer(gift, new Offer(), Enemy, Player, Offer.Attitude.Respectful, 1f);

        Assert.AreSame(Enemy, fighting.Owner, "the planet with a fight is not given away");
        Assert.IsTrue(fighting.Troops.Contains(defenders), "and its defenders stay to fight");
        Assert.AreSame(Player, quiet.Owner, "the quiet planet in the same deal changes hands");
    }

    [TestMethod]
    public void APlanetFightingOnlyThePartnerIsListedOnceTheDealMakesPeace()
    {
        Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy), "not listed without peace");
        Assert.IsTrue(Player.CanOfferColonyInTrade(Homeworld, Enemy, dealMakesPeace: true),
                      "listed when the deal makes peace with the empire it fights");

        Planet theirs = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.IsFalse(Enemy.CanOfferColonyInTrade(theirs, Player), "the AI's list leaves it out without peace");
        Assert.IsTrue(Enemy.CanOfferColonyInTrade(theirs, Player, dealMakesPeace: true), "and lists it with peace");
    }

    [TestMethod]
    public void APlanetAlsoFightingAThirdEmpireIsNotListedEvenWithPeace()
    {
        CreateThirdMajorEmpire();
        SetWar(Player, ThirdMajor, true);
        Place("Space Marine", Player);
        Place("Space Marine", Enemy);
        Place("Space Marine", ThirdMajor);

        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy, dealMakesPeace: true),
                       "peace with one empire does not end the fight with the other");
    }

    [TestMethod]
    public void ADealThatMakesPeaceHandsOverThePlanetItWasFightingFor()
    {
        Planet ceded = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        ceded.Name = "TEST_Ceded";
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        ceded.AddTroop(defenders);
        ceded.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.IsTrue(ceded.HasGroundFight, "setup: a fight on it");

        var theirOffer = new Offer { PeaceTreaty = true };
        theirOffer.ColoniesOffered.Add(ceded.Name);
        Enemy.AI.AcceptOffer(theirOffer, new Offer { PeaceTreaty = true }, Enemy, Player, Offer.Attitude.Respectful, 1f);

        Assert.IsFalse(Player.IsAtWarWith(Enemy), "setup: the deal made peace");
        Assert.AreSame(Player, ceded.Owner, "the peace ended the fight, so the planet changes hands");
        Assert.IsFalse(ceded.Troops.Contains(defenders), "and the giver's squads launch");
    }

    [TestMethod]
    public void AfterAPeaceDealTheInvadersLaunch()
    {
        Place("Space Marine", Player);
        Troop invaders = Place("Space Marine", Enemy);
        Assert.IsTrue(invaders.InGroundFight, "setup: they fight");

        Enemy.AI.AcceptOffer(new Offer { PeaceTreaty = true }, new Offer { PeaceTreaty = true }, Enemy, Player, Offer.Attitude.Respectful, 1f);

        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "peace ends the fight first, so the invaders leave");
    }

    [TestMethod]
    public void FreedOwlwoksOnAPlanetWithACombatBuildingAreSeenFighting()
    {
        Empire cordrazine = UState.Cordrazine
            ?? UState.CreateEmpire(ResourceManager.MajorRaces.First(e => e.ArchetypeName.Contains("Cordrazine")), isPlayer: false);
        Planet colony = AddHomeWorldToEmpire(new Vector2(700_000), cordrazine);
        ArmedBuilding(colony);
        Troop owlwoks = ResourceManager.CreateTroop("Owlwok Infantry", cordrazine);
        colony.AddTroop(owlwoks);
        Empire bomber = cordrazine == Enemy ? Player : Enemy;
        SetWar(bomber, cordrazine, true);
        Assert.IsFalse(colony.HasGroundFight, "setup: the Owlwoks stand with their own buildings");

        var antidote = new Bomb(new SDGraphics.Vector3(0f, 0f, 0f), bomber, "Owlwok Antidote", 1, 1f);
        antidote.ResolveSpecialBombActions(colony);

        Assert.AreSame(bomber, owlwoks.Loyalty, "setup: the Owlwoks are freed to the bomber");
        Assert.IsTrue(owlwoks.InGroundFight, "they now fight their old masters' buildings");
        Assert.IsTrue(colony.HasGroundFight, "and the planet has a fight");
    }

    [TestMethod]
    public void ASquadLeavingThePlanetCarriesNoFightState()
    {
        Troop leaving = Place("Space Marine", Player);
        foreach (TroopUnit unit in leaving.Units)
        {
            unit.X = 40f;
            unit.Y = 20f;
            unit.Cooldown = 3f;
            unit.Target = leaving.Units[0];
            unit.TargetBuilding = Homeworld.Buildings[0];
        }

        Assert.IsNotNull(Homeworld.LaunchIfStillHere(leaving), "setup: it launches");
        Assert.IsTrue(leaving.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && u.TargetBuilding == null),
                      "its ship carries none of the fight's state into a save");
    }

    [TestMethod]
    public void PositionsCooldownsSalvosTargetsAndTheBuildingsSpotsAreSaved()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 50f);
        Building b = ArmedBuilding(Homeworld);
        PlanetGridSquare buildingTile = TileOf(Homeworld, b);
        Troop defenders = Place("Space Marine", Player);
        Troop attackers = Place("Space Marine", Enemy);
        Troop raiders = Place("Space Marine", Enemy);
        Deploy(attackers);
        Deploy(raiders);
        Arm(defenders, Gun, cooldown: 7f);
        Arm(attackers, Gun, cooldown: 9f);
        Arm(raiders, Gun, cooldown: 3f);
        defenders.Units[1].X = 61f;
        defenders.Units[1].Y = 12f;
        defenders.Units[1].Target = attackers.Units[3];
        defenders.Units[1].SalvoLeft = 2;
        raiders.Units[0].TargetBuilding = b;
        b.EnsureGroundSlotState(b.GroundSlots);
        b.GroundSlotCooldowns[0] = 4.5f;
        b.GroundSlotSalvoLeft[0] = 1;
        b.GroundSlotTargets[0] = raiders.Units[2];
        b.GroundHP = 123.5f;
        float fieldX = b.FieldX, fieldY = b.FieldY;
        Assert.IsTrue(fieldX > 0f && fieldY > 0f, "setup: the building has its spot on the field");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.GroundFight", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        Troop loadedDefenders = planet.Troops.FieldTroops.First(t => t.Loyalty == loaded.UState.Player);
        Troop[] foreign = planet.Troops.FieldTroops.Where(t => t.Loyalty != loaded.UState.Player).ToArray();
        Troop loadedAttackers = foreign[0];
        Troop loadedRaiders = foreign[1];
        AssertEqual(0.001f, 61f, loadedDefenders.Units[1].X, "a unit's position");
        AssertEqual(0.001f, 12f, loadedDefenders.Units[1].Y, "a unit's position");
        AssertEqual(0.001f, 7f, loadedDefenders.Units[1].Cooldown, "a unit's cooldown");
        AssertEqual(2, loadedDefenders.Units[1].SalvoLeft, "the shots left of its salvo");
        Assert.AreSame(loadedAttackers.Units[3], loadedDefenders.Units[1].Target, "a unit's target");
        AssertEqual(2, loadedDefenders.Units[11].Figure, "the team a soldier belongs to, for its color");

        Building loadedBuilding = planet.TilesList.First(t => t.X == buildingTile.X && t.Y == buildingTile.Y).Building;
        Assert.AreSame(loadedBuilding, loadedRaiders.Units[0].TargetBuilding, "a unit that targets the building");
        AssertEqual(0.001f, fieldX, loadedBuilding.FieldX, "the building's spot on the field");
        AssertEqual(0.001f, fieldY, loadedBuilding.FieldY, "the building's spot on the field");
        AssertEqual(0.001f, 4.5f, loadedBuilding.GroundSlotCooldowns[0], "a slot's cooldown");
        AssertEqual(1, loadedBuilding.GroundSlotSalvoLeft[0], "the shots left of its salvo");
        Assert.AreSame(loadedRaiders.Units[2], loadedBuilding.GroundSlotTargets[0], "a slot's target");
        AssertEqual(0.001f, 123.5f, loadedBuilding.GroundHP, "the building's HP");
        Assert.IsTrue(loadedBuilding.IsAttackable, "and it still stands in the fight: Attackable comes from its template");

        Assert.IsTrue(planet.Troops.Field.Fighting, "the field's fight flag is saved");
        float attackerX = loadedAttackers.Units[0].X;
        GroundFight.Update(planet, 0.001f);
        AssertEqual(0.01f, 61f, loadedDefenders.Units[1].X, "a tick after loading keeps the positions, a unit backing away from a near target moving a step");
        AssertEqual(0.01f, attackerX, loadedAttackers.Units[0].X, "and does not start the fight over");
        AssertEqual(0.0001f, 6.999f, loadedDefenders.Units[1].Cooldown, "the cooldown runs on");
    }
}
