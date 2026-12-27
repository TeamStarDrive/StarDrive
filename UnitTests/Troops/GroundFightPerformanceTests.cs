using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Ground combat's cost, for step 4d (3561): a homeworld's full field, 35 squads a side, the defenders' combat buildings
/// among their 35, Mk III race designs, soldiers, ground and airborne vehicles 4 to 2 to 1, the Terrans landing on the
/// Kulrathi; the planet's ground update is timed every sim step, 60 a game second, until the fight ends or 3 minutes
/// pass. Also the same attackers against the combat buildings alone, an owner and its ally sharing a planet at peace,
/// 35 squads between them, the combat screen's frame on the full field, its update and its draw with the game's
/// graphics device, and an empire's automatic designs rebuilt, with its ground ratings, as a change in the enemies it
/// has met makes it. Each runs once to warm up and is timed the second time. A plain local test run runs them and
/// prints their timings; AppVeyor skips them.
/// </summary>
[TestClass]
public class GroundFightPerformanceTests : StarDriveTest
{
    static readonly string[] Terrans = { "Space Marine Mk III", "Federation Battle Tank Mk III", "Federation Gunship Mk III" };
    static readonly string[] Kulrathi = { "Kulrathi Swordsbear Mk III", "Kulrathi Battle Sledge Mk III", "Kulrathi Kite Gunship Mk III" };
    const float MostSeconds = 180f;
    const float FullFieldSeconds = 10f;
    const int ArmedBuildings = 3;

    public GroundFightPerformanceTests()
    {
        NewUniverse();
    }

    void NewUniverse()
    {
        CreateUniverseAndPlayerEmpire();
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
    }

    static string DesignFor(string[] race, int i) => race[(i % 7) switch { < 4 => 0, < 6 => 1, _ => 2 }];

    static void Fill(Planet p, Empire owner, string[] race, int most = TroopManager.MaxSquadsASide)
    {
        for (int i = 0; i < most && p.Troops.RoomFor(owner) > 0; ++i)
        {
            Assert.IsTrue(ResourceManager.GetTroopDesign(DesignFor(race, i), out TroopDesign design), "setup: the design loads");
            Assert.IsTrue(ResourceManager.TryCreateTroop(design, owner, out Troop squad), "setup: the squad is made");
            p.AddTroop(squad);
        }
    }

    Planet Homeworld(bool defenders, bool attackers)
    {
        UState.Paused = false;
        SetWar(Player, Enemy, true);
        Planet p = AddHomeWorldToEmpire(new Vector2(200_000f), Enemy);
        for (int i = 0; i < ArmedBuildings; ++i)
            PlaceArmedBuilding(p, EmptyTile(p));
        if (defenders)
            Fill(p, Enemy, Kulrathi);
        if (attackers)
            Fill(p, Player, Terrans);
        return p;
    }

    record FightTimes(double FullFieldMs, double MeanMs, double P99Ms, int Steps, int SquadsAtStart, int SquadsLeft, bool Ended);

    FightTimes Fight(Planet p)
    {
        int squadsAtStart = p.Troops.Count;
        var stepMs = new List<double>();
        var timer = new Stopwatch();
        double fullMs = 0.0;
        int fullSteps = 0;
        float dt = TestSimStep.FixedTime;
        for (float t = 0f; t < MostSeconds; t += dt)
        {
            timer.Restart();
            p.Troops.Update(TestSimStep);
            double ms = timer.Elapsed.TotalMilliseconds;
            stepMs.Add(ms);
            if (t < FullFieldSeconds)
            {
                fullMs += ms;
                ++fullSteps;
            }
            if (!p.Troops.Field.Fighting)
                break;
        }
        double sum = 0.0;
        for (int i = 0; i < stepMs.Count; ++i)
            sum += stepMs[i];
        stepMs.Sort();
        return new(fullMs / Math.Max(fullSteps, 1), sum / stepMs.Count, stepMs[(int)(stepMs.Count * 0.99)], stepMs.Count,
                   squadsAtStart, p.Troops.Count, !p.Troops.Field.Fighting);
    }

    static void Report(string name, FightTimes r)
        => Console.WriteLine($"{name}: {r.FullFieldMs:0.000} ms/step over the first {FullFieldSeconds:0} s, {r.MeanMs:0.000} ms/step " +
                             $"over the fight, 99th percentile {r.P99Ms:0.000} ms; {r.Steps} steps ({r.Steps / 60f:0.0} s), " +
                             $"{r.SquadsAtStart} squads at the start, {r.SquadsLeft} left, {(r.Ended ? "ended" : "still fighting")}");

    FightTimes WarmedUp(Func<Planet> setUp)
    {
        Fight(setUp());
        NewUniverse();
        return Fight(setUp());
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void AFullField()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("A full field, 35 squads a side", WarmedUp(() => Homeworld(defenders: true, attackers: true)));
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void AttackersAgainstTheBuildingsAlone()
    {
        TestEnvironment.SkipOnAppVeyor();
        Report("35 squads against the combat buildings alone", WarmedUp(() => Homeworld(defenders: false, attackers: true)));
    }

    Planet SharedAtPeace()
    {
        UState.Paused = false;
        SetWar(Player, Enemy, false);
        Ally(Player, Enemy);
        Planet p = AddHomeWorldToEmpire(new Vector2(200_000f), Enemy);
        Fill(p, Enemy, Kulrathi, most: TroopManager.MaxSquadsASide / 2);
        Fill(p, Player, Terrans);
        Assert.IsFalse(p.Troops.Field.Fighting, "setup: no fight between allies");
        return p;
    }

    double PeaceMs(Planet p)
    {
        var timer = new Stopwatch();
        const int steps = 1200;
        for (int i = 0; i < steps; ++i)
        {
            timer.Start();
            p.Troops.Update(TestSimStep);
            timer.Stop();
        }
        return timer.Elapsed.TotalMilliseconds / steps;
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void AnOwnerAndItsAllySharingAPlanetAtPeace()
    {
        TestEnvironment.SkipOnAppVeyor();
        PeaceMs(SharedAtPeace());
        NewUniverse();
        Planet p = SharedAtPeace();
        Console.WriteLine($"An owner and its ally at peace, {p.Troops.Count} squads: {PeaceMs(p):0.0000} ms/step over 20 s");
    }

    static readonly PropertyInfo FrameId = typeof(GameBase).GetProperty(nameof(GameBase.FrameId));

    // as the game's loop does each frame, so a UI element updated once a frame is not taken for one updated twice
    static void NextFrame() => FrameId.SetValue(GameBase.Base, GameBase.Base.FrameId + 1);

    (double UpdateMs, double DrawMs, int Frames) Frames(Planet p)
    {
        GlobalStats.TakingInput = false;
        var screen = new CombatScreen(Universe, p);
        for (int f = 0; f < 120; ++f)
        {
            NextFrame();
            p.Troops.Update(TestSimStep);
            screen.Update(1f / 60f);
        }
        Assert.IsTrue(screen.FieldShown, "setup: the screen shows the field");

        GraphicsDevice device = Game.GraphicsDevice;
        using var target = new RenderTarget2D(device, GameBase.ScreenWidth, GameBase.ScreenHeight, mipMap: false, SurfaceFormat.Color,
                                              DepthFormat.None);
        using var batch = new SpriteBatch(device);
        RenderTargetBinding[] before = device.GetRenderTargets();
        SpriteBatch was = Universe.ScreenManager.SpriteBatch;
        var pixel = new XnaColor[1];
        var corner = new XnaRectangle(0, 0, 1, 1);
        var update = new Stopwatch();
        var draw = new Stopwatch();
        int frames = 0;
        try
        {
            device.SetRenderTarget(target);
            Universe.ScreenManager.SpriteBatch = batch;
            void Frame(bool timed)
            {
                NextFrame();
                p.Troops.Update(TestSimStep);
                if (timed) update.Start();
                screen.Update(1f / 60f);
                if (timed) update.Stop();
                if (timed) draw.Start();
                device.Clear(XnaColor.Black);
                batch.SafeBegin(SpriteBlendMode.AlphaBlend);
                screen.Draw(batch, new DrawTimes());
                batch.SafeEnd();
                target.GetData(0, corner, pixel, 0, 1);
                if (timed) draw.Stop();
            }
            for (int f = 0; f < 60; ++f)
                Frame(timed: false);
            for (; frames < 600 && p.Troops.Field.Fighting; ++frames)
                Frame(timed: true);
        }
        finally
        {
            device.SetRenderTargets(before);
            Universe.ScreenManager.SpriteBatch = was;
        }
        return (update.Elapsed.TotalMilliseconds / Math.Max(frames, 1), draw.Elapsed.TotalMilliseconds / Math.Max(frames, 1), frames);
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void TheCombatScreenOnAFullField()
    {
        TestEnvironment.SkipOnAppVeyor();
        Frames(Homeworld(defenders: true, attackers: true));
        NewUniverse();
        (double updateMs, double drawMs, int frames) = Frames(Homeworld(defenders: true, attackers: true));
        Console.WriteLine($"The combat screen on a full field at {GameBase.ScreenWidth}x{GameBase.ScreenHeight}: update {updateMs:0.000} ms/frame, " +
                          $"draw {drawMs:0.000} ms/frame with the GPU, over {frames} frames (the ground update untimed)");
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void AnEmpireRebuildingItsAutomaticDesigns()
    {
        TestEnvironment.SkipOnAppVeyor();
        foreach (IWeaponTemplate weapon in ResourceManager.GroundWeapons)
            Enemy.UnlockEmpireGroundWeapon(weapon.UID);
        foreach (GroundGear piece in ResourceManager.AllGroundGear)
            Enemy.UnlockEmpireGroundGear(piece.UID);
        string[] bodies = { "Kulrathi Swordsbear", "Kulrathi Battle Sledge", "Kulrathi Kite Gunship" };
        foreach (string body in bodies)
            Enemy.UnlockEmpireTroop(body);

        FieldInfo ratings = typeof(Empire).GetField("Ratings", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo automatic = typeof(Empire).GetField("Automatic", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(ratings, "setup: the empire keeps its ground ratings");
        Assert.IsNotNull(automatic, "setup: the empire keeps its automatic designs");
        void Rebuild()
        {
            ratings.SetValue(Enemy, null);
            automatic.SetValue(Enemy, null);
            Assert.IsNotNull(Enemy.AutomaticTroopDesign(bodies[0]), "setup: an automatic design");
        }

        bool wereOn = Empire.AutomaticTroopDesignsOn;
        Empire.AutomaticTroopDesignsOn = true;
        try
        {
            Rebuild();
            Assert.IsTrue(Enemy.AutomaticTroopDesign(bodies[0]).IsAutomatic, "setup: the empire builds automatic designs");
            var timer = Stopwatch.StartNew();
            const int rebuilds = 10;
            for (int i = 0; i < rebuilds; ++i)
                Rebuild();
            Console.WriteLine($"Automatic designs and ground ratings rebuilt for {bodies.Length} bodies with every ground weapon and piece: " +
                              $"{timer.Elapsed.TotalMilliseconds / rebuilds:0.00} ms each");
        }
        finally
        {
            Empire.AutomaticTroopDesignsOn = wereOn;
        }
    }
}
