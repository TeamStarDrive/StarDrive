using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Graphics;
using Ship_Game.Ships;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// Chain lightning in combat: the bolt locks on its first target, strikes it once per pulse,
/// and each pulse's chains jump to the nearest enemies not yet hit in that pulse.
/// Uses ChainTestWeapons.Chain (4 pulses 0.25s apart, 2 chains of 3 jumps, 25% falloff, 600 jump range).
/// </summary>
[TestClass]
public class ChainLightningTests : StarDriveTest
{
    const string ShipName = "Proton Troopship  Mk1";
    const string Shielded = "TEST_ShipShield"; // small enough that its shields cover the whole hull
    readonly Ship Shooter;
    readonly Weapon Chain;
    readonly int DefaultCap = GlobalStats.Defaults.MaxChainHitsPerSecond;

    public ChainLightningTests()
    {
        LoadStarterShips(ShipName, Shielded, "Basic Research Station");
        CreateUniverseAndPlayerEmpire();
        ChainTestWeapons.Register();
        UState.Objects.EnableParallelUpdate = false;
        Shooter = SpawnShip(ShipName, Player, new Vector2(0f, 0f));
        ShipModule emitter = Shooter.Modules.First(m => m.InstalledWeapon != null);
        Chain = ResourceManager.CreateWeapon(UState, ChainTestWeapons.Chain, Shooter, emitter);
    }

    [TestCleanup]
    public override void Cleanup()
    {
        GlobalStats.Defaults.MaxChainHitsPerSecond = DefaultCap;
        ChainTestWeapons.Unregister();
        base.Cleanup();
    }

    Ship SpawnAt(Empire owner, float x, float y) => SpawnShip(ShipName, owner, new Vector2(x, y));

    // all the hit points and shield power a ship has left
    static float Toughness(Ship ship) => ship.Modules.Sum(m => m.Health + m.ShieldPower);

    // fires at `target` once every ship is in the universe's spatial search
    ChainBeam Fire(Ship target)
    {
        RunObjectsSim(TestSimStep);
        return new(UState.CreateId(), Chain, Chain.Module.Position, target.Position, target);
    }

    // one sim step for the bolt: it updates, then its due pulses fire as UniverseObjectManager fires them
    void Step(ChainBeam bolt)
    {
        bolt.Update(TestSimStep);
        UState.Objects.FireChainPulses();
    }

    void Run(ChainBeam bolt, float seconds)
    {
        for (float time = 0f; time < seconds; time += TestSimStep.FixedTime)
            Step(bolt);
    }

    // ---- the bolt and its pulses ----

    [TestMethod]
    public void TheBoltStrikesItsTargetOncePerPulse()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        float before = Toughness(enemy);

        Step(bolt);
        AssertEqual(3, bolt.PulsesLeft, "the first pulse fires at once");
        float afterOne = Toughness(enemy);
        Assert.IsTrue(afterOne < before, "the first pulse damaged the target");

        Run(bolt, 0.1f);
        AssertEqual(afterOne, Toughness(enemy), "no damage between pulses: the bolt itself does not burn");

        Run(bolt, 1f);
        AssertEqual(0, bolt.PulsesLeft, "all 4 pulses fired");
        Assert.IsFalse(bolt.Active, "the shot ends after its pulses");
    }

    [TestMethod]
    public void TheRendererIsMadeOnlyOnceAChainBoltIsFired()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", Shooter, Chain.Module);
        _ = new Beam(UState.CreateId(), laser, laser.Module.Position, enemy.Position, enemy);
        Assert.IsFalse(UState.Objects.HasChainBolts, "a game with normal beams only never makes the chain lightning renderer");
        Fire(enemy);
        Assert.IsTrue(UState.Objects.HasChainBolts, "the first chain bolt asks for it");
    }

    [TestMethod]
    public void TheDrawerStopsOnceNoChainBoltIsLeftAndStartsAgainWithTheNext()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam first = Fire(enemy);
        ChainBeam second = new(UState.CreateId(), Chain, Chain.Module.Position, enemy.Position, enemy);
        first.Die(null, cleanupOnly: false);
        first.Die(null, cleanupOnly: false); // a second end changes nothing
        Assert.IsTrue(UState.Objects.HasChainBolts, "one bolt is still alive");
        Run(second, 2f); // its pulses run out and it ends
        Assert.IsFalse(second.Active, "setup: the last bolt has ended");
        Assert.IsFalse(UState.Objects.HasChainBolts, "with no bolt alive the drawer is not run");

        Fire(enemy);
        Assert.IsTrue(UState.Objects.HasChainBolts, "the next bolt starts it again");
    }

    [TestMethod]
    public void TheBoltHoldsOnItsTarget()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        Assert.IsTrue(bolt.ActualHitDestination.Distance(enemy.Position) < enemy.Radius + 1f,
                      "the bolt ends on its target, not at the end of its range");
    }

    [TestMethod]
    public void EveryPulseFiresWhenTheIntervalIsShorterThanASimStep()
    {
        // pulses due at 0.07, 0.12, 0.17 and 0.22 seconds, and a shot of 0.27: the last one falls in the step ending at 0.3
        string fast = ChainTestWeapons.Variant("TEST Fast Pulses", t => (t.ChainPulseInterval, t.ChainGrowTime) = (0.05f, 0.07f));
        Weapon w = ResourceManager.CreateWeapon(UState, fast, Shooter, Chain.Module);
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        RunObjectsSim(TestSimStep);
        var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, enemy.Position, enemy);
        var slowStep = new FixedSimTime(0.1f); // the game drops to 10 sim steps a second under load
        for (int i = 0; i < 10 && bolt.Active; ++i)
        {
            bolt.Update(slowStep);
            UState.Objects.FireChainPulses();
        }
        AssertEqual(0, bolt.PulsesLeft, "all 4 pulses fired, the last one too");
        Assert.IsFalse(bolt.Active, "and then the shot ends");
    }

    [TestMethod]
    public void PulsesFireInBoltOrderWhateverOrderTheyFellDue()
    {
        GlobalStats.Defaults.MaxChainHitsPerSecond = 1; // one jump for whichever bolt fires first
        Ship a = SpawnAt(Enemy, 0f, -1000f);
        SpawnAt(Enemy, 0f, -1300f);
        Ship b = SpawnAt(Enemy, 3000f, -1000f);
        SpawnAt(Enemy, 3000f, -1300f);
        ChainBeam first = Fire(a);
        var second = new ChainBeam(UState.CreateId(), Chain, Chain.Module.Position, b.Position, b);
        second.Update(TestSimStep); // falls due first, as the parallel update may have it
        first.Update(TestSimStep);
        UState.Objects.FireChainPulses();
        AssertEqual(1, first.NumArcs, "the older bolt fires first and gets the jump");
        AssertEqual(0, second.NumArcs, "not the newer one that was queued first");
    }

    [TestMethod]
    public void APulseThatThrowsIsNotFiredAgainNextStep()
    {
        var broken = (ChainBeam)Activator.CreateInstance(typeof(ChainBeam), nonPublic: true); // no universe: its pulse throws
        UState.Objects.QueueChainPulse(broken);
        Assert.ThrowsExactly<NullReferenceException>(() => UState.Objects.FireChainPulses(), "setup: the pulse throws");
        UState.Objects.FireChainPulses(); // the sim loop ends the game on a second failure in a row
    }

    [TestMethod]
    public void BoltsQueuedAfterOneThatThrowsStillPulseNextStep()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        var broken = (ChainBeam)Activator.CreateInstance(typeof(ChainBeam), nonPublic: true); // id 0: it fires first
        UState.Objects.QueueChainPulse(broken);
        bolt.Update(TestSimStep); // its first pulse falls due, after the broken one
        Assert.ThrowsExactly<NullReferenceException>(() => UState.Objects.FireChainPulses(), "setup: the broken pulse throws");
        AssertEqual(4, bolt.PulsesLeft, "setup: the good bolt's pulse did not fire in that step");

        Run(bolt, 0.3f);
        Assert.IsTrue(bolt.PulsesLeft < 4, "it queues again and pulses on the next steps");
    }

    [TestMethod]
    public void TheShotEndsWhenItsTargetIsGone()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        enemy.Die(null, cleanupOnly: true);
        Step(bolt);
        Assert.IsFalse(bolt.Active, "a bolt with no target left goes out");
    }

    [TestMethod]
    public void AShotInProgressCarriesOnAfterASave()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        RunObjectsSim(TestSimStep); // the bolt joins the universe and fires its first pulse
        AssertEqual(3, bolt.PulsesLeft, "setup: one pulse fired");

        UniverseState loaded = UnitTests.Serialization.BinarySerializerTests.SerDes(UState);
        var loadedBolt = loaded.Objects.GetAllProjectilesAndBeams().FirstOrDefault(p => p.Id == bolt.Id) as ChainBeam;
        Assert.IsNotNull(loadedBolt, "the chain bolt is in the save, as a chain bolt");
        AssertEqual(3, loadedBolt.PulsesLeft, "with the pulses it had left");
        Assert.IsTrue(loadedBolt.DisableSpatialCollision, "and still does no touch damage");
        Assert.IsTrue(loaded.Objects.HasChainBolts, "the loaded game makes the renderer to draw it");
    }

    [TestMethod]
    public void ABoltThatHadReachedItsTargetIsStillDrawnAfterASave()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = FireCrawling(enemy);
        RunCrawling(bolt, 1f); // the tip has crawled to the target (0.8s) and pulsed
        RunObjectsSim(TestSimStep); // the bolt joins the universe, so it is saved
        Assert.IsTrue(bolt.Active && bolt.PulsesLeft < bolt.Weapon.ChainPulses, "setup: the bolt is on its target and has pulsed");

        UniverseState loaded = UnitTests.Serialization.BinarySerializerTests.SerDes(UState);
        var loadedBolt = (ChainBeam)loaded.Objects.GetAllProjectilesAndBeams().First(p => p.Id == bolt.Id);
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new Beam[] { loadedBolt }, loaded.SimSeconds + 0.01, true, default, default);
        Assert.IsTrue(renderer.VerticesBuilt > 0, "the game clock restarts on load, and the bolt is drawn all the way, not as a tip yet to set out");
    }

    // ---- drawing (geometry only: the renderer runs without a graphics device here) ----

    // a moment `secondsIn` seconds into one of the bolt's strikes, long after its pulse (so its jumps have grown)
    static double MomentInStrike(ChainBeam bolt, float secondsIn)
    {
        for (double t = 10.0; t < 11.0; t += 0.0005)
            if (Math.Abs(ChainLightningRenderer.SecondsIntoStrike(bolt.Id, t, bolt.Weapon.ChainRestrikes, out _) - secondsIn) < 0.001f)
                return t;
        throw new InvalidOperationException("no such moment");
    }

    // vertices built for the bolt `secondsIn` into a strike: by default fully grown (the TEST weapon grows in 0.06s)
    static int VerticesFor(ChainBeam bolt, bool detailed, float secondsIn = 0.1f) => Draw(bolt, detailed, secondsIn).VerticesBuilt;

    static ChainLightningRenderer Draw(ChainBeam bolt, bool detailed, float secondsIn)
    {
        var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new Beam[] { bolt }, MomentInStrike(bolt, secondsIn), detailed, default, default);
        return renderer;
    }

    // ---- the crawling tip: ChainTestWeapons.Grow takes 0.8s to reach its target, each jump 0.15s ----

    ChainBeam FireCrawling(Ship target)
    {
        RunObjectsSim(TestSimStep);
        Weapon crawling = ResourceManager.CreateWeapon(UState, ChainTestWeapons.Grow, Shooter, Chain.Module);
        return new(UState.CreateId(), crawling, crawling.Module.Position, target.Position, target);
    }

    // `seconds` of sim time for the bolt, with the universe's clock moving as in the game
    void RunCrawling(ChainBeam bolt, float seconds)
    {
        for (float time = 0f; time < seconds; time += TestSimStep.FixedTime)
        {
            UState.SimSeconds += TestSimStep.FixedTime;
            Step(bolt);
        }
    }

    [TestMethod]
    public void TheFirstPulseWaitsForTheTipToReachTheTarget()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = FireCrawling(enemy);
        float before = Toughness(enemy);

        RunCrawling(bolt, 0.7f);
        AssertEqual(4, bolt.PulsesLeft, "no pulse while the tip is still crawling");
        AssertEqual(before, Toughness(enemy), "nothing is hit before the tip arrives");

        RunCrawling(bolt, 0.15f);
        AssertEqual(3, bolt.PulsesLeft, "the first pulse fires when it arrives, at 0.8s");
        Assert.IsTrue(Toughness(enemy) < before, "and strikes the target");
    }

    [TestMethod]
    public void ManyJumpsOnTheirWayAllWaitToArrive()
    {
        // 16 jumps a pulse, 20 pulses a second, each jump a second on its way: far more than 64 on their way at once
        string busy = ChainTestWeapons.Variant("TEST Busy Chains", t =>
        {
            (t.ChainsPerPulse, t.ChainJumps, t.ChainFalloff) = (8, 2, 0f);
            (t.ChainPulses, t.ChainPulseInterval, t.ChainJumpGrowTime) = (10, 0.05f, 1f);
        });
        Weapon w = ResourceManager.CreateWeapon(UState, busy, Shooter, Chain.Module);
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship[] around = Enumerable.Range(0, 16).Select(i => SpawnAt(Enemy, -150f + (i % 4) * 100f, -1150f - (i / 4) * 100f)).ToArray();
        RunObjectsSim(TestSimStep);
        float before = around.Sum(Toughness);
        var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, first.Position, first);

        RunCrawling(bolt, 0.6f);
        AssertEqual(before, around.Sum(Toughness), "no jump strikes before it arrives, a second after its pulse");
        Assert.IsTrue(bolt.JumpsOnTheirWay > 64, $"more than 64 jumps on their way, not {bolt.JumpsOnTheirWay}");
    }

    [TestMethod]
    public void JumpsStrikeWhenTheyArriveOneAfterAnother()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        Ship third = SpawnAt(Enemy, 0f, -1800f);
        ChainBeam bolt = FireCrawling(first);
        float secondBefore = Toughness(second), thirdBefore = Toughness(third);

        RunCrawling(bolt, 0.81f); // the first pulse: its jumps set off
        AssertEqual(3, bolt.PulsesLeft, "setup: the first pulse fired");
        AssertEqual(secondBefore, Toughness(second), "the first jump is still on its way");
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "jumps on their way");

        RunCrawling(bolt, 0.16f); // 0.15s: the first jump arrives
        Assert.IsTrue(Toughness(second) < secondBefore, "the first jump strikes as it arrives");
        AssertEqual(thirdBefore, Toughness(third), "the second jump is still on its way");

        RunCrawling(bolt, 0.16f); // another 0.15s: the second jump arrives
        Assert.IsTrue(Toughness(third) < thirdBefore, "the second jump strikes as it arrives");
    }

    [TestMethod]
    public void ABoltCutShortDrawsOnlyItsJumpsNotItsTrunk()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        SpawnAt(Enemy, 0f, -1400f);
        ChainBeam bolt = FireCrawling(first);
        RunCrawling(bolt, 0.81f); // the first pulse: its jumps set off
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "setup: jumps on their way");
        int whole = VerticesFor(bolt, detailed: true);

        Shooter.engineState = Ship.MoveState.Warp;
        Step(bolt); // the same moment: no jump has landed
        Assert.IsTrue(bolt.Released && bolt.Active, "setup: the bolt waits for its jumps");
        int cutShort = VerticesFor(bolt, detailed: true);
        Assert.IsTrue(cutShort > 0, "its jumps are still drawn");
        Assert.IsTrue(cutShort < whole, "but not the trunk from where its shooter was");
    }

    [TestMethod]
    public void JumpsOnTheirWayStillLandWhenTheShooterGoesToWarp()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        Ship third = SpawnAt(Enemy, 0f, -1800f);
        ChainBeam bolt = FireCrawling(first);
        RunCrawling(bolt, 0.81f); // the first pulse: its jumps set off
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "setup: jumps on their way");
        float firstBefore = Toughness(first), secondBefore = Toughness(second), thirdBefore = Toughness(third);

        Shooter.engineState = Ship.MoveState.Warp;
        RunCrawling(bolt, 0.16f);
        Assert.IsTrue(bolt.Active, "the bolt waits for its last jump");
        Assert.IsTrue(Toughness(second) < secondBefore, "the first jump still lands");

        RunCrawling(bolt, 0.5f);
        Assert.IsTrue(Toughness(third) < thirdBefore, "and so does the second");
        AssertEqual(firstBefore, Toughness(first), "no more pulses strike the target");
        Assert.IsFalse(bolt.Active, "the bolt ends once nothing is left on its way");
    }

    [TestMethod]
    public void ABoltThatLosesItsTargetDrawsOnlyItsJumpsAndUsesNoMorePower()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        ChainBeam bolt = FireCrawling(first);
        RunCrawling(bolt, 0.81f); // the first pulse: its jumps set off
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "setup: jumps on their way");
        int whole = VerticesFor(bolt, detailed: true);
        float secondBefore = Toughness(second);

        first.InitLaunch(LaunchPlan.Planet, 0f); // its target starts taking off, which it may not strike
        Step(bolt);
        Assert.IsTrue(bolt.Released && bolt.Active, "the bolt lets go of its target and waits for its jumps");
        int cutShort = VerticesFor(bolt, detailed: true);
        Assert.IsTrue(cutShort > 0 && cutShort < whole, $"only its jumps are drawn, not the trunk to where its target was: {cutShort} of {whole}");

        float power = Shooter.PowerCurrent;
        RunCrawling(bolt, 0.5f);
        AssertEqual(power, Shooter.PowerCurrent, "no more power is spent on it");
        Assert.IsTrue(Toughness(second) < secondBefore, "its jumps still land");
        Assert.IsFalse(bolt.Active, "it ends once nothing is left on its way");
    }

    [TestMethod]
    public void ABoltLoadedWithoutItsWeaponGoesOut()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        // what a load leaves of a bolt whose weapon is gone from its ship's design
        (bolt.Weapon, bolt.Module, bolt.Range) = (null, null, 0f);

        Step(bolt);
        Assert.IsFalse(bolt.Active, "it goes out");
    }

    [TestMethod]
    public void TheTipCrawlsOnceThenStaysOnTheTarget()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = FireCrawling(enemy);
        Step(bolt);
        using var early = new ChainLightningRenderer(null);
        early.Draw(new Beam[] { bolt }, bolt.FireTime + 0.2, detailed: true, default, default);
        using var arrived = new ChainLightningRenderer(null);
        arrived.Draw(new Beam[] { bolt }, bolt.FireTime + 1.0, detailed: true, default, default);
        using var later = new ChainLightningRenderer(null);
        later.Draw(new Beam[] { bolt }, bolt.FireTime + 1.9, detailed: true, default, default);

        Assert.IsTrue(early.VerticesBuilt > 0 && early.VerticesBuilt < arrived.VerticesBuilt, "a quarter of the way there at 0.2s");
        AssertEqual(1, early.TipsBuilt, "led by a bright flickering tip");
        AssertEqual(0, early.ImpactVerticesBuilt, "no impact glow before it reaches the target");
        AssertEqual(0, arrived.TipsBuilt, "no tip once it has arrived");
        Assert.IsTrue(arrived.ImpactVerticesBuilt > 0, "a bright glow where it strikes");
        AssertEqual(0, later.TipsBuilt, "it does not crawl again on later re-strikes");
    }

    [TestMethod]
    public void ManyWeaponsOnOneShipAtOneTargetAreDrawnAsOneBolt()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam first = Fire(enemy);
        ChainBeam second = Fire(enemy); // another chain weapon on the same ship, at the same target
        Step(first);
        Step(second);
        double moment = MomentInStrike(first, 0.1f);

        using var one = new ChainLightningRenderer(null);
        one.Draw(new Beam[] { first }, moment, true, default, default);
        using var both = new ChainLightningRenderer(null);
        both.Draw(new Beam[] { first, second }, moment, true, default, default);
        AssertEqual(one.VerticesBuilt, both.VerticesBuilt, "one bolt per ship and target, not a net of overlapping bolts");
        AssertEqual(one.ImpactVerticesBuilt, both.ImpactVerticesBuilt, "and one impact glow");
    }

    [TestMethod]
    public void ManyWeaponsOnOneShipAtOneTargetSpawnOneImpactStrike()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam first = Fire(enemy);
        ChainBeam second = Fire(enemy);
        UState.SimSeconds += 1.0; // a pulse at time 0 would show no impact
        Step(first);
        Step(second);
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new Beam[] { first, second }, UState.SimSeconds + 0.01, true, default, default);
        AssertEqual(1, renderer.ImpactStrikes, "one flash and set of sparks on the shared spot, not one per weapon");
    }

    [TestMethod]
    public void ALongerBoltGetsMorePiecesZoomedInAndOut()
    {
        foreach (bool detailed in new[] { true, false })
        {
            int shorter = ChainLightningRenderer.DepthFor(500f, detailed);
            int longer = ChainLightningRenderer.DepthFor(5000f, detailed);
            Assert.IsTrue(longer > shorter, $"a bolt ten times as long is cut into more pieces (detailed: {detailed})");
        }
        Assert.IsTrue(ChainLightningRenderer.DepthFor(5000f, detailed: false) < ChainLightningRenderer.DepthFor(5000f, detailed: true),
                      "zoomed out it uses fewer pieces");
    }

    [TestMethod]
    public void TwoShipsFiringAtEachOtherAreTwoBolts()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam ours = Fire(enemy);
        ShipModule emitter = enemy.Modules.First(m => m.InstalledWeapon != null);
        Weapon theirs = ResourceManager.CreateWeapon(UState, ChainTestWeapons.Chain, enemy, emitter);
        var back = new ChainBeam(UState.CreateId(), theirs, emitter.Position, Shooter.Position, Shooter);
        Step(ours);

        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new Beam[] { ours, back }, MomentInStrike(ours, 0.1f), true, default, default);
        AssertEqual(2, renderer.ArcsDrawn, "a bolt each way, not one bolt for the pair");
    }

    [TestMethod]
    public void BoltsAreDrawnGroupedByTexture()
    {
        Weapon red = ResourceManager.CreateWeapon(UState, ChainTestWeapons.Variant("TEST Red Chain", t => t.ChainTexture = "beam_red"),
                                                  Shooter, Chain.Module);
        var bolts = new Beam[4];
        for (int i = 0; i < 4; ++i) // blue, red, blue, red, at targets too far apart for jumps
        {
            Ship target = SpawnAt(Enemy, -3000f + i * 2000f, -1000f);
            RunObjectsSim(TestSimStep);
            Weapon w = i % 2 == 0 ? Chain : red;
            var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, target.Position, target);
            Step(bolt);
            bolts[i] = bolt;
        }
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(bolts, MomentInStrike((ChainBeam)bolts[0], 0.1f), true, default, default);
        AssertEqual(4, renderer.ArcsDrawn, "setup: all four drawn");
        AssertEqual(2, renderer.StripBatches, "one batch per texture, not one per bolt");
    }

    [TestMethod]
    public void ABatchHoldsAsManyVerticesAsItsIndicesReach()
    {
        var targets = new Ship[40];
        for (int i = 0; i < targets.Length; ++i) // a fan of long bolts, all in reach
        {
            float angle = -MathF.PI * (0.1f + 0.8f * i / targets.Length);
            targets[i] = SpawnAt(Enemy, MathF.Cos(angle) * 2500f, MathF.Sin(angle) * 2500f);
        }
        RunObjectsSim(TestSimStep);
        var bolts = new Beam[targets.Length];
        for (int i = 0; i < bolts.Length; ++i)
        {
            var bolt = new ChainBeam(UState.CreateId(), Chain, Chain.Module.Position, targets[i].Position, targets[i]);
            Step(bolt);
            bolts[i] = bolt;
        }
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(bolts, UState.SimSeconds + 0.1, true, default, default);
        Assert.IsTrue(renderer.VerticesBuilt > 8192 && renderer.VerticesBuilt <= 32768, $"setup: between 8192 and 32768 vertices, not {renderer.VerticesBuilt}");
        AssertEqual(1, renderer.StripBatches, "one batch, not one per 8192 vertices");
    }

    [TestMethod]
    public void TheVerticesDrawnEachFrameAreCapped()
    {
        // three enemies too far apart for jumps between them: three bolts
        Beam[] bolts = { Fire(SpawnAt(Enemy, 0f, -1000f)), Fire(SpawnAt(Enemy, 2000f, -1000f)), Fire(SpawnAt(Enemy, -2000f, -1000f)) };
        foreach (Beam bolt in bolts)
            Step((ChainBeam)bolt);
        double moment = MomentInStrike((ChainBeam)bolts[0], 0.1f);

        int cap = GlobalStats.Defaults.MaxChainVerticesDrawn;
        try
        {
            GlobalStats.Defaults.MaxChainVerticesDrawn = 0;
            using var all = new ChainLightningRenderer(null);
            all.Draw(bolts, moment, true, default, default);
            AssertEqual(3, all.ArcsDrawn, "setup: with no cap all three are drawn");

            GlobalStats.Defaults.MaxChainVerticesDrawn = all.VerticesBuilt / 2; // room for one bolt and a half
            using var capped = new ChainLightningRenderer(null);
            capped.Draw(bolts, moment, true, default, default);
            AssertEqual(2, capped.ArcsDrawn, "the bolt that reaches the cap is drawn, the one after it is not");
            Assert.IsTrue(capped.VerticesBuilt < all.VerticesBuilt, "and is not built at all");
        }
        finally
        {
            GlobalStats.Defaults.MaxChainVerticesDrawn = cap;
        }
    }

    [TestMethod]
    public void StrandsHugTheBoltTheyBelongTo()
    {
        const float length = 2000f; // a long last third: strands must still stay close
        var path = new Vector2[257];
        int n = ChainLightningRenderer.BuildPath(path, new Vector2(0f, 0f), new Vector2(0f, -length), new Vector2(1f, 0f), length,
                                                 seed: 42, depth: 6, roughness: 1f, curve: 0.15f, crackle: 4f, minZigzag: 40f);
        int split = n * 2 / 3;
        const float strandThickness = 12f;
        var points = new Vector2[257];
        for (int s = 0; s < 3; ++s)
        {
            int pieces = ChainLightningRenderer.BuildStrand(points, path, split, n, seed: 42, strand: s, strands: 3, roughness: 1f, strandThickness);
            AssertEqual(n - split, pieces, "one strand point for each of the bolt's points");
            float boltLength = path[split].Distance(path[n]);
            for (int k = 0; k <= pieces; ++k)
            {
                float limit = ChainLightningRenderer.MaxStrandOffset(boltLength, k / (float)pieces, strandThickness);
                Assert.IsTrue(limit <= strandThickness * 2f, "a strand never strays far from the bolt, however long it is");
                Assert.IsTrue(points[k].Distance(path[split + k]) <= limit + 0.01f,
                              $"strand {s} stays beside the bolt's own point {k}, within {limit}, not {points[k].Distance(path[split + k])}");
            }
            Assert.IsTrue(points[0].Distance(path[split]) < 0.01f, "strands leave the bolt together");
            Assert.IsTrue(points[pieces].Distance(path[n]) < 0.01f, "and meet again on the target");
        }
    }

    static Vector2[] PathOf(float length, float crackle, int depth = 6)
    {
        var path = new Vector2[257];
        ChainLightningRenderer.BuildPath(path, new Vector2(0f, 0f), new Vector2(0f, -length), new Vector2(1f, 0f), length,
                                         seed: 11, depth, roughness: 1f, curve: 0f, crackle, minZigzag: 0f);
        return path;
    }

    [TestMethod]
    public void TheBoltsPiecesAreUnevenNotAnEvenSpring()
    {
        Vector2[] path = PathOf(2000f, crackle: 4f);
        float shortest = float.MaxValue, longest = 0f;
        for (int i = 0; i < 64; ++i)
        {
            float along = path[i].Y - path[i + 1].Y; // the bolt runs straight down
            shortest = Math.Min(shortest, along);
            longest = Math.Max(longest, along);
        }
        Assert.IsTrue(shortest > 0f, "the points still run in order along the bolt");
        Assert.IsTrue(longest > shortest * 1.5f, $"some pieces are much longer than others ({shortest:0} to {longest:0})");
    }

    [TestMethod]
    public void TheSmallWigglesHaveStraightRunsAndSharperKinks()
    {
        const float crackle = 10f; // roughness 1: an ordinary wiggle is at most 10 to the side
        Vector2[] plain = PathOf(2000f, crackle: 0f), wiggled = PathOf(2000f, crackle);
        int still = 0;
        float widest = 0f;
        for (int i = 1; i < 64; ++i)
        {
            float wiggle = Math.Abs(wiggled[i].X - plain[i].X);
            if (wiggle < 0.001f)
                ++still;
            widest = Math.Max(widest, wiggle);
        }
        Assert.IsTrue(still >= 3, $"some runs of the bolt have no small wiggle at all ({still} points)");
        Assert.IsTrue(widest > crackle, $"and now and then a kink sharper than the ordinary wiggle ({widest:0.0})");
    }

    [TestMethod]
    public void OverlappingBoltsKeepTheBrighterGlowInsteadOfAddingUp()
    {
        AssertEqual(Microsoft.Xna.Framework.Graphics.BlendFunction.Max, ChainLightningRenderer.StackingBlend.ColorBlendFunction,
                    "two bolts over one spot show the brighter, so a big fight never blows out to white");
        Microsoft.Xna.Framework.Color half = ChainLightningRenderer.Faded(new Microsoft.Xna.Framework.Color(200, 100, 50), 0.5f);
        Assert.IsTrue(half.R == 100 && half.G == 50 && half.B == 25, "a faded color is darkened, as the max blend ignores alpha");
    }

    [TestMethod]
    public void AShortThickBoltZigzagsWiderThanAThinOne()
    {
        const float length = 400f;
        float Widest(float minZigzag)
        {
            var path = new Vector2[257];
            int n = ChainLightningRenderer.BuildPath(path, new Vector2(0f, 0f), new Vector2(0f, -length), new Vector2(1f, 0f), length,
                                                     seed: 7, depth: 4, roughness: 0.5f, curve: 0f, crackle: 0f, minZigzag);
            float widest = 0f;
            for (int i = 0; i <= n; ++i)
                widest = Math.Max(widest, Math.Abs(path[i].X));
            return widest;
        }
        Assert.IsTrue(Widest(minZigzag: 40f) > Widest(minZigzag: 0f) * 1.5f,
                      "the zigzag grows with the bolt's thickness, so a short thick jump never reads as a straight ribbon");
    }

    [TestMethod]
    public void AJumpStartsWhereTheBoltStrikes()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        Ship third = SpawnAt(Enemy, 0f, -1800f);
        ShipModule aimedAt = first.Modules.First(m => m.Position.Distance(first.Position) > 10f);
        RunObjectsSim(TestSimStep);
        var bolt = new ChainBeam(UState.CreateId(), Chain, Chain.Module.Position, aimedAt.Position, aimedAt); // aimed at a module
        Step(bolt);
        Assert.IsTrue(bolt.NumArcs >= 2 && bolt.Arcs[0].From == first, "setup: the bolt's target sends a chain of jumps");
        Assert.IsTrue(bolt.ActualHitDestination.Distance(first.Position) > 1f, "setup: the bolt strikes off the target's center");
        AssertEqual(bolt.ActualHitDestination, ChainLightningRenderer.JumpStart(bolt, bolt.Arcs[0].From), "the first jump leaves from the bolt's end");
        AssertEqual(bolt.Arcs[0].To.Position, ChainLightningRenderer.JumpStart(bolt, bolt.Arcs[1].From), "the next leaves from where the first arrived");
    }

    [TestMethod]
    public void ABeamTextureIsNotLaidAlongTheBolt()
    {
        IWeaponTemplate beamOnly = ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Chain);
        Assert.IsTrue(beamOnly.BeamTexture.NotEmpty() && beamOnly.ChainTexture.IsEmpty(), "setup: a beam texture, no chain texture");
        AssertEqual("", ChainLightningRenderer.TextureName(beamOnly), "the soft built-in glow, not a picture of a beam");
        string own = ChainTestWeapons.Variant("TEST Own Texture", t => t.ChainTexture = "beam_red");
        AssertEqual("beam_red", ChainLightningRenderer.TextureName(ResourceManager.GetWeaponTemplateOrNull(own)), "a ChainTexture is used");
    }

    [TestMethod]
    public void KinksAreUnevenNotARegularStaircase()
    {
        const int samples = 2000;
        int signChanges = 0;
        float prev = ChainLightningRenderer.Jag(7, 0);
        float smallest = Math.Abs(prev), largest = smallest;
        for (int i = 1; i <= samples; ++i)
        {
            float jag = ChainLightningRenderer.Jag(7, i);
            if (Math.Sign(jag) != Math.Sign(prev)) ++signChanges;
            smallest = Math.Min(smallest, Math.Abs(jag));
            largest = Math.Max(largest, Math.Abs(jag));
            prev = jag;
        }
        Assert.IsTrue(signChanges > 0 && signChanges < samples, "neighboring kinks turn either way, neither always alternating nor always the same way");
        Assert.IsTrue(smallest < largest, "kinks differ in size");
    }

    [TestMethod]
    public void TheLastShapeLeavesOneFadingGhost()
    {
        const float period = 1f / 3f; // 3 strikes a second
        float start = ChainLightningRenderer.GhostBrightness(0f, period);
        Assert.IsTrue(start > 0f && start < 1f, "faint as the new strike begins");
        float later = ChainLightningRenderer.GhostBrightness(period * 0.25f, period);
        Assert.IsTrue(later > 0f && later < start, "fading");
        AssertEqual(0f, ChainLightningRenderer.GhostBrightness(period * 0.99f, period), "gone before the next strike");
    }

    [TestMethod]
    public void ZoomedOutTheBoltNeverShrinksOutOfSight()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        const float worldPerPixel = 40f; // far out: one screen pixel covers 40 units, more than the bolt is wide
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new Beam[] { bolt }, MomentInStrike(bolt, 0.1f), detailed: false, default, default, null, worldPerPixel);
        Assert.IsTrue(renderer.VerticesBuilt > 0, "still drawn, simplified, not hidden");
        Assert.IsTrue(renderer.NarrowestWidth >= worldPerPixel - 0.01f, "nothing thinner than a pixel on screen");
        Assert.IsTrue(renderer.ImpactVerticesBuilt > 0, "and still glowing where it hits");
    }

    [TestMethod]
    public void ZoomedOutTheBoltStillGlowsWhereItHits()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        using ChainLightningRenderer far = Draw(bolt, detailed: false, secondsIn: 0.1f);
        Assert.IsTrue(far.ImpactVerticesBuilt > 0, "the impact glow shows at planet zoom too");
    }

    [TestMethod]
    public void StrandsAndForksAddDetail()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        var template = (WeaponTemplate)ResourceManager.GetWeaponTemplate(ChainTestWeapons.Chain);
        (int strands, int forks) = (template.ChainStrands, template.ChainForks);
        try
        {
            int full = VerticesFor(bolt, detailed: true);
            template.ChainStrands = 0;
            int noStrands = VerticesFor(bolt, detailed: true);
            template.ChainForks = 0;
            int plain = VerticesFor(bolt, detailed: true);
            Assert.IsTrue(noStrands < full, "braided strands near the end add strips");
            Assert.IsTrue(plain < noStrands, "forks add strips");
        }
        finally
        {
            (template.ChainStrands, template.ChainForks) = (strands, forks);
        }
    }

    [TestMethod]
    public void AStrikeHoldsItsBrightnessThenFadesThroughAnAfterglow()
    {
        const float period = 0.125f, afterglow = 0.08f; // 8 strikes a second
        AssertEqual(1f, ChainLightningRenderer.StrikeBrightness(0.02f, period, afterglow), "full brightness at first");
        float mid = ChainLightningRenderer.StrikeBrightness(0.085f, period, afterglow);
        float end = ChainLightningRenderer.StrikeBrightness(0.125f, period, afterglow);
        Assert.IsTrue(mid < 1f && end < mid, "fading through the afterglow");
        Assert.IsTrue(end > 0f, "dim, not dark, by the next strike");
        AssertEqual(0.5f, ChainLightningRenderer.GrowFraction(0.03f, 0.06f), "half grown halfway through its grow time");
        AssertEqual(1f, ChainLightningRenderer.GrowFraction(0.03f, 0f), "no grow time: there at once");
    }

    [TestMethod]
    public void TheBoltIsDrawnSimplerWhenZoomedOut()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        int near = VerticesFor(bolt, detailed: true);
        int far = VerticesFor(bolt, detailed: false);
        Assert.IsTrue(near > 0 && near % 2 == 0, "whole ribbons are built, two vertices a joint");
        Assert.IsTrue(far < near, "zoomed out: fewer segments and no forks");
    }

    [TestMethod]
    public void NeighboringPiecesShareTheVerticesOfTheirJoint()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        using ChainLightningRenderer drawn = Draw(bolt, detailed: true, secondsIn: 0.1f);
        Assert.IsTrue(drawn.VerticesBuilt < drawn.TrianglesBuilt * 1.5f,
                      $"about one vertex a triangle, not two for every separate quad ({drawn.VerticesBuilt} for {drawn.TrianglesBuilt})");
    }

    [TestMethod]
    public void ADeadBoltsJumpsBeingDrawnAreNotOverwrittenByAnotherBolt()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        Ship other = SpawnAt(Enemy, 3000f, -1000f);
        SpawnAt(Enemy, 3000f, -1400f);
        ChainBeam dying = Fire(first);
        Step(dying);
        ReadOnlySpan<ChainBeam.ChainArc> drawing = dying.Arcs; // the draw thread holds this mid-frame
        Assert.AreSame(second, drawing[0].To, "setup: the bolt jumped to the second ship");

        dying.Die(null, cleanupOnly: false); // the sim thread ends the bolt
        Step(new ChainBeam(UState.CreateId(), Chain, Chain.Module.Position, other.Position, other));
        Assert.AreSame(second, drawing[0].To, "the jumps being drawn still are the dead bolt's own");
    }

    [TestMethod]
    public void TheArcsOfAPulseAreDrawnToo()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam alone = Fire(first);
        Step(alone);
        int mainOnly = VerticesFor(alone, detailed: true);

        SpawnAt(Enemy, 0f, -1400f);
        ChainBeam chained = Fire(first);
        Step(chained);
        Assert.IsTrue(chained.NumArcs > 0, "setup: a chain jumped");
        Assert.IsTrue(VerticesFor(chained, detailed: true) > mainOnly, "its arc is drawn");
    }

    [TestMethod]
    public void OtherBeamsAreNotDrawnAsLightning()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", Shooter, Chain.Module);
        var beam = new Beam(UState.CreateId(), laser, laser.Module.Position, enemy.Position, enemy);
        using var renderer = new ChainLightningRenderer(null);
        renderer.Draw(new[] { beam }, 1f, true, default, default);
        AssertEqual(0, renderer.VerticesBuilt, "a normal beam keeps its own look");
    }

    // ---- the chains ----

    [TestMethod]
    public void AStrikeCarriesItsLeftoverDamagePastAShieldItBreaks()
    {
        Ship enemy = SpawnShip(Shielded, Enemy, new Vector2(0f, -1000f));
        ChainBeam bolt = Fire(enemy);
        ShipModule[] shields = enemy.GetShields().ToArray();
        Assert.IsTrue(shields.Contains(enemy.RayHitTestSingle(bolt.Source, enemy.Position, ignoreShields: false)),
                      "setup: a shield is the first thing on the line of fire");
        ShipModule inLine = enemy.RayHitTestSingle(bolt.Source, enemy.Position, ignoreShields: true);
        Assert.IsFalse(shields.Contains(inLine), "setup: a module other than a shield generator is first in the line of fire behind the bubble");
        foreach (ShipModule s in shields)
            s.DamageShield(s.ShieldPower - 5f, null, out _); // a 40 damage strike breaks one with 35 to spare
        float[] shieldHealth = shields.Select(s => s.Health).ToArray();
        float inLineHealth = inLine.Health;
        Step(bolt);
        Assert.IsTrue(inLine.Health < inLineHealth, "the 35 left after the shield carries on into the module in the line of fire behind the bubble");
        for (int i = 0; i < shields.Length; ++i)
            AssertEqual(shieldHealth[i], shields[i].Health, "no shield generator's hull is struck through the armor");
    }

    [TestMethod]
    public void AJumpFromInsideAShieldItBreaksCarriesOnFromWhereItStarts()
    {
        Ship second = SpawnShip(Shielded, Enemy, new Vector2(0f, -1500f));
        RunObjectsSim(TestSimStep);
        ShipModule[] shields = second.GetShields().ToArray();
        ShipModule bubble = shields[0];
        Vector2 inside = bubble.Position + new Vector2(0f, 1f) * (bubble.ShieldHitRadius - 20f); // under the bubble, on the shooter's side
        Ship first = SpawnAt(Enemy, inside.X, inside.Y);
        ChainBeam bolt = Fire(first);
        Assert.IsTrue(shields.Contains(second.RayHitTestSingle(first.Position, second.Position, ignoreShields: false)),
                      "setup: the jump from inside the bubble meets a shield first");
        ShipModule inLine = second.RayHitTestSingle(first.Position, second.Position, ignoreShields: true);
        Assert.IsFalse(inLine == null || shields.Contains(inLine), "setup: a module other than a shield generator is first in its line");
        foreach (ShipModule s in shields)
            s.DamageShield(s.ShieldPower - 5f, null, out _); // the jump breaks it with damage to spare
        float[] shieldHealth = shields.Select(s => s.Health).ToArray();
        float inLineHealth = inLine.Health;

        Step(bolt);
        Assert.IsTrue(bolt.NumArcs > 0 && bolt.Arcs[0].To == second, "setup: the bolt jumped to the shielded ship");
        Assert.IsTrue(inLine.Health < inLineHealth, "the damage left carries on into the module in its line");
        for (int i = 0; i < shields.Length; ++i)
            AssertEqual(shieldHealth[i], shields[i].Health, "no shield generator's hull is struck through the armor");
    }

    [TestMethod]
    public void APenetratingStrikeHitsTheModuleInTheLineOfFireNotTheShieldGenerator()
    {
        Ship target = SpawnShip(Shielded, Enemy, new Vector2(0f, -1500f));
        RunObjectsSim(TestSimStep);
        ShipModule[] shields = target.GetShields().ToArray();
        Assert.IsTrue(shields.Length > 0 && shields.All(s => s.ShieldsAreActive), "setup: the target's shields are up");
        var bolt = new ChainBeam(UState.CreateId(), Chain, Chain.Module.Position, target.Position, target);
        bolt.IgnoresShields = true; // the bolt rolled shield penetration
        Assert.IsTrue(shields.Contains(target.RayHitTestSingle(bolt.Source, target.Position, ignoreShields: false)),
                      "setup: a shield covers the line of fire");
        ShipModule inLine = target.RayHitTestSingle(bolt.Source, target.Position, ignoreShields: true);
        Assert.IsFalse(shields.Contains(inLine), "setup: a module other than a shield generator is first in the line of fire");
        float[] shieldHealth = shields.Select(s => s.Health).ToArray();
        float inLineHealth = inLine.Health;

        Step(bolt);
        Assert.IsTrue(inLine.Health < inLineHealth, "the module in the line of fire takes the strike");
        for (int i = 0; i < shields.Length; ++i)
            AssertEqual(shieldHealth[i], shields[i].Health, "no shield generator's hull is struck through the armor");
    }

    [TestMethod]
    public void AJumpSparesAResearchStationOfAnEmpireWeAreNotAtWarWith()
    {
        CreateThirdMajorEmpire();
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship station = SpawnShip("Basic Research Station", ThirdMajor, new Vector2(0f, -1300f));
        ChainBeam bolt = Fire(first);
        foreach (Relationship rel in new[] { Player.GetRelations(ThirdMajor), ThirdMajor.GetRelations(Player) })
            (rel.CanAttack, rel.AtWar) = (true, false);
        Assert.IsTrue(Chain.CanStrikeShip(station, Player), "setup: the empire-only rule would let a jump strike it");
        float before = Toughness(station);
        Step(bolt);
        AssertEqual(before, Toughness(station), "the per-ship rule protects it from jumps too");
        for (int i = 0; i < bolt.NumArcs; ++i)
            Assert.AreNotSame(station, bolt.Arcs[i].To, "no jump is even sent its way");
    }

    [TestMethod]
    public void AJumpGoesToTheNearestEnemyNotTheFirstFound()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship farther = SpawnAt(Enemy, 500f, -1000f); // spawned first, so first in the spatial search
        Ship nearer = SpawnAt(Enemy, 250f, -1000f);
        ChainBeam bolt = Fire(first);
        Step(bolt);
        Assert.IsTrue(bolt.NumArcs > 0, "setup: a chain jumped");
        Assert.AreSame(nearer, bolt.Arcs[0].To, $"the nearer enemy, 250 away, not the one 500 away ({farther.Id})");
    }

    [TestMethod]
    public void AJumpIsNotStoppedByShipsItMayNotStrike()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        CreateThirdMajorEmpire();
        Assert.IsFalse(Player.IsEmpireAttackable(ThirdMajor), "setup: at peace with the third empire");
        for (int i = 0; i < 40; ++i) // more of its ships in reach than one search returns
            SpawnAt(ThirdMajor, -300f + (i % 8) * 20f, -1100f + (i / 8) * 20f);
        Ship enemy = SpawnAt(Enemy, 0f, -1500f);
        ChainBeam bolt = Fire(first);
        Step(bolt);
        Assert.IsTrue(bolt.NumArcs > 0 && bolt.Arcs[0].To == enemy, "the enemy in reach is struck, whatever else is around");
    }

    [TestMethod]
    public void ChainsJumpToNearbyEnemiesWithFalloff()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f); // 400 from the first
        Ship third = SpawnAt(Enemy, 0f, -1800f);  // 400 from the second
        ChainBeam bolt = Fire(first);
        float secondBefore = Toughness(second), thirdBefore = Toughness(third);

        Step(bolt);
        Assert.IsTrue(Toughness(second) < secondBefore, "the chain jumped to the nearest enemy");
        Assert.IsTrue(Toughness(third) < thirdBefore, "and on to the next");
        AssertEqual(2, bolt.NumArcs, "two jumps: one chain reached both, the other found nobody new");
        AssertEqual(0.01f, 0.75f, bolt.Arcs[0].Power, "the first jump keeps 75%");
        AssertEqual(0.01f, 0.5625f, bolt.Arcs[1].Power, "the second keeps 75% of that");
        Assert.AreSame(second, bolt.Arcs[0].To, "nearest first");
    }

    [TestMethod]
    public void ChainsNeverJumpToFriendsOrBeyondTheirRange()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship friend = SpawnAt(Player, 300f, -1000f);   // close, but ours
        Ship farEnemy = SpawnAt(Enemy, 0f, -2200f);    // 1200 away: beyond the 600 jump range
        ChainBeam bolt = Fire(first);
        float friendBefore = Toughness(friend), farBefore = Toughness(farEnemy);

        Step(bolt);
        AssertEqual(friendBefore, Toughness(friend), "never our own ships");
        AssertEqual(farBefore, Toughness(farEnemy), "nothing beyond the jump range");
        AssertEqual(0, bolt.NumArcs, "no jumps");
    }

    [TestMethod]
    public void TheJumpBudgetStopsTheJumpsButNotTheFirstHitAndRefillsWithTime()
    {
        GlobalStats.Defaults.MaxChainHitsPerSecond = 2; // 2 a second, at most 2 held
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        SpawnAt(Enemy, 0f, -1400f);
        SpawnAt(Enemy, 0f, -1800f);
        SpawnAt(Enemy, 0f, -2200f); // three jumps in reach
        ChainBeam bolt = Fire(first);

        UState.SimSeconds += 5.0; // five quiet seconds: still only one second's worth held
        RunCrawling(bolt, TestSimStep.FixedTime);
        AssertEqual(2, bolt.NumArcs, "the first pulse spends the whole budget");

        float firstBefore = Toughness(first);
        RunCrawling(bolt, 0.25f);
        AssertEqual(0, bolt.NumArcs, "a quarter second refills half a jump: none on the next pulse");
        Assert.IsTrue(Toughness(first) < firstBefore, "the first target is still hit every pulse");

        RunCrawling(bolt, 0.25f);
        AssertEqual(1, bolt.NumArcs, "half a second in, one jump has come back");
    }

    [TestMethod]
    public void AJumpBudgetOfZeroMeansNoLimit()
    {
        GlobalStats.Defaults.MaxChainHitsPerSecond = 0;
        for (int i = 0; i < 1000; ++i)
        {
            Assert.IsTrue(Player.HasChainHit(UState.SimSeconds), $"jump {i} in the same moment is allowed");
            Player.UseChainHit();
        }
    }

    [TestMethod]
    public void ALoadedBoltStillEndsWithItsPulsesNotItsDuration()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        RunObjectsSim(TestSimStep);
        UniverseState loaded = UnitTests.Serialization.BinarySerializerTests.SerDes(UState);
        var loadedBolt = (ChainBeam)loaded.Objects.GetAllProjectilesAndBeams().First(p => p.Id == bolt.Id);
        Assert.IsTrue(loadedBolt.PulsesLeft > 0, "setup: the loaded bolt has pulses left");
        Assert.IsTrue(loadedBolt.Infinite, "it ends when its pulses and jumps are done, not when its duration runs out");
    }

    [TestMethod]
    public void APenetratingStrikesLeftoverPassesTheShieldsBehindItsFirstModule()
    {
        string heavy = ChainTestWeapons.Variant("TEST Heavy Chain", t => (t.DamageAmount, t.ChainsPerPulse) = (5000f, 0));
        Weapon w = ResourceManager.CreateWeapon(UState, heavy, Shooter, Chain.Module);
        Ship target = SpawnShip(Shielded, Enemy, new Vector2(0f, -1500f));
        RunObjectsSim(TestSimStep);
        ShipModule[] shields = target.GetShields().ToArray();
        Assert.IsTrue(shields.Length > 1 && shields.All(s => s.ShieldsAreActive), "setup: the target has more than one shield up");
        var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, target.Position, target);
        bolt.IgnoresShields = true; // the bolt rolled shield penetration
        float[] shieldPower = shields.Select(s => s.ShieldPower).ToArray();
        float[] shieldHealth = shields.Select(s => s.Health).ToArray();
        float hullBefore = target.Modules.Sum(m => m.Health);

        Step(bolt);
        Assert.IsTrue(hullBefore - target.Modules.Sum(m => m.Health) > 0f, "setup: the strike tore into the hull");
        int spared = 0;
        for (int i = 0; i < shields.Length; ++i)
        {
            if (shields[i].Health < shieldHealth[i])
                continue; // a generator in the line of fire is struck like any module
            ++spared;
            AssertEqual(shieldPower[i], shields[i].ShieldPower, "no shield on the leftover's way stops it");
        }
        Assert.IsTrue(spared > 0, "setup: a shield whose generator the strike did not reach");
    }

    [TestMethod]
    public void BoltsAreDrawnWithTheBlendThatKeepsTheBrighterGlow()
    {
        Microsoft.Xna.Framework.Graphics.GraphicsDevice device = Game.GraphicsDevice;
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        using var frame = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(device, 32, 32);
        Microsoft.Xna.Framework.Graphics.RenderTargetBinding[] targets = device.GetRenderTargets();
        Microsoft.Xna.Framework.Graphics.BlendState blend = device.BlendState;
        Microsoft.Xna.Framework.Graphics.RasterizerState rasterizer = device.RasterizerState;
        Microsoft.Xna.Framework.Graphics.DepthStencilState depth = device.DepthStencilState;
        Microsoft.Xna.Framework.Graphics.SamplerState sampler = device.SamplerStates[0];
        try
        {
            device.SetRenderTarget(frame);
            using var renderer = new ChainLightningRenderer(device);
            renderer.Draw(new Beam[] { bolt }, UState.SimSeconds, detailed: true, default, default);
            Assert.IsTrue(renderer.VerticesBuilt > 0, "setup: the bolt is drawn");
            Assert.AreSame(ChainLightningRenderer.StackingBlend, device.BlendState, "drawn with the max blend, not added up");
        }
        finally
        {
            device.SetRenderTargets(targets);
            device.BlendState = blend;
            device.RasterizerState = rasterizer;
            device.DepthStencilState = depth;
            device.SamplerStates[0] = sampler;
        }
    }

    // ---- the rules the review's mutations showed untested ----

    [TestMethod]
    public void AJumpOnItsWaySparesAShipThatHasGoneToWarp()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        ChainBeam bolt = FireCrawling(first);
        RunCrawling(bolt, 0.81f); // the first pulse: its jump to the second ship sets off
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "setup: a jump on its way");
        float before = Toughness(second);
        second.engineState = Ship.MoveState.Warp;
        RunCrawling(bolt, 0.16f);
        AssertEqual(before, Toughness(second), "a ship that warped away before the jump arrived is not struck");
    }

    [TestMethod]
    public void ALoadedShotWhoseWeaponIsNoLongerChainLightningStopsPulsing()
    {
        string uid = ChainTestWeapons.Variant("TEST Saved Chain", _ => { });
        Weapon w = ResourceManager.CreateWeapon(UState, uid, Shooter, Chain.Module);
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        RunObjectsSim(TestSimStep);
        var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, enemy.Position, enemy);
        RunObjectsSim(TestSimStep);
        Assert.IsTrue(bolt.Active && bolt.PulsesLeft > 0, "setup: a shot with pulses left");

        ((WeaponTemplate)ResourceManager.GetWeaponTemplate(uid)).ChainLightning = false; // a mod changed the weapon
        UniverseState loaded = UnitTests.Serialization.BinarySerializerTests.SerDes(UState);
        var loadedBolt = (ChainBeam)loaded.Objects.GetAllProjectilesAndBeams().First(p => p.Id == bolt.Id);
        AssertEqual(0, loadedBolt.PulsesLeft, "no more pulses from a weapon that is no longer chain lightning");
    }

    [TestMethod]
    public void AChainWeaponNeverFiresAtAPointOrAMissile()
    {
        var fireBeam = typeof(Weapon).GetMethod("FireBeam", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        RunObjectsSim(TestSimStep);
        Vector2 ahead = Chain.Module.Position + Shooter.Direction * 500f;
        bool fired = (bool)fireBeam.Invoke(Chain, new object[] { Chain.Module.Position, ahead, null });
        Assert.IsFalse(fired, "no bolt at a point in space");
        Assert.IsFalse(UState.Objects.GetAllProjectilesAndBeams().Any(p => p is ChainBeam), "and none is made");
    }

    [TestMethod]
    public void AChainWeaponSpendsNothingOnATargetItMayNotStrike()
    {
        var fireBeam = typeof(Weapon).GetMethod("FireBeam", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        RunObjectsSim(TestSimStep);
        enemy.engineState = Ship.MoveState.Warp; // it warped away after the target scan
        float cooldown = Chain.CooldownTimer, power = Shooter.PowerCurrent;
        bool fired = (bool)fireBeam.Invoke(Chain, new object[] { Chain.Module.Position, enemy.Position, enemy });
        Assert.IsFalse(fired, "no bolt at a ship it may not strike");
        AssertEqual(cooldown, Chain.CooldownTimer, "no shot used up");
        AssertEqual(power, Shooter.PowerCurrent, "no power spent");
    }

    static Ship ShipOf(GameObject target) => target as Ship ?? (target as ShipModule)?.GetParent();

    [TestMethod]
    public void AChainWeaponLeavesATargetItCanNoLongerStrikeAtItsNextTargetCheck()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship other = SpawnAt(Enemy, 300f, -1000f);
        RunObjectsSim(TestSimStep);
        Ship[] enemies = { first, other };
        Projectile[] none = SDUtils.Empty<Projectile>.Array;
        Assert.IsTrue(Chain.UpdateAndFireAtTarget(first, none, enemies, TestSimStep.FixedTime), "setup: it fires at its target");
        Assert.AreSame(first, ShipOf(Chain.FireTarget), "setup: its main target");

        first.InitLaunch(LaunchPlan.Planet, 0f); // after the shot, its target starts taking off, still in range
        Chain.CooldownTimer = 0f;
        int steps = 0;
        while (!Chain.UpdateAndFireAtTarget(first, none, enemies, TestSimStep.FixedTime) && ++steps < 60) {}
        Assert.AreSame(other, ShipOf(Chain.FireTarget), "it moves on to an enemy it may strike");
        float recheck = 0.1f * Math.Max(Chain.Module.XSize, Chain.Module.YSize); // a weapon's own target re-check
        Assert.IsTrue(steps * TestSimStep.FixedTime <= recheck + TestSimStep.FixedTime,
                      $"no later than its next target check, not after {steps} steps");
    }

    [TestMethod]
    public void AChainWeaponPassesOverAMainTargetItMayNotStrikeForAnEnemyItMay()
    {
        CreateThirdMajorEmpire();
        Ship neutral = SpawnAt(ThirdMajor, 0f, -1000f);
        Ship enemy = SpawnAt(Enemy, 300f, -1000f);
        RunObjectsSim(TestSimStep);
        Shooter.AI.HasPriorityTarget = true;
        neutral.KnownByEmpires.SetSeen(Player);
        Assert.IsTrue(Shooter.IsTargetInFireArcRange(Chain, neutral), "setup: the player's priority target passes the ship's own target check");
        Assert.IsFalse(Chain.CanChainStrike(neutral, Player), "setup: but it is a ship the chain weapon may not strike");
        Projectile[] none = SDUtils.Empty<Projectile>.Array;
        Assert.IsTrue(Chain.UpdateAndFireAtTarget(neutral, none, new[] { enemy }, TestSimStep.FixedTime), "it fires at the enemy near it");
        Assert.AreSame(enemy, ShipOf(Chain.FireTarget), "not at the main target");
    }

    [TestMethod]
    public void TheBoltLetsGoOfATargetOutOfReach()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        Step(bolt);
        AssertEqual(3, bolt.PulsesLeft, "setup: one pulse fired");
        enemy.Position = new Vector2(0f, -10_000f); // far beyond its 3000 range
        float before = Toughness(enemy);
        Run(bolt, 0.3f);
        AssertEqual(before, Toughness(enemy), "no pulse strikes a target out of reach");
        Assert.IsFalse(bolt.Active, "the shot ends");
    }

    [TestMethod]
    public void AJumpSharedByTwoBoltsIsDrawnOnce()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        SpawnAt(Enemy, 0f, -1300f);
        ChainBeam first = Fire(enemy);
        ChainBeam second = Fire(enemy);
        Step(first);
        Step(second);
        Assert.IsTrue(first.NumArcs > 0 && second.NumArcs > 0, "setup: both bolts jumped between the same two ships");
        double moment = MomentInStrike(first, 0.1f);
        using var one = new ChainLightningRenderer(null);
        one.Draw(new Beam[] { first }, moment, true, default, default);
        using var both = new ChainLightningRenderer(null);
        both.Draw(new Beam[] { first, second }, moment, true, default, default);
        AssertEqual(one.VerticesBuilt, both.VerticesBuilt, "one jump drawn between two ships, not one per bolt");
    }

    [TestMethod]
    public void TheBoltDealsNoDamageByTouch()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        Weapon crawling = ResourceManager.CreateWeapon(UState, ChainTestWeapons.Grow, Shooter, Chain.Module);
        void HoldFire() // no ship's own weapons fire during the test
        {
            foreach (Weapon w in Shooter.Weapons.Concat(enemy.Weapons))
                w.CooldownTimer = 100f;
        }
        HoldFire();
        RunObjectsSim(TestSimStep);
        _ = new ChainBeam(UState.CreateId(), crawling, crawling.Module.Position, enemy.Position, enemy);
        float before = Toughness(enemy);
        for (int i = 0; i < 30; ++i) // half a second of the universe's own updates and collisions, before the first pulse
        {
            HoldFire();
            RunObjectsSim(TestSimStep);
        }
        AssertEqual(before, Toughness(enemy), "only pulses deal damage, never the bolt touching its target");
    }

    [TestMethod]
    public void ABoltEndsWithItsJumpsWhenItsShipChangesHands()
    {
        Ship first = SpawnAt(Enemy, 0f, -1000f);
        Ship second = SpawnAt(Enemy, 0f, -1400f);
        void HoldFire() // no ship's own weapons fire during the test
        {
            foreach (Weapon w in Shooter.Weapons.Concat(first.Weapons).Concat(second.Weapons))
                w.CooldownTimer = 100f;
        }
        HoldFire();
        ChainBeam bolt = FireCrawling(first);
        RunCrawling(bolt, 0.81f); // the first pulse: its jumps set off
        Assert.IsTrue(bolt.JumpsOnTheirWay > 0, "setup: jumps on their way");

        Shooter.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        HoldFire();
        RunObjectsSim(TestSimStep); // the capture is applied, then the bolt updates
        Assert.AreSame(Enemy, Shooter.Loyalty, "setup: the shooter now belongs to its target's empire");
        Assert.IsFalse(bolt.Active, "the bolt ends at once");
        float firstBefore = Toughness(first), secondBefore = Toughness(second);

        RunCrawling(bolt, 1f);
        AssertEqual(firstBefore, Toughness(first), "no more pulses strike its old target, now a ship of its own side");
        AssertEqual(secondBefore, Toughness(second), "and its jumps on their way never land");
    }

    [TestMethod]
    public void AChainWeaponLooksPastAShipItMayNotStrikeForTheNextEnemy()
    {
        Ship launching = SpawnAt(Enemy, 0f, -1000f);
        Ship enemy = SpawnAt(Enemy, 300f, -1000f);
        RunObjectsSim(TestSimStep);
        launching.InitLaunch(LaunchPlan.Planet, 0f);
        Shooter.AI.HasPriorityTarget = true;
        Assert.IsFalse(Chain.CanChainStrike(launching, Player), "setup: a ship taking off may not be struck");
        Projectile[] none = SDUtils.Empty<Projectile>.Array;
        Assert.IsTrue(Chain.UpdateAndFireAtTarget(null, none, new[] { launching, enemy }, TestSimStep.FixedTime),
                      "with no main target it fires at an enemy in its list");
        Assert.AreSame(enemy, ShipOf(Chain.FireTarget), "the next one, not the ship taking off");
    }

    [TestMethod]
    public void ABoltWithNegativeDamageNeitherHarmsNorHealsItsTarget()
    {
        string negative = ChainTestWeapons.Variant("TEST Negative Chain", t => t.DamageAmount = -20f);
        Weapon w = ResourceManager.CreateWeapon(UState, negative, Shooter, Chain.Module);
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        RunObjectsSim(TestSimStep);
        foreach (ShipModule m in enemy.Modules) // its shields down and every module half broken
        {
            m.DamageShield(m.ShieldPower, null, out _);
            m.SetHealth(m.ActualMaxHealth * 0.5f, "test");
        }
        float before = Toughness(enemy);
        var bolt = new ChainBeam(UState.CreateId(), w, w.Module.Position, enemy.Position, enemy);
        Run(bolt, 1.2f);
        Assert.IsFalse(bolt.Active, "setup: the shot has ended");
        AssertEqual(before, Toughness(enemy), "a negative DamageAmount changes nothing on the ship it strikes");
    }

    [TestMethod]
    public void ABoltThatEndedJustBeforeASaveIsNotCountedAliveAfterLoading()
    {
        Ship enemy = SpawnAt(Enemy, 0f, -1000f);
        ChainBeam bolt = Fire(enemy);
        RunObjectsSim(TestSimStep); // the bolt joins the universe

        UState.PrepareForSave();
        bolt.Die(null, cleanupOnly: false); // it ends after the save took its list, before the save is written
        var serializer = new Ship_Game.Data.Binary.BinarySerializer(UState);
        var stream = new System.IO.MemoryStream();
        using (var writer = new Ship_Game.Data.Binary.Writer(stream))
            serializer.Serialize(writer, UState);
        using var reader = new Ship_Game.Data.Binary.Reader(new System.IO.MemoryStream(stream.ToArray()));
        var loaded = (UniverseState)serializer.Deserialize(reader);
        Projectile loadedBolt = loaded.Objects.GetAllProjectilesAndBeams().FirstOrDefault(p => p.Id == bolt.Id);
        Assert.IsTrue(loadedBolt is ChainBeam { Active: false }, "setup: the save holds the bolt that had ended");
        Assert.IsFalse(loaded.Objects.HasChainBolts, "no bolt counts as alive, so the bolt drawer does not run");
    }
}
