using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A planet's ground fight keeps a record for the colony screen's Battle tab: from the fight's start, once a second of game
/// time, each side's strength, HP, units alive and squads, the defenders being the owner's side with its allies, and the
/// combat buildings' strength, rated the way a squad's is. A long fight keeps its whole length in 300 samples, the older
/// ones thinned as it goes. The record stays after the fight until the next one starts, is dropped when the planet changes
/// owner (3670), and is not saved, so a fight going on after a load starts a new one (3656-3662).
/// </summary>
[TestClass]
public class GroundFightRecordTests : StarDriveTest
{
    readonly Planet Target;

    public GroundFightRecordTests()
    {
        CreateUniverseAndPlayerEmpire();
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
        DisarmBuildings(Target);
    }

    Troop Place(Empire owner, float x, bool armed = true)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        Target.AddTroop(troop);
        Assert.IsTrue(Target.Troops.Contains(troop), $"setup: a squad of {owner.Name} is on the planet");
        Deploy(troop, x);
        if (!armed)
            foreach (TroopUnit unit in troop.Units)
                unit.Weapon = null;
        return troop;
    }

    void Tick(float dt = 0.25f) => GroundFight.Update(Target, dt);

    GroundFightRecord Record => Target.Troops.Field.Record;

    [TestMethod]
    public void AFightStartsARecordWithEachSidesNumbersAtOnce()
    {
        Troop defender = Place(Enemy, 240f);
        Troop attacker = Place(Player, 55f);
        Tick();

        Assert.IsNotNull(Record, "a fight keeps a record");
        GroundFightSample first = Record.Shown.Samples[0];
        AssertEqual(0f, first.Time, "the first sample is taken as the fight starts");
        AssertEqual(1, first.DefenderSquads, "the owner's squad defends");
        AssertEqual(1, first.AttackerSquads, "the other squad attacks");
        Assert.IsTrue(first.DefenderStrength > 0f && first.AttackerStrength > 0f, "setup: both squads are armed");
        Assert.AreEqual(defender.Strength, first.DefenderStrength, 0.01f, "the defenders' strength is their squads' strength");
        Assert.AreEqual(attacker.HP, first.AttackerHP, 0.01f, "the attackers' HP is their squads' HP");
        AssertEqual(attacker.LivingUnits, first.AttackerUnits, "the attackers' units alive");
        AssertEqual(defender.LivingUnits, first.DefenderUnits, "the defenders' units alive");
    }

    [TestMethod]
    public void TheRecordTakesASampleEverySecond()
    {
        Place(Enemy, 240f, armed: false);
        Place(Player, 55f, armed: false);
        for (int i = 0; i < 20; ++i)
            Tick();

        GroundFightRecord.Snapshot shown = Record.Shown;
        AssertEqual(6, shown.Count, "five seconds of fight: a sample at its start and one each second");
        for (int i = 0; i < shown.Count; ++i)
            Assert.AreEqual(i, shown.Samples[i].Time, 0.001f, $"sample {i} is taken {i} s into the fight");
    }

    [TestMethod]
    public void ASquadsLostUnitsCountNoMore()
    {
        Place(Enemy, 240f, armed: false);
        Troop attacker = Place(Player, 55f);
        Tick();
        attacker.Units[0].HP = 0f;
        Assert.IsTrue(attacker.LivingUnits < attacker.TotalUnits, "setup: the squad lost a unit");
        for (int i = 0; i < 4; ++i)
            Tick();

        EmpireFightSample e = Record.Shown.Last.Empires[1];
        AssertEqual(attacker.LivingUnits, e.Units, "only its living units count");
        Assert.AreEqual(attacker.HP, e.HP, 0.01f, "its HP is what its units have left");
        Assert.AreEqual(attacker.Strength, e.Strength, 0.01f, "its strength is its living units'");
        Assert.IsTrue(e.Strength < attacker.ActualStrengthMax, "below its full strength");
    }

    [TestMethod]
    public void TheOwnerComesFirstEvenWhenAnAttackerLandedFirst()
    {
        Place(Player, 55f);
        Place(Enemy, 240f);
        Tick();

        AssertEqual(Enemy, Record.Shown.Empires[0], "the owner is the record's first empire");
        AssertEqual(Player, Record.Shown.Empires[1], "then the attacker");
    }

    [TestMethod]
    public void AnAllysSquadCountsWithTheDefenders()
    {
        CreateThirdMajorEmpire();
        Ally(ThirdMajor, Enemy);
        SetWar(ThirdMajor, Player, true);
        Place(Enemy, 240f);
        Place(ThirdMajor, 230f);
        Place(Player, 55f);
        Tick();

        GroundFightSample first = Record.Shown.Samples[0];
        AssertEqual(2, first.DefenderSquads, "the owner's ally defends with it");
        AssertEqual(1, first.AttackerSquads, "the enemy attacks");
    }

    [TestMethod]
    public void EachEmpireKeepsItsOwnNumbers()
    {
        CreateThirdMajorEmpire();
        SetWar(ThirdMajor, Enemy, true);
        SetWar(ThirdMajor, Player, false);
        Troop owners = Place(Enemy, 240f);
        Troop first = Place(Player, 55f);
        Troop second = Place(ThirdMajor, 60f);
        Place(ThirdMajor, 65f);
        for (int i = 0; i < 4; ++i)
            Tick();

        GroundFightRecord.Snapshot shown = Record.Shown;
        AssertEqual(Enemy, shown.Empires[0], "the owner comes first");
        AssertEqual(3, shown.Empires.Length, "each empire fighting there has its own entry");
        GroundFightSample sample = shown.Last;
        for (int i = 0; i < shown.Empires.Length; ++i)
        {
            EmpireFightSample e = sample.Empires[i];
            Empire empire = shown.Empires[i];
            AssertEqual(empire == Enemy, e.Defends, $"{empire.Name} is on its side");
            AssertEqual(empire == ThirdMajor ? 2 : 1, e.Squads, $"{empire.Name}'s squads");
        }
        int third = shown.Empires[1] == ThirdMajor ? 1 : 2;
        Assert.AreEqual(2f * second.Strength, sample.Empires[third].Strength, 0.01f, "an empire's strength is its own squads'");
        Assert.AreEqual(owners.HP, sample.Empires[0].HP, 0.01f, "the owner's HP is its own squads'");
        AssertEqual(first.LivingUnits + 2 * second.LivingUnits, sample.AttackerUnits, "the attackers together");
    }

    [TestMethod]
    public void TheCombatBuildingsCountWithTheirOwnStrength()
    {
        Building b = null;
        foreach (Building armed in Target.Buildings)
            if (b == null && armed.GroundSlots > 0)
                b = armed;
        Assert.IsNotNull(b, "setup: an armed building");
        b.Attackable = true;
        Assert.IsTrue(GroundFight.StandsInFight(b), "setup: it stands in the fight");
        Place(Player, 55f, armed: false);
        Tick();

        GroundFightSample first = Record.Shown.Samples[0];
        AssertEqual(1, first.Buildings, "the combat building standing");
        Assert.IsTrue(first.BuildingStrength > 0f, "an armed combat building has strength");
        Assert.AreEqual(b.GroundStrength(Target), first.BuildingStrength, 0.01f, "the buildings' strength is their rating");
        AssertEqual(0f, first.DefenderStrength, "no squad defends: the buildings' strength stands apart");

        float rated = b.GroundStrength(Target);
        b.GroundHP /= 2f;
        float soft = b.GroundDamagePerSecond(Enemy, hard: false, Target.Level, rated: true);
        float hard = b.GroundDamagePerSecond(Enemy, hard: true, Target.Level, rated: true);
        float formula = b.FormulaGroundStrength(Enemy, Target.Level, fullHealth: false);
        Assert.AreEqual(Troop.StrengthOf(b.GroundHP, (soft + hard) / 2f, b.ActualGroundArmor, vehicle: true), formula, 0.01f,
                        "the formula under a building's rating counts it as a hard target from its HP left, armor and weapons");
        Assert.AreEqual(rated * formula / b.FormulaGroundStrength(Enemy, Target.Level, fullHealth: true), b.GroundStrength(Target), 0.01f,
                        "and gives a wounded building its share of its rating (3772)");

        IWeaponTemplate w = b.GroundWeapon(0, Enemy);
        float share = GroundFight.HitChanceFactor(w, 0f, GroundFight.ReferenceSoldierSpeed)
                    * GroundFight.AimFactor(w, null, keepsRange: false, speed: 0f, level: 0, stabilized: true)
                    * GroundFight.SoldierHitShare(w);
        Assert.AreEqual(b.GroundDamagePerSecond(Enemy, hard: false, Target.Level) * share, soft, 0.01f,
                        "its weapons rate with their hit chance against a moving soldier and their aim standing still, as a squad's do");
    }

    [TestMethod]
    public void TheRecordStaysAfterTheFightUntilTheNextOneStarts()
    {
        Place(Enemy, 240f, armed: false);
        Troop attacker = Place(Player, 55f, armed: false);
        for (int i = 0; i < 8; ++i)
            Tick();
        attacker.KillTroop(Target);
        Tick();

        GroundFightRecord ended = Record;
        Assert.IsFalse(Target.Troops.Field.Fighting, "setup: the fight is over");
        Assert.IsNotNull(ended, "the record stays after the fight");
        Assert.IsTrue(ended.Shown.Ended, "and says the fight is over");
        AssertEqual(0, ended.Shown.Last.AttackerSquads, "its last sample is the fight's end");
        for (int i = 1; i < ended.Shown.Count; ++i)
            Assert.IsTrue(ended.Shown.Samples[i].Time > ended.Shown.Samples[i - 1].Time, $"sample {i} comes after the one before");
        Tick();
        Assert.AreSame(ended, Record, "it stays while there is no fight");

        Place(Player, 55f, armed: false);
        Tick();
        Assert.AreNotSame(ended, Record, "a new fight starts a new record");
        AssertEqual(1, Record.Shown.Count, "with only its own first sample");
        Assert.IsFalse(Record.Shown.Ended, "and goes on");
    }

    [TestMethod]
    public void ALongFightKeepsItsWholeLengthWithinTheLimit()
    {
        Place(Enemy, 240f, armed: false);
        Place(Player, 55f, armed: false);
        for (int i = 0; i < 400; ++i)
            Tick(1f);

        GroundFightRecord.Snapshot shown = Record.Shown;
        Assert.IsTrue(shown.Count <= GroundFightRecord.MostSamples, "no more samples than the limit");
        AssertEqual(0f, shown.Samples[0].Time, "it still starts at the fight's start");
        Assert.AreEqual(400f, shown.Last.Time, Record.SampleInterval, "and reaches the present");
        AssertEqual(2f * GroundFightRecord.FirstInterval, Record.SampleInterval, "thinned once, a sample every 2 s");
        for (int i = 1; i < shown.Count; ++i)
            Assert.AreEqual(2f, shown.Samples[i].Time - shown.Samples[i - 1].Time, 0.01f, $"sample {i} comes 2 s after the one before");
    }

    [TestMethod]
    public void APlanetChangingOwnerDropsItsRecord()
    {
        Place(Enemy, 240f, armed: false);
        Place(Player, 55f, armed: false);
        Tick();
        Assert.IsNotNull(Record, "setup: a record");

        Target.SetOwner(ThirdMajorOrNew());
        Assert.IsNull(Record, "the new owner sees no record of the fight before (3670)");
    }

    [TestMethod]
    public void AFightWithNoRecordAsAfterALoadStartsOne()
    {
        Place(Enemy, 240f, armed: false);
        Place(Player, 55f, armed: false);
        for (int i = 0; i < 8; ++i)
            Tick();
        Target.Troops.Field.Record = null;
        Tick();

        Assert.IsNotNull(Record, "a fight going on with no record starts one");
        AssertEqual(0f, Record.Shown.Samples[0].Time, "from then on");
    }

    Empire ThirdMajorOrNew()
    {
        if (ThirdMajor == null)
            CreateThirdMajorEmpire();
        return ThirdMajor;
    }
}
