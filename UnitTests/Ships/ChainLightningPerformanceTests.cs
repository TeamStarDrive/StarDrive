using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Graphics;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// A large battle measured with normal laser beams and with chain lightning: 200 ships a side, every one of
/// one side firing one bolt a second at an enemy in reach, for 10 seconds of game time. It times the
/// simulation step (movement, collisions, pulses, jumps, damage) and building the bolts' shapes for one
/// frame with everything on screen. GPU drawing is not measured here. Run by hand, not in normal test runs.
/// </summary>
[TestClass]
public class ChainLightningPerformanceTests : StarDriveTest
{
    const string ShipName = "Proton Troopship  Mk1";
    const int PerSide = 200;
    const float BattleSeconds = 10f;

    public ChainLightningPerformanceTests()
    {
        LoadStarterShips(ShipName);
        CreateUniverseAndPlayerEmpire();
        ChainTestWeapons.Register();
        UState.Objects.EnableParallelUpdate = true; // as in the game
    }

    [TestCleanup]
    public override void Cleanup()
    {
        ChainTestWeapons.Unregister();
        base.Cleanup();
    }

    // two blocks of ships 1200 apart: every shooter has enemies within its 3000 reach, and enemies stand 150 apart
    (Ship[] Shooters, Ship[] Targets) SetUpBattle()
    {
        Ship[] Spawn(Empire owner, float y) => Enumerable.Range(0, PerSide)
            .Select(i => SpawnShip(ShipName, owner, new Vector2((i % 20) * 150f, y + (i / 20) * 150f))).ToArray();
        Ship[] shooters = Spawn(Player, 0f);
        Ship[] targets = Spawn(Enemy, 2700f);
        UState.Objects.Update(TestSimStep); // everyone into the spatial search
        return (shooters, targets);
    }

    Ship[][] InReach;

    // the battle run twice in fresh universes: the first warms up the code, the second is the one reported
    (double SimMs, double ShapeMs, int MostBeams) Battle(string weaponUid)
    {
        BattleOnce(weaponUid);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = true;
        return BattleOnce(weaponUid);
    }

    // average milliseconds per sim step over the battle, and the bolts' shape-building time for one frame
    (double SimMs, double ShapeMs, int MostBeams) BattleOnce(string weaponUid)
    {
        (Ship[] shooters, Ship[] targets) = SetUpBattle();
        Weapon[] weapons = shooters.Select(s => ResourceManager.CreateWeapon(UState, weaponUid, s,
                                                     s.Modules.First(m => m.InstalledWeapon != null))).ToArray();
        // each shooter fires at enemies within 2800, inside both weapons' 3000 reach
        InReach = shooters.Select(s => targets.Where(t => t.Position.InRadius(s.Position, 2800f)).ToArray()).ToArray();
        Assert.IsTrue(InReach.All(r => r.Length > 0), "setup: every shooter has an enemy in reach");
        var random = new Random(1);
        var simTime = new Stopwatch();
        int steps = 0, mostBeams = 0;
        float sinceVolley = 1f;

        for (float time = 0f; time < BattleSeconds; time += TestSimStep.FixedTime)
        {
            sinceVolley += TestSimStep.FixedTime;
            if (sinceVolley >= 1f) // one bolt a second from every shooter at a random enemy still alive
            {
                sinceVolley = 0f;
                for (int i = 0; i < weapons.Length; ++i)
                {
                    Ship[] inReach = InReach[i];
                    Ship target = inReach[random.Next(inReach.Length)];
                    Weapon w = weapons[i];
                    if (w.ChainLightning)
                        _ = new ChainBeam(UState.CreateId(), w, w.Module.Position, target.Position, target);
                    else
                        _ = new Beam(UState.CreateId(), w, w.Module.Position, target.Position, target);
                }
            }

            // the targets are mended before every step (untimed), so both battles last the full time with
            // the same number of ships taking hits, and differ only in the weapons
            foreach (Ship t in targets)
                foreach (ShipModule m in t.Modules)
                    m.SetHealth(m.ActualMaxHealth, "benchmark");

            simTime.Start();
            UState.Objects.Update(TestSimStep);
            simTime.Stop();
            ++steps;
            mostBeams = Math.Max(mostBeams, UState.Objects.GetAllProjectilesAndBeams().Count(p => p is Beam { Active: true }));
        }

        // one frame's shapes with every bolt on screen, zoomed in (the most detailed)
        Beam[] beams = UState.Objects.GetAllProjectilesAndBeams().OfType<Beam>().ToArray();
        using var renderer = new ChainLightningRenderer(null);
        // warm up first: .NET starts code unoptimised and optimises it after a while, as it is long before
        // a real battle; untimed, so only the steady speed a game runs at is reported
        for (int f = 0; f < 400; ++f)
            renderer.Draw(beams, f / 60f, detailed: true, default, default);
        System.Threading.Thread.Sleep(500); // time for the optimised code to be swapped in
        GC.Collect(); // the battle's garbage is cleared first, so its clean-up isn't timed as drawing
        GC.WaitForPendingFinalizers();
        const int frames = 60;
        var frameMs = new double[frames];
        var shapeTime = new Stopwatch();
        for (int f = 0; f < frames; ++f)
        {
            shapeTime.Restart();
            renderer.Draw(beams, f / 60f, detailed: true, default, default);
            frameMs[f] = shapeTime.Elapsed.TotalMilliseconds;
        }
        Array.Sort(frameMs);
        double medianFrameMs = frameMs[frames / 2]; // the typical frame
        int nearVertices = renderer.VerticesBuilt;

        // the same battle zoomed out to planet view: simplified (trunk and jumps), with the minimum thickness
        const float farWorldPerPixel = 30f;
        for (int f = 0; f < 200; ++f)
            renderer.Draw(beams, f / 60f, detailed: false, default, default, null, farWorldPerPixel);
        for (int f = 0; f < frames; ++f)
        {
            shapeTime.Restart();
            renderer.Draw(beams, f / 60f, detailed: false, default, default, null, farWorldPerPixel);
            frameMs[f] = shapeTime.Elapsed.TotalMilliseconds;
        }
        Array.Sort(frameMs);

        Console.WriteLine($"  {steps} steps ({steps * TestSimStep.FixedTime:0.0}s), {targets.Count(t => t.Active && !t.Dying)}/{PerSide} targets left, " +
                          $"{beams.Count(b => b is ChainBeam { Active: true })} chain bolts drawn, {nearVertices} vertices zoomed in; " +
                          $"zoomed out {frameMs[frames / 2]:0.000} ms/frame, {renderer.VerticesBuilt} vertices");
        return (simTime.Elapsed.TotalMilliseconds / steps, medianFrameMs, mostBeams);
    }

    void Report(string name, (double SimMs, double ShapeMs, int MostBeams) r)
        => Console.WriteLine($"{name}: sim {r.SimMs:0.000} ms/step, bolt shapes {r.ShapeMs:0.000} ms/frame, up to {r.MostBeams} beams at once");

    [TestMethod]
    [TestCategory("Performance")]
    public void LaserBeams()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("Laser beams", Battle("LaserBeam"));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void ChainLightningWithTheTurnCap()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("Chain lightning (cap 2000)", Battle(ChainTestWeapons.Chain));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void ChainLightningWithNoCap()
    {
        TestEnvironment.SkipOnAppVeyor();
        int cap = GlobalStats.Defaults.MaxChainHitsPerSecond;
        GlobalStats.Defaults.MaxChainHitsPerSecond = 0; // every jump that finds a target strikes: the worst case
        try { Report("Chain lightning (no cap)", Battle(ChainTestWeapons.Chain)); }
        finally { GlobalStats.Defaults.MaxChainHitsPerSecond = cap; }
    }
}
