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

/// <summary>
/// Draws chain lightning bolts (ChainBeam), set per weapon in its XML (see WeaponTemplate).
///
/// THE LOOK: every piece of a bolt is drawn like a normal textured beam (Beam.Draw): the weapon's
/// BeamTexture (or ChainTexture) at the beam's width (2 x BeamThickness), its texture running along the
/// bolt and scrolling as a beam's does, tinted by ChainColor (the texture carries its own glow), and a thin
/// white core on top. On top of that glowing beam the SHAPE makes it read as lightning, not a ribbon:
///   - one trunk with a gentle overall bow (ChainCurve, a new random bend each strike), finely kinked by
///     midpoint displacement with small offsets (ChainRoughness) over enough pieces that no piece is
///     long and straight, plus a small crackle at every point;
///   - only in its last third it splits into ChainStrands (2-3) braided strands that stay close together
///     and meet again on the target, plus ChainForks short dead-end forks;
///   - each strike grows out of the weapon over ChainGrowTime (jumps faster), re-strikes ChainRestrikes
///     times a second with a new shape, fades through a dim afterglow (ChainAfterglow), and leaves one
///     faint ghost of the last shape; a bright impact glow flares on every pulse (ChainImpact).
///   - one bolt per jump: bolts from the same ship to the same target are drawn as one, a little thicker
///     per extra weapon, and a jump between the same two ships is drawn once.
///
/// Performance, for hundreds of bolts on screen:
///   - all pieces go into shared vertex buffers, drawn in a few batched calls (a new batch only when the
///     texture changes);
///   - nothing is allocated per bolt or per frame: shapes are rebuilt each frame from a seed that changes
///     only once per strike, in small reused point buffers, and the "drawn already" sets are reused;
///   - at most Globals MaxChainVerticesDrawn vertices a frame; the bolts past it still strike, unseen;
///   - zoomed out past ship view: fewer pieces, two layers, no strands or forks. Off-screen bolts and
///     anything beyond planet view are never passed in (UniverseObjectManager.VisibleBeams). Damage never
///     depends on drawing: ChainBeam's pulses deal it.
/// The geometry works without a graphics device (device null), so tests can check it.
/// </summary>
public sealed class ChainLightningRenderer : IDisposable
{
    const int MaxVertices = 8192;         // strip vertices per batch; a full batch is drawn and the buffer reused
    const int MaxImpactVertices = 2048;   // impact glow vertices per batch
    const int MaxDepth = 8;               // at most 256 pieces for one bolt, so a 10000 long one still kinks every 40
    const int MaxFarDepth = 6;            // zoomed out at most 64, so a long bolt never reads as a few straight lines
    const float PieceLength = 45f;        // zoomed in, a bolt gets about one piece per this much length...
    const float FarPieceLength = 120f;    // ...and zoomed out one per this much
    const int StrandSegments = 12;
    const int ForkDepth = 3;              // 8 pieces a fork
    const float StrandSplit = 0.67f;      // the strands branch off this far along the bolt: its last third
    const float JumpThickness = 0.55f;    // a jump's thickness as a share of the main bolt's, at full damage
    const float AfterglowLevel = 0.3f;    // how dim a strike gets by the end of its afterglow
    const float GhostStart = 0.3f;        // the last shape's ghost starts this bright...
    const float GhostShare = 0.5f;        // ...and is gone by this share of the new strike
    const float ExtraWeaponThickness = 0.15f; // each extra weapon on the same ship and target thickens the bolt this much
    const float MaxGroupThickness = 2f;       // up to this many times as thick
    const float ScrollPerSecond = 3f;     // the texture scrolls along the bolt, as a beam's does (Beam.Displacement)
    const float StrandWidth = 0.65f;      // a strand's width as a share of the trunk's (times ChainStrandThickness)
    const float ForkWidth = 0.4f;         // a fork's
    const float MinPartThickness = 4f;    // strands and forks never narrower than this (8 wide), so the texture holds
    const float StrandDrift = 0.04f;      // a strand strays at most this share of the distance left to the target
    // the thinnest a bolt is ever drawn on screen, in pixels, so zooming out never shrinks it out of sight
    const float MinTrunkPixels = 3f, MinJumpPixels = 2f, MinCorePixels = 1f;

    float WorldPerPixel; // this frame: how much of the world one screen pixel covers, 0 = no minimum (tests)

    // the narrowest ribbon built since the last Draw, in world units (for tests)
    internal float NarrowestWidth { get; private set; }

    readonly GraphicsDevice Device;
    BasicEffect Fx;
    Texture2D Glow;        // built-in strip glow, used when a weapon has no beam texture
    Texture2D ImpactGlow;  // built-in round glow for the strike point
    Texture2D StripTexture;
    string StripTextureName;

    readonly VertexPositionColorTexture[] Vertices = new VertexPositionColorTexture[MaxVertices];
    readonly VertexPositionColorTexture[] ImpactVertices = new VertexPositionColorTexture[MaxImpactVertices];
    static readonly short[] QuadIndices = CreateQuadIndices(MaxImpactVertices);
    readonly short[] StripIndices = new short[MaxVertices * 3]; // a ribbon of n joints: 2n vertices, 6(n-1) indices
    int NumVertices, NumIndices, NumImpactVertices;
    readonly Vector2[] Path = new Vector2[(1 << MaxDepth) + 1]; // the bolt being built
    readonly Vector2[] Part = new Vector2[(1 << MaxDepth) + 1]; // a strand or fork being built
    float Z;      // the height of the bolt being built
    float Scroll; // this frame's texture scroll along the bolts
    int FlickerSeed; // changes FlickersPerSecond times a second: the crawling tip's flicker and wander

    // how often the crawling tip flickers and wanders
    const float TipFlickersPerSecond = 30f;

    // crawling tips built since the last Draw, for tests
    internal int TipsBuilt { get; private set; }

    // bolts drawn this frame by (ship, target), how many weapons share each, and jumps drawn by ship pair
    readonly Dictionary<long, int> WeaponsPerBolt = new();
    readonly HashSet<long> DrawnBolts = new();
    readonly HashSet<long> DrawnJumps = new();
    readonly Array<string> TextureNames = new(); // the textures of this frame's bolts

    // bolts and jumps drawn since the last Draw
    internal int ArcsDrawn { get; private set; }
    int MaxVerticesDrawn = int.MaxValue; // Globals MaxChainVerticesDrawn: what drawing costs
    bool Full => VerticesBuilt >= MaxVerticesDrawn;

    // vertices built since the last Draw, for tests
    internal int VerticesBuilt { get; private set; }
    internal int ImpactVerticesBuilt { get; private set; }
    internal int TrianglesBuilt { get; private set; }
    internal int StripBatches { get; private set; }
    internal int ImpactStrikes { get; private set; } // impact strikes spawned since the last Draw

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

    // ---- timing ----

    // seconds since the bolt's current strike began; each bolt strikes on its own phase so they don't flash together
    internal static float SecondsIntoStrike(int boltId, double simTime, float restrikes, out long strike)
    {
        double clock = simTime * restrikes + (boltId * 0.6180339887) % 1.0;
        strike = (long)Math.Floor(clock);
        return (float)(clock - strike) / restrikes;
    }

    // how far a strike has grown, 0 to 1
    internal static float GrowFraction(float secondsIn, float growTime)
        => growTime <= 0f ? 1f : (secondsIn / growTime).Clamped(0f, 1f);

    // full brightness, then fading to AfterglowLevel over the strike's last `afterglow` seconds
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

    // the brightness of the last strike's ghost: faint at the new strike's start, gone halfway through it
    internal static float GhostBrightness(float secondsIn, float period)
    {
        float u = secondsIn / (period * GhostShare);
        return u >= 1f ? 0f : GhostStart * (1f - u);
    }

    // midpoint displacement levels for a bolt this long: enough that no piece is long and straight
    internal static int DepthFor(float length, bool detailed)
    {
        float pieces = length / (detailed ? PieceLength : FarPieceLength);
        int depth = (int)Math.Ceiling(Math.Log(Math.Max(pieces, 1f), 2));
        return depth.Clamped(detailed ? 4 : 2, detailed ? MaxDepth : MaxFarDepth);
    }

    // ---- drawing ----

    // Draws every active chain bolt among `beams` (the beams on screen) at `simTime` (UniverseState.SimSeconds).
    // `detailed`: zoomed in to ship view or closer.
    // `particles`: for the impact strike's sparks; null draws without them (tests)
    // `worldPerPixel`: how much of the world one screen pixel covers now, for the minimum on-screen thickness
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

        // how many chain weapons fire from each ship at each target: they are drawn as one bolt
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
                    // another weapon of the same ship at the same target drew the trunk: only this bolt's own jumps
                    bool trunk = DrawnBolts.Add(key);
                    AddBolt(bolt, simTime, detailed, particles, WeaponsPerBolt.TryGetValue(key, out int weapons) ? weapons : 1, trunk);
                }
            }
        }
        Flush();
        FlushImpacts();
    }

    // the shooter and the target of a bolt, in that order: two ships firing at each other are two bolts
    static long BoltKey(ChainBeam bolt) => ((long)(bolt.Owner?.Id ?? -bolt.Id) << 32) | (uint)(bolt.TargetShip?.Id ?? 0);

    // the same for a and b in either order
    static long PairKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    // the weapon's ChainTexture, else its BeamTexture (both in Textures/Beams/, as Beam.Draw uses), else "" for the built-in glow
    static string TextureName(IWeaponTemplate w) => w.ChainTexture.NotEmpty() ? w.ChainTexture : w.BeamTexture ?? "";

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

    // beam textures by name, looked up once
    readonly Dictionary<string, Texture2D> Textures = new();

    // The main bolt from the emitter to its target, then the jumps of its latest pulse.
    // `weapons`: how many chain weapons on the same ship fire at the same target, drawn as this one bolt.
    // `trunk`: false when the trunk is drawn already for another weapon on the same ship and target
    void AddBolt(ChainBeam bolt, double simTime, bool detailed, ParticleManager particles = null, int weapons = 1,
                        bool trunk = true)
    {
        IWeaponTemplate w = bolt.Weapon;
        float period = 1f / w.ChainRestrikes;
        float secondsIn = SecondsIntoStrike(bolt.Id, simTime, w.ChainRestrikes, out long strike);
        float groupThickness = Math.Min(MaxGroupThickness, 1f + ExtraWeaponThickness * (weapons - 1));
        float thickness = Math.Max(2f, bolt.Thickness) * groupThickness; // BeamThickness: half the beam's width
        thickness = Math.Max(thickness, MinTrunkPixels * 0.5f * WorldPerPixel); // never thinner than 3 pixels on screen
        Z = bolt.BeamHeight;

        // The tip crawls from the weapon to the target once per shot, over ChainGrowTime (the first pulse waits
        // for it). While it crawls the shape holds still and the bolt is at full brightness; once it has arrived
        // it re-strikes ChainRestrikes times a second with a new shape, a faint ghost of the last one, and an afterglow
        float grow = GrowFraction((float)(simTime - bolt.FireTime), w.ChainGrowTime);
        bool crawling = grow < 1f;
        SecondsIntoStrike(bolt.Id, bolt.FireTime, w.ChainRestrikes, out long fireStrike);
        int seed = StrikeSeed(bolt, crawling ? fireStrike : strike);
        float ghost = crawling ? 0f : GhostBrightness(secondsIn, period);
        float brightness = crawling ? 1f : StrikeBrightness(secondsIn, period, w.ChainAfterglow);

        // the impact strike: right after each pulse the impact glows flare up and shrink back
        float sincePulse = (float)(simTime - bolt.LastPulseTime);
        float impactScale = ImpactStrikeScale(sincePulse, w.ChainImpact);

        if (trunk)
        {
            SpawnImpactStrike(bolt, particles); // once for the weapons sharing this trunk
            if (ghost > 0f) // the last strike's shape, faint and fading: the trunk only
                AddLightning(bolt.Source, bolt.ActualHitDestination, thickness, 1f, StrikeSeed(bolt, strike - 1), detailed,
                             Look.Ghost(w, ghost), impact: false);

            var main = new Look(w, brightness, detailed, detailed ? w.ChainStrands : 0, detailed ? w.ChainForks : 0, impactScale);
            AddLightning(bolt.Source, bolt.ActualHitDestination, thickness, grow, seed, detailed, main, impact: true);
            ++ArcsDrawn;
        }

        ReadOnlySpan<ChainBeam.ChainArc> arcs = bolt.Arcs;
        if (arcs.Length == 0)
            return;

        // each jump crawls from its ship to the next over ChainJumpGrowTime, one after another along the chain
        // (ChainBeam sets when each starts); it strikes, glows and sparks as it arrives
        float jumpGrowTime = w.ChainJumpGrowTime;
        for (int i = 0; i < arcs.Length && !Full; ++i)
        {
            ChainBeam.ChainArc arc = arcs[i];
            if (arc.From == null || arc.To == null || !arc.To.Active)
                continue; // a ship struck by the last pulse is gone
            float sinceStart = (float)(simTime - arc.StartTime);
            float jumpGrow = GrowFraction(sinceStart, jumpGrowTime);
            // its impact glow flares as it arrives, not when the pulse fired
            var jump = new Look(w, brightness, detailed, strands: 0, forks: detailed ? 1 : 0,
                                ImpactStrikeScale(sinceStart - jumpGrowTime, w.ChainImpact));
            if (jumpGrow <= 0f)
                continue; // not on its way yet: the jump before it is still crawling
            if (!DrawnJumps.Add(PairKey(arc.From.Id, arc.To.Id)))
                continue; // another bolt drew this jump already
            float jumpThickness = Math.Max(1.5f, thickness * JumpThickness * arc.Power);
            jumpThickness = Math.Max(jumpThickness, MinJumpPixels * 0.5f * WorldPerPixel); // never thinner than 2 pixels
            bool jumpCrawling = jumpGrow < 1f;
            int jumpSeed = (jumpCrawling ? StrikeSeed(bolt, fireStrike + i) : seed) + (i + 1) * 31; // still while crawling
            if (ghost > 0f && !jumpCrawling)
                AddLightning(arc.From.Position, arc.To.Position, jumpThickness, 1f, StrikeSeed(bolt, strike - 1) + (i + 1) * 31,
                             detailed, Look.Ghost(w, ghost), impact: false);
            AddLightning(arc.From.Position, arc.To.Position, jumpThickness, jumpGrow, jumpSeed, detailed, jump, impact: true);
            ++ArcsDrawn;

            if (!jumpCrawling && !arc.Sparked && particles != null && detailed)
            {
                bolt.MarkArcSparked(i); // its arrival sparks, once
                SpawnArrivalSparks(arc.To.Position, w, particles);
            }
        }
    }

    static int StrikeSeed(ChainBeam bolt, long strike) => unchecked((int)strike * 7919 + bolt.Id * 104729);

    // how long the impact strike flares after a pulse, and how much bigger it makes the impact glow at first
    const float ImpactStrikeSeconds = 0.15f;
    const float ImpactStrikeFlare = 2.5f;

    // the impact glow's size: flared right after a pulse, shrinking back to normal; `impact` is ChainImpact
    internal static float ImpactStrikeScale(float sincePulse, float impact)
    {
        if (impact <= 0f || sincePulse < 0f || sincePulse >= ImpactStrikeSeconds)
            return 1f;
        return 1f + ImpactStrikeFlare * impact * (1f - sincePulse / ImpactStrikeSeconds);
    }

    // once per pulse: a flash, blue sparks and crackling lightning where the bolt strikes its first target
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

    // when a jump arrives: blue sparks and crackling lightning on the ship it strikes
    void SpawnArrivalSparks(Vector2 at, IWeaponTemplate w, ParticleManager particles)
    {
        if (w.ChainImpact <= 0f)
            return;
        var pos = new SDGraphics.Vector3(at, Z);
        particles.BlueSparks.AddParticle(pos, new SDGraphics.Vector3(20f * w.ChainImpact));
        particles.Lightning.AddParticle(pos);
    }

    // what one bolt, jump or ghost draws with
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
            StrandColor = w.ChainStrandBoltColor; // the strands and forks may have their own colour
            StrandThickness = w.ChainStrandThickness; // as a share of the bolt's thickness
            Brightness = brightness;
            Detailed = detailed;
            Strands = strands;
            Forks = forks;
            ImpactScale = impactScale;
            IsGhost = isGhost;
        }

        // the last strike's faint shape: its trunk only, one layer
        public static Look Ghost(IWeaponTemplate w, float brightness)
            => new(w, brightness, detailed: false, strands: 0, forks: 0, impactScale: 1f, isGhost: true);
    }

    // One bolt or jump from a to b, grown `grow` of the way: the bowed, kinked trunk, its braided strands
    // in the last third, its forks, and the impact glow once it has reached its target
    void AddLightning(Vector2 a, Vector2 b, float thickness, float grow, int seed, bool detailed, in Look look, bool impact)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 1f || grow <= 0f)
            return;
        Vector2 side = (delta / length).LeftVector();

        int n = BuildPath(Path, a, b, side, length, seed, DepthFor(length, detailed), look.Roughness, look.Curve,
                          crackle: thickness * 0.5f);
        float reach = grow * n; // in pieces: the leader's tip
        bool braid = look.Strands >= 2;
        int split = braid ? (int)(n * StrandSplit) : n;
        AddPath(Path, n, Math.Min(reach, split), thickness, look.Color, look.Brightness, look, vStart: 0f, vEnd: split / (float)n);

        // the strands and forks are drawn exactly as the trunk (texture, tint, core), only narrower, and never
        // so narrow that the texture breaks up into dots
        if (braid && reach > split)
        {
            float strandReach = (reach - split) / (n - split) * StrandSegments;
            float strandThickness = Math.Max(MinPartThickness, thickness * StrandWidth * look.StrandThickness);
            for (int s = 0; s < look.Strands; ++s)
            {
                BuildStrand(Part, Path[split], b, side, seed, s, look.Strands, look.Roughness, strandThickness);
                AddPath(Part, StrandSegments, strandReach, strandThickness, look.StrandColor, look.Brightness, look,
                        vStart: split / (float)n, vEnd: 1f);
            }
        }

        for (int f = 0; f < look.Forks && n > 2; ++f)
        {
            int k = 1 + (int)((Noise(seed, 100 + f) * 0.5f + 0.5f) * (split - 2));
            if (k >= reach || k <= 0 || k >= n)
                continue; // the leader has not got there yet
            Vector2 along = (Path[k + 1] - Path[k - 1]).Normalized();
            float angle = 0.4f + 0.4f * Math.Abs(Noise(seed, 200 + f)); // 0.4 to 0.8 radian off the bolt
            float turn = Noise(seed, 300 + f) >= 0f ? 1f : -1f;
            Vector2 forkDir = along * (float)Math.Cos(angle) + along.LeftVector() * ((float)Math.Sin(angle) * turn);
            float forkLength = Math.Min(length * 0.06f, thickness * 12f) * (0.6f + 0.4f * Math.Abs(Noise(seed, 400 + f)));
            float forkThickness = Math.Max(MinPartThickness, thickness * ForkWidth);
            int forkPieces = BuildPath(Part, Path[k], Path[k] + forkDir * forkLength, forkDir.LeftVector(), forkLength,
                                       seed + 500 + f, ForkDepth, look.Roughness, 0f, crackle: forkThickness * 0.5f);
            AddPath(Part, forkPieces, forkPieces, forkThickness, look.StrandColor, look.Brightness * 0.8f, look, 0f, 1f);
        }

        // the impact glow, flared by the impact strike right after a pulse
        if (impact && grow >= 1f)
            AddImpact(b, thickness * 5f * (0.6f + 0.4f * look.Brightness) * look.ImpactScale, look.Color,
                      Math.Min(1f, look.Brightness * look.ImpactScale));

        // while it crawls: a bright, flickering tip leading it, wandering a little either side of the path
        if (grow < 1f && !look.IsGhost)
        {
            float atPiece = Math.Min(reach, n);
            int whole = Math.Min((int)atPiece, n - 1);
            Vector2 tip = Path[whole] + (Path[whole + 1] - Path[whole]) * (atPiece - whole);
            tip += side * (Noise(FlickerSeed, seed) * thickness * 0.8f); // the leader wanders
            float flicker = 0.7f + 0.3f * Math.Abs(Noise(FlickerSeed + 1, seed));
            AddTip(tip, thickness * 3.5f * flicker, look.Color, flicker);
        }
    }

    // Midpoint displacement from a to b over 2^depth pieces. At every level each midpoint moves sideways by a
    // random amount in a random direction (Jag: mostly small, now and then a bigger jag), each level about
    // half as rough as the one before, so the kinks are uneven, never a regular staircase. Then a gentle bow
    // of up to half `curve` of the length to one side (a new bend for every seed), and a small uneven
    // `crackle` at every point so it reads as lightning, not a smooth ribbon
    static int BuildPath(Vector2[] points, Vector2 a, Vector2 b, Vector2 side, float length,
                         int seed, int depth, float roughness, float curve, float crackle)
    {
        int n = 1 << depth;
        points[0] = a;
        points[n] = b;
        float amplitude = roughness * length * 0.06f;
        int level = 0;
        for (int step = n; step > 1; step >>= 1, ++level)
        {
            int half = step >> 1;
            float levelAmplitude = amplitude * (0.75f + 0.5f * Math.Abs(Noise(seed, 5000 + level))); // levels vary too
            for (int i = half; i < n; i += step)
                points[i] = (points[i - half] + points[i + half]) * 0.5f + side * (Jag(seed + level * 7919, i) * levelAmplitude);
            amplitude *= 0.5f;
        }

        float bow = curve * length * 0.5f * Noise(seed, 7);
        float jitter = crackle * roughness;
        for (int i = 1; i < n; ++i)
            points[i] += side * ((float)Math.Sin(Math.PI * i / n) * bow + Jag(seed + 104729, i) * jitter);
        return n;
    }

    // a random sideways move in [-1, 1], either way: the signed square of a noise, so most moves are small and
    // a few are big
    internal static float Jag(int seed, int index)
    {
        float n = Noise(seed, index);
        return n * Math.Abs(n);
    }

    // One of `strands` braided strands from `from` to `to`, StrandSegments pieces: they weave around each other
    // on their own phases, never straying more than StrandDrift of the distance still left to the target (nor
    // more than a strand width and a half), so they braid close together, taper in and meet on the target
    internal static void BuildStrand(Vector2[] points, Vector2 from, Vector2 to, Vector2 side,
                                   int seed, int strand, int strands, float roughness, float strandThickness)
    {
        float length = from.Distance(to);
        float phase = strand * 2f * (float)Math.PI / strands;
        for (int k = 0; k <= StrandSegments; ++k)
        {
            float u = k / (float)StrandSegments;
            float limit = StrandLimit(length, u, strandThickness);
            float weave = (float)Math.Sin(u * 4f * Math.PI + phase) * 0.75f;  // the braid
            float crackle = Jag(seed + strand * 97, k) * 0.25f * roughness;   // a little unevenness
            points[k] = from + (to - from) * u + side * ((weave + crackle) * limit);
        }
    }

    // how far a strand may stray at `u` (0 at the split, 1 on the target): a small share of what is left,
    // easing in from the split so the strands leave the trunk together
    static float StrandLimit(float length, float u, float strandThickness)
        => Math.Min(StrandDrift * (1f - u) * length, strandThickness * 1.5f) * Math.Min(1f, u * 4f);

    // the most a strand may stray at `u` (for tests)
    internal static float MaxStrandOffset(float length, float u, float strandThickness)
        => StrandLimit(length, u, strandThickness);

    // the path's first `reach` pieces, the last one cut short at the leader's tip, as one continuous ribbon;
    // the texture runs from vStart to vEnd along the whole path, as a beam's runs along its length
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

        // The beam itself at its full width (2 x thickness, as Beam does) in the weapon's colour, with a thin
        // white core on top; the beam texture carries its own soft glow, as on the Remnant beams. A ghost is
        // the beam alone, faint
        float width = thickness * 2f;
        AddRibbon(count, width, Faded(color, brightness));
        if (!look.IsGhost) // the core: never thinner than a pixel, so the bright centre shows when zoomed out
            AddRibbon(count, Math.Max(width * 0.3f, MinCorePixels * WorldPerPixel), Faded(Color.White, 0.8f * brightness));
    }

    // the ribbon's points and texture positions, built by AddPath: reused, never allocated per bolt
    readonly Vector2[] Ribbon = new Vector2[(1 << MaxDepth) + 2];
    readonly float[] RibbonV = new float[(1 << MaxDepth) + 2];
    readonly Vector2[] RibbonSide = new Vector2[(1 << MaxDepth) + 2];

    // One textured ribbon through the first `count` Ribbon points: neighbouring pieces share their edges at each
    // joint (turned halfway between the two pieces), so there are no gaps or seams where it kinks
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
                dir = lastDir.Length() > 0f ? lastDir : outOf; // folded back on itself, or a piece of no length
            dir = dir.Normalized();
            lastDir = dir;
            // keep the ribbon's width through the turn, within reason at sharp kinks
            float keep = Math.Max(0.5f, Math.Abs(dir.Dot(outOf.Normalized())));
            RibbonSide[k] = dir.LeftVector() * (half / keep);
        }

        if (NumVertices + count * 2 > MaxVertices)
            Flush();
        int first = NumVertices;
        for (int k = 0; k < count; ++k) // two vertices a joint, shared by the pieces either side of it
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

    static Color Faded(Color c, float alpha) => new(c.R, c.G, c.B, (byte)(255f * alpha.Clamped(0f, 1f)));

    // A repeatable number in [-1, 1] for a seed and an index, well mixed so neighbouring indexes are unrelated
    // (no alternating or repeating pattern): no Random object, no allocation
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

    // a round glow where the bolt strikes: coloured, with a small white heart
    void AddImpact(Vector2 at, float size, Color color, float brightness)
    {
        if (NumImpactVertices + 8 > MaxImpactVertices)
            FlushImpacts();
        AddGlowQuad(at, size, Faded(color, 0.7f * brightness));
        AddGlowQuad(at, size * 0.35f, Faded(Color.White, brightness));
        ImpactVerticesBuilt += 8;
    }

    // the crawling tip: a bright white heart in a coloured glow, in the impact glow batch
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

    // draws the strips in the buffer with the current texture, then empties it for reuse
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

    // `wrap`: the beam texture repeats as it scrolls along the bolt, as Beam's sampler does
    void DrawBatch(VertexPositionColorTexture[] vertices, int numVertices, short[] indices, int triangles, Texture2D texture, bool wrap)
    {
        if (Device == null)
            return;
        RenderStates.BasicBlendMode(Device, additive: true, depthWrite: false);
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

    // white, fading from the middle of the strip to its edges; tinted by the vertex colour
    static Texture2D CreateStripGlow(GraphicsDevice device)
    {
        const int width = 32, height = 4;
        var pixels = new Color[width * height];
        for (int x = 0; x < width; ++x)
        {
            float fromCenter = Math.Abs((x + 0.5f) / width - 0.5f) * 2f;
            float glow = (float)Math.Exp(-fromCenter * fromCenter * 4f) * (1f - fromCenter);
            for (int y = 0; y < height; ++y)
                pixels[y * width + x] = new Color(1f, 1f, 1f, glow);
        }
        return CreateTexture(device, width, height, pixels);
    }

    // white, round, fading from the middle; tinted by the vertex colour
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
                pixels[y * size + x] = new Color(1f, 1f, 1f, glow);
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
