// Probe for check_cut_model.ps1, which copies it into UnitTests, runs it and takes it out again; it never stays there.
// The hulls named by CUT_HULL (a hull name, or a part of their model path) with their models as the game loads them:
// the part map over the hull's slots, each thruster's part, each design's slot area per part and the chance each
// plate comes off once its modules die, and how much of the burnt insides shows from outside on a model drawn as
// damaged. CUT_MOD names a mod ("Combined Arms", "Star Trek"), CUT_OUT the report file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using SynapseGaming.LightingSystem.Core;
using SynapseGaming.LightingSystem.Rendering;
using DirectionalLight = SynapseGaming.LightingSystem.Lights.DirectionalLight;

namespace UnitTests.Graphics;

[TestClass]
public class ZzCutModelProbe : StarDriveTest
{
    readonly StringBuilder Report = new();
    int Errors, Warnings;

    void Line(string text) => Report.AppendLine(text);
    void Error(string text) { ++Errors; Line("  ERROR " + text); }
    void Warn(string text) { ++Warnings; Line("  WARN  " + text); }

    [TestMethod]
    public void CheckCutModel()
    {
        string hullKey = Environment.GetEnvironmentVariable("CUT_HULL") ?? "";
        string modName = Environment.GetEnvironmentVariable("CUT_MOD") ?? "";
        string outFile = Environment.GetEnvironmentVariable("CUT_OUT") ?? Path.Combine(Path.GetTempPath(), "cut_check.txt");
        try
        {
            LoadedExtraData = true;
            ScreenManager.Instance.UpdateGraphicsDevice();
            GlobalStats.AsteroidVisibility = ObjectVisibility.None;
            ModEntry mod = modName == "" ? null : new ModEntry(GamePlayGlobals.Deserialize(new FileInfo($"Mods/{modName}/Globals.yaml")));
            ResourceManager.UnloadAllData(ScreenManager.Instance);
            typeof(ResourceManager).GetMethod("LoadAllResources", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, new object[] { ScreenManager.Instance, mod });

            // several keys go separated by '|'; each is a hull name or a part of a model path
            string[] keys = hullKey.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            ShipHull[] hulls = ResourceManager.Hulls.Where(h => keys.Any(k => h.HullName.Equals(k, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (hulls.Length == 0)
                hulls = ResourceManager.Hulls.Where(h => keys.Any(k => h.ModelPath?.Contains(k.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase) == true)).ToArray();
            if (hulls.Length == 0)
                Error($"no hull named '{hullKey}' or with it in its model path{(modName != "" ? " in " + modName : "")}");
            using var content = new GameContentManager(Content.ServiceProvider, "ZzCutCheck");
            foreach (ShipHull hull in hulls)
                CheckHull(hull, content);
        }
        catch (Exception e)
        {
            Error("the probe threw: " + e);
        }
        finally
        {
            GlobalStats.SetActiveModNoSave(null);
            Line(Errors + Warnings == 0 ? "In game: all clear" : $"In game: {Errors} errors, {Warnings} warnings");
            File.WriteAllText(outFile, Report.ToString());
        }
    }

    static char PartChar(int part) => part == 0 ? '.' : part < 10 ? (char)('0' + part) : (char)('A' + part - 10);

    void CheckHull(ShipHull hull, GameContentManager content)
    {
        Line($"== hull {hull.HullName} ({hull.Source?.Name}), model {hull.ModelPath}, grid {hull.Size.X}x{hull.Size.Y}, {hull.HullSlots.Length} slots, role {hull.Role}");
        if (!hull.LoadModel(out SceneObject model, content))
        {
            Error("its model does not load");
            return;
        }
        foreach (var rm in model.RenderableMeshes)
            if (rm.Effect is SynapseGaming.LightingSystem.Effects.BaseMaterialEffect fx && fx.DiffuseMapTexture == null)
                Error($"a material of the model has no texture: it loads untextured (game/blackbox.log names the texture it could not load)");
        if (hull.ModelInOnePiece || !hull.GetPartMap(out byte[,] map, out int numParts))
        {
            Line("  its model is in one piece: no parts to check");
            return;
        }
        Line($"  {numParts} parts (0 the core)");

        var slotCells = new HashSet<(int, int)>();
        foreach (HullSlot s in hull.HullSlots)
            slotCells.Add((s.Pos.X, s.Pos.Y));
        var slotsOfPart = new int[numParts];
        Line("  part map over the hull's slots ('.' the core, 1-9 then A-V):");
        for (int y = 0; y < hull.Size.Y; ++y)
        {
            var row = new StringBuilder("    ");
            for (int x = 0; x < hull.Size.X; ++x)
            {
                if (!slotCells.Contains((x, y)))
                {
                    row.Append(' ');
                    continue;
                }
                int part = map[x, y];
                ++slotsOfPart[part];
                row.Append(PartChar(part));
            }
            Line(row.ToString().TrimEnd());
        }
        for (int part = 1; part < numParts; ++part)
        {
            bool shape = hull.GetPartBounds(part, out _, out _, out _);
            Line($"  part {part}: {slotsOfPart[part]} slots under it{(shape ? "" : ", no triangles")}");
            if (!shape)
                Warn($"part {part} has no triangles: is a number skipped?");
            else if (slotsOfPart[part] == 0)
                Warn($"part {part} covers no slot seen from above, so no module sits under it and it comes off only with a part it hangs on");
        }
        var triangles = (Microsoft.Xna.Framework.Vector3[][])typeof(ShipHull).GetField("PartTriangles", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(hull);
        uint[] links = ShipHull.FindPartLinks(triangles, out uint loose);
        for (int part = 1; part < numParts; ++part)
        {
            if ((loose & 1u << part) != 0)
                Warn($"part {part} touches nothing that reaches the core: the game keeps it on as if it touched the core");
            else if ((links[part] & 1u) == 0)
                Line($"  part {part} hangs on part {string.Join(" and ", Enumerable.Range(1, numParts - 1).Where(p => (links[part] & 1u << p) != 0))} only: it comes off with it and comes back no faster");
        }

        CheckThrusters(hull, model);
        CheckDesigns(hull);
        CheckInsides(hull, content);
    }

    void CheckThrusters(ShipHull hull, SceneObject model)
    {
        byte[] parts = hull.ThrusterParts;
        var rm = model.RenderableMeshes.FirstOrDefault(r => r.PartReach != null);
        for (int i = 0; i < hull.Thrusters.Length; ++i)
        {
            var p = hull.Thrusters[i].Position;
            int part = parts[i];
            string reachText = "";
            if (part > 0 && rm != null && part < rm.PartReach.Length)
            {
                Vector4 shape = rm.ReachShape;
                float dx = (p.X - hull.MeshOffset.X - shape.X) * shape.Z, dy = (p.Y - hull.MeshOffset.Y - shape.Y) * shape.W;
                Vector2 r = rm.PartReach[part];
                float reach = Math.Clamp((MathF.Sqrt(dx * dx + dy * dy) - r.X) / Math.Max(r.Y - r.X, 0.0001f), 0f, 1f);
                float drawnAt = 0.7f * reach + 0.3f;
                reachText = $", its spot on the plate fully back at {drawnAt:0%} (it relights at {Ship.ThrusterBackShare:0%})";
                if (drawnAt > Ship.ThrusterBackShare)
                    Warn($"thruster {i} relights at {Ship.ThrusterBackShare:0%} back, before its plate is drawn around it ({drawnAt:0%})");
            }
            Line($"  thruster {i} at ({p.X:0}, {p.Y:0}, {p.Z:0}) rides {(part == 0 ? "the core" : "part " + part)}{reachText}");
        }
    }

    void CheckDesigns(ShipHull hull)
    {
        Ship[] designs = ResourceManager.Ships.Ships.Where(s => s.BaseHull?.HullName == hull.HullName).OrderBy(s => s.Name).ToArray();
        Line($"  {designs.Length} designs on this hull; per part its slot area and the chance it comes off before its last module dies (then it always does):");
        foreach (Ship s in designs)
        {
            if (!s.Grid.GetParts(out int[] area))
            {
                Error($"{s.Name}: its grid finds no parts");
                continue;
            }
            var modulesOf = new List<int>[area.Length];
            foreach (ShipModule m in s.Modules)
                (modulesOf[s.Grid.PartOf(m.Pos)] ??= new()).Add(m.Area);
            var cells = new StringBuilder();
            for (int part = 1; part < area.Length; ++part)
            {
                if (area[part] == 0)
                {
                    cells.Append($" {part}:none");
                    Warn($"{s.Name}: no module under part {part}, so it never comes off");
                    continue;
                }
                cells.Append($" {part}:{area[part]} {ChanceToGo(modulesOf[part]):0%}");
            }
            Line($"    {s.Name,-36}{cells}");
        }
    }

    // a death at a time in a random order, each past PartLossDeadShare but the last rolling as the game does; one roll per death, where the game rolls once per update with deaths
    static float ChanceToGo(List<int> moduleAreas)
    {
        var random = new Random(1);
        int[] areas = moduleAreas.ToArray();
        int total = areas.Sum();
        const int tries = 4000;
        double gone = 0;
        for (int t = 0; t < tries; ++t)
        {
            for (int i = areas.Length - 1; i > 0; --i)
            {
                int j = random.Next(i + 1);
                (areas[i], areas[j]) = (areas[j], areas[i]);
            }
            double stays = 1.0;
            int dead = 0;
            foreach (int a in areas)
            {
                dead += a;
                float chance = dead / (float)total - Ship.PartLossDeadShare;
                if (dead < total && chance > 0f)
                    stays *= 1.0 - chance;
            }
            gone += 1.0 - stays;
        }
        return (float)(gone / tries);
    }

    void CheckInsides(ShipHull hull, GameContentManager content)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        hull.GetPartBounds(0, out _, out _, out int numParts);
        for (int part = 0; part < numParts; ++part)
        {
            if (!hull.GetPartBounds(part, out Vector3 c, out float radius, out _))
                continue;
            min = Vector3.Min(min, c - new Vector3(radius));
            max = Vector3.Max(max, c + new Vector3(radius));
        }
        Vector3 center = (min + max) * 0.5f;
        float half = Math.Max(max.X - min.X, max.Y - min.Y) * 0.6f;
        Matrix world = Matrix.CreateTranslation(-center) * Matrix.CreateRotationX(MathHelper.Pi);
        var views = new (string View, Matrix V, Matrix P)[]
        {
            ("from above", Matrix.CreateLookAt(new Vector3(0, 0, 4000f), Vector3.Zero, Vector3.Up), Matrix.CreateOrthographic(half * 2f, half * 2f, 1f, 8000f)),
            ("from the side", Matrix.CreateLookAt(new Vector3(-half * 1.6f, 0f, half * 2.2f), new Vector3(-half * 0.2f, 0f, 0f), Vector3.Up),
                              Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(45f), 1f, 1f, 20000f)),
        };
        foreach (var (view, v, p) in views)
        {
            if (!hull.LoadModel(out SceneObject whole, content) || !hull.LoadModel(out SceneObject damaged, content))
                return;
            whole.World = damaged.World = world;
            whole.Visibility = damaged.Visibility = ObjectVisibility.Rendered;
            damaged.PartShown = Enumerable.Repeat(1f, numParts).ToArray(); // drawn as a ship with a part lost is, every part on
            Color[] a = Shot(whole, v, p), b = Shot(damaged, v, p);
            int drawn = 0, differ = 0;
            for (int i = 0; i < a.Length; ++i)
            {
                if (a[i] != Background)
                    ++drawn;
                if (Math.Abs(a[i].R - b[i].R) > 8 || Math.Abs(a[i].G - b[i].G) > 8 || Math.Abs(a[i].B - b[i].B) > 8)
                    ++differ;
            }
            float share = differ / (float)Math.Max(1, drawn);
            string shots = Environment.GetEnvironmentVariable("CUT_SHOTS");
            if (!string.IsNullOrEmpty(shots))
                SaveShots(Path.Combine(shots, $"{hull.HullName.Replace('/', '_')}_{view.Replace(' ', '_')}"), a, b);
            Line($"  burnt insides showing through the hull {view}: {differ} of {drawn} pixels ({share:0.0%})");
            if (share > 0.01f)
                Warn($"{share:0.0%} of the hull {view} shows its insides when drawn as damaged: a hole, a thin wall or faces wound the wrong way");
        }
    }

    // env CUT_SHOTS=<folder>: each view as <hull>_<view>_whole.ppm, _damaged.ppm and _diff.ppm (differing pixels red)
    static void SaveShots(string stem, Color[] whole, Color[] damaged)
    {
        var diff = new Color[whole.Length];
        for (int i = 0; i < whole.Length; ++i)
        {
            bool differs = Math.Abs(whole[i].R - damaged[i].R) > 8 || Math.Abs(whole[i].G - damaged[i].G) > 8 || Math.Abs(whole[i].B - damaged[i].B) > 8;
            diff[i] = differs ? new Color(255, 0, 0) : new Color(whole[i].R / 3, whole[i].G / 3, whole[i].B / 3);
        }
        WritePpm(stem + "_whole.ppm", whole);
        WritePpm(stem + "_damaged.ppm", damaged);
        WritePpm(stem + "_diff.ppm", diff);
    }

    static void WritePpm(string path, Color[] pixels)
    {
        using var f = File.Create(path);
        byte[] header = System.Text.Encoding.ASCII.GetBytes($"P6\n{Size} {Size}\n255\n");
        f.Write(header, 0, header.Length);
        var rgb = new byte[pixels.Length * 3];
        for (int i = 0; i < pixels.Length; ++i)
        {
            rgb[i * 3] = pixels[i].R;
            rgb[i * 3 + 1] = pixels[i].G;
            rgb[i * 3 + 2] = pixels[i].B;
        }
        f.Write(rgb, 0, rgb.Length);
    }

    static readonly Color Background = new(8, 10, 16);
    const int Size = 512;

    Color[] Shot(SceneObject so, Matrix view, Matrix projection)
    {
        GraphicsDevice device = Game.GraphicsDevice;
        using var scene = new SceneInterface(Game.Graphics);
        scene.LightManager.Submit(new DirectionalLight { Name = "Key", Direction = new(0.45f, -0.55f, -0.70f), DiffuseColor = new(1f, 1f, 1f), Intensity = 1.75f, Enabled = true });
        scene.LightManager.Submit(new DirectionalLight { Name = "Fill", Direction = new(-0.60f, 0.30f, -0.75f), DiffuseColor = new(0.85f, 0.88f, 0.92f), Intensity = 0.8f, Enabled = true });
        scene.ObjectManager.Submit(so);
        var state = new SceneState();
        state.BeginFrameRendering(ref view, ref projection, 0f, null, false);
        scene.BeginFrameRendering(state);
        using var rt = new RenderTarget2D(device, Size, Size, false, SurfaceFormat.Color, DepthFormat.Depth24);
        RenderTargetBinding[] previous = device.GetRenderTargets();
        try
        {
            device.SetRenderTarget(rt);
            device.Clear(Background);
            scene.RenderScene();
        }
        finally
        {
            device.SetRenderTargets(previous);
        }
        var pixels = new Color[Size * Size];
        rt.GetData(pixels);
        return pixels;
    }
}
