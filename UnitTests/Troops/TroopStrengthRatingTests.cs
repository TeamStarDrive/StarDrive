using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// The tests pin a Space Marine at 10 HP, so a squad of twelve has 120; every soldier fires at his weapon's own rate
/// (3471). A troop's Strength is a combat rating from its living units' HP and their weapons' damage per second, armor
/// weighed against a reference shot: 10 for the reference squad, times the root of its HP and damage over the
/// reference squad's, so it grows with the root of its HP. It
/// rises with better weapons and levels and falls with wounds and deaths; a squad without weapons rates 0 but lives
/// while it has HP. A landing injury comes as 10 HP a point. A weapon's GroundTarget makes it fire at a building
/// while one stands, or at units while any are on the field; without one a unit on the move goes for the nearer, and
/// one that cannot move picks at random among those in its reach. A rating is always finite:
/// a broken weapon with no fire delay fires at the fastest rate, and a boarding round with such a squad ends.
/// </summary>
[TestClass]
public class TroopStrengthRatingTests : StarDriveTest
{
    const string Gun = "TEST_TargetGun";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;

    public TroopStrengthRatingTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.data.Traits.GroundCombatModifier = 0f;
        Enemy.data.Traits.GroundCombatModifier = 0f;
        MarineType = ResourceManager.GetTroopTemplate("Space Marine");
        MarineHP = MarineType.UnitHP;
        MarineType.UnitHP = 10f;
        FreshMarines = Marines(Player).ActualStrengthMax;
    }

    readonly Troop MarineType;
    readonly float MarineHP;
    readonly float FreshMarines;

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        MarineType.UnitHP = MarineHP;
    }

    static void AddGun(GroundTarget target)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = 1f, GroundDamageHard = 1f, HitChance = 0f, FireDelay = 1f, GroundEffectiveRange = 100f, GroundMaxRange = 200f,
            GroundTarget = target,
        });
    }

    static void Arm(Troop troop, string weapon)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.Weapon = weapon;
            unit.Cooldown = 0f;
        }
    }

    static Troop Marines(Empire owner)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign("Space Marine"), owner, out Troop troop),
                      "setup: Space Marines with their standard rifles");
        return troop;
    }

    Troop Place(Empire owner)
    {
        Troop troop = Marines(owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: the troop of {owner.Name} is on the planet");
        return troop;
    }

    static void HoldBuildingFire(Building b)
    {
        b.EnsureGroundSlotState(b.GroundSlots);
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 1000f;
    }

    bool Tick() => GroundFight.Update(Homeworld, 0.02f);

    [TestMethod]
    public void AFreshSquadRatesAsItsTemplateAndItsRatingGrowsWithTheRootOfItsHP()
    {
        Troop marines = Marines(Player);

        AssertEqual(12, marines.Units.Count, "a Space Marines squad has twelve soldiers");
        AssertEqual(0.001f, 120f, marines.HP, "of 10 HP each");
        AssertEqual(0.001f, FreshMarines, marines.Strength, "a fresh squad rates its max");
        AssertEqual(0.001f, FreshMarines, ResourceManager.GetTroopTemplate("Space Marine").Strength, "its template rates the same");

        MarineType.UnitHP = 40f;
        AssertEqual(0.001f, FreshMarines * 2f, Marines(Player).ActualStrengthMax, "four times the HP rates twice as high");
    }

    [TestMethod]
    public void StrengthRisesWithABetterRifleWithLevelsAndWithDamageTechnologies()
    {
        Troop basic = Marines(Player);
        Troop polaron = Marines(Player);
        Arm(polaron, "Polaron Rifle");
        Assert.IsTrue(polaron.Strength > basic.Strength + 1f,
                      $"a better rifle rates higher: {polaron.Strength} against {basic.Strength}");

        Troop veteran = Marines(Player);
        veteran.Level = 5;
        IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull("Basic Rifle");
        float steadier = GroundFight.AimFactor(rifle, rifle, false, Troop.DefaultUnitSpeed, 5, false);
        Assert.IsTrue(steadier > 1f, "setup: a squad at level 5 loses less of its aim on the move (3230)");
        AssertEqual(0.001f, 1.25f * FreshMarines * (float)Math.Sqrt(steadier), veteran.ActualStrengthMax,
                    "level 5 adds 25% to HP and damage, so 25% to the rating, and its steadier aim a little more (3251)");

        int before = Player.GetTypicalTroopStrength();
        Player.data.WeaponTags[WeaponTag.Kinetic].Damage += 1f;
        Assert.IsTrue(Player.GetTypicalTroopStrength() > before, "a damage technology raises the empire's typical troop");
        Assert.IsTrue(basic.Strength > FreshMarines + 0.1f, "and its squads' strength");
    }

    [TestMethod]
    public void StrengthFallsWithWoundsAndDeathsAndHealingRaisesIt()
    {
        Troop marines = Marines(Player);

        marines.DamageUnits(5f);
        AssertEqual(0.001f, FreshMarines * (float)Math.Sqrt(115.0 / 120.0), marines.Strength, "a wound of 5 of 120 HP, every soldier still firing");

        marines.HealTroop(0.25f);
        AssertEqual(0.001f, 117.5f, marines.HP, "a quarter of a strength point of healing is 2.5 HP on the wounded soldier");

        marines.DamageUnits(57.5f);
        AssertEqual(6, marines.LivingUnits, "setup: six soldiers fell");
        AssertEqual(0.001f, FreshMarines * 0.5f, marines.Strength, "six soldiers with 60 HP fire half as much: sqrt(0.5 x 0.5)");

        marines.HealTroop(2f);
        AssertEqual(8, marines.LivingUnits, "two strength points of healing, 20 HP, bring two soldiers back");
        Assert.IsTrue(marines.Strength > FreshMarines * 0.5f, "and raises the strength");
    }

    [TestMethod]
    public void ASquadWithoutWeaponsRatesZeroButLivesWhileItHasHP()
    {
        DisarmBuildings(Homeworld);
        Troop ours = Place(Player);
        Troop theirs = Place(Enemy);
        Arm(ours, null);
        Arm(theirs, null);
        AssertEqual(0f, ours.Strength, "no weapon, no fighting value");
        Assert.IsFalse(ours.IsDead, "but its units are alive");

        Assert.IsTrue(Tick(), "setup: the planet has a fight");

        Assert.IsTrue(Homeworld.Troops.Contains(ours) && Homeworld.Troops.Contains(theirs),
                      "squads without weapons stay on the planet while they have HP");
    }

    [TestMethod]
    public void ALandingInjuryTakesTenHPForEachPoint()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        foreach (Building b in theirs.Buildings)
            b.InvadeInjurePoints = 0;
        theirs.Buildings[0].InvadeInjurePoints = 1;
        theirs.UpdatePlanetStatsByRecalculation();
        Troop marines = Marines(Player);

        Assert.IsTrue(marines.TryLandTroop(theirs), "setup: the troop lands");

        AssertEqual(0.001f, 110f, marines.HP, "an injury of 1 point takes 10 HP");
    }

    [TestMethod]
    public void ArmorCountsAgainstAReferenceShotOfItsWearersKindAndAThickerArmorLetsOnlyCriticalHitsThrough()
    {
        float hp = Troop.ReferenceSquadHP, dps = Troop.ReferenceSquadDPS;
        AssertEqual(0.001f, Troop.ReferenceSquadStrength, Troop.StrengthOf(hp, dps, 0f, vehicle: false), "setup: the reference squad");
        float soft = Troop.ReferenceSoftShot, hard = Troop.ReferenceHardShot, crit = Troop.ReferenceCritChance;
        AssertEqual(0.001f, 10f * (float)Math.Sqrt(soft / ((soft - 2f) * (1f - crit) + soft * crit)), Troop.StrengthOf(hp, dps, 2f, vehicle: false),
                    "a soldier's armor of 2 counts against the reference rifle shot: what passes it, and the critical hits that skip it (3464, 3465)");
        AssertEqual(0.001f, 10f * (float)Math.Sqrt(hard / ((hard - 2f) * (1f - crit) + hard * crit)), Troop.StrengthOf(hp, dps, 2f, vehicle: true),
                    "a vehicle's against the reference cannon shot");
        AssertEqual(0.001f, 10f * (float)Math.Sqrt(1f / crit), Troop.StrengthOf(hp, dps, soft + 5f, vehicle: false),
                    "armor thicker than the shot deflects it, so only its critical hits get through");
    }

    [TestMethod]
    public void AWeaponThatPrefersBuildingsFiresAtTheBuildingWhileItStands()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop defenders = Place(Player);
        Troop raiders = Place(Enemy);
        Deploy(raiders);
        Arm(defenders, null);
        AddGun(GroundTarget.Buildings);
        Arm(raiders, Gun);
        HoldBuildingFire(b);

        Assert.IsTrue(Tick(), "setup: the planet has a fight");

        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == b), "every unit fires at the building, though defenders stand there");
    }

    [TestMethod]
    public void AWeaponThatPrefersUnitsFiresAtUnitsWhileAnyAreThereThenAtTheBuilding()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop defenders = Place(Player);
        Troop raiders = Place(Enemy);
        Deploy(raiders);
        Arm(defenders, null);
        AddGun(GroundTarget.Units);
        Arm(raiders, Gun);
        HoldBuildingFire(b);

        for (int i = 0; i < 20; ++i)
        {
            foreach (TroopUnit unit in raiders.Units)
                unit.ClearTarget();
            Tick();
            Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == null && defenders.Units.ContainsRef(u.Target)),
                          "every unit fires at a defender while any stands on the field");
        }

        defenders.DamageUnits(float.MaxValue);
        Tick();
        Assert.IsFalse(Homeworld.Troops.Contains(defenders), "setup: the defenders are gone");
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == b), "then at the building");
    }

    [TestMethod]
    public void AUnitsWeaponOnTheBuildingTurnsToAUnitThatComesIn()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop raiders = Place(Enemy);
        Deploy(raiders);
        AddGun(GroundTarget.Units);
        Arm(raiders, Gun);
        HoldBuildingFire(b);
        Tick();
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == b), "setup: with no unit there they fire at the building");

        Troop defenders = Place(Player);
        Arm(defenders, null);
        Tick();

        Assert.IsTrue(raiders.Units.All(u => defenders.Units.ContainsRef(u.Target)), "they turn to the defenders who came in");
    }

    [TestMethod]
    public void OnTheMoveAWeaponWithNoPreferenceGoesForTheNearerOfABuildingAndAnEnemy()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop defenders = Place(Player);
        Troop raiders = Place(Enemy);
        Arm(defenders, null);
        AddGun(GroundTarget.Any);
        Arm(raiders, Gun);
        HoldBuildingFire(b);

        Deploy(raiders, b.FieldX - GroundFight.BuildingRadius - 10f, b.FieldY);
        Deploy(defenders, 60f, b.FieldY);
        Tick();
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == b), "the building 10 away before the defenders far behind");

        foreach (TroopUnit unit in raiders.Units)
            unit.ClearTarget();
        Deploy(raiders, 70f, b.FieldY);
        Tick();
        Assert.IsTrue(raiders.Units.All(u => u.TargetBuilding == null && defenders.Units.ContainsRef(u.Target)),
                      "the defenders 10 away before the building far ahead");
    }

    [TestMethod]
    public void StandingAWeaponWithNoPreferencePicksAtRandomAmongTheBuildingAndTheUnitsInItsReach()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Troop defenders = Place(Player);
        Troop raiders = Place(Enemy);
        Arm(defenders, null);
        AddGun(GroundTarget.Any);
        Arm(raiders, Gun);
        HoldBuildingFire(b);
        raiders.UnitSpeed = 0f;
        Deploy(raiders, b.FieldX - GroundFight.BuildingRadius - 40f, b.FieldY);
        Deploy(defenders, b.FieldX - GroundFight.BuildingRadius - 80f, b.FieldY);

        int atBuilding = 0, atUnits = 0;
        for (int i = 0; i < 1340; ++i)
        {
            foreach (TroopUnit unit in raiders.Units)
                unit.ClearTarget();
            Tick();
            atBuilding += raiders.Units.Count(u => u.TargetBuilding != null);
            atUnits += raiders.Units.Count(u => u.Target != null);
        }

        int picks = atBuilding + atUnits;
        int choices = defenders.Units.Count + 1;
        float expected = 1f / choices;
        float spread = 4.5f * MathF.Sqrt(expected * (1f - expected) / picks);
        Assert.IsTrue(Math.Abs(atBuilding / (float)picks - expected) < spread,
                      $"the building is picked about once in {choices}, weighing as much as one of the {choices - 1} soldiers in reach: building {atBuilding}, units {atUnits}");
    }

    static void AddBrokenGun(float damage)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 50f, FireDelay = 0f, GroundEffectiveRange = 20f, GroundMaxRange = 40f,
        });
    }

    [TestMethod]
    public void ARatingIsAlwaysFinite()
    {
        AddBrokenGun(damage: 5f);
        Troop marines = Marines(Player);
        Arm(marines, Gun);
        Assert.IsTrue(ResourceManager.GetGroundWeaponOrNull(Gun).FireDelay > 0f, "setup: a weapon with no fire delay fires at the fastest rate");
        Assert.IsTrue(float.IsFinite(marines.Strength), $"so its squad's rating is finite: {marines.Strength}");

        AssertEqual(0f, Troop.StrengthOf(100f, float.PositiveInfinity, 0f, vehicle: false), "an endless damage per second rates 0");
        AssertEqual(0f, Troop.StrengthOf(100f, float.NaN, 0f, vehicle: false), "and so does one that is not a number");
    }

    [TestMethod]
    public void ABoardingRoundWithASquadWhoseWeaponHasNoFireDelayEnds()
    {
        AddBrokenGun(damage: 5f);
        Ship ship = SpawnShip(Carrier, Player, Vector2.Zero);
        Troop defenders = Marines(Player);
        defenders.LandOnShip(ship);
        Troop boarders = Marines(Enemy);
        Arm(boarders, Gun);
        boarders.LandOnShip(ship);
        Assert.IsTrue(ship.TroopsAreBoardingShip, "setup: the boarders are aboard");

        MethodInfo attack = typeof(Ship).GetMethod("TroopCombatHostilesAttackingTurn", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo defend = typeof(Ship).GetMethod("TroopCombatDefenseTurn", BindingFlags.Instance | BindingFlags.NonPublic);
        var round = Task.Run(() =>
        {
            attack.Invoke(ship, null);
            defend.Invoke(ship, new object[] { 0f });
        });

        Assert.IsTrue(round.Wait(10_000), "a boarding round with the broken weapon ends");
    }

    [TestMethod]
    public void AGroundWeaponThatTakesOver10SecondsToCrossTheBattlefieldIsFlagged()
    {
        Assert.IsTrue(ResourceManager.TakesTooLongToCrossTheBattlefield(new WeaponTemplate { ProjectileSpeed = 19f }),
                      "200 / 19 is over 10 s: no shot crosses the staging area, so the battlefield's 200 count");
        Assert.IsFalse(ResourceManager.TakesTooLongToCrossTheBattlefield(new WeaponTemplate { ProjectileSpeed = 20f }), "10 s is fine");
        Assert.IsFalse(ResourceManager.TakesTooLongToCrossTheBattlefield(new WeaponTemplate { ProjectileSpeed = 0f }), "no speed lands at once");
        Assert.IsFalse(ResourceManager.TakesTooLongToCrossTheBattlefield(ResourceManager.GetGroundWeaponOrNull("Rocket Launcher")),
                       "the slowest vanilla weapon is fine");
    }
}
