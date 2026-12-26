using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Graphics.Particles;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game
{
    public sealed class ZoomedTileCrafts
    {
        public const float ShuttleLength = 7f;
        public const float TroopShipLength = 10f;
        public const float PictureSpan = 1.1f;
        public const float GroundShare = 0.75f;
        public const float EntryOut = 30f;
        public const float EntryHeight = 70f;
        public const float TakeOffHeight = 160f;
        public const float TakeOffFade = 0.4f;
        public static readonly float[] TurnShares = { 0.55f, 0.7f, 0.85f };
        const float GlideExponent = 3f;
        const float DescentExponent = 2f;
        public const float FallArcShare = 0.15f;
        public const float FallTilt = 60f;
        const float ShadowAlpha = 0.6f;
        const float ShadowWidth = 0.8f;
        const float ShadowDepth = 0.3f;
        const float ShadowFadeHeight = 60f;
        const float EngineSmokeRate = 40f;
        const float EngineSmokeScale = 1f;
        const float TailShare = 0.42f;
        const int LiftDust = 24;
        const float LiftDustScale = 1.2f;
        const int LiftSmoke = 10;
        const float LiftSmokeScale = 1f;
        const float FallTrailRate = 30f;
        public const float LateEffect = 0.3f;
        public const float FlakGap = 0.2f;
        const float FlakJitter = 0.4f;
        public const float FlakFlight = 0.4f;
        public const float FlakScatter = 8f;
        public const float FlakLeastHeight = 20f;
        const float FlakLength = 5f;
        const float FlakWidth = 1f;
        const int FlakPasses = 2;
        const float FlakPuffScale = 0.5f;
        const int FlakPuffSmoke = 3;
        const float FlakSoundGap = 0.12f;
        static readonly Color FlakSmokeColor = new(70, 70, 70);
        public const int DebrisColumns = 5;
        public const int DebrisRows = 3;
        public const float DebrisTime = AirDefense.FallSeconds;
        public const float LeastDebrisCover = 0.15f;
        const float DebrisSpeed = 12.5f;
        const float DebrisKick = 5f;
        const float DebrisGravity = 22.5f;
        const float DebrisCarry = 0.5f;
        const float DebrisSpin = 5f;
        const float DebrisFireRate = 14f;
        static readonly Color DebrisTint = new(110, 95, 85);
        const int BlastParticles = 14;
        const float BlastScale = 0.12f;
        const int HitParticles = 6;
        const float CraftFireSize = 0.1f;
        const string GlowName = "projTear_03_orange";
        const string FlakFireCue = "sd_weapon_flakcannon_01";
        const string FlakBurstCue = "sd_weapon_flakcannon_explode_01";
        const string ExplosionSound = "Explo1";
        public const string ComingInSound = "sd_craft_coming_in";
        public const string LiftOffSound = "sd_craft_lift_off";
        public const float EngineSoundGap = 1f;

        internal struct CraftDraw
        {
            public FieldApproach Approach;
            public Vector3 At;
            public int Frame;
            public float Tilt;
            public float Alpha;
            public bool Right;
        }

        sealed class Look
        {
            public float Seconds = -1f;
            public bool Hit;
            public float SmokeOwed;
            public int Frame;
        }

        internal struct Flak
        {
            public Vector3 From;
            public Vector3 To;
            public double Start;
        }

        internal struct Piece
        {
            public Texture2D Texture;
            public XnaRect Source;
            public bool Right;
            public float Size;
            public Vector3 At;
            public Vector3 Velocity;
            public float Angle;
            public float Spin;
            public double Start;
            public float FireOwed;
        }

        sealed class Nearer : IComparer<CraftDraw>
        {
            public static readonly Nearer Instance = new();
            public int Compare(CraftDraw a, CraftDraw b) => a.At.Y.CompareTo(b.At.Y);
        }

        readonly ZoomedTileView View;
        readonly Dictionary<FieldApproach, Look> Looks = new();
        readonly Array<FieldApproach> Gone = new();
        readonly Dictionary<Building, double> NextFlak = new();
        readonly Array<FieldApproach> Targets = new();
        internal readonly Array<CraftDraw> Drawn = new();
        internal readonly Array<Flak> FlakShells = new();
        internal readonly Array<Piece> Debris = new();
        readonly Random Jitter = new();
        FieldCraftArt Art;
        SubTexture Glow;
        internal int FlakFired;
        internal int SmokePuffs;
        internal int ComingInSounds;
        internal int LiftOffSounds;
        int Frame;
        double LastClock = double.NaN;
        double GameClock;
        double FlakSoundAt = double.NegativeInfinity;
        double BlastSoundAt = double.NegativeInfinity;
        double ComingInSoundAt = double.NegativeInfinity;
        double LiftOffSoundAt = double.NegativeInfinity;

        public ZoomedTileCrafts(ZoomedTileView view)
        {
            View = view;
        }

        public void Clear()
        {
            Looks.Clear();
            NextFlak.Clear();
            Targets.Clear();
            Drawn.Clear();
            FlakShells.Clear();
            Debris.Clear();
            LastClock = double.NaN;
        }

        public static float LengthOf(bool shuttle) => shuttle ? ShuttleLength : TroopShipLength;

        public static bool FacesRight(FieldApproach approach) => !approach.Hostile;

        public static float EntryXOf(FieldApproach approach) => approach.Hostile ? GroundFight.FieldWidth + EntryOut : -EntryOut;

        public static Vector3 CourseAt(FieldApproach approach, float seconds)
        {
            Vector2 spot = approach.Spot;
            if (seconds < AirDefense.FlightSeconds)
            {
                float left = 1f - Math.Max(seconds / AirDefense.FlightSeconds, 0f);
                return new Vector3(spot.X + (EntryXOf(approach) - spot.X) * MathF.Pow(left, GlideExponent), spot.Y,
                                   EntryHeight * MathF.Pow(left, DescentExponent));
            }
            float up = ((seconds - AirDefense.FlightSeconds - AirDefense.GroundSeconds) / AirDefense.TakeOffSeconds).Clamped(0f, 1f);
            return new Vector3(spot.X, spot.Y, TakeOffHeight * up * up);
        }

        public static float FallShare(FieldApproach approach, float seconds)
            => ((seconds - approach.HitAt) / AirDefense.FallSeconds).Clamped(0f, 1f);

        public static Vector3 FallAt(FieldApproach approach, float seconds)
        {
            Vector3 from = CourseAt(approach, approach.HitAt);
            float t = FallShare(approach, seconds);
            float dx = approach.FallSpot.X - from.X, dy = approach.FallSpot.Y - from.Y;
            float arc = FallArcShare * MathF.Sqrt(dx * dx + dy * dy);
            return new Vector3(from.X + dx * t, from.Y + dy * t, from.Z * (1f - t * t) + arc * 4f * t * (1f - t));
        }

        public static bool Falling(FieldApproach approach, float seconds) => approach.HitAt > 0f && seconds >= approach.HitAt;

        public static Vector3 FlightAt(FieldApproach approach, float seconds)
            => Falling(approach, seconds) ? FallAt(approach, seconds) : CourseAt(approach, seconds);

        public static int FrameAt(float seconds)
        {
            float share = seconds / AirDefense.FlightSeconds;
            int frame = 0;
            while (frame < TurnShares.Length && share >= TurnShares[frame])
                ++frame;
            return frame;
        }

        public static float AlphaAt(float seconds)
            => ((AirDefense.FlightSeconds + AirDefense.GroundSeconds + AirDefense.TakeOffSeconds - seconds) / TakeOffFade).Clamped(0f, 1f);

        public static float WreckFireSize(bool shuttle) => LengthOf(shuttle) * CraftFireSize;

        public const float WreckMostTiltDegrees = 45f;

        // each wreck lies at its own angle, from -45 to 45 degrees, the same every frame
        public static float WreckTilt(int ruinId)
        {
            uint hash = (uint)ruinId * 2654435761u;
            float share = (hash >> 8) / 16777216f;
            return (share * 2f - 1f) * WreckMostTiltDegrees * MathF.PI / 180f;
        }

        FieldCraftArt ArtOrNull()
        {
            if (Art is { IsDisposed: false })
                return Art;
            Data.GameContentManager content = View.Planet.Universe.Screen?.TransientContent;
            Art = content?.LoadOrCreate("FieldCraftArt", () => new FieldCraftArt(content.Device));
            return Art;
        }

        Vector2 ToScreen(in Vector3 at) => View.FieldToScreen(at.X, at.Y) - new Vector2(0f, at.Z * View.ScaleAt(at.Y));

        public void Update(double clock)
        {
            float dt = (float)Math.Clamp(double.IsNaN(LastClock) ? 0.0 : clock - LastClock, 0.0, ZoomedTileParticles.LongestGap);
            LastClock = clock;
            ++Frame;
            Drawn.Clear();
            Targets.Clear();
            float step = 0f;
            FieldApproach[] approaches = View.Planet.Troops.Field.Approaches;
            if (approaches != null)
            {
                for (int i = 0; i < approaches.Length; ++i)
                    step = Math.Max(step, Follow(approaches[i], clock));
            }
            GameClock += step;
            ForgetGone();
            Drawn.Sort(Nearer.Instance);
            UpdateFlak(clock);
            UpdateDebris(clock, dt);
        }

        float Follow(FieldApproach approach, double clock)
        {
            float seconds = approach.Seconds;
            if (!Looks.TryGetValue(approach, out Look look))
            {
                Looks[approach] = look = new Look { Seconds = seconds };
                if (seconds <= LateEffect && !Falling(approach, seconds) && EngineSound(ref ComingInSoundAt, ComingInSound, clock))
                    ++ComingInSounds;
            }
            float before = look.Seconds;
            float step = Math.Clamp(seconds - before, 0f, (float)ZoomedTileParticles.LongestGap);
            look.Seconds = seconds;
            look.Frame = Frame;
            bool falling = Falling(approach, seconds);
            Vector3 at = FlightAt(approach, seconds);

            if (falling && !look.Hit)
            {
                look.Hit = true;
                if (seconds - approach.HitAt <= LateEffect)
                    OnHit(approach, at, clock);
            }
            if (falling && approach.BlownUp)
                return step;

            int frame = FrameAt(falling ? approach.HitAt : seconds);
            bool right = FacesRight(approach);
            float tilt = falling ? (right ? 1f : -1f) * FallTilt * FallShare(approach, seconds) * MathF.PI / 180f : 0f;
            float alpha = falling ? 1f : AlphaAt(seconds);
            Drawn.Add(new CraftDraw { Approach = approach, At = at, Frame = frame, Tilt = tilt, Alpha = alpha, Right = right });

            if (falling)
            {
                Trail(look, at, FallTrailRate, step, fire: true);
                return step;
            }
            if (approach.Hostile && seconds < AirDefense.FlightSeconds)
                Targets.Add(approach);
            float landing = AirDefense.FlightSeconds, liftOff = landing + AirDefense.GroundSeconds;
            if (Crossed(before, seconds, landing) || Crossed(before, seconds, liftOff))
                Dust(approach);
            if (Crossed(before, seconds, liftOff) && EngineSound(ref LiftOffSoundAt, LiftOffSound, clock))
                ++LiftOffSounds;
            if (seconds < landing)
                Trail(look, Tail(approach, at), EngineSmokeRate, step, fire: false);
            else if (seconds >= liftOff)
                Trail(look, at, EngineSmokeRate, step, fire: false);
            return step;
        }

        static bool Crossed(float before, float now, float mark) => before < mark && now >= mark && now - mark <= LateEffect;

        static bool EngineSound(ref double playedAt, string cue, double clock)
        {
            if (clock - playedAt < EngineSoundGap)
                return false;
            playedAt = clock;
            GameAudio.PlaySfxAsync(cue);
            return true;
        }

        static Vector3 Tail(FieldApproach approach, in Vector3 at)
        {
            float length = LengthOf(approach.Shuttle);
            return new(at.X + (FacesRight(approach) ? -1f : 1f) * TailShare * length, at.Y, at.Z + length * PictureSpan * (GroundShare - 0.5f));
        }

        void Trail(Look look, in Vector3 at, float rate, float seconds, bool fire)
        {
            look.SmokeOwed += rate * seconds;
            int puffs = (int)look.SmokeOwed;
            look.SmokeOwed -= puffs;
            if (puffs <= 0)
                return;
            SmokePuffs += puffs;
            ZoomedTileParticles particles = View.Shots.ParticlePools;
            Vector2 screen = ToScreen(at);
            float depth = ZoomedTileView.DepthScale(at.Y);
            View.Shots.EmitAtScreen(particles?.Smoke, screen, depth, puffs, EngineSmokeScale, Vector2.Zero, Color.White);
            if (fire)
                View.Shots.EmitAtScreen(particles?.Manager.Fire, screen, depth, puffs, EngineSmokeScale, Vector2.Zero, Color.White);
        }

        void Dust(FieldApproach approach)
        {
            Vector3 ground = new(approach.Spot.X, approach.Spot.Y, 0f);
            Vector2 screen = ToScreen(ground);
            float depth = ZoomedTileView.DepthScale(ground.Y);
            float size = LengthOf(approach.Shuttle) / ShuttleLength;
            ZoomedTileParticles particles = View.Shots.ParticlePools;
            View.Shots.EmitAtScreen(particles?.Dust, screen, depth, LiftDust, LiftDustScale * size, Vector2.Zero, Color.White);
            View.Shots.EmitAtScreen(particles?.Smoke, screen, depth, LiftSmoke, LiftSmokeScale * size, Vector2.Zero, Color.White);
        }

        void OnHit(FieldApproach approach, in Vector3 at, double clock)
        {
            float size = LengthOf(approach.Shuttle);
            Vector2 screen = ToScreen(at);
            float depth = ZoomedTileView.DepthScale(at.Y);
            ZoomedTileParticles particles = View.Shots.ParticlePools;
            bool blast = approach.BlownUp;
            int count = blast ? BlastParticles : HitParticles;
            View.Shots.EmitAtScreen(particles?.Manager.Explosion, screen, depth, count, BlastScale * size, Vector2.Zero, Color.White);
            float flash = BlastScale * size * (blast ? 2f : 1f);
            View.Shots.EmitAtScreen(particles?.Manager.Flash, screen, depth, 1, flash, Vector2.Zero, Color.White);
            View.Shots.EmitAtScreen(particles?.Smoke, screen, depth, count, BlastScale * size, Vector2.Zero, Color.White);
            if (blast)
                Shatter(approach, at, clock);
            if (clock - BlastSoundAt < ZoomedTileShots.SoundInterval)
                return;
            BlastSoundAt = clock;
            GameAudio.PlaySfxAsync(ExplosionSound);
        }

        void Shatter(FieldApproach approach, in Vector3 at, double clock)
        {
            FieldCraftArt art = ArtOrNull();
            int frame = FrameAt(approach.HitAt);
            Texture2D texture = art?.Frame(approach.Loyalty, approach.Shuttle, frame);
            if (texture == null)
                return;
            XnaRect bounds = art.BoundsOf(approach.Loyalty, approach.Shuttle, frame);
            float unitsPerPixel = LengthOf(approach.Shuttle) * PictureSpan / texture.Width;
            Vector3 velocity = (CourseAt(approach, approach.HitAt + 0.05f) - CourseAt(approach, approach.HitAt)) / 0.05f;
            bool right = FacesRight(approach);
            int width = bounds.Width / DebrisColumns, height = bounds.Height / DebrisRows;
            if (width <= 0 || height <= 0)
                return;
            for (int row = 0; row < DebrisRows; ++row)
            {
                for (int column = 0; column < DebrisColumns; ++column)
                {
                    var source = new XnaRect(bounds.X + column * width, bounds.Y + row * height, width, height);
                    if (art.CoverOf(approach.Loyalty, approach.Shuttle, frame, source) < LeastDebrisCover)
                        continue;
                    float across = (right ? 1f : -1f) * (source.Center.X - texture.Width / 2f) * unitsPerPixel;
                    float up = (texture.Height * GroundShare - source.Center.Y) * unitsPerPixel;
                    float reach = MathF.Max(MathF.Sqrt(across * across + up * up), 0.01f);
                    float speed = DebrisSpeed * (0.6f + 0.8f * (float)Jitter.NextDouble());
                    Debris.Add(new Piece
                    {
                        Texture = texture, Source = source, Right = right, Size = width * unitsPerPixel,
                        At = new Vector3(at.X + across, at.Y, at.Z + up),
                        Velocity = velocity * DebrisCarry
                                   + new Vector3(across / reach * speed, ((float)Jitter.NextDouble() - 0.5f) * speed * 0.3f,
                                                 up / reach * speed + DebrisKick),
                        Spin = ((float)Jitter.NextDouble() * 2f - 1f) * DebrisSpin,
                        Start = clock,
                    });
                }
            }
        }

        public static float DebrisAlpha(double age)
        {
            float share = (float)(age / DebrisTime);
            return share >= 1f ? 0f : 1f - share * share;
        }

        void UpdateDebris(double clock, float dt)
        {
            ZoomedTileParticles particles = View.Shots.ParticlePools;
            for (int i = Debris.Count - 1; i >= 0; --i)
            {
                Piece piece = Debris[i];
                if (clock - piece.Start >= DebrisTime)
                {
                    Debris.RemoveAt(i);
                    continue;
                }
                piece.At += piece.Velocity * dt;
                piece.Velocity.Z -= DebrisGravity * dt;
                piece.Angle += piece.Spin * dt;
                if (piece.At.Z <= 0f)
                {
                    piece.At.Z = 0f;
                    piece.Velocity = default;
                    piece.Spin = 0f;
                }
                piece.FireOwed += DebrisFireRate * dt;
                int flames = (int)piece.FireOwed;
                piece.FireOwed -= flames;
                Debris[i] = piece;
                if (flames <= 0)
                    continue;
                Vector2 screen = ToScreen(piece.At);
                float depth = ZoomedTileView.DepthScale(piece.At.Y);
                View.Shots.EmitAtScreen(particles?.Manager.Fire, screen, depth, flames, piece.Size * 0.3f, Vector2.Zero, Color.White);
                View.Shots.EmitAtScreen(particles?.Smoke, screen, depth, flames, piece.Size * 0.3f, Vector2.Zero, Color.White);
            }
        }

        void UpdateFlak(double clock)
        {
            for (int i = FlakShells.Count - 1; i >= 0; --i)
            {
                if (clock - FlakShells[i].Start < FlakFlight)
                    continue;
                FlakPuff(FlakShells[i].To, clock);
                FlakShells.RemoveAt(i);
            }
            if (Targets.Count == 0)
            {
                NextFlak.Clear();
                return;
            }

            Array<ZoomedTileView.StandingBuilding> standing = View.Standing;
            for (int i = 0; i < standing.Count; ++i)
            {
                Building b = standing[i].Building;
                if (b == null || !standing[i].Pad || !AirDefense.Intercepts(b))
                    continue;
                if (!NextFlak.TryGetValue(b, out double next))
                    next = GameClock + Jitter.NextDouble() * FlakGap;
                if (GameClock >= next)
                {
                    FieldApproach target = Targets[Jitter.Next(Targets.Count)];
                    Vector3 aim = FlakAim(target, (float)Jitter.NextDouble() * 2f - 1f, (float)Jitter.NextDouble() * 2f - 1f);
                    FlakShells.Add(new Flak { From = new Vector3(standing[i].X, standing[i].Y, ZoomedTileShots.BuildingShotHeight),
                                              To = aim, Start = clock });
                    ++FlakFired;
                    next = GameClock + FlakGap * (1f + ((float)Jitter.NextDouble() * 2f - 1f) * FlakJitter);
                    FlakSound(FlakFireCue, clock);
                }
                NextFlak[b] = next;
            }
        }

        public static Vector3 FlakAim(FieldApproach target, float across, float up)
        {
            Vector3 lead = CourseAt(target, target.Seconds + FlakFlight);
            return new Vector3(lead.X + across * FlakScatter, lead.Y, Math.Max(lead.Z, FlakLeastHeight) + up * FlakScatter * 0.5f);
        }

        void FlakPuff(in Vector3 at, double clock)
        {
            ZoomedTileParticles particles = View.Shots.ParticlePools;
            Vector2 screen = ToScreen(at);
            float depth = ZoomedTileView.DepthScale(at.Y);
            View.Shots.EmitAtScreen(particles?.Manager.Flash, screen, depth, 1, FlakPuffScale * 0.2f, Vector2.Zero, Color.White);
            View.Shots.EmitAtScreen(particles?.Smoke, screen, depth, FlakPuffSmoke, FlakPuffScale, Vector2.Zero, FlakSmokeColor);
            FlakSound(FlakBurstCue, clock);
        }

        void FlakSound(string cue, double clock)
        {
            if (clock - FlakSoundAt < FlakSoundGap)
                return;
            FlakSoundAt = clock;
            GameAudio.PlaySfxAsync(cue);
        }

        void ForgetGone()
        {
            foreach (KeyValuePair<FieldApproach, Look> pair in Looks)
                if (pair.Value.Frame != Frame)
                    Gone.Add(pair.Key);
            for (int i = 0; i < Gone.Count; ++i)
                Looks.Remove(Gone[i]);
            Gone.Clear();
        }

        public void DrawShadows(SpriteBatch batch)
        {
            SubTexture disc = Drawn.Count > 0 ? ResourceManager.Texture(ZoomedTileView.ShadowDisc) : null;
            for (int i = 0; i < Drawn.Count; ++i)
            {
                CraftDraw draw = Drawn[i];
                float alpha = ShadowAlpha * draw.Alpha * (1f - draw.At.Z / ShadowFadeHeight).Clamped(0f, 1f);
                if (alpha <= 0f)
                    continue;
                Vector2 ground = View.FieldToScreen(draw.At.X, draw.At.Y);
                float width = LengthOf(draw.Approach.Shuttle) * ShadowWidth * View.ScaleAt(draw.At.Y);
                float height = width * ShadowDepth;
                batch.Draw(disc, new RectF(ground.X - width / 2f, ground.Y - height / 2f, width, height), Color.Black.Alpha(alpha));
            }
        }

        internal void DrawCraft(SpriteBatch batch, in CraftDraw draw)
        {
            FieldApproach approach = draw.Approach;
            Texture2D texture = ArtOrNull()?.Frame(approach.Loyalty, approach.Shuttle, draw.Frame);
            if (texture == null || draw.Alpha <= 0f)
                return;
            float zoom = LengthOf(approach.Shuttle) * PictureSpan * View.ScaleAt(draw.At.Y) / texture.Width;
            Vector2 ground = ToScreen(draw.At);
            var origin = new XnaVector2(texture.Width / 2f, texture.Height / 2f);
            var center = new XnaVector2(ground.X, ground.Y - texture.Height * (GroundShare - 0.5f) * zoom);
            SpriteEffects flip = draw.Right ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            for (int i = 0; i < 4; ++i)
            {
                var shift = new XnaVector2((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f);
                batch.Draw(texture, center + shift, null, Color.Black.Alpha(draw.Alpha), draw.Tilt, origin, zoom, flip, 0f);
            }
            batch.Draw(texture, center, null, Color.White.Alpha(draw.Alpha), draw.Tilt, origin, zoom, flip, 0f);
        }

        public void DrawWreck(SpriteBatch batch, in FieldRuin ruin, float tilt)
        {
            Texture2D texture = ArtOrNull()?.Wreck(ruin.WreckOf, ruin.Shuttle);
            if (texture == null)
                return;
            float zoom = LengthOf(ruin.Shuttle) * PictureSpan * View.ScaleAt(ruin.Y) / texture.Width;
            Vector2 ground = View.FieldToScreen(ruin.X, ruin.Y);
            SpriteEffects flip = (ruin.Id & 1) == 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            batch.Draw(texture, new XnaVector2(ground.X, ground.Y), null, Color.White, tilt,
                       new XnaVector2(texture.Width / 2f, texture.Height * GroundShare), zoom, flip, 0f);
        }

        public void DrawDebris(SpriteBatch batch, double clock)
        {
            for (int i = 0; i < Debris.Count; ++i)
            {
                Piece piece = Debris[i];
                float alpha = DebrisAlpha(clock - piece.Start);
                if (alpha <= 0f || piece.Texture.IsDisposed)
                    continue;
                Vector2 screen = ToScreen(piece.At);
                float zoom = piece.Size * View.ScaleAt(piece.At.Y) / Math.Max(piece.Source.Width, 1);
                batch.Draw(piece.Texture, new XnaVector2(screen.X, screen.Y), piece.Source, DebrisTint.Alpha(alpha), piece.Angle,
                           new XnaVector2(piece.Source.Width / 2f, piece.Source.Height / 2f), zoom,
                           piece.Right ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0f);
            }
        }

        public void DrawFlak(SpriteBatch batch, double clock)
        {
            if (FlakShells.Count == 0)
                return;
            if (Glow?.Texture is not { IsDisposed: false })
                Glow = ResourceManager.ProjTexture(GlowName);
            SubTexture glow = Glow;
            Rectangle sub = glow.Rect;
            var source = new XnaRect(sub.X, sub.Y, sub.Width, sub.Height);
            for (int i = 0; i < FlakShells.Count; ++i)
            {
                Flak shell = FlakShells[i];
                float progress = (float)((clock - shell.Start) / FlakFlight).Clamped(0.0, 1.0);
                Vector3 path = shell.To - shell.From;
                Vector3 head = shell.From + path * progress;
                float length = path.Length();
                Vector3 back = length > 0f ? head - path * (Math.Min(FlakLength, length * progress) / length) : head;
                Vector2 front = ToScreen(head), rear = ToScreen(back);
                Vector2 along = front - rear;
                float onScreen = along.Length();
                if (onScreen <= 0f)
                    continue;
                float rotation = MathF.Atan2(along.Y, along.X) + MathF.PI / 2f;
                float across = FlakWidth * View.ScaleAt(head.Y);
                Vector2 middle = (front + rear) / 2f;
                for (int pass = 0; pass < FlakPasses; ++pass)
                    batch.Draw(glow.Texture, new XnaVector2(middle.X, middle.Y), source, Color.White, rotation,
                               new XnaVector2(sub.Width / 2f, sub.Height / 2f), new XnaVector2(across / sub.Width, onScreen / sub.Height),
                               SpriteEffects.None, 0f);
            }
        }
    }
}
