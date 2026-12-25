using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A squad's strength counts each weapon's damage by the share of it that lands in a reference fight: a still target
/// half the field away, the unit walking at its full speed until the target is within its first weapon's maximum range,
/// then on to that weapon's effective range if its team closes in, or standing there if it does not, and firing for a
/// minute from first reaching it; the walk counts against it. Each of its weapons fires whenever the target is within
/// its own reach, losing 15% of its chance on the move, less 1.5 points a level, unless guided or steadied. A unit that
/// cannot move waits for its target to walk in at the default speed. The share is set against a Basic Rifle's at the
/// default speed, so fresh Space Marines rate by their HP and damage alone (3251, 3253, 3255, 3256). Teams walk at their
/// full speed (3254).
/// Three new gear pieces: the Scope, its wearer's weapons hitting a quarter more often, never above 100% (3258); Jump
/// Jets, 3 points of speed; Stabilizers, steady fire on the move at no cost in speed (3246, 3257). The AI's automatic
/// design rates weapons and pieces by the same measure.
/// </summary>
[TestClass]
public class GroundAimTests : StarDriveTest
{
    const string Gun = "TEST_AimGun";
    const string LongGun = "TEST_AimLongGun";
    const string Faint = "TEST_AimFaintShield";
    const string FaintVehicle = "TEST_AimFaintVehicleShield";
    const string Lead = "TEST_AimLead";
    const string Reach = "TEST_AimReach";
    const string Heavy = "TEST_AimHeavy";
    const string BeamGun = "TEST_AimBeam";
    const string SteadyPlate = "TEST_AimSteadyPlate";
    const string DragPlate = "TEST_AimDragPlate";
    const string DragShield = "TEST_AimDragShield";
    const string SoldierShield = "TEST_AimSoldierShield";
    const string SoldierArmor = "TEST_AimSoldierArmor";
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly int TankWeaponSlots;
    readonly float TankSpeed;
    readonly TroopDesign TankPremade;
    readonly string[] TankPremadeWeapons;

    public GroundAimTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.data.Traits.GroundCombatModifier = 0f;
        Enemy.data.Traits.GroundCombatModifier = 0f;
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out TankBody), "setup: the Spider Tank");
        TankWeaponSlots = TankBody.WeaponSlots;
        TankSpeed = TankBody.UnitSpeed;
        TankPremade = ResourceManager.PremadeTroopDesign("Spider Tank");
        TankPremadeWeapons = TankPremade.Weapons;
    }

    [TestCleanup]
    public void RestoreContent()
    {
        TankBody.WeaponSlots = TankWeaponSlots;
        TankBody.UnitSpeed = TankSpeed;
        TankPremade.Weapons = TankPremadeWeapons;
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(LongGun);
        ResourceManager.RemoveGroundWeaponForTesting(Lead);
        ResourceManager.RemoveGroundWeaponForTesting(Reach);
        ResourceManager.RemoveGroundWeaponForTesting(Heavy);
        ResourceManager.RemoveGroundWeaponForTesting(BeamGun);
        ResourceManager.RemoveGroundGearForTesting(SteadyPlate);
        ResourceManager.RemoveGroundGearForTesting(DragPlate);
        ResourceManager.RemoveGroundGearForTesting(DragShield);
        ResourceManager.RemoveGroundGearForTesting(Faint);
        ResourceManager.RemoveGroundGearForTesting(FaintVehicle);
        ResourceManager.RemoveGroundGearForTesting(SoldierShield);
        ResourceManager.RemoveGroundGearForTesting(SoldierArmor);
    }

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);
    static IWeaponTemplate Weapon(string uid) => ResourceManager.GetGroundWeaponOrNull(uid);

    static IWeaponTemplate AddGun(string uid, float effective, float max, float hit = 100f, float damage = 100f, float delay = 1f,
                                  GroundMount mount = GroundMount.Infantry, GroundTarget target = GroundTarget.Units,
                                  float speed = 0f)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hit, FireDelay = delay, GroundEffectiveRange = effective,
            GroundMaxRange = max, GroundTarget = target, GroundMount = mount, GroundSpeed = speed,
        });
        return Weapon(uid);
    }

    Troop Squad(string body, string gear = null, Empire owner = null)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign(body), owner ?? Player, out Troop squad),
                      $"setup: {body} in its premade design");
        foreach (TroopUnit unit in squad.Units)
            unit.Equipment = gear;
        return squad;
    }

    static float Root(float value) => (float)Math.Sqrt(value);

    [TestMethod]
    public void TheScopeJumpJetsAndStabilizersLoadInTheGearSlotWithTheirStatsCostsTechsAndPictures()
    {
        var expected = new (string uid, string name, GroundMount mount, string tech)[]
        {
            ("Scope", "Scope", GroundMount.Infantry, "Coherency"),
            ("Jump Jets", "Jump Jets", GroundMount.Infantry, "ReactionDrive"),
            ("Stabilizers", "Stabilizers", GroundMount.Vehicle, "RapidFirePD"),
        };
        foreach ((string uid, string name, GroundMount mount, string tech) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.IsNotNull(piece, $"{uid} loads");
            Assert.IsNull(piece.Group, $"{uid} is in no group, so it goes on beside any other piece");
            Assert.AreEqual(mount, piece.GroundMount, uid);
            Assert.IsTrue(piece.GroundCost > 0f, $"{uid} has a cost");
            Assert.AreEqual(name, piece.DisplayName, uid);
            Assert.IsTrue(ResourceManager.Tech(tech).GroundGearUnlocked.Any(g => g.Name == uid), $"{tech} unlocks {uid} (3246)");
            Assert.AreEqual("GroundGear/" + uid.Replace(" ", ""), piece.Picture, $"{uid} has its picture (3266)");
            Assert.IsTrue(piece.PictureTexture is { Width: 96, Height: 96 }, $"{uid}'s is 2x2 tiles, 96 x 96");
        }
        AssertEqual(0.001f, 0.25f, Piece("Scope").HitChanceBonus, "the Scope adds a quarter of its wearer's hit chance (3258)");
        Assert.IsTrue(Piece("Stabilizers").Stabilized, "the Stabilizers steady the aim");
        Assert.IsFalse(Piece("Scope").Stabilized || Piece("Jump Jets").Stabilized, "the others do not");
        AssertEqual(0f, Piece("Jump Jets").HitChanceBonus + Piece("Stabilizers").HitChanceBonus, "and only the Scope aims better");
        Assert.IsTrue(Piece("Jump Jets").GroundSpeed > 0f, "the Jump Jets speed their wearer up (3246)");
        AssertEqual(0f, Piece("Stabilizers").GroundSpeed, "and the Stabilizers do not slow a ground vehicle (3257)");
    }

    [TestMethod]
    public void AScopeRaisesItsWearersHitChanceByAQuarterOfItsOwnNeverAbove100()
    {
        IWeaponTemplate rifle = Weapon("Basic Rifle");
        AssertEqual(0.001f, 40f, rifle.HitChance, "setup: the Basic Rifle hits 40% of the time to 20, half that at 40");
        AssertEqual(0.001f, 50f, GroundFight.HitChanceAt(rifle, 10f, 0.25f), "a quarter more: 50% (3258)");
        AssertEqual(0.001f, 25f, GroundFight.HitChanceAt(rifle, 40f, 0.25f), "at any range: half of that at its max range");
        AssertEqual(0.001f, 75f, GroundFight.HitChanceAt(Weapon("Polaron Rifle"), 10f, 0.25f), "the Polaron Rifle's 60% becomes 75%");
        AssertEqual(0.001f, 100f, GroundFight.HitChanceAt(AddGun(Gun, 20f, 40f, hit: 90f), 10f, 0.25f), "never above 100%");
        AssertEqual(0.001f, 120f, GroundFight.HitChanceAt(AddGun(LongGun, 20f, 40f, hit: 120f), 10f, 0.25f),
                    "and a chance already above it is left as it is");

        Troop squad = Squad("Space Marine");
        TroopUnit scoped = squad.Units[0];
        scoped.Equipment = "Scope";
        AssertEqual(0.001f, 50f, GroundFight.ShotChance(rifle, 10f, squad, scoped), "a soldier wearing a Scope fires at 50%");
        AssertEqual(0.001f, 40f, GroundFight.ShotChance(rifle, 10f, squad, squad.Units[1]), "his comrade without one at 40%");
        AssertEqual(0.001f, 40f, GroundFight.ShotChance(rifle, 10f, null, null), "and a building at the weapon's own");
    }

    [TestMethod]
    public void ASoldierWearingAScopeHitsAQuarterMoreOftenInAFight()
    {
        AddGun(Gun, 100f, 200f, hit: 40f, damage: 0.001f, delay: 0.05f);
        AssertHitsAQuarterMore(FireScoped(Gun, ticks: 200), "a 40% gun");
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = BeamGun, Name = BeamGun, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 40f, FireDelay = 0.05f, IsBeam = true, BeamDuration = 0.05f,
            GroundEffectiveRange = 100f, GroundMaxRange = 200f, GroundTarget = GroundTarget.Units, GroundMount = GroundMount.Infantry,
        });
        AssertHitsAQuarterMore(FireScoped(BeamGun, ticks: 400), "a 40% beam");
    }

    static void AssertHitsAQuarterMore((int hits, int shots) fired, string weapon)
    {
        (int hits, int shots) = fired;
        Assert.IsTrue(shots >= 2000, $"setup: {weapon} fires many times: {shots}");
        double sigma = Math.Sqrt(shots * 0.5 * 0.5);
        Assert.IsTrue(Math.Abs(hits - shots * 0.5) < 5.0 * sigma, $"{weapon} hits half the time with a Scope (3258): {hits} of {shots}");
        Assert.IsTrue(hits > shots * 0.45, $"well above its own 40%: {hits} of {shots}");
    }

    (int hits, int shots) FireScoped(string weapon, int ticks)
    {
        DisarmBuildings(Homeworld);
        Troop shooters = Squad("Space Marine", "Scope", Enemy);
        Homeworld.AddTroop(shooters);
        Troop targets = Squad("Space Marine");
        Homeworld.AddTroop(targets);
        targets.UnitSpeed = 0f;
        foreach (TroopUnit unit in targets.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = 100f;
            unit.Y = GroundFight.MiddleY;
        }
        foreach (TroopUnit unit in shooters.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = 0f;
            unit.X = 50f;
            unit.Y = GroundFight.MiddleY;
            unit.ClearTarget();
        }

        int shots = 0, hits = 0, moving = 0;
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop != shooters)
                return;
            ++shots;
            if (shot.Hit)
                ++hits;
            if (shot.ShooterUnit.Moving)
                ++moving;
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < ticks; ++i)
            GroundFight.Update(Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;
        Homeworld.Troops.TryRemoveTroop(shooters, quiet: true);
        Homeworld.Troops.TryRemoveTroop(targets, quiet: true);

        AssertEqual(0, moving, "setup: every shot fired standing, within the effective range");
        return (hits, shots);
    }

    [TestMethod]
    public void StrengthCountsTheShareOfAWeaponsChanceThatLandsInTheReferenceFight()
    {
        float rifle = GroundFight.LandedShare(20f, 40f, steady: false, speed: 5f, level: 0, leadMax: 40f, stopAt: 20f);
        AssertEqual(0.0001f, (4f * 0.75f * 0.85f + 56f) / 72f, rifle,
                    "a rifle of 20 and 40 at speed 5 walks 60 in 12 s, closes 20 in 4 s at three quarters of its chance on average, less 15% on the move, then fires 56 s more (3251, 3254)");
        AssertEqual(0.0001f, (4f * 0.75f + 56f) / 72f, GroundFight.LandedShare(20f, 40f, true, 5f, 0, 40f, 20f),
                    "a guided or steadied weapon loses nothing on the move");
        AssertEqual(0.0001f, (4f * 0.75f + 56f) / 72f, GroundFight.LandedShare(20f, 40f, false, 5f, 10, 40f, 20f), "nor at level 10");
        AssertEqual(0.0001f, (4f * 0.75f + 56f) / 72f, GroundFight.LandedShare(20f, 40f, false, 0f, 0, 40f, 20f),
                    "a unit that cannot move waits for its target to walk in at speed 5, and loses nothing on the move");
        AssertEqual(0.0001f, (2.5f * 0.75f * 0.85f + 57.5f) / 67.5f, GroundFight.LandedShare(20f, 40f, false, 8f, 0, 40f, 20f),
                    "Jump Jets' 3 points bring it there in 7.5 s and close in 2.5 s (3253)");
        AssertEqual(0.0001f, 60f * 0.5f / 72f, GroundFight.LandedShare(20f, 40f, false, 5f, 0, 40f, 40f),
                    "a team that does not close in stands at the max range, at half its chance (3255)");

        float extra = GroundFight.LandedShare(35f, 70f, false, 3f, 0, leadMax: 40f, stopAt: 20f);
        AssertEqual(0.0001f, ((15f + 35f * 0.75f) / 3f * 0.85f + (80f - 80f / 3f)) / 80f, extra,
                    "a vehicle's other weapon of 35 and 70 fires on the move from 70 while it drives on to its first weapon's 20, then stands for the rest of the 20 s walk and its minute (3256)");
        AssertEqual(0f, GroundFight.LandedShare(20f, 40f, false, 5f, 0, leadMax: 60f, stopAt: 60f),
                    "one that never reaches while its vehicle holds at its first weapon's 60 lands nothing");

        IWeaponTemplate basic = Weapon("Basic Rifle");
        AssertEqual(0.0001f, 1f, GroundFight.AimFactor(basic, basic, false, Troop.DefaultUnitSpeed, 0, false),
                    "the Basic Rifle at the default speed counts whole, so fresh Space Marines rate by their HP and damage alone");
        AssertEqual(0.0001f, (4f * 0.75f + 56f) / 72f / rifle, GroundFight.AimFactor(basic, null, false, 5f, 0, false),
                    "a unit with no first weapon stands, and its others wait for their targets to walk in");
    }

    [TestMethod]
    public void ASquadsStrengthCountsItsSpeedItsStanceItsAimAndItsScope()
    {
        IWeaponTemplate rifle = Weapon("Basic Rifle");
        Troop plain = Squad("Space Marine");
        float fresh = plain.FormulaStrengthFor(Player);

        Troop jets = Squad("Space Marine", "Jump Jets");
        float plainSpeed = plain.SpeedOf(plain.Units[0]), jetsSpeed = jets.SpeedOf(jets.Units[0]);
        AssertEqual(0.001f, fresh * Root(GroundFight.AimFactor(rifle, rifle, false, jetsSpeed, 0, false)
                                         / GroundFight.AimFactor(rifle, rifle, false, plainSpeed, 0, false)
                                         * Troop.Evasion(jetsSpeed) / Troop.Evasion(plainSpeed)), jets.FormulaStrengthFor(Player),
                    "Jump Jets bring them to the fight sooner (3253) and make them harder to hit (3494)");
        Assert.IsTrue(jets.FormulaStrengthFor(Player) > fresh * 1.025f, "and that counts");

        Troop scoped = Squad("Space Marine", "Scope");
        AssertEqual(0.001f, fresh * Root(1.25f), scoped.FormulaStrengthFor(Player), "a Scope lands a quarter more of their damage (3258)");
        AssertEqual(0.001f, 1.25f * plain.GroundDamagePerSecond(Player, hard: false), scoped.GroundDamagePerSecond(Player, hard: false),
                    "the damage per second shown counts it too");
        AssertEqual(0.001f, plain.GroundDamagePerSecond(Player, hard: false), jets.GroundDamagePerSecond(Player, hard: false),
                    "but not the walk, which only strength weighs");

        Troop held = Squad("Space Marine");
        foreach (TroopUnit unit in held.Units)
            unit.KeepsRange = true;
        AssertEqual(0.001f, fresh * Root(GroundFight.AimFactor(rifle, rifle, true, 5f, 0, false)), held.FormulaStrengthFor(Player),
                    "a team held at its max range lands less (3255)");
        Assert.IsTrue(held.FormulaStrengthFor(Player) < 0.9f * fresh, "much less");

        Troop tank = Squad("Spider Tank");
        Troop steadied = Squad("Spider Tank", "Stabilizers");
        Assert.IsTrue(steadied.FormulaStrengthFor(Player) > tank.FormulaStrengthFor(Player), "Stabilizers count at level 0 (3257)");
        tank.Level = steadied.Level = 10;
        AssertEqual(0.0001f, tank.FormulaStrengthFor(Player), steadied.FormulaStrengthFor(Player),
                    "and at level 10, which already aims as well on the move, they add nothing and cost nothing");
    }

    [TestMethod]
    public void AVehiclesOtherWeaponsCountAsFiringWhileItDrivesForItsFirst()
    {
        TankBody.WeaponSlots = 2;
        IWeaponTemplate reach = AddGun(LongGun, 35f, 70f, hit: 60f, damage: 12f, delay: 5f, mount: GroundMount.Vehicle);
        IWeaponTemplate cannon = AddGun(Gun, 20f, 40f, hit: 60f, damage: 12f, delay: 4.9f, mount: GroundMount.Vehicle);
        Troop one = Squad("Spider Tank");
        Troop two = Squad("Spider Tank");
        foreach (TroopUnit unit in one.Units.Concat(two.Units))
            unit.Weapon = Gun;
        foreach (TroopUnit unit in two.Units)
            unit.MoreWeapons[0] = LongGun;
        AssertEqual(0.001f, one.SpeedOf(one.Units[0]), two.SpeedOf(two.Units[0]), "setup: the second weapon weighs nothing");

        float speed = one.SpeedOf(one.Units[0]);
        float first = WeaponTemplate.GroundDamagePerSecondWithTechs(cannon, Player.data, hard: false) * GroundFight.AimFactor(cannon, cannon, false, speed, 0, false);
        float other = WeaponTemplate.GroundDamagePerSecondWithTechs(reach, Player.data, hard: false) * GroundFight.AimFactor(reach, cannon, false, speed, 0, false);
        Assert.AreNotEqual(GroundFight.AimFactor(reach, reach, false, speed, 0, false), GroundFight.AimFactor(reach, cannon, false, speed, 0, false),
                           "setup: it matters which weapon leads");
        float ratio = two.FormulaStrengthFor(Player) / one.FormulaStrengthFor(Player);
        AssertEqual(0.0001f, Root((first + other) / first), ratio,
                    "the other weapon counts as firing from wherever the vehicle is as it drives for its first weapon's target (3256)");
    }

    [TestMethod]
    public void TheAIsAutomaticDesignRatesWeaponsAndPiecesByTheDamageThatLands()
    {
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Spider Tank");
        AddGun(Gun, 20f, 40f);
        AddGun(LongGun, 30f, 60f);
        Assert.IsTrue(string.CompareOrdinal(Gun, LongGun) < 0, "setup: the shorter gun comes first by name");
        Enemy.UnlockEmpireGroundWeapon(Gun);
        Enemy.UnlockEmpireGroundWeapon(LongGun);
        Assert.AreEqual(LongGun, Enemy.ReferenceTroopDesign("Space Marine").WeaponOf(0),
                        "of two guns with the same damage per second, the one that reaches further lands more (3251)");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Faint, GroundMount = GroundMount.Infantry, ShieldPowerMax = 0.5f, ShieldRechargeDelay = 4f,
        });
        Enemy.UnlockEmpireGroundGear(Faint);
        Enemy.UnlockEmpireGroundGear("Jump Jets");
        Assert.AreEqual("Jump Jets", Enemy.ReferenceTroopDesign("Space Marine").GearOf(0),
                        "Jump Jets land more than a faint shield adds, so they take the first slot (3253)");
        Enemy.UnlockEmpireGroundGear("Scope");
        Assert.AreEqual(LongGun, Enemy.ReferenceTroopDesign("Space Marine").WeaponOf(0), "setup: a sure-hit gun");
        Assert.AreEqual("Jump Jets", Enemy.ReferenceTroopDesign("Space Marine").GearOf(0), "still first");
        Assert.IsTrue(WearsPiece(Enemy.ReferenceTroopDesign("Space Marine"), 0, "Scope"),
                      "a Scope gives back what a moving target's speed takes off even a sure hit, so it takes the next slot (3494)");

        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(LongGun);
        Enemy.GroundWeaponBonusesChanged();
        Assert.AreEqual("Scope", Enemy.ReferenceTroopDesign("Space Marine").GearOf(0),
                        "but to the Basic Rifle's 40% it adds a quarter, more than the Jump Jets (3258)");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = FaintVehicle, GroundMount = GroundMount.Vehicle, ShieldPowerMax = 0.25f, ShieldRechargeDelay = 4f,
        });
        Enemy.UnlockEmpireGroundGear(FaintVehicle);
        Enemy.UnlockEmpireGroundGear("Stabilizers");
        Assert.AreEqual("Stabilizers", Enemy.ReferenceTroopDesign("Spider Tank").GearOf(0),
                        "a steady aim on the move lands more than a faint shield adds (3257)");
    }

    [TestMethod]
    public void AHitChanceBonusOutsideItsRangeIsMendedAtLoad()
    {
        foreach ((float given, float kept) in new[] { (-1f, 0f), (float.NaN, 0f), (50f, ResourceManager.MostHitChanceBonus), (0.5f, 0.5f) })
        {
            Assert.IsTrue(ResourceManager.AddLoadedGroundGear(new GroundGear
            {
                UID = Faint, GroundMount = GroundMount.Infantry, HitChanceBonus = given,
            }), "setup: the piece loads");
            AssertEqual(0.0001f, kept, Piece(Faint).HitChanceBonus, $"a HitChanceBonus of {given} loads as {kept}");
        }
    }

    [TestMethod]
    public void TheAIRatesGearWithTheArmorItAlreadyWears()
    {
        Troop marine = ResourceManager.GetTroopTemplate("Space Marine");
        float hp = marine.UnitHP;
        marine.UnitHP = 10f;
        try
        {
            ResourceManager.AddGroundGearForTesting(new GroundGear
            {
                UID = SoldierShield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f,
                ShieldRechargeRate = 1f, ShieldRechargeDelay = 4f, GroundSpeed = -0.25f,
            });
            ResourceManager.AddGroundGearForTesting(new GroundGear
            {
                UID = SoldierArmor, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 10, GroundSpeed = -0.25f,
            });
            Enemy.UnlockEmpireTroop("Space Marine");
            Enemy.UnlockEmpireGroundGear(SoldierShield);
            Enemy.UnlockEmpireGroundGear("Scope");
            Assert.AreEqual(SoldierShield, Enemy.ReferenceTroopDesign("Space Marine").GearOf(0),
                            "setup: on a soldier of 10 HP without armor a shield adds more than a Scope");
            Enemy.UnlockEmpireGroundGear(SoldierArmor);
            TroopDesign design = Enemy.ReferenceTroopDesign("Space Marine");
            Assert.AreEqual(SoldierArmor, ArmorWornBy(design, 0), "setup: he wears the best armor");
            Assert.IsTrue(WearsPiece(design, 0, "Scope") && !WearsPiece(design, 0, SoldierShield),
                          "over that armor the Scope adds more, as armor multiplies his HP but not a shield's points (3251)");
        }
        finally
        {
            marine.UnitHP = hp;
        }
    }

    [TestMethod]
    public void TheAIRatesAVehiclesOtherWeaponAsItFiresBehindItsMainOne()
    {
        TankBody.WeaponSlots = 2;
        TankPremade.Weapons = new[] { Lead };
        IWeaponTemplate lead = AddGun(Lead, 50f, 50f, damage: 1000f, mount: GroundMount.Vehicle);
        IWeaponTemplate reach = AddGun(Reach, 30f, 60f, damage: 100f, mount: GroundMount.Vehicle, target: GroundTarget.Buildings);
        IWeaponTemplate heavy = AddGun(Heavy, 20f, 40f, damage: 110f, mount: GroundMount.Vehicle, target: GroundTarget.Buildings);
        float speed = TankBody.UnitSpeed;
        Assert.IsTrue(110f * GroundFight.AimFactor(heavy, heavy, false, speed, 0, false) > 100f * GroundFight.AimFactor(reach, reach, false, speed, 0, false),
                      "setup: alone the heavier gun lands more");
        AssertEqual(0f, GroundFight.AimFactor(heavy, lead, false, speed, 0, false),
                    "setup: but behind a main weapon that stops 50 away it never reaches");
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(Lead);
        Enemy.UnlockEmpireGroundWeapon(Reach);
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(Lead, tank.WeaponAt(0, 0), "setup: the main weapon");
        Assert.AreEqual(Reach, tank.WeaponAt(0, 1), "its other slot takes the gun that reaches from where the main one stops (3256)");

        ResourceManager.RemoveGroundWeaponForTesting(Reach);
        Enemy.GroundWeaponBonusesChanged();
        Assert.AreEqual(Lead, Enemy.ReferenceTroopDesign("Spider Tank").WeaponAt(0, 1),
                        "with no weapon for buildings that reaches from there, the slot takes the main weapon again");
    }

    [TestMethod]
    public void TheAICountsTheAimOfWhatItAlreadyWears()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = FaintVehicle, GroundMount = GroundMount.Vehicle, ShieldPowerMax = 0.25f, ShieldRechargeDelay = 4f,
        });
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundGear(FaintVehicle);
        Enemy.UnlockEmpireGroundGear("Stabilizers");
        Assert.AreEqual("Stabilizers", Enemy.ReferenceTroopDesign("Spider Tank").GearOf(0),
                        "setup: on its own, a steady aim lands more than a faint shield adds");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = SteadyPlate, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Vehicle, Armor = 1, Stabilized = true,
        });
        Enemy.UnlockEmpireGroundGear(SteadyPlate);
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(SteadyPlate, ArmorWornBy(tank, 0), "setup: it wears armor that steadies its aim");
        Assert.IsTrue(WearsPiece(tank, 0, FaintVehicle) && !WearsPiece(tank, 0, "Stabilizers"),
                      "so Stabilizers would add nothing, and the faint shield is worn in their place");
    }

    [TestMethod]
    public void APieceThatAddsNothingIsLeftOff()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = SteadyPlate, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Vehicle, Armor = 1, Stabilized = true,
        });
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundGear(SteadyPlate);
        Enemy.UnlockEmpireGroundGear("Stabilizers");
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(SteadyPlate, ArmorWornBy(tank, 0), "setup: it wears armor that steadies its aim");
        Assert.IsFalse(WearsPiece(tank, 0, "Stabilizers"), "Stabilizers would add nothing over it, so they are left off (3259)");
    }

    [TestMethod]
    public void TheAIWearsAPieceOnlyWhenItAddsStrength()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = DragShield, GroundMount = GroundMount.Vehicle, ShieldPowerMax = 1f, ShieldRechargeDelay = 4f,
            GroundSpeed = -0.9f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = DragPlate, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Vehicle, Armor = 1, GroundSpeed = -2f,
        });
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundGear(DragShield);
        Enemy.UnlockEmpireGroundGear(DragPlate);
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.IsFalse(WearsPiece(tank, 0, DragPlate), "armor that slows it more than it protects is left off (3259)");
        Assert.IsFalse(WearsPiece(tank, 0, DragShield), "and so is a shield that slows it more than it shields");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = FaintVehicle, GroundMount = GroundMount.Vehicle, ShieldPowerMax = 0.25f, ShieldRechargeDelay = 4f,
        });
        Enemy.UnlockEmpireGroundGear(FaintVehicle);
        Assert.IsTrue(WearsPiece(Enemy.ReferenceTroopDesign("Spider Tank"), 0, FaintVehicle), "a piece that adds a little is worn");
    }

    [TestMethod]
    public void TheAIFillsAnExtraWeaponSlotOnlyWhenItAddsStrength()
    {
        TankBody.WeaponSlots = 2;
        TankBody.UnitSpeed = 3.5f;
        TankPremade.Weapons = new[] { Lead };
        AddGun(Lead, 30f, 60f, damage: 1000f, mount: GroundMount.Vehicle);
        AddGun(Heavy, 30f, 60f, damage: 1f, mount: GroundMount.Vehicle, target: GroundTarget.Buildings, speed: -2.5f);
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(Lead);
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(Lead, tank.WeaponAt(0, 0), "setup: the main weapon");
        Assert.AreEqual(Lead, tank.WeaponAt(0, 1),
                        "the slot for buildings would take a weak gun that slows it more than it adds, so the main one goes there (3259)");

        AddGun(Lead, 30f, 60f, damage: 1000f, mount: GroundMount.Vehicle, speed: -1.5f);
        Enemy.GroundWeaponBonusesChanged();
        tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(Lead, tank.WeaponAt(0, 0), "setup: the main weapon, now slowing the vehicle by 1.5");
        Assert.IsNull(tank.WeaponAt(0, 1), "a second one would slow it more than it adds too, so the slot stays empty");
    }

    [TestMethod]
    public void TheArmoryAndTheResearchScreenShowTheNewPieces()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.PieceStatRows(Piece("Scope"), (label, value) => rows.Add(label, value));
            Assert.AreEqual("+25%", rows[GameText.ItemHitChance], "the Armory shows the Scope's hit chance");
            rows.Clear();
            screen.PieceStatRows(Piece("Jump Jets"), (label, value) => rows.Add(label, value));
            Assert.AreEqual(ArmoryScreen.SignedSpeed(Piece("Jump Jets").GroundSpeed), rows[GameText.ItemSpeed], "the Jump Jets' speed, with its sign");
            Assert.IsFalse(rows.ContainsKey(GameText.ItemHitChance), "and no hit chance for a piece without it");
            rows.Clear();
            screen.PieceStatRows(Piece("Stabilizers"), (label, value) => rows.Add(label, value));
            Assert.AreEqual(Localizer.Token(GameText.Yes), rows[GameText.ItemSteadyFire], "the Stabilizers' steady fire");
            Assert.IsFalse(rows.ContainsKey(GameText.ItemSpeed), "and no speed, since they do not slow (3257)");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundGearHitChance), "25"), UnlockItem.GroundGearStats(Piece("Scope")),
                        "the research screen says how much more often the Scope's wearer hits");
        Assert.AreEqual("Its wearer's weapons hit 25% more often, never above a 100% chance.", UnlockItem.GroundGearStats(Piece("Scope")));
        StringAssert.StartsWith(UnlockItem.GroundGearStats(Piece("Stabilizers")), Localizer.Token(GameText.GroundGearStabilized),
                                "and that the Stabilizers steady the aim");
    }
}
