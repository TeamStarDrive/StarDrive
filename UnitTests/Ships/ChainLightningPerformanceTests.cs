using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Graphics;
using Ship_Game.Ships;
using Matrix = SDGraphics.Matrix;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// A large battle: 200 ships a side, 5000 apart, every ship of one side firing its weapons at enemies in reach as
/// their cooldowns allow, for 20 seconds of game time with the game clock moving as the universe update moves it, so
/// the chain budget refills and jumps arrive as they do in the game. The chain weapon has the Star Trek mod's ChainArc_mk1 values. It times the
/// simulation step and building the bolts' shapes for one frame (no graphics device: CPU only, no GPU time).
/// With no device, drawing returns before the vertex copy, the state changes and the GPU, so its milliseconds are
/// build time only; a last timing draws the bolts zoomed in with the game's graphics device, GPU included.
/// Each weapon picks its own target, so a ship draws one trunk per weapon where the game draws one:
/// its vertex counts are an upper bound. A plain local test run runs them and prints their timings; AppVeyor skips them.
/// </summary>
[TestClass]
public class ChainLightningPerformanceTests : StarDriveTest
{
    const string ShipName = "Proton Troopship  Mk1";
    const int PerSide = 200;
    const float BattleSeconds = 20f;
    const float Apart = 5000f;
    readonly string ChainArc;

    public ChainLightningPerformanceTests()
    {
        LoadStarterShips(ShipName);
        CreateUniverseAndPlayerEmpire();
        ChainTestWeapons.Register();
        ChainArc = ChainTestWeapons.Variant("TEST ChainArc_mk1", t =>
        {
            (t.DamageAmount, t.FireDelay, t.BaseRange, t.BeamThickness) = (126f, 6.2f, 6000f, 35);
            (t.ChainPulses, t.ChainPulseInterval, t.ChainGrowTime, t.ChainJumpGrowTime) = (4, 0.25f, 0.8f, 0.15f);
            (t.ChainsPerPulse, t.ChainJumps, t.ChainFalloff, t.ChainJumpRange) = (2, 2, 0f, 1200f);
            (t.ChainRestrikes, t.ChainAfterglow, t.ChainImpact) = (3f, 0.15f, 1f);
        });
        UState.Objects.EnableParallelUpdate = true; // as in the game
    }

    [TestCleanup]
    public override void Cleanup()
    {
        ChainTestWeapons.Unregister();
        base.Cleanup();
    }

    record Result(double SimMs, double JumpsPerSecond, int MostBolts, double NearMs, int NearVertices, double FarMs, int FarVertices,
                  double DeviceMs);

    // run twice in fresh universes: the first warms up the code, the second is reported
    Result Battle(string weaponUid, int weaponsPerShip)
    {
        BattleOnce(weaponUid, weaponsPerShip);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = true;
        return BattleOnce(weaponUid, weaponsPerShip);
    }

    Result BattleOnce(string weaponUid, int weaponsPerShip)
    {
        Ship[] Spawn(Empire owner, float y) => Enumerable.Range(0, PerSide)
            .Select(i => SpawnShip(ShipName, owner, new Vector2((i % 20) * 150f, y + (i / 20) * 150f))).ToArray();
        Ship[] shooters = Spawn(Player, 0f);
        Ship[] targets = Spawn(Enemy, Apart);
        foreach (Ship s in shooters.Concat(targets))
            s.Carrier.SetAllowBoarding(false); // a weapons battle: the troop ships send no boarding parties
        UState.Objects.Update(TestSimStep);

        Weapon[] weapons = shooters.SelectMany(s => Enumerable.Range(0, weaponsPerShip).Select(_ =>
            ResourceManager.CreateWeapon(UState, weaponUid, s, s.Modules.First(m => m.InstalledWeapon != null)))).ToArray();
        Ship[][] inReach = weapons.Select(w => targets.Where(t => t.Position.InRadius(w.Owner.Position, w.BaseRange - 200f)).ToArray()).ToArray();
        Assert.IsTrue(inReach.All(r => r.Length > 0), "setup: every weapon has an enemy in reach");

        var random = new Random(1);
        float[] cooldowns = weapons.Select(w => (float)random.NextDouble() * w.NetFireDelay).ToArray(); // staggered, as in a battle
        var simTime = new Stopwatch();
        int steps = 0, mostBolts = 0;
        long jumps = 0;
        float step = TestSimStep.FixedTime;

        for (float time = 0f; time < BattleSeconds; time += step)
        {
            for (int i = 0; i < weapons.Length; ++i)
            {
                if ((cooldowns[i] -= step) > 0f)
                    continue;
                cooldowns[i] += weapons[i].NetFireDelay;
                Weapon w = weapons[i];
                Ship target = inReach[i][random.Next(inReach[i].Length)];
                if (w.ChainLightning)
                    _ = new ChainBeam(UState.CreateId(), w, w.Module.Position, target.Position, target);
                else
                    _ = new Beam(UState.CreateId(), w, w.Module.Position, target.Position, target);
            }

            // the targets are mended before every step, untimed, so every battle lasts with the same ships in it
            foreach (Ship t in targets)
                foreach (ShipModule m in t.Modules)
                    m.SetHealth(m.ActualMaxHealth, "benchmark");

            simTime.Start();
            UState.Objects.Update(TestSimStep);
            simTime.Stop();
            ++steps;

            int bolts = 0;
            foreach (var p in UState.Objects.GetAllProjectilesAndBeams())
            {
                if (p is ChainBeam { Active: true } bolt)
                {
                    ++bolts;
                    if (bolt.LastPulseTime == UState.SimSeconds)
                        jumps += bolt.NumArcs;
                }
            }
            mostBolts = Math.Max(mostBolts, bolts);
        }

        Beam[] beams = UState.Objects.GetAllProjectilesAndBeams().OfType<Beam>().ToArray();
        (double nearMs, int nearVertices) = TimeFrames(beams, detailed: true, worldPerPixel: 0f);
        (double farMs, int farVertices) = TimeFrames(beams, detailed: false, worldPerPixel: 30f);
        double deviceMs = TimeFramesOnTheDevice(beams);
        return new(simTime.Elapsed.TotalMilliseconds / steps, jumps / BattleSeconds, mostBolts, nearMs, nearVertices, farMs, farVertices,
                   deviceMs);
    }

    // the median time to draw one frame of every bolt in `beams` zoomed in, with the game's graphics device, onto a
    // 1920x1080 picture of the whole battle: building the shapes, sending them and the GPU drawing them, waited for by
    // reading a pixel back
    double TimeFramesOnTheDevice(Beam[] beams)
    {
        GraphicsDevice device = Game.GraphicsDevice;
        using var frame = new RenderTarget2D(device, 1920, 1080);
        RenderTargetBinding[] targets = device.GetRenderTargets();
        (BlendState blend, RasterizerState rasterizer) = (device.BlendState, device.RasterizerState);
        (DepthStencilState depth, SamplerState sampler) = (device.DepthStencilState, device.SamplerStates[0]);
        try
        {
            device.SetRenderTarget(frame);
            using var renderer = new ChainLightningRenderer(device);
            Matrix view = Matrices.CreateLookAtDown(1425.0, (Apart + 1350.0) / 2.0, 9000.0);
            Matrix projection = Matrix.CreatePerspectiveFieldOfView(Math.PI / 4.0, 16.0 / 9.0, 100.0, 50000.0);
            var pixel = new Microsoft.Xna.Framework.Color[1];
            var corner = new Microsoft.Xna.Framework.Rectangle(0, 0, 1, 1);
            double now = UState.SimSeconds;
            void DrawFrame(int f)
            {
                device.Clear(Microsoft.Xna.Framework.Color.Black);
                renderer.Draw(beams, now + f / 60.0, detailed: true, view, projection);
                frame.GetData(0, corner, pixel, 0, 1);
            }
            for (int f = 0; f < 100; ++f)
                DrawFrame(f);
            const int frames = 60;
            var frameMs = new double[frames];
            var timer = new Stopwatch();
            for (int f = 0; f < frames; ++f)
            {
                timer.Restart();
                DrawFrame(f);
                frameMs[f] = timer.Elapsed.TotalMilliseconds;
            }
            Array.Sort(frameMs);
            return frameMs[frames / 2];
        }
        finally
        {
            device.SetRenderTargets(targets);
            (device.BlendState, device.RasterizerState) = (blend, rasterizer);
            (device.DepthStencilState, device.SamplerStates[0]) = (depth, sampler);
        }
    }

    // the median time to build one frame's shapes of every bolt in `beams`, after warming up
    (double Ms, int Vertices) TimeFrames(Beam[] beams, bool detailed, float worldPerPixel)
    {
        using var renderer = new ChainLightningRenderer(null);
        double now = UState.SimSeconds;
        for (int f = 0; f < 400; ++f)
            renderer.Draw(beams, now + f / 60.0, detailed, default, default, null, worldPerPixel);
        GC.Collect(); // the battle's garbage is cleared first, so its clean-up isn't timed as drawing
        GC.WaitForPendingFinalizers();
        const int frames = 60;
        var frameMs = new double[frames];
        var timer = new Stopwatch();
        for (int f = 0; f < frames; ++f)
        {
            timer.Restart();
            renderer.Draw(beams, now + f / 60.0, detailed, default, default, null, worldPerPixel);
            frameMs[f] = timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(frameMs);
        return (frameMs[frames / 2], renderer.VerticesBuilt);
    }

    static void Report(string name, Result r)
        => Console.WriteLine($"{name}: sim {r.SimMs:0.000} ms/step, {r.JumpsPerSecond:0} jumps/s (budget {GlobalStats.Defaults.MaxChainHitsPerSecond}/s), up to {r.MostBolts} chain bolts; " +
                             $"shapes zoomed in {r.NearMs:0.000} ms/frame ({r.NearVertices} vertices), " +
                             $"zoomed out {r.FarMs:0.000} ms/frame ({r.FarVertices} vertices); " +
                             $"drawn zoomed in on the device, GPU included, {r.DeviceMs:0.000} ms/frame");

    [TestMethod]
    [TestCategory("Performance")]
    public void LaserBeams()
    {
        TestEnvironment.SkipOnAppVeyor();
        string laser = ChainTestWeapons.Variant("TEST Laser 6000", t => (t.ChainLightning, t.BaseRange, t.BeamDuration) = (false, 6000f, 2f));
        Report("Laser beams with a 6000 range, 1 a ship", Battle(laser, 1));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void ChainArcOneAShip()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("ChainArc_mk1, 1 a ship", Battle(ChainArc, 1));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void ChainArcSevenAShip()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("ChainArc_mk1, 7 a ship", Battle(ChainArc, 7));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void ChainArcSevenAShipWithNoBudgetOrCap()
    {
        TestEnvironment.SkipOnAppVeyor();
        GamePlayGlobals g = GlobalStats.Defaults;
        (int budget, int cap) = (g.MaxChainHitsPerSecond, g.MaxChainVerticesDrawn);
        (g.MaxChainHitsPerSecond, g.MaxChainVerticesDrawn) = (0, 0); // every jump that finds a target strikes and is drawn
        try { Report("ChainArc_mk1, 7 a ship, no budget or cap", Battle(ChainArc, 7)); }
        finally { (g.MaxChainHitsPerSecond, g.MaxChainVerticesDrawn) = (budget, cap); }
    }
}
