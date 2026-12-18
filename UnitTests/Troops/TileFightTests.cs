using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Each tile with enemies on it runs its own fight. A squad's 20 soldiers (4 vehicles, 8 creatures) stand on a 200 x 120
/// field: soldiers of empires that do not hold the planet enter from the left, the owner's side from the right, and
/// squads already there start at random spots close to the middle, or the owner's in front of a combat building, which
/// stands 20 units in from the owner's edge. A soldier picks a random enemy soldier or building and keeps it until it
/// dies, walks into his weapon's max range, closes in to its effective range unless his team keeps its range, and fires
/// when his cooldown is ready, at his weapon's rate times the units his squad weighs over its soldiers, so a squad keeps
/// the totals it had. A shot hits on its weapon's hit chance, less with distance past its effective range, and is
/// critical on its critical chance
/// plus one point per level; damage has the empire's weapon techs and 5% per level, armor comes off unless the hit is
/// critical, and a hit no stronger than the armor does nothing. A combat building fights the units on its tile with
/// armor 0.75; its ground HP is 10 for each point of its Strength, and it carries fractional damage. Squads meet by
/// stepping into a next tile with an enemy; a squad in a fight stays. A tile takes a second squad only to fight the
/// first, never an ally's or one at peace with it. A combat building's tile takes two squads, but landing never picks
/// it. A bomb rolls for each unit.
/// </summary>
[TestClass]
public class TileFightTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_FightGun";
    const string Rifle = "TEST_FightRifle";
    const int SquadUnits = 20;
    readonly Planet Homeworld;

    public TileFightTests()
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
            UID = uid, Name = uid, DamageAmount = damage, HitChance = hit, CritChance = crit, FireDelay = delay, GroundEffectiveRange = range / 2f, GroundMaxRange = range,
            GroundMount = GroundMount.Vehicle,
        });
    }

    static void Arm(Troop troop, string weapon, float cooldown = 0f)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = cooldown;
        }
    }

    PlanetGridSquare EmptyTile(int skip = 0)
    {
        return Homeworld.TilesList.Where(t => t.NothingOnTile).Skip(skip).First();
    }

    PlanetGridSquare CombatBuildingTile()
    {
        return Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
    }

    (PlanetGridSquare, PlanetGridSquare) NextEmptyTiles()
    {
        foreach (PlanetGridSquare a in Homeworld.TilesList)
            foreach (PlanetGridSquare b in Homeworld.TilesList)
                if (a != b && a.NothingOnTile && b.NothingOnTile && a.InRangeOf(b, 1))
                    return (a, b);
        throw new AssertFailedException("setup: no two empty tiles next to each other");
    }

    Troop Place(string troopType, Empire owner, PlanetGridSquare tile)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        foreach (TroopUnit unit in troop.Units)
            unit.Armor = null;
        Homeworld.AddTroop(troop, tile);
        Assert.IsTrue(tile.TroopsHere.ContainsRef(troop), $"setup: {troopType} of {owner.Name} is on the tile");
        return troop;
    }

    bool Tick(PlanetGridSquare tile, float dt = 0.02f) => TileFight.Update(tile, Homeworld, dt);

    [TestMethod]
    public void ArmorComesOffEachHitAndAHitNoStrongerThanTheArmorDoesNothingUnlessItIsCritical()
    {
        PlanetGridSquare tile = EmptyTile();
        Troop tank = Place("Spider Tank", Player, tile);
        Troop marines = Place("Space Marine", Enemy, tile);
        AssertEqual(0.001f, 0.75f, tank.ArmorOf(tank.Units[0]), "setup: the Spider Tank's armor");
        Arm(tank, null);
        foreach (TroopUnit unit in tank.Units)
            unit.HP = 100f;

        AddWeapon(Gun, damage: 2f, hit: 100f);
        Arm(marines, Gun);
        float before = tank.Units.Sum(u => u.HP);
        Assert.IsTrue(Tick(tile), "a fight runs on the tile");
        AssertEqual(0.001f, before - SquadUnits * 1.25f, tank.Units.Sum(u => u.HP), "twenty hits of 2 less 0.75 armor");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 0.5f, hit: 100f);
        Arm(marines, Gun);
        before = tank.Units.Sum(u => u.HP);
        Tick(tile);
        AssertEqual(0.001f, before, tank.Units.Sum(u => u.HP), "a hit no stronger than the armor does nothing");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 0.5f, hit: 100f, crit: 100f);
        Arm(marines, Gun);
        Tick(tile);
        AssertEqual(0.001f, before - SquadUnits * 0.5f, tank.Units.Sum(u => u.HP), "a critical hit ignores the armor");
    }

    [TestMethod]
    public void AMissDoesNoDamageAndEveryShotIsReported()
    {
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = Place("Space Marine", Player, tile);
        Troop attackers = Place("Space Marine", Enemy, tile);
        Arm(defenders, null);
        AddWeapon(Gun, damage: 2f, hit: 0f);
        Arm(attackers, Gun);

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick(tile);

        AssertEqual(0.001f, defenders.MaxHP, defenders.HP, "no shot hits at 0%");
        AssertEqual(SquadUnits, shots.Count, "each unit's shot is reported");
        GroundShot first = shots[0];
        Assert.AreSame(tile, first.Tile);
        Assert.AreSame(attackers, first.ShooterTroop);
        Assert.AreSame(defenders, first.TargetTroop);
        Assert.AreEqual(Gun, first.Weapon.UID);
        Assert.IsFalse(first.Hit || first.Critical || first.Killed, "a miss");
    }

    [TestMethod]
    public void EachLevelAddsFivePercentDamageAndAPointOfCriticalChance()
    {
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = Place("Space Marine", Player, tile);
        Troop veterans = Place("Space Marine", Enemy, tile);
        Arm(defenders, null);
        foreach (TroopUnit unit in defenders.Units)
            unit.HP = 1000f;

        AddWeapon(Gun, damage: 1f, hit: 100f);
        veterans.Level = 2;
        Arm(veterans, Gun);
        float before = defenders.Units.Sum(u => u.HP);
        Tick(tile);
        AssertEqual(0.01f, before - SquadUnits * 1.1f, defenders.Units.Sum(u => u.HP), "level 2 adds 10% damage");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, damage: 1f, hit: 100f, crit: 90f, delay: 0.016f);
        veterans.Level = 10;
        Arm(veterans, Gun);
        int hits = 0, criticals = 0;
        UState.EvtOnGroundShot += shot => { if (shot.Hit) ++hits; if (shot.Critical) ++criticals; };
        for (int i = 0; i < 30; ++i)
            Tick(tile);
        Assert.IsTrue(hits >= 100, $"setup: enough shots, {hits}");
        AssertEqual(hits, criticals, "90% critical chance and 10 levels make every hit critical");
    }

    [TestMethod]
    public void InvadersEnterFromTheLeftTheOwnersSideFromTheRightAndThoseAlreadyThereStartNearTheMiddle()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 8f);
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Player);
        foreach (TroopUnit unit in defenders.Units)
        {
            unit.X = 33f;
            unit.Y = 11f;
            unit.Cooldown = 4f;
            unit.TargetsBuilding = true;
        }
        Homeworld.AddTroop(defenders, tile);
        Assert.IsFalse(tile.Fighting, "setup: no fight yet");
        Assert.IsTrue(defenders.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && !u.TargetsBuilding),
                      "a squad entering a quiet tile has no fight state");
        foreach (TroopUnit unit in defenders.Units)
            unit.X = 80f;

        Troop invaders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Arm(invaders, Gun);
        Homeworld.AddTroop(invaders, tile);

        AssertEqual(SquadUnits, invaders.Units.Count, "setup: a Space Marines squad has twenty soldiers");
        for (int i = 0; i < SquadUnits; ++i)
        {
            AssertEqual(0.001f, 0f, invaders.Units[i].X, "an invader enters at the left");
            AssertEqual(0.001f, 3f + 6f * i, invaders.Units[i].Y, "spread evenly across the field's depth of 120");
            Assert.IsTrue(FromMiddle(defenders.Units[i]) <= TileFight.StartSpread + 0.001f, "the squad already there moves near the middle");
            Assert.IsTrue(invaders.Units[i].Cooldown >= 0f && invaders.Units[i].Cooldown <= 16f, "a random part of the fire delay, twice as long at half rate");
        }

        PlanetGridSquare other = EmptyTile();
        Troop raiders = Place("Space Marine", Enemy, other);
        Troop guards = Place("Space Marine", Player, other);
        Assert.IsTrue(guards.Units.All(u => u.X == 200f), "the owner's side enters at the right, 200 across");
        Assert.IsTrue(raiders.Units.All(u => FromMiddle(u) <= TileFight.StartSpread + 0.001f), "the invaders already there start near the middle");
        AssertEqual(SquadUnits, raiders.Units.Select(u => (u.X, u.Y)).Distinct().ToArray().Length, "each at its own random spot");
    }

    static float FromMiddle(TroopUnit unit)
        => new Vector2(unit.X, unit.Y).Distance(new Vector2(TileFight.MiddleX, TileFight.MiddleY));

    [TestMethod]
    public void TheOwnersSquadAlreadyOnABuildingsTileStartsInFrontOfIt()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Troop guards = Place("Space Marine", Player, tile);
        Place("Space Marine", Enemy, tile);
        Assert.IsTrue(tile.Fighting, "setup: the fight started");
        AssertEqual(0.001f, TileFight.FieldWidth - 20f, TileFight.BuildingX, "the building stands 20 units in from the owner's edge");
        Vector2 spot = TileFight.StartSpot(guards, tile, Homeworld);
        AssertEqual(0.001f, TileFight.BuildingX - TileFight.BuildingRadius - TileFight.BuildingClearance - TileFight.StartSpread, spot.X,
                    "the owner's spot is a start spread short of the building's clearance, on the owner's side");
        Troop invaders = tile.TroopsHere.First(t => t.Loyalty == Enemy);
        AssertEqual(0.001f, TileFight.MiddleX, TileFight.StartSpot(invaders, tile, Homeworld).X, "any other squad's spot is the middle");
        foreach (TroopUnit unit in guards.Units)
        {
            var at = new Vector2(unit.X, unit.Y);
            Assert.IsTrue(at.Distance(spot) <= TileFight.StartSpread + 0.001f, $"close to the spot in front of it: {at}");
            Assert.IsTrue(unit.X < TileFight.BuildingX - TileFight.BuildingRadius - TileFight.BuildingClearance + 0.001f,
                          $"between it and the invaders, clear of its edge: {at}");
        }
    }

    [TestMethod]
    public void AUnitWalksIntoItsWeaponsRangeThenClosesToHalfOfIt()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 10f);
        PlanetGridSquare tile = EmptyTile();
        Troop targets = Place("Space Marine", Enemy, tile);
        Troop walkers = Place("Space Marine", Player, tile);
        Arm(targets, null);
        Arm(walkers, Gun);

        Tick(tile, dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
        {
            Assert.IsNotNull(unit.Target, "it picked a target");
            float distance = new Vector2(unit.X, unit.Y).Distance(new Vector2(unit.Target.X, unit.Target.Y));
            Assert.IsTrue(distance > 10f, "still out of range after one second");
        }

        for (int i = 0; i < 40; ++i)
            Tick(tile, dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
        {
            float distance = new Vector2(unit.X, unit.Y).Distance(new Vector2(unit.Target.X, unit.Target.Y));
            AssertEqual(0.05f, 5f, distance, "it closes in to its weapon's effective range, where it hits at its full chance, and stops");
        }
    }

    [TestMethod]
    public void AUnitThatKeepsItsRangeStopsAsSoonAsItsTargetIsInRangeAndFiresFromThere()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f, range: 10f);
        PlanetGridSquare tile = EmptyTile();
        Troop targets = Place("Space Marine", Enemy, tile);
        Troop walkers = Place("Space Marine", Player, tile);
        Arm(targets, null);
        Arm(walkers, Gun);
        foreach (TroopUnit unit in walkers.Units)
            unit.KeepsRange = true;
        int shots = 0;
        UState.EvtOnGroundShot += shot => { if (walkers.Units.ContainsRef(shot.ShooterUnit)) ++shots; };

        for (int i = 0; i < 40; ++i)
            Tick(tile, dt: 1f);
        foreach (TroopUnit unit in walkers.Units)
        {
            float distance = new Vector2(unit.X, unit.Y).Distance(new Vector2(unit.Target.X, unit.Target.Y));
            AssertEqual(0.05f, 10f, distance, "it stops at its weapon's max range");
        }
        Assert.IsTrue(shots > 0, "and fires from there");
    }

    [TestMethod]
    public void AUnitMovesAtItsSpeed()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, range: 1f);
        PlanetGridSquare tile = EmptyTile();
        Troop target = Place("Space Marine", Enemy, tile);
        Troop walker = Place("Space Marine", Player, tile);
        Arm(target, null);
        Arm(walker, Gun);
        TroopUnit unit = walker.Units[2];
        Tick(tile, dt: 0.5f);
        float x0 = unit.X, y0 = unit.Y;
        Tick(tile, dt: 1f);
        float moved = new Vector2(unit.X, unit.Y).Distance(new Vector2(x0, y0));
        AssertEqual(0.01f, walker.UnitSpeed, moved, "it covers its speed in a second");
    }

    [TestMethod]
    public void ACombatBuildingFightsTheUnitsOnItsTileWithArmorAndAddsUpFractionalDamage()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        AssertEqual(0.001f, 0.75f, b.ActualGroundArmor, "setup: a combat building's armor");

        AddWeapon(Gun, damage: 5.75f, hit: 100f, delay: 0.016f);
        Troop attackers = Place("Space Marine", Enemy, tile);
        Arm(attackers, null);
        attackers.Units[0].Weapon = Gun;
        attackers.Units[0].Cooldown = 0f;
        attackers.UnitCount = attackers.Units.Count;
        foreach (TroopUnit unit in attackers.Units)
            unit.HP = 1000f;
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 1000f;

        int strength = b.Strength;
        Tick(tile);
        AssertEqual(strength, b.Strength, "5.75 less 0.75 armor is 5 HP, half a point of Strength, carried");
        Tick(tile);
        AssertEqual(strength - 1, b.Strength, "two half points make one");
    }

    [TestMethod]
    public void ACombatBuildingFiresEverySlotAtUnitsOnItsTile()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        AddWeapon(Rifle, damage: 1000f, hit: 100f, delay: 5f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Assert.IsTrue(b.GroundSlots >= 1 && b.GroundSlots < 5, $"setup: the building has {b.GroundSlots} slots");

        Troop attackers = Place("Space Marine", Enemy, tile);
        Arm(attackers, null);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        Tick(tile);
        AssertEqual(SquadUnits - b.GroundSlots, attackers.LivingUnits, "each slot kills a soldier");
    }

    [TestMethod]
    public void ASquadWipedOutLeavesThePlanetAndTheSquadThatKilledItGainsALevel()
    {
        PlanetGridSquare tile = EmptyTile();
        Troop victims = Place("Space Marine", Enemy, tile);
        Troop killers = Place("Space Marine", Player, tile);
        Arm(victims, null);
        AddWeapon(Gun, damage: 100f, hit: 100f);
        Arm(killers, Gun);
        AssertEqual(0, killers.Level, "setup");

        Tick(tile);

        Assert.IsFalse(tile.TroopsHere.ContainsRef(victims), "off the tile");
        Assert.IsFalse(Homeworld.Troops.Contains(victims), "off the planet");
        AssertEqual(1, killers.Level, "a level 0 squad always levels up on a kill");
        Assert.IsFalse(Tick(tile), "no fight is left");
    }

    [TestMethod]
    public void ATroopStepsIntoANextTileWithAnEnemyAndATroopInAFightStays()
    {
        (PlanetGridSquare a, PlanetGridSquare b) = NextEmptyTiles();
        Troop ours = Place("Space Marine", Player, a);
        Troop theirs = Place("Space Marine", Enemy, b);
        Homeworld.SetInGroundCombat(Enemy);
        Homeworld.Troops.Update(new FixedSimTime(0.1f));

        PlanetGridSquare fightTile = a.TroopsHere.Count == 2 ? a : b;
        AssertEqual(2, fightTile.TroopsHere.Count, "one stepped into the other's tile");
        Assert.IsTrue(TileFight.HasFight(fightTile, Homeworld), "and they fight there");

        PlanetGridSquare third = Homeworld.TilesList.First(t => t.NothingOnTile && t.InRangeOf(fightTile, 1));
        Troop reserve = Place("Space Marine", Enemy, third);
        Homeworld.SetInGroundCombat(Enemy);
        Homeworld.Troops.Update(new FixedSimTime(Homeworld.Troops.SecondsToNextTurn + 0.01f));
        Assert.IsTrue(fightTile.TroopsHere.ContainsRef(ours) && fightTile.TroopsHere.ContainsRef(theirs),
                      "neither squad leaves a tile with a fight");
        AssertEqual(2, fightTile.TroopsHere.Count, "a full tile takes no third squad");
        Assert.IsFalse(fightTile.TroopsHere.ContainsRef(reserve), "the reserve stays out of the full tile");
    }

    [TestMethod]
    public void ACombatBuildingsTileTakesTwoSquadsButLandingNeverPicksIt()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Assert.IsTrue(tile.CanEnter(Enemy), "an attacker may enter");
        Assert.IsFalse(tile.CanLandOn(Enemy), "but not land there");
        Place("Space Marine", Player, tile);
        Place("Space Marine", Enemy, tile);
        Assert.IsFalse(tile.CanEnter(UState.Remnants), "two squads fill it");

        for (int i = 0; i < 40; ++i)
        {
            Troop lander = ResourceManager.CreateTroop("Space Marine", Enemy);
            if (!lander.TryLandTroop(Homeworld))
                break;
            Assert.IsFalse(Homeworld.TilesList.Any(t => t.CombatBuildingOnTile && t.TroopsHere.ContainsRef(lander)),
                           "a landing troop never lands on a combat building's tile");
        }
    }

    [TestMethod]
    public void ABombRollsForEachSoldierAndArmorCountsAgainstIt()
    {
        PlanetGridSquare marineTile = EmptyTile();
        Troop marines = Place("Space Marine", Enemy, marineTile);
        var drop = new OrbitalDrop { TargetTile = marineTile, Surface = Homeworld };
        for (int i = 0; i < 40 && !marines.Units.Any(u => u.Alive && u.HP < marines.UnitMaxHP); ++i)
            drop.DamageTroops(5, Player);
        Assert.IsTrue(marines.Units.Any(u => u.Alive && (marines.UnitMaxHP - u.HP).AlmostEqual(2.5f, 0.001f)),
                      "a bomb of 5 over 20 soldiers is a quarter of a strength point: a hit soldier loses 2.5 of his 5 HP");
        Assert.IsTrue(marines.Units.All(u => !u.Alive || (marines.UnitMaxHP - u.HP).AlmostEqual(0f, 0.001f)
                                          || (marines.UnitMaxHP - u.HP).AlmostEqual(2.5f, 0.001f)),
                      "and every soldier hit loses the same, a second hit killing him");

        PlanetGridSquare tankTile = EmptyTile(skip: 1);
        Troop tanks = Place("Spider Tank", Enemy, tankTile);
        float armor = tanks.UnitArmor;
        AssertEqual(0.001f, 0.75f, armor, "setup: the Spider Tank's armor");
        AssertEqual(4, tanks.TotalUnits, "setup: a squad of 4 tanks");
        drop = new OrbitalDrop { TargetTile = tankTile, Surface = Homeworld };
        tanks.UnitArmor = 10f;
        for (int i = 0; i < 20; ++i)
            drop.DamageTroops(3, Player);
        AssertEqual(0.001f, tanks.MaxHP, tanks.HP, "3 over 4 tanks is 7.5 HP each, no more than an armor of 10 at the tanks' 3/4 share");

        tanks.UnitArmor = armor;
        for (int i = 0; i < 40 && tanks.Units.All(u => u.HP >= tanks.UnitMaxHP); ++i)
            drop.DamageTroops(3, Player);
        Assert.IsTrue(tanks.Units.Any(u => u.HP < tanks.UnitMaxHP), "setup: a bomb hit some tanks");
        Assert.IsTrue(tanks.Units.All(u => (tanks.UnitMaxHP - u.HP).AlmostEqual(0f, 0.001f)
                                        || (tanks.UnitMaxHP - u.HP).AlmostEqual(6.9375f, 0.001f)),
                      "a hit tank loses 7.5 HP less its 0.75 armor at its 3/4 share, as the squad's totals were");

        for (int i = 0; i < 60 && tankTile.TroopsHere.ContainsRef(tanks); ++i)
            drop.DamageTroops(1000, Player);
        Assert.IsFalse(Homeworld.Troops.Contains(tanks), "a squad bombed to its last tank leaves the planet");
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
        AssertEqual(0.001f, (0.2f + (SquadUnits - 1) * 0.1f) * 0.5f, squad.GroundDamagePerSecond(Player),
                    "each living soldier's damage after its hit chance, at half rate: 20 soldiers fire for the 10 units the squad weighs");
        Assert.AreEqual($"{Rifle}, {Gun}", squad.WeaponNames(), "each weapon once");

        squad.Level = 2;
        squad.DamageUnit(squad.Units[1], 1000f);
        AssertEqual(0.001f, (0.2f + (SquadUnits - 2) * 0.1f) * 0.5f * 1.1f, squad.GroundDamagePerSecond(Player), "dead soldiers do not count, the level does");
        AssertEqual(SquadUnits - 1, squad.LivingUnits, "living units");
        AssertEqual(SquadUnits, squad.TotalUnits, "the squad's size");

        Troop template = ResourceManager.GetTroopTemplate("Space Marine");
        Assert.IsNull(template.Units, "setup: a template has no units");
        Assert.AreEqual(WeaponTemplate.GroundDisplayName(ResourceManager.GetGroundWeaponOrNull(ResourceManager.PremadeTroopDesign("Space Marine").WeaponOf(0))),
                        template.WeaponNames(), "a template shows its premade design");

        Building b = CombatBuildingTile().Building;
        IWeaponTemplate slotWeapon = b.GroundWeapon(0, Player);
        AssertEqual(0.001f, b.GroundSlots * WeaponTemplate.GroundDamagePerSecondWithTechs(slotWeapon, Player.data),
                    b.GroundDamagePerSecond(Player), "every slot's weapon");
        Assert.AreEqual(WeaponTemplate.GroundDisplayName(slotWeapon), b.GroundWeaponNames(Player));
    }

    [TestMethod]
    public void TheTroopPanelShowsACombatBuildingWhenItsIconIsChosenAndATroopWhenTheTroopIs()
    {
        PlanetGridSquare buildingTile = CombatBuildingTile();
        Troop mine = Place("Space Marine", Player, buildingTile);
        Troop theirs = Place("Space Marine", Enemy, buildingTile);
        PlanetGridSquare troopTile = EmptyTile();
        Place("Space Marine", Player, troopTile);
        var panel = new TroopInfoUIElement(new Rectangle(10, 250, 225, 380), ScreenManager.Instance, Universe);

        panel.SetTile(buildingTile, theirs);
        Assert.AreSame(theirs, panel.DescribedTroop, "choosing the enemy squad describes it");
        Assert.AreSame(theirs, panel.RefreshShown(), "and draws its stats, though the player's squad shares the tile");
        panel.SetTile(buildingTile, mine);
        Assert.AreSame(mine, panel.DescribedTroop, "choosing the other squad on the same tile describes it");
        Assert.AreSame(mine, panel.RefreshShown(), "and draws its stats");

        panel.ShowBuilding(true);
        Assert.IsTrue(panel.ShowsBuilding, "choosing the building's icon shows the building");
        Assert.IsNull(panel.RefreshShown(), "and no squad's stats");
        panel.SetTile(buildingTile);
        Assert.IsTrue(panel.ShowsBuilding, "and it stays while the same tile stays chosen, frame after frame");

        panel.ShowBuilding(false);
        Assert.AreSame(mine, panel.RefreshShown(), "setup: the squad is shown again");
        Homeworld.Troops.TryRemoveTroop(buildingTile, theirs, quiet: true);
        Homeworld.Troops.TryRemoveTroop(buildingTile, mine, quiet: true);
        Assert.IsNull(panel.RefreshShown(), "a building tile whose squads are gone draws the building");
        Assert.IsNull(panel.DescribedTroop, "and no longer describes the squad that left");
        Homeworld.AddTroop(mine, buildingTile);
        panel.SetTile(buildingTile, mine);
        panel.ShowBuilding(true);

        Homeworld.DestroyBuildingOn(buildingTile);
        Assert.AreSame(mine, panel.RefreshShown(), "a destroyed building gives way to the squad last chosen");
        Assert.IsFalse(panel.ShowsBuilding, "and is no longer shown or described");

        panel.SetTile(troopTile);
        Assert.IsFalse(panel.ShowsBuilding, "another tile starts with its squad");
        panel.ShowBuilding(true);
        Assert.IsFalse(panel.ShowsBuilding, "and a tile with no building never shows one");
    }

    [TestMethod]
    public void HoveringATileShowsItsBuildingUnlessTheCursorIsOnASquad()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Troop squad = Place("Space Marine", Player, tile);
        tile.ClickRect = new Rectangle(100, 100, 64, 64);
        squad.SetCombatScreenRect(tile, 64);
        Assert.AreSame(squad, CombatScreen.TroopUnderCursor(tile, squad.ClickRect.CenterF), "the cursor on the squad shows the squad");
        Assert.IsNull(CombatScreen.TroopUnderCursor(tile, new Vector2(101, 101)), "elsewhere on the tile it shows the building");
    }

    [TestMethod]
    public void TheHoverPanelShowsTheSquadUnderTheCursorThoughThePlayersSquadSharesTheTile()
    {
        PlanetGridSquare tile = EmptyTile();
        Troop theirs = Place("Space Marine", Enemy, tile);
        Troop mine = Place("Space Marine", Player, tile);
        Assert.AreSame(theirs, tile.TroopsHere[0], "setup: the enemy squad comes first on the tile");
        var panel = new TroopInfoUIElement(new Rectangle(10, 250, 225, 380), ScreenManager.Instance, Universe);

        panel.SetTile(tile);
        Assert.AreSame(mine, panel.RefreshShown(), "with no squad under the cursor the player's squad is shown");
        theirs.Hovered = true;
        Assert.AreSame(theirs, panel.RefreshShown(), "the enemy squad under the cursor is shown, not the player's after it");
        Assert.AreSame(theirs, panel.DescribedTroop, "and described");
        theirs.Hovered = false;

        panel.SetTileUnderCursor(tile, theirs);
        Assert.AreSame(theirs, panel.RefreshShown(), "the squad the screen finds under the cursor is shown");
        panel.SetTileUnderCursor(tile, null);
        Assert.AreSame(mine, panel.RefreshShown(), "off the squad, the panel goes back to the player's squad");
        panel.SetTileUnderCursor(tile, theirs);
        panel.SetTileUnderCursor(tile, mine);
        Assert.AreSame(mine, panel.RefreshShown(), "and it follows the cursor from one squad to the other");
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

        Building b = CombatBuildingTile().Building;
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
        Assert.AreEqual(Gun, Player.StrongestGroundWeapon().UID, "and picked");

        Enemy.AbsorbEmpire(Player);
        Assert.IsTrue(Enemy.IsGroundWeaponUnlocked(Gun), "a federation gets it");

        Player.ResetAllTechsAndBonuses();
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Gun), "a reset clears it");
    }

    void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    void Ally(Empire a, Empire b)
    {
        a.GetRelations(b).Treaty_Alliance = true;
        b.GetRelations(a).Treaty_Alliance = true;
    }

    [TestMethod]
    public void EachSoldierFiresAtHisWeaponsRateTimesTheUnitsHisSquadWeighsOverItsSoldiers()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f);
        PlanetGridSquare tile = EmptyTile();
        Troop targets = Place("Space Marine", Player, tile);
        Troop shooters = Place("Space Marine", Enemy, tile);
        Arm(targets, null);
        Arm(shooters, Gun);
        AssertEqual(0.001f, 0.5f, shooters.SoldierShare, "setup: twenty soldiers for the ten units a squad of marines weighs");

        Tick(tile, dt: 0.1f);
        Assert.IsTrue(shooters.Units.All(u => u.Cooldown.AlmostEqual(2f, 0.001f)),
                      "after his shot a soldier waits 2 s with a 1 s weapon, so twenty fire as ten units did");

        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        AssertEqual(0.001f, 0.75f, tanks.SoldierShare, "4 tanks for the 3 units their squad weighs");
    }

    [TestMethod]
    public void AUnitKeepsItsTargetUntilItDies()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 1f);
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = Place("Space Marine", Player, tile);
        Troop attackers = Place("Space Marine", Enemy, tile);
        Arm(defenders, Gun);
        Arm(attackers, Gun);

        Tick(tile);
        TroopUnit[] targets = attackers.Units.Select(u => u.Target).ToArray();
        Assert.IsTrue(targets.All(t => t != null), "setup: every unit picked a target");
        for (int i = 0; i < 10; ++i)
            Tick(tile, dt: 0.5f);
        CollectionAssert.AreEqual(targets, attackers.Units.Select(u => u.Target).ToArray(), "each keeps its target");

        TroopUnit victim = targets[0];
        defenders.DamageUnit(victim, 1000f);
        Tick(tile);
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
    public void SquadsOfAlliesOnOneTileDoNotFight()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        SetWar(Player, ThirdMajor, false);
        PlanetGridSquare tile = EmptyTile();
        Place("Space Marine", Player, tile);
        Place("Space Marine", ThirdMajor, tile);

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Assert.IsFalse(Tick(tile), "no fight between allies");
        Assert.IsFalse(tile.Fighting);
        AssertEqual(0, shots.Count, "nobody fires");
    }

    [TestMethod]
    public void ASecondSquadComesOntoATileOnlyToFightTheFirst()
    {
        CreateThirdMajorEmpire();
        PlanetGridSquare tile = EmptyTile();
        Place("Space Marine", Player, tile);
        Assert.IsFalse(tile.CanEnter(Player), "not a second squad of the same empire");

        Ally(Player, ThirdMajor);
        SetWar(Player, ThirdMajor, false);
        Assert.IsFalse(tile.CanEnter(ThirdMajor), "nor an ally's");
        Assert.IsFalse(tile.CanLandOn(ThirdMajor), "so an ally's squad does not land there either");

        Player.GetRelations(ThirdMajor).Treaty_Alliance = false;
        ThirdMajor.GetRelations(Player).Treaty_Alliance = false;
        Assert.IsFalse(tile.CanEnter(ThirdMajor), "nor one at peace with it");

        Assert.IsTrue(TileFight.AtWar(Player, Enemy), "setup: the player and the enemy are at war");
        Assert.IsTrue(tile.CanEnter(Enemy), "a squad at war with it comes in to fight");
        Place("Space Marine", Enemy, tile);
        SetWar(Player, ThirdMajor, true);
        SetWar(Enemy, ThirdMajor, true);
        Assert.IsFalse(tile.CanEnter(ThirdMajor), "and two squads fill the tile");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerEntersFromTheOwnersSide()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, true);
        PlanetGridSquare tile = EmptyTile();
        Troop invaders = Place("Space Marine", Enemy, tile);
        Troop allies = Place("Space Marine", ThirdMajor, tile);
        Assert.IsTrue(allies.Units.All(u => u.X == TileFight.FieldWidth), "the owner's ally enters from the right");
        Assert.IsTrue(invaders.Units.All(u => FromMiddle(u) <= TileFight.StartSpread + 0.001f), "the invaders already there start near the middle");
    }

    [TestMethod]
    public void ABuildingOnAPlanetWithNoOwnerDoesNotFight()
    {
        Planet wild = AddHomeWorldToEmpire(new Vector2(600_000), Enemy);
        wild.SetOwner(null);
        PlanetGridSquare tile = wild.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building bunker = tile.Building;
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Player);
        wild.AddTroop(raiders, tile);
        int strength = bunker.Strength;

        Assert.IsFalse(TileFight.Update(tile, wild, 1f), "no fight");
        AssertEqual(strength, bunker.Strength, "the building is not attacked");
        AssertEqual(0.001f, raiders.MaxHP, raiders.HP, "and does not attack");
    }

    [TestMethod]
    public void ABuildingDestroyedMidVolleyTakesNoMoreShots()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        b.Strength = 1;
        b.CombatStrength = 1;
        AddWeapon(Gun, damage: 100f, hit: 100f);
        Troop raiders = Place("Space Marine", Enemy, tile);
        Arm(raiders, Gun);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 1000f;

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick(tile);

        Assert.IsNull(tile.Building, "the building is destroyed");
        AssertEqual(1, shots.Count, "the rest of the volley has nothing left to fire at");
        Assert.AreSame(b, shots[0].TargetBuilding);
        Assert.IsTrue(shots[0].Killed, "the shot that destroyed it says so");
        Assert.IsFalse(tile.Fighting, "the fight is over");
    }

    [TestMethod]
    public void BuildingShotsAreReported()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        AddWeapon(Rifle, damage: 1000f, hit: 1f, delay: 0.5f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, b.GroundWeapon(0, Player).UID, "setup: the building fires the test weapon");
        Troop raiders = Place("Space Marine", Enemy, tile);
        Arm(raiders, null);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 0f;

        var shots = new Array<GroundShot>();
        UState.EvtOnGroundShot += shot => shots.Add(shot);
        Tick(tile);

        AssertEqual(b.GroundSlots, shots.Count, "one shot per slot");
        Assert.IsTrue(shots.All(s => s.ShooterBuilding == b && s.ShooterTroop == null && s.TargetTroop == raiders && s.Weapon.UID == Rifle));
    }

    [TestMethod]
    public void AFightStartedByADeclarationOfWarStartsEveryoneInTheMiddleWithStaggeredCooldowns()
    {
        SetWar(Player, Enemy, false);
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 8f);
        PlanetGridSquare tile = EmptyTile();
        Troop ours = Place("Space Marine", Player, tile);
        Troop theirs = Place("Space Marine", Enemy, tile);
        Arm(ours, Gun);
        Arm(theirs, Gun);
        Assert.IsFalse(Tick(tile), "setup: at peace they do not fight");
        foreach (TroopUnit unit in ours.Units.Concat(theirs.Units))
            unit.X = 77f;

        SetWar(Player, Enemy, true);
        Assert.IsTrue(Tick(tile, dt: 0.001f), "war starts the fight");
        Assert.IsTrue(tile.Fighting);
        foreach (TroopUnit unit in ours.Units.Concat(theirs.Units))
        {
            Assert.IsTrue(FromMiddle(unit) <= TileFight.StartSpread + 0.001f, "nobody entered, so everyone starts near the middle");
            Assert.IsTrue(unit.Cooldown >= 0f && unit.Cooldown <= 16f, "a random part of the fire delay, twice as long at half rate");
        }
        Assert.IsTrue(ours.Units.Concat(theirs.Units).Select(u => u.Cooldown).Distinct().ToArray().Length > 1, "the cooldowns are staggered");
        Assert.IsTrue(ours.Units.Concat(theirs.Units).Max(u => u.Cooldown) > 8f,
                      "over the longer cycle of a soldier firing at half rate, so some wait longer than the weapon's fire delay of 8");
    }

    [TestMethod]
    public void AFightEndsWhenItsLastEnemyLeavesTheTile()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        Troop raiders = Place("Space Marine", Enemy, tile);
        Assert.IsTrue(tile.Fighting, "setup: the raiders fight the building");

        Assert.IsTrue(Homeworld.Troops.TryRemoveTroop(tile, raiders), "setup: the raiders leave");
        Homeworld.SetInGroundCombat(Player);
        Homeworld.Troops.Update(new FixedSimTime(0.1f));

        Assert.IsFalse(tile.Fighting, "the tile is quiet again");
        Assert.IsNull(b.GroundSlotCooldowns, "and the building's fight state is cleared");
    }

    [TestMethod]
    public void ASquadJoiningAFightEntersFromItsSideAndTheFightersStayWhereTheyAre()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Troop raiders = Place("Space Marine", Enemy, tile);
        foreach (TroopUnit unit in raiders.Units)
            unit.X = 21f;

        Troop defenders = Place("Space Marine", Player, tile);
        Assert.IsTrue(defenders.Units.All(u => u.X == TileFight.FieldWidth), "the owner's squad enters from the right");
        Assert.IsTrue(raiders.Units.All(u => u.X == 21f), "the raiders already fighting stay where they are");
    }

    [TestMethod]
    public void TheFightStateIsClearedWhenTheFightEnds()
    {
        PlanetGridSquare tile = CombatBuildingTile();
        Building b = tile.Building;
        AddWeapon(Rifle, damage: 1000f, hit: 100f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Troop defenders = Place("Space Marine", Player, tile);
        Troop raiders = Place("Space Marine", Enemy, tile);
        Arm(raiders, null);
        Assert.IsTrue(tile.Fighting && b.GroundSlotCooldowns != null, "setup: the fight started");

        for (int i = 0; i < 100 && !raiders.IsDead; ++i)
            Tick(tile, dt: 0.5f);
        for (int i = 0; i < 10 && tile.ShotsInFlight != null; ++i)
            Tick(tile, dt: 0.5f);

        Assert.IsFalse(Homeworld.Troops.Contains(raiders), "setup: the raiders are gone");
        Assert.IsNull(tile.ShotsInFlight, "setup: the last shots in flight landed");
        Assert.IsFalse(tile.Fighting, "the tile is quiet");
        Assert.IsNull(b.GroundSlotCooldowns, "the building's slot cooldowns are cleared");
        Assert.IsNull(b.GroundSlotTargets, "and its slot targets");
        Assert.IsNull(b.GroundSlotSalvoLeft, "and its slot salvos");
        Assert.IsTrue(defenders.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && !u.TargetsBuilding),
                      "the survivors' fight state is cleared, so none of it is saved");
        defenders.Units[0].SalvoLeft = 2;
        TileFight.ClearFightState(defenders);
        AssertEqual(0, defenders.Units[0].SalvoLeft, "nor a salvo a unit was in the middle of");
    }

    [TestMethod]
    public void ThePanelLaunchesThePlayersTroopNotTheOneFirstOnTheTile()
    {
        SetWar(Player, Enemy, false);
        PlanetGridSquare tile = EmptyTile();
        Troop theirs = Place("Space Marine", Enemy, tile);
        Troop ours = Place("Space Marine", Player, tile);
        Assert.AreSame(theirs, tile.TroopsHere[0], "setup: their troop is first on the tile");
        Assert.AreSame(ours, CombatScreen.PlayerTroopToLaunch(tile, Player));
    }

    [TestMethod]
    public void ATroopInAFightCannotLaunchWhileOneOnAQuietTileCan()
    {
        PlanetGridSquare fightTile = EmptyTile();
        Troop fighter = Place("Space Marine", Player, fightTile);
        Place("Space Marine", Enemy, fightTile);
        Troop idle = Place("Space Marine", Player, EmptyTile());

        Assert.IsTrue(fighter.InGroundFight, "setup: it is in a fight");
        Assert.IsFalse(fighter.CanLaunch || fighter.CanLaunchWounded, "a squad in a fight fights to the end");
        Assert.IsNull(CombatScreen.PlayerTroopToLaunch(fightTile, Player), "the panel cannot launch it");
        Assert.IsNull(Homeworld.LaunchIfStillHere(fighter), "nor a queued launch");
        Assert.IsNull(fighter.Launch(forceLaunch: true), "nor a forced one");
        foreach (Troop launchable in Homeworld.Troops.GetLaunchableTroops(Player))
            Assert.AreNotSame(fighter, launchable, "the AI does not count it as launchable");
        Assert.IsTrue(fightTile.TroopsHere.ContainsRef(fighter), "it is still on its tile");

        Assert.IsTrue(idle.CanLaunch, "a squad on a quiet tile can launch");
        Assert.IsNotNull(Homeworld.LaunchIfStillHere(idle), "and leaves in a troop ship");
        Assert.IsFalse(Homeworld.Troops.Contains(idle), "off the planet");
    }

    [TestMethod]
    public void AQueuedLaunchOnlyLaunchesFromThePlanetItWasQueuedOn()
    {
        Planet other = AddHomeWorldToEmpire(new Vector2(800_000), Player);
        PlanetGridSquare tile = other.TilesList.First(t => t.NothingOnTile);
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        other.AddTroop(troop, tile);
        Assert.IsTrue(troop.CanLaunch, "setup: it could launch from its own planet");

        Assert.IsNull(Homeworld.LaunchIfStillHere(troop), "a launch queued on another planet does nothing");
        Assert.IsTrue(other.Troops.Contains(troop), "the troop stays where it is");
    }

    [TestMethod]
    public void RecallTroopsIsQueuedAndLaunchesOnlyWhenTheSimRunsIt()
    {
        Troop troop = Place("Space Marine", Player, EmptyTile());
        Assert.IsTrue(Homeworld.QueueRecallTroops(Player), "setup: a troop to recall");
        Assert.IsTrue(Homeworld.Troops.Contains(troop), "nothing launches from the UI thread");

        Universe.InvokePendingSimThreadActions();
        Assert.IsFalse(Homeworld.Troops.Contains(troop), "the sim launches it");
    }

    [TestMethod]
    public void SendTroopsIsQueuedAndPicksItsShipOnlyWhenTheSimRunsIt()
    {
        Planet target = AddDummyPlanet(new Vector2(900_000));
        Troop troop = Place("Space Marine", Player, EmptyTile());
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
        Place("Space Marine", Player, EmptyTile());
        Assert.IsFalse(Homeworld.HasGroundFight, "the owner's squads alone are no fight");

        PlanetGridSquare tile = EmptyTile();
        Troop enemy = Place("Space Marine", Enemy, tile);
        Place("Space Marine", ThirdMajor, tile);
        Assert.IsTrue(enemy.InGroundFight, "two foreign empires fight on the owner's planet");
        Assert.IsTrue(Homeworld.HasGroundFight, "and the planet has a fight");
    }

    [TestMethod]
    public void APlanetWithAGroundFightCannotBeOfferedUntilTheFightEnds()
    {
        Assert.IsTrue(Player.CanOfferColonyTo(Homeworld, Enemy), "setup: a quiet colony can be offered");
        PlanetGridSquare tile = EmptyTile();
        Place("Space Marine", Player, tile);
        Troop raiders = Place("Space Marine", Enemy, tile);
        Assert.IsFalse(Player.CanOfferColonyTo(Homeworld, Enemy), "the player cannot offer it");
        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy), "it is not in the player's list");

        Planet theirs = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        Assert.IsTrue(Enemy.CanOfferColonyInTrade(theirs, Player), "setup: the AI's quiet colony is listed");
        PlanetGridSquare theirTile = theirs.TilesList.First(t => t.NothingOnTile);
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), theirTile);
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Player), theirTile);
        Assert.IsFalse(Enemy.CanOfferColonyInTrade(theirs, Player), "the AI's fighting colony is not listed either");

        raiders.KillTroop(Homeworld, tile);
        Assert.IsTrue(Player.CanOfferColonyTo(Homeworld, Enemy), "offerable again once the fight ends");
    }

    [TestMethod]
    public void ADealCarriedOutWithAFightingPlanetSkipsIt()
    {
        Planet fighting = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        fighting.Name = "TEST_Fighting";
        Planet quiet = AddHomeWorldToEmpire(new Vector2(900_000), Enemy);
        quiet.Name = "TEST_Quiet";
        PlanetGridSquare tile = fighting.TilesList.First(t => t.NothingOnTile);
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        fighting.AddTroop(defenders, tile);
        fighting.AddTroop(ResourceManager.CreateTroop("Space Marine", Player), tile);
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
        PlanetGridSquare tile = EmptyTile();
        Place("Space Marine", Player, tile);
        Place("Space Marine", Enemy, tile);
        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy), "not listed without peace");
        Assert.IsTrue(Player.CanOfferColonyInTrade(Homeworld, Enemy, dealMakesPeace: true),
                      "listed when the deal makes peace with the empire it fights");

        Planet theirs = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        PlanetGridSquare theirTile = theirs.TilesList.First(t => t.NothingOnTile);
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), theirTile);
        theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Player), theirTile);
        Assert.IsFalse(Enemy.CanOfferColonyInTrade(theirs, Player), "the AI's list leaves it out without peace");
        Assert.IsTrue(Enemy.CanOfferColonyInTrade(theirs, Player, dealMakesPeace: true), "and lists it with peace");
    }

    [TestMethod]
    public void APlanetAlsoFightingAThirdEmpireIsNotListedEvenWithPeace()
    {
        CreateThirdMajorEmpire();
        SetWar(Player, ThirdMajor, true);
        PlanetGridSquare first = EmptyTile();
        Place("Space Marine", Player, first);
        Place("Space Marine", Enemy, first);
        PlanetGridSquare second = EmptyTile();
        Place("Space Marine", Player, second);
        Place("Space Marine", ThirdMajor, second);

        Assert.IsFalse(Player.CanOfferColonyInTrade(Homeworld, Enemy, dealMakesPeace: true),
                       "peace with one empire does not end the fight with the other");
    }

    [TestMethod]
    public void ADealThatMakesPeaceHandsOverThePlanetItWasFightingFor()
    {
        Planet ceded = AddHomeWorldToEmpire(new Vector2(700_000), Enemy);
        ceded.Name = "TEST_Ceded";
        PlanetGridSquare tile = ceded.TilesList.First(t => t.NothingOnTile);
        Troop defenders = ResourceManager.CreateTroop("Space Marine", Enemy);
        ceded.AddTroop(defenders, tile);
        ceded.AddTroop(ResourceManager.CreateTroop("Space Marine", Player), tile);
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
        PlanetGridSquare tile = EmptyTile();
        Place("Space Marine", Player, tile);
        Troop invaders = Place("Space Marine", Enemy, tile);
        Assert.IsTrue(invaders.InGroundFight, "setup: they fight");

        Enemy.AI.AcceptOffer(new Offer { PeaceTreaty = true }, new Offer { PeaceTreaty = true }, Enemy, Player, Offer.Attitude.Respectful, 1f);

        Assert.IsFalse(Homeworld.Troops.Contains(invaders), "peace ends the fight first, so the invaders leave");
    }

    [TestMethod]
    public void FreedOwlwoksOnATileWithAFightAreSeenFighting()
    {
        Empire cordrazine = UState.Cordrazine
            ?? UState.CreateEmpire(ResourceManager.MajorRaces.First(e => e.ArchetypeName.Contains("Cordrazine")), isPlayer: false);
        Planet colony = AddHomeWorldToEmpire(new Vector2(700_000), cordrazine);
        PlanetGridSquare tile = colony.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Troop owlwoks = ResourceManager.CreateTroop("Owlwok Infantry", cordrazine);
        colony.AddTroop(owlwoks, tile);
        Empire bomber = cordrazine == Enemy ? Player : Enemy;
        SetWar(bomber, cordrazine, true);
        Assert.IsFalse(colony.HasGroundFight, "setup: the Owlwoks stand with their own building");

        var antidote = new Bomb(new SDGraphics.Vector3(0f, 0f, 0f), bomber, "Owlwok Antidote", 1, 1f);
        antidote.ResolveSpecialBombActions(colony);

        Assert.AreSame(bomber, owlwoks.Loyalty, "setup: the Owlwoks are freed to the bomber");
        Assert.IsTrue(owlwoks.InGroundFight, "they now fight their old masters' building");
        Assert.IsTrue(colony.HasGroundFight, "and the planet has a fight");
    }

    [TestMethod]
    public void ASquadLeavingThePlanetCarriesNoFightState()
    {
        Troop leaving = Place("Space Marine", Player, EmptyTile());
        foreach (TroopUnit unit in leaving.Units)
        {
            unit.X = 40f;
            unit.Y = 20f;
            unit.Cooldown = 3f;
            unit.Target = leaving.Units[0];
            unit.TargetsBuilding = true;
        }

        Assert.IsNotNull(Homeworld.LaunchIfStillHere(leaving), "setup: it launches");
        Assert.IsTrue(leaving.Units.All(u => u.X == 0f && u.Y == 0f && u.Cooldown == 0f && u.Target == null && !u.TargetsBuilding),
                      "its ship carries none of the fight's state into a save");
    }

    [TestMethod]
    public void PositionsCooldownsSalvosAndTargetsAreSaved()
    {
        AddWeapon(Gun, damage: 1f, hit: 0f, delay: 50f);
        PlanetGridSquare tile = EmptyTile();
        Troop defenders = Place("Space Marine", Player, tile);
        Troop attackers = Place("Space Marine", Enemy, tile);
        Arm(defenders, Gun, cooldown: 7f);
        Arm(attackers, Gun, cooldown: 9f);
        defenders.Units[1].X = 61f;
        defenders.Units[1].Y = 12f;
        defenders.Units[1].Target = attackers.Units[3];
        defenders.Units[1].SalvoLeft = 2;

        PlanetGridSquare buildingTile = CombatBuildingTile();
        Troop raiders = Place("Space Marine", Enemy, buildingTile);
        Arm(raiders, Gun, cooldown: 3f);
        raiders.Units[0].TargetsBuilding = true;
        Building b = buildingTile.Building;
        b.EnsureGroundSlotState(b.GroundSlots);
        b.GroundSlotCooldowns[0] = 4.5f;
        b.GroundSlotSalvoLeft[0] = 1;
        b.GroundSlotTargets[0] = raiders.Units[2];
        b.GroundDamageCarry = 0.5f;
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.TileFight", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        PlanetGridSquare loadedTile = planet.TilesList.First(t => t.X == tile.X && t.Y == tile.Y);
        Troop loadedDefenders = loadedTile.TroopsHere.First(t => t.Loyalty == loaded.UState.Player);
        Troop loadedAttackers = loadedTile.TroopsHere.First(t => t.Loyalty != loaded.UState.Player);
        AssertEqual(0.001f, 61f, loadedDefenders.Units[1].X, "a unit's position");
        AssertEqual(0.001f, 12f, loadedDefenders.Units[1].Y, "a unit's position");
        AssertEqual(0.001f, 7f, loadedDefenders.Units[1].Cooldown, "a unit's cooldown");
        AssertEqual(2, loadedDefenders.Units[1].SalvoLeft, "the shots left of its salvo");
        Assert.AreSame(loadedAttackers.Units[3], loadedDefenders.Units[1].Target, "a unit's target");
        AssertEqual(4, loadedDefenders.Units[19].Figure, "the team a soldier belongs to, for its color");

        PlanetGridSquare loadedBuildingTile = planet.TilesList.First(t => t.X == buildingTile.X && t.Y == buildingTile.Y);
        Troop loadedRaiders = loadedBuildingTile.TroopsHere.First();
        Assert.IsTrue(loadedRaiders.Units[0].TargetsBuilding, "a unit that targets the building");
        Building loadedBuilding = loadedBuildingTile.Building;
        AssertEqual(0.001f, 4.5f, loadedBuilding.GroundSlotCooldowns[0], "a slot's cooldown");
        AssertEqual(1, loadedBuilding.GroundSlotSalvoLeft[0], "the shots left of its salvo");
        Assert.AreSame(loadedRaiders.Units[2], loadedBuilding.GroundSlotTargets[0], "a slot's target");
        AssertEqual(0.001f, 0.5f, loadedBuilding.GroundDamageCarry, "the damage carried");

        Assert.IsTrue(loadedTile.Fighting && loadedBuildingTile.Fighting, "the tiles' fight flags are saved");
        float attackerX = loadedAttackers.Units[0].X;
        TileFight.Update(loadedTile, planet, 0.001f);
        AssertEqual(0.001f, 61f, loadedDefenders.Units[1].X, "a tick after loading keeps the positions");
        AssertEqual(0.001f, attackerX, loadedAttackers.Units[0].X, "and does not start the fight over");
        AssertEqual(0.0001f, 6.999f, loadedDefenders.Units[1].Cooldown, "the cooldown runs on");
    }
}
