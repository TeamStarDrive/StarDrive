using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Utils;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A target's speed comes off every shot's hit chance, whether it moves or not: it is taking evasive action (3490). The
/// speed comes off the weapon's own chance, before a piece's hit chance bonus, the falloff with distance and the
/// moving-fire penalty (3492); a guided weapon loses nothing, and neither does a shot at a target within melee range,
/// 5 (3490, 3493). A chance under 1% is 1%, and such a shot is never a critical hit (3491, 3495). Airborne units have no
/// miss of their own any more (3493). The squad strength rating counts a squad's speed as evasion against a reference
/// shot of 50%, and each weapon's chance against a reference target's speed, 5 for soldiers and 10 for vehicles; the
/// AI's weapon, building and piece picks count both (3494). A beam that hit and swings onto a new target lands there at
/// the share of its chance that target's speed leaves, and ends if it misses (3498).
/// </summary>
[TestClass]
public class HitChanceSpeedTests : StarDriveTest
{
    const string Gun = "TEST_HCSGun";
    const string Sure = "TEST_HCSSure";
    const string Rare = "TEST_HCSRare";
    const string Shield = "TEST_HCSShield";
    const string Jets = "TEST_HCSJets";
    readonly Troop Tank, Marine;
    readonly float TankSpeed, MarineSpeed;
    readonly int MarineGearSlots;
    int Planets;

    public HitChanceSpeedTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Tank) && ResourceManager.GetTroopTemplate("Space Marine", out Marine),
                      "setup: the Spider Tank and the Space Marine");
        TankSpeed = Tank.UnitSpeed;
        MarineSpeed = Marine.UnitSpeed;
        MarineGearSlots = Marine.GearSlots;
    }

    [TestCleanup]
    public void Restore()
    {
        Tank.UnitSpeed = TankSpeed;
        Marine.UnitSpeed = MarineSpeed;
        Marine.GearSlots = MarineGearSlots;
        foreach (string uid in new[] { Gun, Sure, Rare })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveGroundGearForTesting(Shield);
        ResourceManager.RemoveGroundGearForTesting(Jets);
    }

    static WeaponTemplate AddWeapon(string uid, float hitChance, float damage, bool guided = false, float crit = 0f,
                                    int projectiles = 1, float delay = 1f, GroundMount mount = GroundMount.Any)
    {
        var w = new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hitChance, CritChance = crit,
            FireDelay = delay, ProjectileCount = projectiles, ProjectileSpeed = 100f, GroundEffectiveRange = 100f, GroundMaxRange = 200f,
            GroundTarget = GroundTarget.Any, GroundMount = mount, GroundCost = 1f, Tag_Guided = guided,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    static void Unarmed(Troop squad)
    {
        foreach (TroopUnit unit in squad.Units)
        {
            unit.Weapon = null;
            for (int s = 1; s < unit.WeaponSlots; ++s)
                unit.MoreWeapons[s - 1] = null;
            TakeOffPieces(unit);
        }
    }

    [TestMethod]
    public void AShotLosesItsTargetsSpeedFromTheWeaponsOwnChanceUnlessGuidedOrInMelee()
    {
        Tank.UnitSpeed = 20f;
        Planet p = AddHomeWorldToEmpire(new Vector2(400_000 + 200_000 * ++Planets), Player);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Enemy);
        p.AddTroop(tanks);
        Unarmed(tanks);
        TroopUnit target = tanks.Units[0];
        AssertEqual(0.001f, 20f, GroundFight.TargetSpeed(p, target, 50f), "setup: the tank's speed counts against a shot from 50 away");
        AssertEqual(0f, GroundFight.TargetSpeed(p, target, GroundFight.MeleeRange), "but not against one from within melee range (3490)");

        WeaponTemplate gun = AddWeapon(Gun, hitChance: 60f, damage: 1f);
        AssertEqual(0.001f, 40f, GroundFight.HitChanceWith(gun, 0f, 20f), "60% less its speed of 20 hits 40% of the time");
        AssertEqual(0.001f, 50f, GroundFight.HitChanceWith(gun, 0.25f, 20f), "and a Scope's 25% adds to what is left, 50% (3492)");
        AssertEqual(0.001f, 40f * GroundFight.MaxRangeHitShare, GroundFight.HitChanceAt(gun, gun.GroundMaxRange, 0f, 20f),
                    "before the falloff with distance");
        gun.Tag_Guided = true;
        AssertEqual(0.001f, 60f, GroundFight.HitChanceWith(gun, 0f, 20f), "a guided weapon loses nothing (3493)");
    }

    (int shots, int hits, int crits) Volley(float hitChance, float crit, float targetSpeed, bool guided = false)
    {
        Tank.UnitSpeed = targetSpeed;
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        AddWeapon(Gun, hitChance, damage: 0.001f, guided: guided, crit: crit, projectiles: 200, delay: 100f);
        Planet p = AddHomeWorldToEmpire(new Vector2(400_000 + 200_000 * ++Planets), Player);
        DisarmBuildings(p);
        Troop soldiers = ResourceManager.CreateTroop("Space Marine", Enemy);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        p.AddTroop(soldiers);
        p.AddTroop(tanks);
        Assert.IsTrue(p.Troops.Contains(soldiers) && p.Troops.Contains(tanks), "setup: both on the planet");
        Unarmed(tanks);
        soldiers.UnitSpeed = 0f;
        foreach (TroopUnit unit in soldiers.Units)
        {
            unit.X = 60f;
            unit.Y = 30f;
            unit.Weapon = Gun;
            unit.Cooldown = 0f;
            TakeOffPieces(unit);
        }
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.X = 110f;
            unit.Y = 30f;
            unit.HP = 1_000_000f;
        }
        GroundShotInFlight[] volley = new GroundShotInFlight[0];
        for (int i = 0; i < 20 && volley.Length < 2000; ++i)
        {
            GroundFight.Update(p, 0.02f);
            volley = p.Troops.Field.ShotsInFlight?.Where(s => s.ShooterTroop == soldiers).ToArray() ?? volley;
        }
        Assert.IsTrue(volley.Length >= 2000, $"setup: the soldiers fire a volley at the tanks: {volley.Length} shots");
        return (volley.Length, volley.Count(s => s.Hit), volley.Count(s => s.Critical));
    }

    [TestMethod]
    public void InAFightAShotHitsAtItsChanceLessItsTargetsSpeed()
    {
        (int shots, int hits, _) = Volley(hitChance: 100f, crit: 0f, targetSpeed: 30f);
        Assert.AreEqual(0.7, hits / (double)shots, 0.04, "a 100% weapon hits a tank of speed 30, 50 away, 70% of the time (3490)");
        (shots, hits, _) = Volley(hitChance: 100f, crit: 0f, targetSpeed: 30f, guided: true);
        AssertEqual(shots, hits, "a guided one every time");
    }

    [TestMethod]
    public void AChanceUnderOnePercentIsOnePercentAndNeverACriticalHit()
    {
        (int shots, int hits, int crits) = Volley(hitChance: 10f, crit: 100f, targetSpeed: 30f);
        Assert.IsTrue(hits > 0, "a 10% weapon at a target of speed 30 still hits now and then (3491)");
        Assert.AreEqual(0.01, hits / (double)shots, 0.01, "1% of the time (3495)");
        AssertEqual(0, crits, "and never critically, though every hit of its would be critical");
        AssertEqual(0.001f, 1f, GroundFight.AtLeastLeastChance(0.5f, out bool raised), "half a percent is raised to 1% too, not only 0 or below (3495)");
        Assert.IsTrue(raised, "so it cannot be critical");
        (_, hits, crits) = Volley(hitChance: 50f, crit: 100f, targetSpeed: 30f);
        Assert.IsTrue(hits > 0 && crits == hits, "setup: a chance left above 1% keeps its critical hits");
    }

    [TestMethod]
    public void ABeamSwingingOntoANewTargetLandsAtTheShareOfItsChanceThatTargetsSpeedLeaves()
    {
        Tank.UnitSpeed = 20f;
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Enemy);
        Unarmed(tanks);
        TroopUnit target = tanks.Units[0];
        WeaponTemplate beam = AddWeapon(Gun, hitChance: 50f, damage: 1f);
        var random = new SeededRandom(5);
        const int Tries = 4000;
        int lands = 0, near = 0, guided = 0;
        for (int i = 0; i < Tries; ++i)
        {
            if (GroundFight.SwingLands(beam, tanks, target, 50f, random)) ++lands;
            if (GroundFight.SwingLands(beam, tanks, target, GroundFight.MeleeRange, random)) ++near;
        }
        beam.Tag_Guided = true;
        for (int i = 0; i < Tries; ++i)
            if (GroundFight.SwingLands(beam, tanks, target, 50f, random)) ++guided;
        Assert.AreEqual(0.6, lands / (double)Tries, 0.04, "a 50% beam swinging onto a target of speed 20 lands there 30 times in 50 (3498)");
        AssertEqual(Tries, near, "always on one within melee range");
        AssertEqual(Tries, guided, "and always for a guided beam");
    }

    [TestMethod]
    public void ASquadsRatingCountsItsSpeedAsEvasionAndEachWeaponsChanceAgainstAReferenceSpeed()
    {
        float still = Troop.StrengthOf(100f, 4f, 0f, vehicle: false);
        AssertEqual(0.001f, still * (float)System.Math.Sqrt(50.0 / 40.0), Troop.StrengthOf(100f, 4f, 0f, vehicle: false, speed: 10f),
                    "a squad at speed 10 lasts as if a reference 50% shot hit it at 40% (3494)");

        WeaponTemplate gun = AddWeapon(Gun, hitChance: 20f, damage: 10f);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        Unarmed(tanks);
        foreach (TroopUnit unit in tanks.Units)
            unit.Weapon = Gun;
        RatedForce formula = tanks.FormulaStrengthsFor(Player);
        float soft = formula.VsSoldiers, hard = formula.VsVehicles;
        Assert.IsTrue(soft > 0f && hard > 0f, "setup: the gun counts against both");
        AssertEqual(0.001f, (float)System.Math.Sqrt(15.0 / 10.0), soft / hard,
                    "a 20% weapon doing the same soft and hard damage counts at 15% against soldiers, their reference speed being 5, "
                    + "and at 10% against vehicles, theirs being 10");
    }

    [TestMethod]
    public void TheAIsPicksCountAWeaponsChanceAgainstAMovingTarget()
    {
        AddWeapon(Sure, hitChance: 100f, damage: 10f, mount: GroundMount.Infantry).GroundTarget = GroundTarget.Units;
        AddWeapon(Rare, hitChance: 15f, damage: 70f, mount: GroundMount.Infantry).GroundTarget = GroundTarget.Units;
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Sure);
        Enemy.UnlockEmpireGroundWeapon(Rare);
        Assert.AreEqual(Sure, Enemy.ReferenceTroopDesign("Space Marine").WeaponOf(0),
                        "the sure weapon, 9.5 a second at 95% against a soldier of speed 5, over the rare one's 7 at 10%, though it does more still");

        ResourceManager.RemoveGroundWeaponForTesting(Sure);
        ResourceManager.RemoveGroundWeaponForTesting(Rare);
        AddWeapon(Sure, hitChance: 100f, damage: 10f, mount: GroundMount.GroundVehicle);
        AddWeapon(Rare, hitChance: 15f, damage: 70f, mount: GroundMount.GroundVehicle);
        Player.UnlockEmpireGroundWeapon(Sure);
        Player.UnlockEmpireGroundWeapon(Rare);
        Assert.AreEqual(Sure, Player.AutomaticBuildingWeapon(1).UID, "and so does Infantry automatic in a combat building's slot");
    }

    [TestMethod]
    public void TheAIsDesignCountsTheEvasionAPiecesSpeedGivesIt()
    {
        Marine.GearSlots = 1;
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Shield, GroundMount = GroundMount.Infantry, ShieldPowerMax = 5f, ShieldRechargeDelay = 4f, GroundCost = 1f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear { UID = Jets, GroundMount = GroundMount.Infantry, GroundSpeed = 20f, GroundCost = 1f });
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundGear(Shield);
        Enemy.UnlockEmpireGroundGear(Jets);
        TroopDesign design = Enemy.ReferenceTroopDesign("Space Marine");
        Assert.IsTrue(WearsPiece(design, 0, Jets) && !WearsPiece(design, 0, Shield),
                      "in its one slot a soldier wears the jets that make him hard to hit, not the small shield (3494)");
    }
}
