using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;

namespace UnitTests.Troops;

/// <summary>
/// A squad's strength rests on its reference fight (3769): the squad and an enemy start 100 apart on a line, each team
/// walking to where it stops and backing away from a nearer enemy that can walk at three quarters of its speed, firing
/// with its falloff and moving penalty, until one side falls or three minutes pass, worked out with average damage and
/// no dice. A hit loses the target's armor unless its armor piercing beats the target's resist or it is critical, and a
/// shield soaks what the shield-pen chance does not let by (3770). A building stands and fires at any distance. The
/// outcome gives a strength ratio by the square law, at most 4 times either way.
/// </summary>
[TestClass]
public class ReferenceFightTests : StarDriveTest
{
    static WeaponTemplate Gun(float damage, float effective, float max, float crit = 0f, float pen = 0f, int piercing = 0)
        => new()
        {
            UID = "TEST_RefGun", Name = "TEST_RefGun", GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 50f, FireDelay = 1f,
            GroundEffectiveRange = effective, GroundMaxRange = max, CritChance = crit, ShieldPenChance = pen, GroundArmorPiercing = piercing,
        };

    static FightSide Side(WeaponTemplate weapon, float speed, float hp = 20f, float armor = 0f, int resist = 0, float shield = 0f,
                          bool building = false, float shieldRate = 0f, float heal = 0f)
    {
        var team = new FightTeam
        {
            Units = building ? 1 : 4, UnitHP = hp, Armor = armor, Resist = resist, Shield = shield, ShieldRate = shieldRate, Heal = heal,
            Speed = speed, Building = building,
            Kind = building ? GroundMount.GroundVehicle : GroundMount.Infantry,
            Weapons = weapon != null ? new IWeaponTemplate[] { weapon } : Empty<IWeaponTemplate>.Array,
        };
        var side = new FightSide { Teams = new[] { team } };
        ReferenceFight.Prepare(side);
        return side;
    }

    static float Dealt(FightSide side, FightSide target)
    {
        ReferenceFight.Run(side, target, out _, out _, out _, out float dealt, out _);
        return dealt;
    }

    [TestMethod]
    public void ASquadThatCannotCloseInFallsWalkingUnderFireAndOneFastEnoughWins()
    {
        FightSide riflemen = Side(Gun(4f, 30f, 60f), speed: 5f);
        ReferenceFight.Run(Side(Gun(10f, 5f, 10f), speed: 5f), riflemen, out float flamers, out float left);
        Assert.IsTrue(flamers == 0f && left > 0.5f,
                      "short-range squads no faster than the enemy backs away walk in under its fire and fall before they get close (3769)");
        ReferenceFight.Run(Side(Gun(10f, 5f, 10f), speed: 20f), riflemen, out float fast, out float riflemenLeft);
        Assert.IsTrue(fast > 0f && riflemenLeft == 0f, "squads fast enough to catch it close in and win with their heavier fire");
    }

    [TestMethod]
    public void ATeamBacksAwayFromANearerEnemyThatCanWalkToTheEndOfItsRoom()
    {
        FightSide riflemen = Side(Gun(4f, 30f, 60f), speed: 5f);
        ReferenceFight.Run(Side(Gun(0f, 5f, 10f), speed: 5f, hp: 1_000_000f), riflemen, out _, out _);
        AssertEqual(0.001f, GroundFight.ReferenceFightDistance + ReferenceFight.Room, riflemen.Teams[0].X,
                    "riflemen keep backing away from a faster closing enemy, firing, until they stand at the end of their room (3769)");
        ReferenceFight.Run(Side(null, speed: 0f, hp: 1_000_000f), riflemen, out _, out _);
        AssertEqual(0.001f, 30f, riflemen.Teams[0].X, "and from one that cannot walk they stop at their weapon's effective range");
    }

    [TestMethod]
    public void AHitLosesTheArmorUnlessItPiercesTheResistOrIsCritical()
    {
        FightSide Armored() => Side(null, speed: 0f, hp: 100_000f, armor: 3f, resist: 1);
        float held = Dealt(Side(Gun(4f, 30f, 60f), speed: 5f), Armored());
        Assert.IsTrue(held > 0f, "setup: 1 of every 4 gets through an armor of 3");
        AssertEqual(0.0001f, held * 4f, Dealt(Side(Gun(4f, 30f, 60f, piercing: 2), speed: 5f), Armored()),
                    "armor piercing 2 beats a resist of 1 and gets all 4 through (3770)");
        AssertEqual(0.0001f, held * 4f, Dealt(Side(Gun(4f, 30f, 60f, crit: 100f), speed: 5f), Armored()),
                    "as does a critical hit");
    }

    [TestMethod]
    public void AShieldSoaksWhatThePenChanceDoesNotLetBy()
    {
        FightSide Shielded() => Side(null, speed: 0f, hp: 100_000f, shield: 200f);
        float soaked = Dealt(Side(Gun(5f, 30f, 60f), speed: 5f), Shielded());
        float bare = Dealt(Side(Gun(5f, 30f, 60f), speed: 5f), Side(null, speed: 0f, hp: 100_000f));
        AssertEqual(0.0001f, bare - 800f / 400_000f, soaked, "the four units' shields of 200 take the first 800 of the damage (3770)");
        AssertEqual(0.0001f, bare, Dealt(Side(Gun(5f, 30f, 60f, pen: 100f), speed: 5f), Shielded()),
                    "while a weapon that always gets past a shield deals it all");
        Assert.IsTrue(Dealt(Side(Gun(5f, 30f, 60f), speed: 5f), Side(null, speed: 0f, hp: 100_000f, shield: 200f, shieldRate: 1f)) < soaked,
                      "and shields that recharge soak more");
    }

    [TestMethod]
    public void KitsHealTheWoundedDuringTheFight()
    {
        ReferenceFight.Run(Side(Gun(5f, 30f, 60f), speed: 5f), Side(null, speed: 0f, hp: 100_000f), out _, out float bare);
        ReferenceFight.Run(Side(Gun(5f, 30f, 60f), speed: 5f), Side(null, speed: 0f, hp: 100_000f, heal: 1f), out _, out float healed);
        Assert.IsTrue(healed > bare, "a squad that heals ends the fight with more of its HP (3769)");
    }

    [TestMethod]
    public void ABuildingFiresAtAnyDistance()
    {
        FightSide building = Side(Gun(5f, 20f, 40f), speed: 0f, hp: 1000f, building: true);
        Assert.IsTrue(Dealt(building, Side(null, speed: 0f)) > 0f, "a building hits an enemy standing 100 away, past its weapon's range");
        AssertEqual(0f, Dealt(Side(Gun(5f, 20f, 40f), speed: 0f), Side(null, speed: 0f)), "where a squad standing still never fires");
    }

    [TestMethod]
    public void TheOutcomeGivesTheSquareLawRatioAtMostFourTimesEitherWay()
    {
        float floor = ReferenceFight.LossFloor;
        AssertEqual(0.0001f, (float)System.Math.Sqrt((1f + floor) / (1f - 0.36f + floor)), ReferenceFight.RatioOf(0.6f, 0f),
                    "winning with 60% left: the root of the enemy's loss over its own, 1 - 0.6 x 0.6, each raised by the floor");
        AssertEqual(0.0001f, 1f / ReferenceFight.RatioOf(0.6f, 0f), ReferenceFight.RatioOf(0f, 0.6f), "and losing to an enemy left with 60% the other way round");
        AssertEqual(0.0001f, 1f, ReferenceFight.RatioOf(1f, 1f), "neither hurt: as strong");
        Assert.IsTrue(ReferenceFight.RatioOf(0.999f, 1f) > 0.9f, "a scratch against an untouched enemy is near even, not a quarter");
        AssertEqual(0.0001f, ReferenceFight.MostRatio, ReferenceFight.RatioOf(1f, 0f), "winning untouched: at most 4 times");
        AssertEqual(0.0001f, 1f / ReferenceFight.MostRatio, ReferenceFight.RatioOf(0f, 1f), "and falling without a scratch at least a quarter");
    }
}
