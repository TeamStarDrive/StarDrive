using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using UnitTests.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A squad falls back once its living units' HP is below its share of the squad's full HP (3589). The player's Troop
/// Doctrine sets the shares for attacking and defending infantry, vehicle and airborne squads, 0% (never) to 50%, 25% by
/// default (3602); the AI's come from its personality's AttackResolve and DefendResolve (3617). Attackers, the squads that
/// came in through the staging area, turn their backs and walk straight to it at their full speed, firing at what is in
/// reach on the move; a unit inside is safe, and the squad launches when its last living unit is in (3588, 3591). Its
/// troop ship flies to the nearest ship of its empire within its sensor range with a sickbay and room, a vehicle squad's
/// to the nearest with room and a working troop bay free for it, sickbay or not (3632, 3636); with none, the AI's
/// rebases to its nearest safe planet and the player's waits for orders (3592). Defenders, the owner's side with its
/// allies, back away facing the enemy at three quarters of their speed, firing, to the rightmost spot of the combat
/// buildings' block, and stand there; one already behind it stands where it is (3601, 3605-3607, 3616). A squad with a
/// unit that cannot move holds (3588, 3612); factions never fall back, nor does an attacker whose empire has no troop
/// ship design (3598, 3611). A squad that landing injuries push below its share falls back like any other (3599), and
/// when the fight ends a squad falling back stops and stays (3597). Squads in the staging area launch one at a time, so
/// of two last foes there on one tick, the one left with no foe stays (3961).
/// </summary>
[TestClass]
public class GroundRetreatTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_RetreatGun";
    const string Beam = "TEST_RetreatBeam";
    const string Anchor = "TEST_RetreatAnchor";
    readonly Planet Target;

    public GroundRetreatTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultTroopShip, Enemy.data.DefaultTroopShip, Player.data.DefaultAssaultShuttle);
        UState.Objects.EnableParallelUpdate = false;
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        DisarmBuildings(Target);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(Beam);
        ResourceManager.RemoveGroundWeaponForTesting(Anchor);
    }

    Troop Place(Empire owner, string troopType = "Space Marine", Planet planet = null)
    {
        planet ??= Target;
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        planet.AddTroop(troop);
        Assert.IsTrue(planet.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    static void Arm(Troop troop, string weapon)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.Weapon = weapon;
    }

    Troop Defender()
    {
        Troop defender = Place(Enemy);
        Deploy(defender, 200f);
        Arm(defender, null);
        return defender;
    }

    Troop Attacker(float share, string troopType = "Space Marine")
    {
        Troop squad = Place(Player, troopType);
        Deploy(squad, 150f);
        Arm(squad, null);
        Wound(squad, share);
        return squad;
    }

    Planet Colony()
    {
        Planet colony = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        DisarmBuildings(colony);
        return colony;
    }

    Troop Raiders(Planet colony)
    {
        Troop raiders = Place(Enemy, planet: colony);
        Deploy(raiders, 60f);
        Arm(raiders, null);
        return raiders;
    }

    Troop Guard(Planet colony, float share, string troopType = "Space Marine")
    {
        Troop squad = Place(Player, troopType, colony);
        Deploy(squad, 150f);
        Arm(squad, null);
        Wound(squad, share);
        return squad;
    }

    static void Wound(Troop troop, float share)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.HP = troop.UnitMaxHP * share;
        AssertEqual(0.001f, share, troop.HP / troop.MaxHP, "setup: the squad's share of its full HP");
    }

    bool Tick(Planet planet = null, float dt = 0.1f) => GroundFight.Update(planet ?? Target, dt);

    Ship FallBackAndLaunch(Troop troop, Planet planet = null)
    {
        planet ??= Target;
        for (int i = 0; i < 2000 && planet.Troops.Contains(troop); ++i)
            Tick(planet);
        Assert.IsFalse(planet.Troops.Contains(troop), "the squad left the planet");
        Assert.IsNotNull(troop.HostShip, "aboard a troop ship");
        return troop.HostShip;
    }

    static string VehicleType(bool airborne)
        => ResourceManager.TroopTypes.First(t => ResourceManager.GetTroopTemplate(t, out Troop body)
                                                 && body.TargetType == TargetType.Hard && body.Airborne == airborne
                                                 && body.UnitSpeed > 0f && ResourceManager.AnyTechUnlocksTroop(t));

    static void AddGun()
        => ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = 5f, GroundDamageHard = 5f, HitChance = 100f, FireDelay = 0.1f,
            GroundEffectiveRange = 200f, GroundMaxRange = 400f, GroundMount = GroundMount.Any, Tag_Guided = true,
        });

    static void AddBeam()
        => ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Beam, Name = Beam, GroundDamageSoft = 500f, GroundDamageHard = 500f, HitChance = 100f, FireDelay = 1f,
            IsBeam = true, BeamDuration = 1f, GroundEffectiveRange = 50f, GroundMaxRange = 100f,
            SalvoCount = 1, ProjectileCount = 1, GroundMount = GroundMount.Any,
        });

    static void AddAnchor()
        => ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Anchor, Name = Anchor, GroundSpeed = -1000f, FireDelay = 1f, GroundEffectiveRange = 10f, GroundMaxRange = 10f,
            GroundMount = GroundMount.Any,
        });

    [TestMethod]
    public void ASquadBelowItsShareFallsBackAndLaunchesFromTheStagingArea()
    {
        float share = TroopDoctrine.DefaultResolvePercent / 100f;
        Defender();
        Troop squad = Attacker(share + 0.05f);
        Tick();
        Assert.IsFalse(squad.FallingBack, "above the default share it fights on");

        Wound(squad, share - 0.05f);
        Tick();
        Assert.IsTrue(squad.FallingBack, "below it, it falls back");
        Ship ship = FallBackAndLaunch(squad);
        Assert.AreSame(Player, ship.Loyalty);
        Assert.IsFalse(squad.FallingBack, "aboard, it no longer falls back");
    }

    [TestMethod]
    public void EachKindFallsBackAtItsOwnShareAttackingAndDefending()
    {
        Player.SetDoctrine(new TroopDoctrine
        {
            AttackInfantryPercent = 40, AttackVehiclesPercent = 0, AttackAirbornePercent = 20,
            DefendInfantryPercent = 10, DefendVehiclesPercent = 30, DefendAirbornePercent = 0,
        });
        Defender();
        Troop infantry = Attacker(0.3f);
        Troop tanks = Attacker(0.05f, VehicleType(airborne: false));
        Troop flyers = Attacker(0.3f, VehicleType(airborne: true));
        Troop lowFlyers = Attacker(0.1f, VehicleType(airborne: true));
        Assert.IsTrue(!tanks.IsAirborne && tanks.IsVehicle && flyers.IsAirborne, "setup: a ground vehicle and airborne squads");
        Tick();
        Assert.IsTrue(infantry.FallingBack, "attacking infantry at 30% falls back with a share of 40%");
        Assert.IsFalse(tanks.FallingBack, "attacking vehicles with a share of 0% never fall back");
        Assert.IsFalse(flyers.FallingBack, "an attacking airborne squad at 30% holds with its own share of 20%");
        Assert.IsTrue(lowFlyers.FallingBack, "and falls back at 10%");

        Planet colony = Colony();
        Raiders(colony);
        Troop guards = Guard(colony, 0.3f);
        Troop lowGuards = Guard(colony, 0.05f);
        Troop guardTanks = Guard(colony, 0.2f, VehicleType(airborne: false));
        Troop guardFlyers = Guard(colony, 0.05f, VehicleType(airborne: true));
        Tick(colony);
        Assert.IsFalse(guards.FallingBack, "defending infantry at 30% holds with its Defending share of 10%");
        Assert.IsTrue(lowGuards.FallingBack, "and falls back at 5%");
        Assert.IsTrue(guardTanks.FallingBack, "defending vehicles at 20% fall back with their share of 30%");
        Assert.IsFalse(guardFlyers.FallingBack, "defending airborne squads with a share of 0% never fall back");
    }

    [TestMethod]
    public void TheDoctrineKeepsItsSharesBetween0And50AndCountsEachAsAChange()
    {
        TroopDoctrine filled = Player.Filled(new TroopDoctrine
        {
            AttackInfantryPercent = 70, AttackVehiclesPercent = 10, AttackAirbornePercent = 15,
            DefendInfantryPercent = 20, DefendVehiclesPercent = -5, DefendAirbornePercent = 35,
        });
        AssertEqual(50, filled.AttackInfantryPercent, "above 50% is 50%");
        AssertEqual(10, filled.AttackVehiclesPercent, "a share in range stays");
        AssertEqual(15, filled.AttackAirbornePercent, "a share in range stays");
        AssertEqual(20, filled.DefendInfantryPercent, "a share in range stays");
        AssertEqual(0, filled.DefendVehiclesPercent, "below 0% is 0%");
        AssertEqual(35, filled.DefendAirbornePercent, "a share in range stays");

        TroopDoctrine fresh = new();
        int[] defaults = { fresh.AttackInfantryPercent, fresh.AttackVehiclesPercent, fresh.AttackAirbornePercent,
                           fresh.DefendInfantryPercent, fresh.DefendVehiclesPercent, fresh.DefendAirbornePercent };
        foreach (int share in defaults)
            AssertEqual(TroopDoctrine.DefaultResolvePercent, share, "the default share");

        Action<TroopDoctrine>[] changes =
        {
            d => d.AttackInfantryPercent = 45, d => d.AttackVehiclesPercent = 45, d => d.AttackAirbornePercent = 45,
            d => d.DefendInfantryPercent = 45, d => d.DefendVehiclesPercent = 45, d => d.DefendAirbornePercent = 45,
        };
        for (int i = 0; i < changes.Length; ++i)
        {
            TroopDoctrine changed = filled.Clone();
            Assert.IsTrue(changed.SameAs(filled), $"share {i}: a copy keeps it");
            changes[i](changed);
            Assert.IsFalse(changed.SameAs(filled), $"share {i}: a changed share is a change to execute");
        }
    }

    [TestMethod]
    public void TheAIsSharesComeFromItsPersonality()
    {
        Enemy.TestSetPersonality(nameof(PersonalityType.Xenophobic));
        PersonalityModifiers personality = Enemy.PersonalityModifiers;
        Assert.AreNotEqual(personality.AttackResolve, personality.DefendResolve, "setup: a personality with different shares");
        Troop squad = ResourceManager.CreateTroop("Space Marine", Enemy);
        AssertEqual(0.0001f, personality.AttackResolve / 100f, Enemy.FallBackShare(squad, defending: false), "attacking, its AttackResolve");
        AssertEqual(0.0001f, personality.DefendResolve / 100f, Enemy.FallBackShare(squad, defending: true), "defending, its DefendResolve");
    }

    [TestMethod]
    public void FactionsNeverFallBackAttackingOrDefending()
    {
        CreateAMinorFaction("Corsairs");
        Assert.IsTrue(Faction.IsFaction, "setup: a faction");
        SetWar(Faction, Enemy, atWar: true);
        Defender();
        Troop pirates = Place(Faction);
        Deploy(pirates, 150f);
        Arm(pirates, null);
        Wound(pirates, 0.05f);
        Tick();
        Assert.IsFalse(pirates.FallingBack, "a faction's attacking squad fights to the end");
        AssertEqual(0f, Faction.FallBackShare(pirates, defending: false), "attacking");
        AssertEqual(0f, Faction.FallBackShare(pirates, defending: true), "and defending");
    }

    [TestMethod]
    public void ASquadWithAUnitThatCannotMoveHoldsUntilThatUnitIsDead()
    {
        AddAnchor();
        Defender();
        Troop attackers = Attacker(0.2f);
        TroopUnit anchored = attackers.Units[0];
        anchored.Weapon = Anchor;
        Assert.IsTrue(attackers.SpeedOf(anchored) <= 0f && attackers.SpeedOf(attackers.Units[1]) > 0f, "setup: one unit that cannot move");
        Tick();
        Tick();
        Assert.IsFalse(attackers.FallingBack, "an attacking squad with a unit that cannot move holds");

        anchored.HP = 0f;
        Tick();
        Assert.IsTrue(attackers.FallingBack, "with that unit dead, the rest fall back");
        FallBackAndLaunch(attackers);

        Planet colony = Colony();
        Raiders(colony);
        Troop guards = Guard(colony, 0.1f);
        guards.UnitSpeed = 0f;
        Tick(colony);
        Assert.IsFalse(guards.FallingBack, "so does a defending one");
        AssertEqual(0.001f, 150f, guards.Units[0].X, "where it is");
    }

    [TestMethod]
    public void WithoutItsTroopShipDesignAnAttackerFightsOnAndADefenderStillBacksAway()
    {
        Planet colony = Colony();
        string troopShip = Player.data.DefaultTroopShip;
        Player.data.DefaultTroopShip = "TEST_NoSuchTroopShip";
        try
        {
            Defender();
            Troop attackers = Attacker(0.1f);
            Tick();
            Assert.IsFalse(attackers.FallingBack, "an attacking squad with no troop ship to launch in fights on");

            Raiders(colony);
            Troop guards = Guard(colony, 0.1f);
            Tick(colony);
            Assert.IsTrue(guards.FallingBack, "a defending one launches in nothing, so it backs away");
        }
        finally
        {
            Player.data.DefaultTroopShip = troopShip;
        }
    }

    [TestMethod]
    public void ADefenderBacksAwayAtThreeQuartersSpeedFiringToTheBuildingLineAndStands()
    {
        AddGun();
        Planet colony = Colony();
        Troop raiders = Raiders(colony);
        Deploy(raiders, 100f);
        Troop guards = Guard(colony, 0.2f);
        Arm(guards, Gun);
        Troop behind = Guard(colony, 0.2f);
        Deploy(behind, GroundField.BuildingBackX + 3f);
        float before = raiders.HP;

        Tick(colony, dt: 0.5f);
        Assert.IsTrue(guards.FallingBack && behind.FallingBack, "setup: falling back");
        TroopUnit first = guards.Units[0];
        AssertEqual(0.001f, 150f + guards.SpeedOf(first) * GroundFight.BackOffSpeedShare * 0.5f, first.X,
                    "it backs away at three quarters of its speed");
        Assert.IsTrue(first.Moving, "on the move, so its shots take the moving-fire penalty");
        AssertEqual(0.001f, GroundField.BuildingBackX + 3f, behind.Units[0].X, "one already behind the line stands where it is");
        Assert.IsTrue(raiders.HP < before, "it fires at what is in reach as it backs away");

        Arm(guards, null);
        for (int i = 0; i < 2000 && first.X < GroundField.BuildingBackX; ++i)
            Tick(colony);
        Tick(colony);
        AssertEqual(0.001f, GroundField.BuildingBackX, first.X, "it stops at the rightmost spot of the buildings' block");
        Assert.IsFalse(first.Moving, "and stands there");
        Assert.IsTrue(guards.FallingBack, "holding until the fight ends");

        Arm(guards, Gun);
        float standing = raiders.HP;
        for (int i = 0; i < 5; ++i)
            Tick(colony);
        Assert.IsTrue(raiders.HP < standing, "firing at what is in reach");
    }

    [TestMethod]
    public void AnAllyOfTheOwnerBacksAwayAsADefender()
    {
        CreateThirdMajorEmpire();
        Ally(Player, ThirdMajor);
        SetWar(ThirdMajor, Enemy, atWar: true);
        Planet colony = Colony();
        Raiders(colony);
        Troop allies = Place(ThirdMajor, planet: colony);
        Deploy(allies, 150f);
        Arm(allies, null);
        Wound(allies, 0.04f);
        Tick(colony, dt: 0.5f);
        Assert.IsTrue(allies.FallingBack, "setup: falling back");
        Assert.IsTrue(allies.Units[0].X > 150f, "the owner's ally backs away toward the buildings, as the owner's squads do");
    }

    [TestMethod]
    public void OnAPlanetWithNoOwnerEverySquadFallsBackToTheStagingArea()
    {
        Planet wild = AddDummyPlanet(new Vector2(800_000));
        Assert.IsNull(wild.Owner, "setup: a planet with no owner");
        Troop theirs = Place(Enemy, planet: wild);
        Deploy(theirs, 200f);
        Arm(theirs, null);
        Troop ours = Place(Player, planet: wild);
        Deploy(ours, 150f);
        Arm(ours, null);
        Wound(ours, 0.2f);
        Tick(wild, dt: 0.5f);
        Assert.IsTrue(ours.FallingBack && ours.Units[0].X < 150f, "every squad came in through the staging area, so it walks back to it");
        FallBackAndLaunch(ours, wild);
    }

    [TestMethod]
    public void UnitsFallingBackTurnAndWalkAtFullSpeedFiringOnTheMove()
    {
        AddGun();
        Troop defender = Defender();
        Troop squad = Attacker(0.2f);
        Arm(squad, Gun);
        float before = defender.HP;

        Tick(dt: 0.5f);
        TroopUnit first = squad.Units[0];
        AssertEqual(0.001f, 150f - squad.SpeedOf(first) * 0.5f, first.X, "a unit walks back at its full speed");
        Assert.IsTrue(first.Moving, "on the move, so its shots take the moving-fire penalty");
        for (int i = 0; i < 5; ++i)
            Tick();
        Assert.IsTrue(defender.HP < before, "it fires at what is in reach while it walks back");
    }

    [TestMethod]
    public void AUnitInTheStagingAreaIsSafeAndTheSquadLaunchesWhenItsLastIsIn()
    {
        Defender();
        Troop squad = Attacker(0.2f);
        Deploy(squad, 60f);
        TroopUnit inside = squad.Units[0];
        TroopUnit near = squad.Units[1];
        TroopUnit far = squad.Units[squad.Units.Count - 1];
        inside.X = 30f;
        far.X = 240f;
        Tick();
        Assert.IsTrue(squad.FallingBack, "setup: falling back");
        Assert.IsTrue(Target.Troops.Contains(squad), "one unit is in the staging area, the others are not yet");
        AssertEqual(0.001f, 30f, inside.X, "a unit already past the stop stays where it is");

        for (int i = 0; i < 2000 && near.X > GroundFight.StagingWidth - GroundFight.FallBackDepth; ++i)
            Tick();
        Tick();
        Assert.IsTrue(Target.Troops.Contains(squad) && !GroundFight.InStaging(far), "setup: the far unit is still on its way");
        AssertEqual(0.01f, GroundFight.StagingWidth - GroundFight.FallBackDepth, near.X, "a unit walks just inside and stands");

        for (int i = 0; i < 2000 && Target.Troops.Contains(squad); ++i)
            Tick();
        Assert.IsFalse(Target.Troops.Contains(squad), "the squad launched with its last unit in");
    }

    [TestMethod]
    public void AShotOrBeamOnAUnitInTheStagingAreaDoesNothingAndItsOwnBeamEnds()
    {
        AddGun();
        AddBeam();
        Troop defender = Defender();
        Deploy(defender, 80f);
        Troop squad = Attacker(0.2f);
        Deploy(squad, 240f);
        TroopUnit inside = squad.Units[0];
        inside.X = 30f;
        Tick();
        Assert.IsTrue(squad.FallingBack && Target.Troops.Contains(squad), "setup: falling back, one unit inside and the rest on their way");
        GroundField field = Target.Troops.Field;
        float hp = inside.HP;

        field.ShotsInFlight = new()
        {
            new GroundShotInFlight
            {
                Owner = Enemy, ShooterTroop = defender, ShooterUnit = defender.Units[0], TargetUnit = inside, Weapon = Gun,
                Damage = 50f, Hit = true, TimeLeft = 0.01f, FlightTime = 0.01f, FromX = 80f, FromY = inside.Y,
            }
        };
        Tick();
        AssertEqual(0.001f, hp, inside.HP, "a shot landing on a unit inside the staging area does nothing");

        field.Beams = new()
        {
            new GroundBeam
            {
                Owner = Enemy, ShooterTroop = defender, ShooterUnit = defender.Units[0], TargetUnit = inside, Weapon = Beam,
                SoftDamagePerSecond = 500f, HardDamagePerSecond = 500f, Hit = true, TimeLeft = 1f, Duration = 1f,
                EndX = inside.X, EndY = inside.Y,
            }
        };
        Tick();
        AssertEqual(0.001f, hp, inside.HP, "nor does a beam on it");

        TroopUnit target = defender.Units[0];
        float targetHP = target.HP;
        field.Beams = new()
        {
            new GroundBeam
            {
                Owner = Player, ShooterTroop = squad, ShooterUnit = inside, TargetUnit = target, Weapon = Beam,
                SoftDamagePerSecond = 500f, HardDamagePerSecond = 500f, Hit = true, TimeLeft = 1f, Duration = 1f,
                EndX = target.X, EndY = target.Y,
            }
        };
        Tick();
        AssertEqual(0.001f, targetHP, target.HP, "a unit inside fires no more: its beam ends");
        Assert.IsNull(field.Beams, "and is gone");
    }

    [TestMethod]
    public void AUnitInsideTheStagingAreaFiresNoShot()
    {
        AddGun();
        Troop defender = Defender();
        Troop squad = Attacker(0.2f);
        Deploy(squad, 240f);
        TroopUnit inside = squad.Units[0];
        inside.X = 30f;
        inside.Weapon = Gun;
        float before = defender.HP;
        for (int i = 0; i < 20; ++i)
            Tick();
        Assert.IsTrue(squad.FallingBack && Target.Troops.Contains(squad), "setup: falling back, the others still on their way");
        AssertEqual(0.001f, before, defender.HP, "a unit inside the staging area fires no shot");
    }

    [TestMethod]
    public void ASquadInNoFightDoesNotFallBack()
    {
        CreateThirdMajorEmpire();
        SetWar(Player, Enemy, atWar: false);
        SetWar(Player, ThirdMajor, atWar: false);
        SetWar(ThirdMajor, Enemy, atWar: true);
        Planet wild = AddDummyPlanet(new Vector2(800_000));
        Troop theirs = Place(Enemy, planet: wild);
        Deploy(theirs, 200f);
        Arm(theirs, null);
        Troop others = Place(ThirdMajor, planet: wild);
        Deploy(others, 100f);
        Arm(others, null);
        Troop ours = Place(Player, planet: wild);
        Deploy(ours, 150f);
        Arm(ours, null);
        Wound(ours, 0.2f);
        Tick(wild);
        Assert.IsTrue(GroundFight.HasFight(wild), "setup: the others fight");
        Assert.IsFalse(ours.FallingBack, "a squad at war with nobody on the field is in no fight, so it stays");

        SetWar(Player, Enemy, atWar: true);
        Tick(wild);
        Assert.IsTrue(ours.FallingBack, "at war, it falls back");
    }

    [TestMethod]
    public void TheTroopShipSkipsAHospitalBeyondItsSensorRange()
    {
        Defender();
        Ship first = FallBackAndLaunch(Attacker(0.2f));
        float beyond = first.SensorRange + Target.Radius + 2000f;
        TestShip hospital = SpawnShip(Carrier, Player, Target.Position + new Vector2(beyond, 0f));
        hospital.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        RunObjectsSim(TestSimStep);
        hospital.KillAllTroops();
        hospital.HealPerTurn = 5f;

        Ship troopShip = FallBackAndLaunch(Attacker(0.2f));
        Assert.IsTrue(troopShip.Position.Distance(hospital.Position) > troopShip.SensorRange, "setup: the hospital beyond its sensor range");
        Assert.AreNotEqual(AIState.RebaseToShip, troopShip.AI.State, "it does not fly to a hospital it cannot see");
    }

    [TestMethod]
    public void TheTroopShipSkipsAHospitalWhoseLastRoomAnotherIsTaking()
    {
        Defender();
        TestShip taken = ShipAt(1);
        TestShip free = ShipAt(3);
        RunObjectsSim(TestSimStep);
        taken.KillAllTroops();
        free.KillAllTroops();
        for (int i = 0; i < taken.TroopCapacity - 1; ++i)
            taken.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        TestShip coming = SpawnShip(Player.data.DefaultTroopShip, Player, Target.Position + new Vector2(0f, 8000f));
        if (coming.TroopCount == 0)
            coming.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        coming.AI.OrderRebaseToShip(taken);
        RunObjectsSim(TestSimStep);
        taken.HealPerTurn = 5f;
        free.HealPerTurn = 5f;
        Assert.AreEqual(1, taken.NumTroopsRebasingHere, "setup: a troop ship on its way to the nearer hospital");
        Assert.AreEqual(taken.TroopCapacity - 1, taken.Carrier.NumTroopsInShipAndInSpace, "setup: with room for that one squad only");

        Ship troopShip = FallBackAndLaunch(Attacker(0.2f));
        Assert.AreSame(free, troopShip.AI.EscortTarget, "it flies to the next hospital with room");
    }

    TestShip ShipAt(int order, string design = Carrier)
    {
        TestShip ship = SpawnShip(design, Player, Target.Position + new Vector2(1500f * (order + 1), 0f));
        ship.AI.OrderHoldPosition(MoveOrder.HoldPosition);
        return ship;
    }

    [TestMethod]
    public void AVehicleSquadFliesToTheNearestShipWithAFreeWorkingTroopBaySickbayOrNot()
    {
        const string noBaysDesign = "TEST_Heavy Carrier mk1";
        LoadStarterShips(noBaysDesign);
        Defender();
        string vehicle = VehicleType(airborne: false);
        TestShip noBays = ShipAt(1, noBaysDesign);
        TestShip shuttlesOut = ShipAt(2);
        TestShip coming = ShipAt(3);
        TestShip shotOut = ShipAt(4);
        TestShip free = ShipAt(5);
        RunObjectsSim(TestSimStep);
        foreach (TestShip ship in new[] { noBays, shuttlesOut, coming, shotOut, free })
            ship.KillAllTroops();
        foreach (TestShip ship in new[] { noBays, shuttlesOut, coming, shotOut })
            ship.HealPerTurn = 5f;
        free.HealPerTurn = 0f;
        Assert.IsFalse(noBays.Carrier.HasTroopBays, "setup: one ship with a sickbay and room but no troop bay");
        foreach (ShipModule bay in shotOut.Carrier.AllTroopBays)
            bay.SetHealth(0f, "Test");
        Assert.IsTrue(shotOut.Active && !shotOut.Carrier.AllTroopBays.Any(bay => bay.Active), "setup: one with its troop bays destroyed");

        int bays = shuttlesOut.Carrier.AllTroopBays.Length;
        for (int i = 0; i < bays; ++i)
            shuttlesOut.AddTroop(ResourceManager.CreateTroop(vehicle, Player));
        shuttlesOut.Carrier.ScrambleAllAssaultShips();
        Assert.AreEqual(bays, shuttlesOut.Carrier.LaunchedAssaultShuttlesWithTroops, "setup: one with a vehicle squad out in each of its shuttles");

        coming.AddTroop(ResourceManager.CreateTroop(vehicle, Player));
        for (int i = 1; i < bays; ++i)
        {
            TestShip troopShip = SpawnShip(Player.data.DefaultTroopShip, Player, Target.Position + new Vector2(0f, 8000f + 500f * i));
            troopShip.KillAllTroops();
            troopShip.AddTroop(ResourceManager.CreateTroop(vehicle, Player));
            troopShip.AI.OrderRebaseToShip(coming);
        }
        RunObjectsSim(TestSimStep);
        Assert.AreEqual(bays - 1, coming.NumTroopsRebasingHere, "setup: one with a vehicle squad aboard and the others on their way");

        Ship launched = FallBackAndLaunch(Attacker(0.2f, vehicle));
        Assert.IsTrue(launched.SensorRange > launched.Position.Distance(free.Position), "setup: every ship within the troop ship's sensor range");
        Assert.AreEqual(AIState.RebaseToShip, launched.AI.State, "it flies to a ship");
        Assert.AreSame(free, launched.AI.EscortTarget, "the nearest with a working troop bay free for it, past the sickbay ships whose bays are taken, destroyed or none");
    }

    [TestMethod]
    public void TheSquadFliesToTheNearestShipWithASickbayAndRoom()
    {
        Defender();
        TestShip noSickbay = ShipAt(1);
        TestShip full = ShipAt(2);
        TestShip shuttlesOut = ShipAt(3);
        TestShip boarded = ShipAt(4);
        TestShip nearest = ShipAt(5);
        TestShip farther = ShipAt(6);
        RunObjectsSim(TestSimStep);
        foreach (TestShip ship in new[] { noSickbay, boarded, nearest, farther })
            ship.KillAllTroops();
        foreach (TestShip ship in new[] { full, shuttlesOut, boarded, nearest, farther })
            ship.HealPerTurn = 5f;
        noSickbay.HealPerTurn = 0f;
        Assert.IsTrue(full.TroopCount >= full.TroopCapacity, "setup: one ship full");
        shuttlesOut.Carrier.ScrambleAllAssaultShips();
        Assert.IsTrue(shuttlesOut.TroopCount < shuttlesOut.TroopCapacity
                      && shuttlesOut.Carrier.NumTroopsInShipAndInSpace >= shuttlesOut.TroopCapacity,
                      "setup: one full with its squads out in its shuttles");
        boarded.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));
        Assert.IsTrue(boarded.TroopsAreBoardingShip, "setup: one with boarders aboard");

        Troop squad = Attacker(0.2f);
        Ship troopShip = FallBackAndLaunch(squad);
        Assert.IsTrue(troopShip.SensorRange > troopShip.Position.Distance(farther.Position), "setup: every ship within the troop ship's sensor range");
        Assert.AreEqual(AIState.RebaseToShip, troopShip.AI.State, "it flies to a ship with a sickbay");
        Assert.AreSame(nearest, troopShip.AI.EscortTarget, "the nearest with room, past the ships with no sickbay, no room or boarders aboard");
    }

    [TestMethod]
    public void WithNoSickbayThePlayersSquadWaitsForOrders()
    {
        AddHomeWorldToEmpire(new Vector2(600_000), Player);
        Defender();
        Troop ours = Attacker(0.2f);
        Ship ourShip = FallBackAndLaunch(ours);
        Assert.IsTrue(ourShip.AI.State != AIState.Rebase && ourShip.AI.State != AIState.RebaseToShip, "the player's squad waits for orders");
    }

    [TestMethod]
    public void WithNoSickbayTheAIsSquadRebasesToItsNearestSafePlanet()
    {
        Planet colony = Colony();
        Troop guard = Place(Player, planet: colony);
        Deploy(guard, 200f);
        Arm(guard, null);
        Troop theirs = Place(Enemy, planet: colony);
        Deploy(theirs, 150f);
        Arm(theirs, null);
        Wound(theirs, 0.04f);
        Ship theirShip = FallBackAndLaunch(theirs, colony);
        Assert.AreEqual(AIState.Rebase, theirShip.AI.State, "the AI's squad rebases to its nearest safe planet");
    }

    [TestMethod]
    public void WhenTheFightEndsASquadFallingBackStopsAndStays()
    {
        Troop defender = Defender();
        Troop attackers = Attacker(0.2f);
        Tick();
        Assert.IsTrue(attackers.FallingBack, "setup: an attacker falling back");
        Assert.IsTrue(Target.Troops.TryRemoveTroop(defender), "setup: its foe leaves");
        Tick();
        Assert.IsFalse(attackers.FallingBack, "with the fight over it stops falling back");
        for (int i = 0; i < 100; ++i)
            Tick();
        Assert.IsTrue(Target.Troops.Contains(attackers), "and stays on the planet");

        Planet colony = Colony();
        Troop raiders = Raiders(colony);
        Troop guards = Guard(colony, 0.2f);
        Tick(colony);
        Assert.IsTrue(guards.FallingBack, "setup: a defender falling back");
        Assert.IsTrue(colony.Troops.TryRemoveTroop(raiders), "setup: the attackers leave");
        Tick(colony);
        Assert.IsFalse(guards.FallingBack, "a defender stops too");
    }

    [TestMethod]
    public void ASquadReachingTheStagingAreaAsItsLastFoeDiesStays()
    {
        AddGun();
        Troop defender = Defender();
        Troop attackers = Attacker(0.2f);
        Tick();
        Assert.IsTrue(attackers.FallingBack, "setup: an attacker falling back");
        foreach (TroopUnit unit in attackers.Units)
            unit.X = GroundFight.StagingWidth + 0.01f;
        for (int u = 1; u < defender.Units.Count; ++u)
            defender.Units[u].HP = 0f;
        Target.Troops.Field.ShotsInFlight = new()
        {
            new GroundShotInFlight
            {
                Owner = Player, ShooterTroop = attackers, ShooterUnit = attackers.Units[0], TargetUnit = defender.Units[0],
                Weapon = Gun, Damage = 10_000f, Hit = true, TimeLeft = 0.01f, FlightTime = 1f,
            },
        };
        Tick();
        Assert.IsTrue(defender.IsDead, "setup: its shot kills its last foe at the start of the tick");
        Assert.IsTrue(Target.Troops.Contains(attackers), "its units reach the staging area as its last foe dies, and it stays (3597)");
        Assert.IsFalse(attackers.FallingBack, "with the fight over it no longer falls back");
    }

    [TestMethod]
    public void OfTwoFoesInTheStagingAreaOnOneTickTheOneLeftWithNoFoeStays()
    {
        Planet wild = AddDummyPlanet(new Vector2(800_000));
        Troop theirs = Place(Enemy, planet: wild);
        Troop ours = Place(Player, planet: wild);
        foreach (Troop squad in new[] { theirs, ours })
        {
            Deploy(squad, 30f);
            Arm(squad, null);
            Wound(squad, 0.2f);
            squad.FallingBack = true;
        }
        Assert.IsTrue(theirs.Units.Concat(ours.Units).All(GroundFight.InStaging), "setup: every unit of both squads is in the staging area");

        Tick(wild);
        int stayed = (wild.Troops.Contains(theirs) ? 1 : 0) + (wild.Troops.Contains(ours) ? 1 : 0);
        AssertEqual(1, stayed, "once one launches, the other has no foe left and stays (3961)");
    }

    [TestMethod]
    public void FallingBackAndANeverShareAreSaved()
    {
        AddHomeWorldToEmpire(new Vector2(600_000), Player);
        Player.SetDoctrine(new TroopDoctrine { AttackVehiclesPercent = 0, DefendAirbornePercent = 0 });
        Defender();
        Troop squad = Attacker(0.2f);
        Tick();
        Assert.IsTrue(squad.FallingBack, "setup: falling back");

        SavedGame save = Universe.Save("UnitTest.GroundRetreat", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Planet planet = loaded.UState.GetPlanet(Target.Id);
        Troop ours = planet.Troops.FieldTroops.First(t => t.Loyalty == loaded.UState.Player);
        Assert.IsTrue(ours.FallingBack, "falling back");
        TroopDoctrine doctrine = loaded.UState.Player.CurrentDoctrine();
        AssertEqual(0, doctrine.AttackVehiclesPercent, "a share of 0%, Never, stays 0%");
        AssertEqual(0, doctrine.DefendAirbornePercent, "a share of 0%, Never, stays 0%");
        AssertEqual(TroopDoctrine.DefaultResolvePercent, doctrine.AttackInfantryPercent, "and the others keep theirs");
    }
}
