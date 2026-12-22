using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A ground weapon's or piece's GroundMount and a weapon's Hits are letters in any combination: I for soldiers and
/// creatures, V for ground vehicles, A for airborne vehicles and x for all of them (3482, 3484). A body takes only what
/// mounts on its kind and a combat building what mounts on V; a weapon fires only at what it hits, creatures being hit as
/// I and combat buildings as V, and a weapon naming no Hits hits all. A word in place of the letters leaves the item out
/// (3485). The squad strength rating and the AI's picks count a weapon only against what it hits, the share of the enemy
/// vehicles its fights met that fly weighing its hits against vehicles (3483). A body no technology unlocks is a
/// creature (3485).
/// </summary>
[TestClass]
public class GroundMountTests : StarDriveTest
{
    const string Gun = "TEST_GMGun";
    const string Plain = "TEST_GMPlain";
    const string Strong = "TEST_GMStrong";
    const string Odd = "TEST_GMOdd";
    const string Piece = "TEST_GMPiece";
    readonly Troop Marine, Tank, Gunship;
    int Planets;

    public GroundMountTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Marine) && ResourceManager.GetTroopTemplate("Spider Tank", out Tank)
                      && ResourceManager.GetTroopTemplate("Federation Gunship", out Gunship) && Gunship.IsAirborne && !Tank.IsAirborne,
                      "setup: a soldier, a ground vehicle and an airborne one");
    }

    [TestCleanup]
    public void RemoveTestItems()
    {
        foreach (string uid in new[] { Gun, Plain, Strong, Odd })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveGroundGearForTesting(Piece);
        ResourceManager.RemoveGroundGearForTesting(Odd);
    }

    static WeaponTemplate NewWeapon(string uid, string mount, string hits, float damage = 10f, float range = 40f)
        => new()
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 50f, FireDelay = 1f,
            GroundEffectiveRange = range / 2f, GroundMaxRange = range, GroundCost = 1f, ProjectileSpeed = 200f,
            GroundMountLetters = mount, HitsLetters = hits,
        };

    static WeaponTemplate Loaded(string uid, string mount, string hits, float damage = 10f, float range = 40f)
    {
        WeaponTemplate w = NewWeapon(uid, mount, hits, damage, range);
        Assert.IsTrue(ResourceManager.AddLoadedGroundWeapon(w), $"setup: {uid} loads");
        return w;
    }

    [TestMethod]
    public void AnItemsMountAndHitsAreLettersInAnyCombination()
    {
        WeaponTemplate w = Loaded(Gun, "vA", "I");
        Assert.AreEqual(GroundMount.Vehicle, w.GroundMount, "vA mounts on ground and airborne vehicles, the letters in either case");
        Assert.AreEqual(GroundMount.Infantry, w.Hits, "and I hits soldiers");
        Assert.IsTrue(GroundFight.TryParseGroundKinds("I, a", out GroundMount spaced) && spaced == (GroundMount.Infantry | GroundMount.Airborne),
                      "spaces and commas between the letters are let be");
        WeaponTemplate any = Loaded(Plain, "x", null);
        Assert.IsTrue(any.GroundMount == GroundMount.Any && any.Hits == GroundMount.Any, "x is all, and a weapon naming no Hits hits all");
        Assert.IsFalse(ResourceManager.AddLoadedGroundWeapon(NewWeapon(Odd, "Vehicle", null)), "a word in place of the letters leaves it out (3485)");
        Assert.IsNull(ResourceManager.GetGroundWeaponOrNull(Odd));
        WeaponTemplate badHits = Loaded(Strong, "I", "Q");
        Assert.AreEqual(GroundMount.Any, badHits.Hits, "a Hits that is no letters keeps the weapon, hitting all");

        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = Piece, GroundMountLetters = "A" }), "a piece with letters loads");
        Assert.AreEqual(GroundMount.Airborne, ResourceManager.GetGroundGearOrNull(Piece).GroundMount);
        Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = Odd, GroundMountLetters = "Infantry" }),
                       "and one with a word is left out");
    }

    [TestMethod]
    public void ABodyTakesWhatMountsOnItsKindAndACombatBuildingWhatMountsOnV()
    {
        WeaponTemplate air = Loaded(Gun, "A", null);
        Assert.IsTrue(ResourceManager.GroundWeaponFits(Gunship, air) && !ResourceManager.GroundWeaponFits(Tank, air)
                      && !ResourceManager.GroundWeaponFits(Marine, air), "A mounts on airborne vehicles only");
        WeaponTemplate soldiersAndTanks = Loaded(Plain, "IV", null);
        Assert.IsTrue(ResourceManager.GroundWeaponFits(Marine, soldiersAndTanks) && ResourceManager.GroundWeaponFits(Tank, soldiersAndTanks)
                      && !ResourceManager.GroundWeaponFits(Gunship, soldiersAndTanks), "IV on soldiers and ground vehicles");
        Assert.IsTrue(Empire.FitsBuildings(soldiersAndTanks) && !Empire.FitsBuildings(air), "a combat building takes what mounts on V (3485)");

        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = Piece, GroundMountLetters = "A" }), "setup: a piece for airborne vehicles");
        GroundGear piece = ResourceManager.GetGroundGearOrNull(Piece);
        Assert.IsTrue(piece.Fits(Gunship) && !piece.Fits(Tank) && !piece.Fits(Marine), "pieces mount by their letters too (3484)");
    }

    [TestMethod]
    public void AWeaponFiresOnlyAtWhatItHits()
    {
        WeaponTemplate soldiers = Loaded(Gun, "x", "I");
        WeaponTemplate tanks = Loaded(Plain, "x", "V");
        WeaponTemplate air = Loaded(Strong, "x", "A");
        Troop marines = ResourceManager.CreateTroop("Space Marine", Enemy);
        Troop skeletons = ResourceManager.CreateTroop("Skeleton", Enemy);
        Troop spiders = ResourceManager.CreateTroop("Spider Tank", Enemy);
        Troop gunships = ResourceManager.CreateTroop("Federation Gunship", Enemy);
        Assert.IsTrue(GroundFight.CanHit(soldiers, null, marines) && GroundFight.CanHit(soldiers, null, skeletons)
                      && !GroundFight.CanHit(soldiers, null, spiders) && !GroundFight.CanHit(soldiers, null, gunships),
                      "I hits soldiers and creatures (3485)");
        Assert.IsTrue(GroundFight.CanHit(tanks, null, spiders) && !GroundFight.CanHit(tanks, null, marines) && !GroundFight.CanHit(tanks, null, gunships),
                      "V ground vehicles");
        Assert.IsTrue(GroundFight.CanHit(air, null, gunships) && !GroundFight.CanHit(air, null, spiders) && !GroundFight.CanHit(air, null, marines),
                      "A airborne ones");

        Assert.IsFalse(GoesForTheCombatBuilding(Gun), "a weapon that hits only soldiers leaves the combat building alone");
        Assert.IsTrue(GoesForTheCombatBuilding(Plain), "one that hits V goes for it, a combat building being hit as V (3485)");
    }

    bool GoesForTheCombatBuilding(string weapon)
    {
        Planet p = AddHomeWorldToEmpire(new Vector2(400_000 + 200_000 * ++Planets), Player);
        foreach (Troop t in p.Troops.GetTroopsOf(Player).ToArray())
            p.Troops.TryRemoveTroop(t, quiet: true);
        OnlyArmedBuilding(p);
        SetWar(Player, Enemy, true);
        Troop marines = ResourceManager.CreateTroop("Space Marine", Enemy);
        p.AddTroop(marines);
        Deploy(marines);
        Assert.IsTrue(p.Troops.Contains(marines), "setup: the invaders landed");
        foreach (TroopUnit unit in marines.Units)
        {
            unit.Weapon = weapon;
            unit.HP = 1_000_000f;
        }
        for (int i = 0; i < 10; ++i)
            GroundFight.Update(p, 0.02f);
        return marines.Units.Any(u => u.TargetBuilding != null);
    }

    [TestMethod]
    public void ASquadsRatingCountsAWeaponOnlyAgainstWhatItHits()
    {
        WeaponTemplate w = Loaded(Gun, "x", null, damage: 20f);
        Troop spiders = ResourceManager.CreateTroop("Spider Tank", Player);
        foreach (TroopUnit unit in spiders.Units)
            unit.Weapon = Gun;
        float Rating(GroundMount hits, float airShare, bool vehicles)
        {
            w.Hits = hits;
            spiders.StrengthsFor(Player, new ArmorAndResist(0f, 0f, airShare), out float vsSoldiers, out float vsVehicles);
            return vehicles ? vsVehicles : vsSoldiers;
        }
        float all = Rating(GroundMount.Any, 0.5f, vehicles: true);
        Assert.IsTrue(all > 0f && Rating(GroundMount.Any, 0.5f, vehicles: false) > 0f, "setup: a weapon that hits all counts against both");
        AssertEqual(0f, Rating(GroundMount.Vehicle, 0f, vehicles: false), "one that hits no soldiers adds nothing against them");
        AssertEqual(0.001f, all * (float)System.Math.Sqrt(0.5), Rating(GroundMount.GroundVehicle, 0.5f, vehicles: true),
                    "against vehicles one counts for the share it hits: the half of them on the ground (3483)");
        AssertEqual(0f, Rating(GroundMount.GroundVehicle, 1f, vehicles: true), "nothing when every vehicle met flies");
        AssertEqual(0.001f, all, Rating(GroundMount.Airborne, 1f, vehicles: true), "while one that hits airborne vehicles counts in full");
        w.GroundMaxRange = 5f;
        w.GroundEffectiveRange = 3f;
        AssertEqual(0f, Rating(GroundMount.Airborne, 1f, vehicles: true), "unless it cannot reach them from the ground (3287)");
    }

    [TestMethod]
    public void TheAIsSoldiersCarryOnlyAWeaponThatHitsSoldiers()
    {
        Loaded(Strong, "I", "V", damage: 100_000f);
        Loaded(Plain, "I", "x", damage: 1000f);
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.UnlockEmpireGroundWeapon(Plain);
        Assert.AreEqual(Plain, Enemy.AutomaticTroopDesign("Space Marine").WeaponOf(0),
                        "its main teams carry the weapon that hits soldiers, not the stronger one that cannot (3483)");
    }

    [TestMethod]
    public void TheAIsHeavyTeamsCarryOnlyAWeaponThatHitsBuildings()
    {
        Loaded(Strong, "I", "A", damage: 100_000f).GroundTarget = GroundTarget.Buildings;
        Loaded(Plain, "I", "x", damage: 1000f).GroundTarget = GroundTarget.Buildings;
        SetWar(Enemy, Player, true);
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Strong);
        Enemy.UnlockEmpireGroundWeapon(Plain);
        Enemy.NoteGroundForceMet(Player, MetGroundForce.Vehicles, 0f, 0f, airborne: true);
        Enemy.UpdateHeavyTeams();
        Enemy.SetHeavyTeamsForTesting(1);
        Assert.AreEqual(1f, Enemy.EnemyAirShare, "setup: every enemy vehicle met flies");
        TroopDesign design = Enemy.AutomaticTroopDesign("Space Marine");
        Assert.IsTrue(design.Carries(Plain), "setup: its teams carry the weapon that hits all");
        Assert.IsFalse(design.Carries(Strong),
                       "and its heavy team never the stronger one that hits only airborne vehicles, which cannot hit a combat building");
    }

    [TestMethod]
    public void ABodyNoTechnologyUnlocksIsACreature()
    {
        foreach (string creature in new[] { "Skeleton", "Antlion", "Wyvern" })
            Assert.IsTrue(ResourceManager.GetTroopTemplate(creature).IsCreature && ResourceManager.PremadeTroopDesign(creature).IsCreature,
                          $"{creature}: no technology unlocks it, so it and its design are a creature's (3485)");
        foreach (string body in new[] { "Space Marine", "Spider Tank", "Federation Gunship" })
            Assert.IsFalse(ResourceManager.GetTroopTemplate(body).IsCreature, $"{body}: a technology unlocks it");
    }
}
