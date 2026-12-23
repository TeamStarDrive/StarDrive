using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Gameplay;
using Ship_Game.Graphics.Particles;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = SDGraphics.Matrix;
using Vector2 = SDGraphics.Vector2;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Ship_Game.Graphics;

// Draws chain lightning bolts (ChainBeam), see docs/chain-lightning.md
public sealed class ChainLightningRenderer : IDisposable
{
    const int MaxVertices = 8192;
    const int MaxImpactVertices = 2048;
    const int MaxDepth = 8;
    const int MaxFarDepth = 6;            // zoomed out at most 64, so a long bolt never reads as a few straight lines
    const float PieceLength = 45f;
    const float FarPieceLength = 120f;
    const int ForkDepth = 3;
    const float StrandSplit = 0.67f;
    const float ThicknessShare = 0.5f; // a bolt is BeamThickness wide, half a normal beam's width
    const float JumpThickness = 0.55f;
    const float AfterglowLevel = 0.3f;
    const float GhostStart = 0.3f;
    const float GhostShare = 0.5f;
    const float ExtraWeaponThickness = 0.15f;
    const float MaxGroupThickness = 2f;
    const float ScrollPerSecond = 3f;
    const float StrandWidth = 0.65f;
    const float ForkWidth = 0.4f;
    const float MinPartThickness = 4f;    // strands and forks never narrower than this (8 wide), so the texture holds
    const float StrandDrift = 0.04f;
    // the thinnest a bolt is ever drawn on screen, in pixels, so zooming out never shrinks it out of sight
    const float MinTrunkPixels = 3f, MinJumpPixels = 2f, MinCorePixels = 1f;

    float WorldPerPixel;

    internal float NarrowestWidth { get; private set; }

    readonly GraphicsDevice Device;
    BasicEffect Fx;
    Texture2D Glow;
    Texture2D ImpactGlow;
    Texture2D StripTexture;
    string StripTextureName;

    readonly VertexPositionColorTexture[] Vertices = new VertexPositionColorTexture[MaxVertices];
    readonly VertexPositionColorTexture[] ImpactVertices = new VertexPositionColorTexture[MaxImpactVertices];
    static readonly short[] QuadIndices = CreateQuadIndices(MaxImpactVertices);
    readonly short[] StripIndices = new short[MaxVertices * 3];
    int NumVertices, NumIndices, NumImpactVertices;
    readonly Vector2[] Path = new Vector2[(1 << MaxDepth) + 1];
    readonly Vector2[] Part = new Vector2[(1 << MaxDepth) + 1];
    float Z;
    float Scroll;
    int FlickerSeed;

    const float TipFlickersPerSecond = 30f;

    internal int TipsBuilt { get; private set; }

    readonly Dictionary<long, int> WeaponsPerBolt = new();
    readonly HashSet<long> DrawnBolts = new();
    readonly HashSet<long> DrawnJumps = new();
    readonly Array<string> TextureNames = new();

    internal int ArcsDrawn { get; private set; }
    int MaxVerticesDrawn = int.MaxValue;
    bool Full => VerticesBuilt >= MaxVerticesDrawn;

    internal int VerticesBuilt { get; private set; }
    internal int ImpactVerticesBuilt { get; private set; }
    internal int TrianglesBuilt { get; private set; }
    internal int StripBatches { get; private set; }
    internal int ImpactStrikes { get; private set; }

    public ChainLightningRenderer(GraphicsDevice device)
    {
        Device = device;
        if (device != null)
        {
            Glow = CreateStripGlow(device);
            ImpactGlow = CreateRoundGlow(device);
            Fx = new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true };
        }
    }

    public void Dispose()
    {
        Mem.Dispose(ref Fx);
        Mem.Dispose(ref Glow);
        Mem.Dispose(ref ImpactGlow);
    }

    // each bolt strikes on its own phase so they do not flash together
    internal static float SecondsIntoStrike(int boltId, double simTime, float restrikes, out long strike)
    {
        double clock = simTime * restrikes + (boltId * 0.6180339887) % 1.0;
        strike = (long)Math.Floor(clock);
        return (float)(clock - strike) / restrikes;
    }

    internal static float GrowFraction(float secondsIn, float growTime)
        => growTime <= 0f ? 1f : (secondsIn / growTime).Clamped(0f, 1f);

    internal static float StrikeBrightness(float secondsIn, float period, float afterglow)
    {
        if (afterglow <= 0f)
            return 1f;
        float fadeStart = period - afterglow;
        if (secondsIn <= fadeStart)
            return 1f;
        float u = ((secondsIn - fadeStart) / afterglow).Clamped(0f, 1f);
        return 1f - (1f - AfterglowLevel) * u;
    }

    internal static float GhostBrightness(float secondsIn, float period)
    {
        float u = secondsIn / (period * GhostShare);
        return u >= 1f ? 0f : GhostStart * (1f - u);
    }

    internal static int DepthFor(float length, bool detailed)
    {
        float pieces = length / (detailed ? PieceLength : FarPieceLength);
        int depth = (int)Math.Ceiling(Math.Log(Math.Max(pieces, 1f), 2));
        return depth.Clamped(detailed ? 4 : 2, detailed ? MaxDepth : MaxFarDepth);
    }

    public void Draw(Beam[] beams, double simTime, bool detailed, in Matrix view, in Matrix projection,
                     ParticleManager particles = null, float worldPerPixel = 0f)
    {
        VerticesBuilt = ImpactVerticesBuilt = TrianglesBuilt = StripBatches = ImpactStrikes = 0;
        ArcsDrawn = 0;
        int cap = GlobalStats.Defaults.MaxChainVerticesDrawn;
        MaxVerticesDrawn = cap > 0 ? cap : int.MaxValue;
        NarrowestWidth = float.MaxValue;
        WorldPerPixel = worldPerPixel;
        Scroll = -(float)(simTime * ScrollPerSecond % 1.0);
        FlickerSeed = (int)(simTime * TipFlickersPerSecond);
        TipsBuilt = 0;
        if (Fx != null)
        {
            Fx.View = view;
            Fx.Projection = projection;
            Fx.World = Microsoft.Xna.Framework.Matrix.Identity;
        }

        WeaponsPerBolt.Clear();
        DrawnBolts.Clear();
        DrawnJumps.Clear();
        TextureNames.Clear();
        for (int i = 0; i < beams.Length; ++i)
        {
            if (beams[i] is ChainBeam { Active: true, Weapon: not null } bolt)
            {
                long key = BoltKey(bolt);
                WeaponsPerBolt[key] = WeaponsPerBolt.TryGetValue(key, out int n) ? n + 1 : 1;
                string name = TextureName(bolt.Weapon);
                if (!TextureNames.Contains(name))
                    TextureNames.Add(name);
            }
        }

        // one texture at a time, so each is one batch however the bolts are ordered
        for (int t = 0; t < TextureNames.Count && !Full; ++t)
        {
            string name = TextureNames[t];
            if (name != StripTextureName)
            {
                Flush();
                StripTextureName = name;
                StripTexture = TextureFor(name);
            }
            for (int i = 0; i < beams.Length && !Full; ++i)
            {
                if (beams[i] is ChainBeam { Active: true, Weapon: not null } bolt && TextureName(bolt.Weapon) == name)
                {
                    long key = BoltKey(bolt);
                    // another weapon of the same ship at the same target drew the trunk
                    bool trunk = DrawnBolts.Add(key);
                    AddBolt(bolt, simTime, detailed, particles, WeaponsPerBolt.TryGetValue(key, out int weapons) ? weapons : 1, trunk);
                }
            }
        }
        Flush();
        FlushImpacts();
    }

    // two ships firing at each other are two bolts
    static long BoltKey(ChainBeam bolt) => ((long)(bolt.Owner?.Id ?? -bolt.Id) << 32) | (uint)(bolt.TargetShip?.Id ?? 0);

    static long PairKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    // a beam texture is a picture of a beam, not a glow to lay along a jagged bolt: only ChainTexture replaces the soft glow
    internal static string TextureName(IWeaponTemplate w) => w.ChainTexture ?? "";

    // a bolt's first jumps leave from where the bolt strikes, not from its target's center
    internal static Vector2 JumpStart(ChainBeam bolt, Ships.Ship from) => from == bolt.TargetShip ? bolt.ActualHitDestination : from.Position;

    Texture2D TextureFor(string name)
    {
        if (Device == null)
            return null;
        if (name.IsEmpty())
            return Glow;
        if (!Textures.TryGetValue(name, out Texture2D texture))
            Textures[name] = texture = ResourceManager.TextureOrNull("Beams/" + name)?.Texture ?? Glow;
        return texture;
    }

    readonly Dictionary<string, Texture2D> Textures = new();

    void AddBolt(ChainBeam bolt, double simTime, bool detailed, ParticleManager particles = null, int weapons = 1,
                        bool trunk = true)
    {
        IWeaponTemplate w = bolt.Weapon;
        float period = 1f / w.ChainRestrikes;
        float secondsIn = SecondsIntoStrike(bolt.Id, simTime, w.ChainRestrikes, out long strike);
        float groupThickness = Math.Min(MaxGroupThickness, 1f + ExtraWeaponThickness * (weapons - 1));
        float thickness = Math.Max(1f, bolt.Thickness * ThicknessShare) * groupThickness;
        thickness = Math.Max(thickness, MinTrunkPixels * 0.5f * WorldPerPixel);
        Z = bolt.BeamHeight;

        float grow = GrowFraction((float)(simTime - bolt.FireTime), w.ChainGrowTime);
        bool crawling = grow < 1f;
        SecondsIntoStrike(bolt.Id, bolt.FireTime, w.ChainRestrikes, out long fireStrike);
        int seed = StrikeSeed(bolt, crawling ? fireStrike : strike);
        float ghost = crawling ? 0f : GhostBrightness(secondsIn, period);
        float brightness = crawling ? 1f : StrikeBrightness(secondsIn, period, w.ChainAfterglow);

        float sincePulse = (float)(simTime - bolt.LastPulseTime);
        float impactScale = ImpactStrikeScale(sincePulse, w.ChainImpact);

        if (trunk)
        {
            SpawnImpactStrike(bolt, particles);
            if (ghost > 0f)
                AddLightning(bolt.Source, bolt.ActualHitDestination, thickness, 1f, StrikeSeed(bolt, strike - 1), detailed,
                             Look.Ghost(w, ghost), impact: false);

            var main = new Look(w, brightness, detailed, detailed ? w.ChainStrands : 0, detailed ? w.ChainForks : 0, impactScale);
            AddLightning(bolt.Source, bolt.ActualHitDestination, thickness, grow, seed, detailed, main, impact: true);
            ++ArcsDrawn;
        }

        ReadOnlySpan<ChainBeam.ChainArc> arcs = bolt.Arcs;
        if (arcs.Length == 0)
            return;

        float jumpGrowTime = w.ChainJumpGrowTime;
        for (int i = 0; i < arcs.Length && !Full; ++i)
        {
            ChainBeam.ChainArc arc = arcs[i];
            if (arc.From == null || arc.To == null || !arc.To.Active)
                continue;
            float sinceStart = (float)(simTime - arc.StartTime);
            float jumpGrow = GrowFraction(sinceStart, jumpGrowTime);
            var jump = new Look(w, brightness, detailed, strands: detailed ? w.ChainStrands : 0, forks: detailed ? 1 : 0,
                                ImpactStrikeScale(sinceStart - jumpGrowTime, w.ChainImpact));
            if (jumpGrow <= 0f)
                continue;
            if (!DrawnJumps.Add(PairKey(arc.From.Id, arc.To.Id)))
                continue;
            float jumpThickness = Math.Max(1.5f, thickness * JumpThickness * arc.Power);
            jumpThickness = Math.Max(jumpThickness, MinJumpPixels * 0.5f * WorldPerPixel);
            bool jumpCrawling = jumpGrow < 1f;
            int jumpSeed = (jumpCrawling ? StrikeSeed(bolt, fireStrike + i) : seed) + (i + 1) * 31;
            AddLightning(JumpStart(bolt, arc.From), arc.To.Position, jumpThickness, jumpGrow, jumpSeed, detailed, jump, impact: true);
            ++ArcsDrawn;

            if (!jumpCrawling && !arc.Sparked && particles != null && detailed)
            {
                bolt.MarkArcSparked(i);
                SpawnArrivalSparks(arc.To.Position, w, particles);
            }
        }
    }

    static int StrikeSeed(ChainBeam bolt, long strike) => unchecked((int)strike * 7919 + bolt.Id * 104729);

    const float ImpactStrikeSeconds = 0.15f;
    const float ImpactStrikeFlare = 2.5f;

    internal static float ImpactStrikeScale(float sincePulse, float impact)
    {
        if (impact <= 0f || sincePulse < 0f || sincePulse >= ImpactStrikeSeconds)
            return 1f;
        return 1f + ImpactStrikeFlare * impact * (1f - sincePulse / ImpactStrikeSeconds);
    }

    void SpawnImpactStrike(ChainBeam bolt, ParticleManager particles)
    {
        IWeaponTemplate w = bolt.Weapon;
        if (w.ChainImpact <= 0f || bolt.LastPulseTime <= 0.0 || bolt.ImpactShownFor == bolt.LastPulseTime)
            return;
        bolt.ImpactShownFor = bolt.LastPulseTime;
        ++ImpactStrikes;
        if (particles == null)
            return;

        var hit = new SDGraphics.Vector3(bolt.ActualHitDestination, Z);
        particles.Flash.AddParticle(hit, SDGraphics.Vector3.Zero, w.ChainImpact, w.ChainBoltColor);
        particles.BlueSparks.AddParticle(hit, new SDGraphics.Vector3(30f * w.ChainImpact));
        particles.Lightning.AddParticle(hit);
    }

    void SpawnArrivalSparks(Vector2 at, IWeaponTemplate w, ParticleManager particles)
    {
        if (w.ChainImpact <= 0f)
            return;
        var pos = new SDGraphics.Vector3(at, Z);
        particles.BlueSparks.AddParticle(pos, new SDGraphics.Vector3(20f * w.ChainImpact));
        particles.Lightning.AddParticle(pos);
    }

    readonly struct Look
    {
        public readonly float Roughness, Curve, Brightness, ImpactScale, StrandThickness;
        public readonly Color Color, StrandColor;
        public readonly bool Detailed, IsGhost;
        public readonly int Strands, Forks;

        public Look(IWeaponTemplate w, float brightness, bool detailed, int strands, int forks, float impactScale, bool isGhost = false)
        {
            Roughness = w.ChainRoughness;
            Curve = w.ChainCurve;
            Color = w.ChainBoltColor;
            StrandColor = w.ChainStrandBoltColor;
            StrandThickness = w.ChainStrandThickness;
            Brightness = brightness;
            Detailed = detailed;
            Strands = strands;
            Forks = forks;
            ImpactScale = impactScale;
            IsGhost = isGhost;
        }

        public static Look Ghost(IWeaponTemplate w, float brightness)
            => new(w, brightness, detailed: false, strands: 0, forks: 0, impactScale: 1f, isGhost: true);
    }

    void AddLightning(Vector2 a, Vector2 b, float thickness, float grow, int seed, bool detailed, in Look look, bool impact)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 1f || grow <= 0f)
            return;
        Vector2 side = (delta / length).LeftVector();

        int n = BuildPath(Path, a, b, side, length, seed, DepthFor(length, detailed), look.Roughness, look.Curve,
                          crackle: thickness * 0.5f, minZigzag: thickness * 2f);
        float reach = grow * n;
        bool braid = look.Strands >= 2;
        int split = braid ? (int)(n * StrandSplit) : n;
        AddPath(Path, n, reach, thickness, look.Color, look.Brightness, look, vStart: 0f, vEnd: 1f);

        if (braid && reach > split)
        {
            // thinner than the bolt they hug, and never so narrow that the texture breaks up into dots
            float strandThickness = Math.Min(thickness * 0.6f, Math.Max(MinPartThickness, thickness * StrandWidth * look.StrandThickness));
            for (int s = 0; s < look.Strands; ++s)
            {
                int pieces = BuildStrand(Part, Path, split, n, seed, s, look.Strands, look.Roughness, strandThickness);
                AddPath(Part, pieces, reach - split, strandThickness, look.StrandColor, look.Brightness, look,
                        vStart: split / (float)n, vEnd: 1f);
            }
        }

        for (int f = 0; f < look.Forks && n > 2; ++f)
        {
            int k = 1 + (int)((Noise(seed, 100 + f) * 0.5f + 0.5f) * (split - 2));
            if (k >= reach || k <= 0 || k >= n)
                continue;
            Vector2 along = (Path[k + 1] - Path[k - 1]).Normalized();
            float angle = 0.4f + 0.4f * Math.Abs(Noise(seed, 200 + f));
            float turn = Noise(seed, 300 + f) >= 0f ? 1f : -1f;
            Vector2 forkDir = along * (float)Math.Cos(angle) + along.LeftVector() * ((float)Math.Sin(angle) * turn);
            float forkLength = Math.Min(length * 0.06f, thickness * 12f) * (0.6f + 0.4f * Math.Abs(Noise(seed, 400 + f)));
            float forkThickness = Math.Max(MinPartThickness, thickness * ForkWidth);
            int forkPieces = BuildPath(Part, Path[k], Path[k] + forkDir * forkLength, forkDir.LeftVector(), forkLength,
                                       seed + 500 + f, ForkDepth, look.Roughness, 0f, crackle: forkThickness * 0.5f, minZigzag: 0f);
            AddPath(Part, forkPieces, forkPieces, forkThickness, look.StrandColor, look.Brightness * 0.8f, look, 0f, 1f);
        }

        if (impact && grow >= 1f)
            AddImpact(b, thickness * 5f * (0.6f + 0.4f * look.Brightness) * look.ImpactScale, look.Color,
                      Math.Min(1f, look.Brightness * look.ImpactScale));

        if (grow < 1f && !look.IsGhost)
        {
            float atPiece = Math.Min(reach, n);
            int whole = Math.Min((int)atPiece, n - 1);
            Vector2 tip = Path[whole] + (Path[whole + 1] - Path[whole]) * (atPiece - whole);
            tip += side * (Noise(FlickerSeed, seed) * thickness * 0.8f);
            float flicker = 0.7f + 0.3f * Math.Abs(Noise(FlickerSeed + 1, seed));
            AddTip(tip, thickness * 3.5f * flicker, look.Color, flicker);
        }
    }

    // `minZigzag`: so a short, thick bolt zigzags wider than itself and never reads as a straight ribbon
    internal static int BuildPath(Vector2[] points, Vector2 a, Vector2 b, Vector2 side, float length,
                                  int seed, int depth, float roughness, float curve, float crackle, float minZigzag)
    {
        int n = 1 << depth;
        points[0] = a;
        points[n] = b;
        float amplitude = roughness * Math.Max(length * 0.06f, Math.Min(minZigzag, length * 0.15f));
        int level = 0;
        for (int step = n; step > 1; step >>= 1, ++level)
        {
            int half = step >> 1;
            float levelAmplitude = amplitude * (0.75f + 0.5f * Math.Abs(Noise(seed, 5000 + level)));
            for (int i = half; i < n; i += step)
                points[i] = (points[i - half] + points[i + half]) * 0.5f + side * (Jag(seed + level * 7919, i) * levelAmplitude);
            amplitude *= 0.5f;
        }

        float bow = curve * length * 0.5f * Noise(seed, 7);
        for (int i = 1; i < n; ++i)
            points[i] += side * ((float)Math.Sin(Math.PI * i / n) * bow);

        // round the big zigzags' corners, then small wiggles on top
        Vector2 before = points[0];
        for (int i = 1; i < n; ++i)
        {
            Vector2 here = points[i];
            points[i] = before * 0.25f + here * 0.5f + points[i + 1] * 0.25f;
            before = here;
        }
        // irregular, as real lightning: uneven pieces, straighter runs, now and then a sharper kink
        float jitter = crackle * roughness;
        Vector2 along = (b - a) / length;
        float pieceLength = length / n;
        for (int i = 1; i < n; ++i)
        {
            bool straightRun = Noise(seed + 31337, i / 3) < -0.2f;
            float kink = Noise(seed + 4242, i) > 0.8f ? 2.5f : 1f;
            float wiggle = straightRun ? 0f : Jag(seed + 104729, i) * jitter * kink;
            points[i] += side * wiggle + along * (Noise(seed + 977, i) * 0.35f * pieceLength);
        }
        return n;
    }

    internal static float Jag(int seed, int index)
    {
        float n = Noise(seed, index);
        return n * Math.Abs(n);
    }

    // a strand hugging `path` from point `start` to `end`, weaving across it; returns its pieces
    internal static int BuildStrand(Vector2[] points, Vector2[] path, int start, int end,
                                    int seed, int strand, int strands, float roughness, float strandThickness)
    {
        int pieces = end - start;
        float length = path[start].Distance(path[end]);
        float phase = strand * 2f * (float)Math.PI / strands;
        for (int k = 0; k <= pieces; ++k)
        {
            float u = k / (float)pieces;
            int i = start + k;
            Vector2 along = path[Math.Min(i + 1, end)] - path[Math.Max(i - 1, start)];
            Vector2 side = along.Normalized().LeftVector();
            float limit = StrandLimit(length, u, strandThickness);
            float weave = (float)Math.Sin(u * 4f * Math.PI + phase) * 0.75f;
            float crackle = Jag(seed + strand * 97, k) * 0.25f * roughness;
            points[k] = path[i] + side * ((weave + crackle) * limit);
        }
        return pieces;
    }

    static float StrandLimit(float length, float u, float strandThickness)
        => Math.Min(StrandDrift * (1f - u) * length, strandThickness * 1.5f) * Math.Min(1f, u * 4f);

    internal static float MaxStrandOffset(float length, float u, float strandThickness)
        => StrandLimit(length, u, strandThickness);

    void AddPath(Vector2[] points, int pieces, float reach, float thickness, Color color, float brightness, in Look look,
                 float vStart, float vEnd)
    {
        int whole = Math.Min((int)reach, pieces);
        float vPerPiece = (vEnd - vStart) / pieces;
        int count = 0;
        for (int k = 0; k <= whole; ++k)
        {
            Ribbon[count] = points[k];
            RibbonV[count++] = vStart + k * vPerPiece;
        }
        float part = reach - whole;
        if (part > 0f && whole < pieces)
        {
            Ribbon[count] = points[whole] + (points[whole + 1] - points[whole]) * part;
            RibbonV[count++] = vStart + (whole + part) * vPerPiece;
        }
        if (count < 2)
            return;

        float width = thickness * 2f;
        AddRibbon(count, width, Faded(color, brightness));
        if (!look.IsGhost) // never thinner than a pixel, so the bright center shows when zoomed out
            AddRibbon(count, Math.Max(width * 0.3f, MinCorePixels * WorldPerPixel), Faded(Color.White, 0.8f * brightness));
    }

    readonly Vector2[] Ribbon = new Vector2[(1 << MaxDepth) + 2];
    readonly float[] RibbonV = new float[(1 << MaxDepth) + 2];
    readonly Vector2[] RibbonSide = new Vector2[(1 << MaxDepth) + 2];

    void AddRibbon(int count, float width, Color color)
    {
        NarrowestWidth = Math.Min(NarrowestWidth, width);
        float half = width * 0.5f;
        Vector2 lastDir = Vector2.Zero;
        for (int k = 0; k < count; ++k)
        {
            Vector2 into = k > 0 ? Ribbon[k] - Ribbon[k - 1] : Ribbon[1] - Ribbon[0];
            Vector2 outOf = k < count - 1 ? Ribbon[k + 1] - Ribbon[k] : into;
            Vector2 dir = into.Normalized() + outOf.Normalized();
            if (dir.Length() < 0.001f)
                dir = lastDir.Length() > 0f ? lastDir : outOf;
            dir = dir.Normalized();
            lastDir = dir;
            float keep = Math.Max(0.5f, Math.Abs(dir.Dot(outOf.Normalized())));
            RibbonSide[k] = dir.LeftVector() * (half / keep);
        }

        if (NumVertices + count * 2 > MaxVertices)
            Flush();
        int first = NumVertices;
        for (int k = 0; k < count; ++k)
        {
            Vector2 left = Ribbon[k] - RibbonSide[k], right = Ribbon[k] + RibbonSide[k];
            float v = RibbonV[k] + Scroll;
            Vertices[first + 2 * k]     = new(new XnaVector3(left.X, left.Y, Z), color, new XnaVector2(0f, v));
            Vertices[first + 2 * k + 1] = new(new XnaVector3(right.X, right.Y, Z), color, new XnaVector2(1f, v));
        }
        for (int k = 0; k < count - 1; ++k)
        {
            short a = (short)(first + 2 * k);
            int i = NumIndices + 6 * k;
            StripIndices[i + 0] = a;
            StripIndices[i + 1] = (short)(a + 1);
            StripIndices[i + 2] = (short)(a + 2);
            StripIndices[i + 3] = (short)(a + 2);
            StripIndices[i + 4] = (short)(a + 1);
            StripIndices[i + 5] = (short)(a + 3);
        }
        NumVertices += count * 2;
        NumIndices += (count - 1) * 6;
        VerticesBuilt += count * 2;
        TrianglesBuilt += (count - 1) * 2;
    }

    // premultiplied, as the stacking blend ignores alpha
    internal static Color Faded(Color c, float alpha)
    {
        float a = alpha.Clamped(0f, 1f);
        return new((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)(255f * a));
    }

    // a repeatable number in [-1, 1] for a seed and an index: no Random object, no allocation
    static float Noise(int seed, int index)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u ^ (uint)index * 0x85EBCA77u;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0x800000 - 1f;
        }
    }

    void AddImpact(Vector2 at, float size, Color color, float brightness)
    {
        if (NumImpactVertices + 8 > MaxImpactVertices)
            FlushImpacts();
        AddGlowQuad(at, size, Faded(color, 0.7f * brightness));
        AddGlowQuad(at, size * 0.35f, Faded(Color.White, brightness));
        ImpactVerticesBuilt += 8;
    }

    void AddTip(Vector2 at, float size, Color color, float brightness)
    {
        if (NumImpactVertices + 8 > MaxImpactVertices)
            FlushImpacts();
        AddGlowQuad(at, size, Faded(color, 0.8f * brightness));
        AddGlowQuad(at, size * 0.4f, Faded(Color.White, brightness));
        TipsBuilt++;
    }

    void AddGlowQuad(Vector2 at, float size, Color color)
    {
        var r = new Vector2(size * 0.5f, 0f);
        var u = new Vector2(0f, size * 0.5f);
        Vector2 a0 = at - r - u, a1 = at + r - u, b0 = at - r + u, b1 = at + r + u;
        int i = NumImpactVertices;
        ImpactVertices[i + 0] = new(new XnaVector3(a0.X, a0.Y, Z), color, new XnaVector2(0f, 0f));
        ImpactVertices[i + 1] = new(new XnaVector3(a1.X, a1.Y, Z), color, new XnaVector2(1f, 0f));
        ImpactVertices[i + 2] = new(new XnaVector3(b0.X, b0.Y, Z), color, new XnaVector2(0f, 1f));
        ImpactVertices[i + 3] = new(new XnaVector3(b1.X, b1.Y, Z), color, new XnaVector2(1f, 1f));
        NumImpactVertices += 4;
    }

    void Flush()
    {
        if (NumVertices > 0)
        {
            ++StripBatches;
            DrawBatch(Vertices, NumVertices, StripIndices, NumIndices / 3, StripTexture ?? Glow, wrap: true);
        }
        NumVertices = NumIndices = 0;
    }

    void FlushImpacts()
    {
        if (NumImpactVertices > 0)
            DrawBatch(ImpactVertices, NumImpactVertices, QuadIndices, NumImpactVertices / 2, ImpactGlow, wrap: false);
        NumImpactVertices = 0;
    }

    // overlapping bolts keep the brighter of their glows instead of adding up to white, so ships stay visible in big fights
    internal static readonly BlendState StackingBlend = new()
    {
        Name = "ChainLightningStacking",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Max,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Max,
    };

    void DrawBatch(VertexPositionColorTexture[] vertices, int numVertices, short[] indices, int triangles, Texture2D texture, bool wrap)
    {
        if (Device == null)
            return;
        RenderStates.BasicBlendMode(Device, additive: true, depthWrite: false);
        Device.BlendState = StackingBlend;
        SamplerState sampler = Device.SamplerStates[0];
        Device.SamplerStates[0] = wrap ? SamplerState.LinearWrap : SamplerState.LinearClamp;
        Fx.Texture = texture;
        foreach (EffectPass pass in Fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            Device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, numVertices, indices, 0, triangles);
        }
        Device.SamplerStates[0] = sampler;
    }

    static short[] CreateQuadIndices(int maxVertices)
    {
        var indices = new short[maxVertices / 4 * 6];
        for (int q = 0, i = 0; q < maxVertices / 4; ++q, i += 6)
        {
            short v = (short)(q * 4);
            indices[i + 0] = v;
            indices[i + 1] = (short)(v + 1);
            indices[i + 2] = (short)(v + 2);
            indices[i + 3] = (short)(v + 2);
            indices[i + 4] = (short)(v + 1);
            indices[i + 5] = (short)(v + 3);
        }
        return indices;
    }

    static Texture2D CreateStripGlow(GraphicsDevice device)
    {
        const int width = 32, height = 4;
        var pixels = new Color[width * height];
        for (int x = 0; x < width; ++x)
        {
            float fromCenter = Math.Abs((x + 0.5f) / width - 0.5f) * 2f;
            float glow = (float)Math.Exp(-fromCenter * fromCenter * 4f) * (1f - fromCenter);
            for (int y = 0; y < height; ++y)
                pixels[y * width + x] = new Color(glow, glow, glow, glow);
        }
        return CreateTexture(device, width, height, pixels);
    }

    static Texture2D CreateRoundGlow(GraphicsDevice device)
    {
        const int size = 64;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                float glow = d >= 1f ? 0f : (float)Math.Exp(-d * d * 4f) * (1f - d);
                pixels[y * size + x] = new Color(glow, glow, glow, glow);
            }
        }
        return CreateTexture(device, size, size, pixels);
    }

    static Texture2D CreateTexture(GraphicsDevice device, int width, int height, Color[] pixels)
    {
        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }
}
