using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Gameplay;
using Ship_Game.Graphics.Particles;
using Ship_Game.SpriteSystem;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = SDGraphics.Matrix;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game
{
    public sealed class ZoomedTileShots
    {
        const float ChestShare = 0.234f;
        public const float ShotHeight = ZoomedTileView.FrameSize * ChestShare;
        public const float BuildingShotHeight = 2f;
        public const float TracerLength = 4f;
        public const float BallSize = 4f;
        public const float MissOffset = GroundFight.MissOffset;
        public const float BeamTime = 0.15f;
        public const float BeamWidth = 0.8f;
        public const float BeamFade = 0.1f;
        public const float BeamThicknessUnit = 20f;
        const float BeamFlicker = 0.2f;
        const float BeamFlickerRate = 25f;
        const float BeamSparkGap = 0.1f;
        const int BeamSparkParticles = 2;
        public const float HitEffectTime = 0.15f;
        public const float ImpactRecordTime = 1f;
        public const float ExplosionFireTime = 6f;
        public const float FlameFireTime = 4f;
        public const float LostTime = 1f;
        public const float WorldPerUnit = 8f;
        public const float SoundInterval = CombatScreen.ShotSoundInterval;
        const float MinTracerWidth = 2f;
        const float RocketShare = 0.8f;
        const float FlameShare = 0.6f;
        const int TracerPasses = 4;
        const float BallFramesPerSecond = 30f;
        const float HitEffectScale = 0.15f;
        const float MuzzleFlashScale = 0.1f;
        const float FlashScale = 0.2f;
        const int ExplosionParticles = 8;
        const int ExplosionSmokeParticles = 10;
        public const float ShotExplosionRadius = 5f;
        const float SmokeRise = 3f;
        const int DustParticles = 8;
        const float DustScale = 1.4f;
        const int SparkParticles = 6;
        const float TrailRate = 40f;
        const float TrailScale = 0.7f;
        const float TrailEffectScale = 0.4f;
        const float TrailSpray = 1.75f;
        const float JetRate = 45f;
        const float JetScale = 0.6f;
        const float FireRate = 10f;
        const float FireScale = 0.5f;
        const float FireSmokeRate = 6f;
        const float FireSmokeScale = 0.6f;
        const float FireRise = 7f;
        const float BuildingFireSize = 2f;
        internal const float WreckBurnTime = 5f;
        const float WreckDieDownTime = 2f;
        const float WreckThinTime = 10f;
        const float WreckSmokeRate = 10f;
        const float WreckSmokeScale = 0.9f;
        const float WreckLeastSmoke = 0.25f;
        public const float WreckLift = 1f;
        public const float ScorchSeconds = 20f;
        public const float ScorchDarkness = 0.75f;
        public const float ScorchSpread = 1.4f;
        const float BurstSizePerRadius = 0.35f;
        const int BurstParticlesPerRadius = 3;
        const string Glow = "projTear_03_orange";
        const string NoArt = "blank";
        const string DefaultHitEffect = "Kinetic_Hit_Armor";
        const string HitSound = "sd_troop_attack_hit";
        const string ExplosionSound = "Explo1";

        public enum Look { Tracer, Ball, Rocket, Flame, Beam, Strike }
        public enum Impact { Hit, Explosion, Strike, Dust }

        public struct ImpactRecord
        {
            public Impact Kind;
            public Vector2 At;
            public double Start;
        }

        public struct Fire
        {
            public Vector2 At;
            public double Until;
            public float Size;
            public bool UntilFightEnds;
            public bool Wreck;
            public bool HeavySmoke;
            public double Start;
            public float FlamesOwed;
            public float SmokeOwed;
        }

        public struct Scorch
        {
            public Vector2 At;
            public float Radius;
            public double Start;
        }

        struct Beam
        {
            public IWeaponTemplate Weapon;
            public Vector2 From;
            public Vector2 To;
            public double Start;
        }

        struct HitEffect
        {
            public ParticleEffect Effect;
            public Vector3 At;
            public float Scale;
            public double Until;
        }

        sealed class Flight
        {
            public IWeaponTemplate Weapon;
            public TroopUnit Target;
            public Building TargetBuilding;
            public bool Blind;
            public Vector2 FromGround;
            public Vector2 From;
            public Vector2 Ground;
            public float Height;
            public Vector2 To;
            public Vector2 At;
            public int Frame;
            public double SeenAt;
            public float TrailOwed;
            public ParticleEffect Trail;
            public Vector3 TrailAt;
            public bool NoTrail;
        }

        readonly ZoomedTileView View;
        readonly Dictionary<GroundShotInFlight, Flight> Flights = new();
        readonly Array<GroundShotInFlight> Lost = new();
        readonly Dictionary<string, TextureAtlas> Atlases = new();
        readonly Dictionary<string, SubTexture> ProjectileTextures = new();
        readonly Array<Beam> Beams = new();
        readonly Array<HitEffect> HitEffects = new();
        public readonly Array<ImpactRecord> Impacts = new();
        public readonly Map<TroopUnit, double> ShieldHits = new();
        readonly Array<TroopUnit> FadedShields = new();
        public readonly Array<Fire> Fires = new();
        public readonly Array<Scorch> Scorches = new();
        readonly Random Jitter = new();
        readonly HashSet<string> MissingTrails = new();
        ZoomedTileParticles Particles;
        int BurnedRuin;
        int RocketPicturesFor = -1;
        int Frame;
        double LastClock = double.NaN;
        internal int FireCuesPlayed;
        double ImpactSoundAt = double.NegativeInfinity;

        public ZoomedTileShots(ZoomedTileView view)
        {
            View = view;
        }

        public int InFlight => Flights.Count;

        public static Look LookOf(IWeaponTemplate weapon)
        {
            bool art = weapon.ProjectileTexturePath.NotEmpty() && weapon.ProjectileTexturePath != NoArt;
            if (weapon.ProjectileSpeed <= 0f)
                return art ? Look.Beam : Look.Strike;
            if (weapon.Animated == 1 && weapon.AnimationPath.NotEmpty())
                return Look.Ball;
            if (weapon.Tag_Missile)
                return Look.Rocket;
            return art ? Look.Tracer : Look.Flame;
        }

        public static bool Explodes(IWeaponTemplate weapon)
        {
            if (GroundFight.Bursts(weapon))
                return true;
            Look look = LookOf(weapon);
            return look != Look.Strike && look != Look.Flame && (weapon.Tag_Missile || weapon.Tag_Torpedo || weapon.Tag_Bomb);
        }

        public static float ExplosionSizeOf(float burstRadius) => burstRadius > 0f ? burstRadius / ShotExplosionRadius : 1f;

        static int Scaled(int count, float size) => Math.Max(1, (int)(count * size + 0.5f));

        public static Impact ImpactOf(IWeaponTemplate weapon, bool hit, bool big)
        {
            if (LookOf(weapon) == Look.Strike)
                return Impact.Strike;
            if (!hit)
                return GroundFight.Bursts(weapon) ? Impact.Explosion : Impact.Dust;
            return big || Explodes(weapon) ? Impact.Explosion : Impact.Hit;
        }

        public static float ScaleOf(IWeaponTemplate weapon) => weapon.Scale > 0f ? weapon.Scale : 1f;

        public static Vector2 Lifted(Vector2 ground, float height) => new(ground.X, ground.Y - height);

        static Vector2 BuildingEdgeToward(Building building, Vector2 toward)
        {
            GroundFight.BuildingEdgeToward(building, toward.X, toward.Y, out float x, out float y);
            return new Vector2(x, y);
        }

        static float MissSide(object shot) => (RuntimeHelpers.GetHashCode(shot) & 1) == 0 ? 1f : -1f;

        static float MissSide(IWeaponTemplate weapon, bool missLeft, object shot)
            => GroundFight.Bursts(weapon) ? (missLeft ? -1f : 1f) : MissSide(shot);

        static Vector2 Beside(Vector2 fromGround, Vector2 ground, float side, float offset = GroundFight.MissOffset)
        {
            GroundFight.MissSpot(fromGround.X, fromGround.Y, ground.X, ground.Y, left: side < 0f, offset, out float x, out float y);
            return new Vector2(x, y);
        }

        static float ShooterHeight(TroopUnit shooterUnit, Troop shooterTroop)
        {
            if (shooterUnit == null)
                return BuildingShotHeight;
            float lift = shooterTroop?.IsAirborne == true ? ZoomedTileView.AirLiftOf(shooterTroop, shooterUnit.Y) : 0f;
            return ShotHeight * ZoomedTileView.DrawSizeOf(shooterTroop) + lift;
        }

        void TargetGround(GroundShotInFlight shot, out Vector2 ground, out float height)
        {
            if (shot.TargetBuilding != null)
            {
                ground = BuildingEdgeToward(shot.TargetBuilding, new Vector2(shot.FromX, shot.FromY));
                height = BuildingShotHeight;
            }
            else if (shot.TargetUnit == null)
            {
                ground = new Vector2(shot.FromX, shot.FromY);
                height = BuildingShotHeight;
            }
            else
            {
                ground = new Vector2(shot.TargetUnit.X, shot.TargetUnit.Y);
                height = ShotHeight + View.LiftOf(shot.TargetUnit);
            }
        }

        public void ShotPath(GroundShotInFlight shot, out Vector2 from, out Vector2 to)
        {
            var fromGround = new Vector2(shot.FromX, shot.FromY);
            from = ShotStart(shot, fromGround);
            to = ShotEnd(shot, ResourceManager.GetGroundWeaponOrNull(shot.Weapon), fromGround, out _, out _);
        }

        static Vector2 ShotStart(GroundShotInFlight shot, Vector2 fromGround)
        {
            return Lifted(fromGround, ShooterHeight(shot.ShooterUnit, shot.ShooterTroop));
        }

        Vector2 ShotEnd(GroundShotInFlight shot, IWeaponTemplate weapon, Vector2 fromGround, out Vector2 ground, out float height)
        {
            TargetGround(shot, out ground, out height);
            return shot.Hit ? Lifted(ground, height)
                 : Beside(fromGround, ground, MissSide(weapon, shot.MissLeft, shot), GroundFight.MissOffsetOf(weapon, shot.Owner));
        }

        static bool TargetStands(Flight flight)
        {
            return flight.Target != null ? flight.Target.Alive : GroundFight.StandsInFight(flight.TargetBuilding);
        }

        GroundField FieldState => View.Planet.Troops.Field;

        public void Update(double clock)
        {
            double elapsed = double.IsNaN(LastClock) ? ZoomedTileParticles.Forgetting : clock - LastClock;
            LastClock = clock;
            Particles?.Advance(elapsed);
            float dt = (float)Math.Clamp(elapsed, 0.0, ZoomedTileParticles.LongestGap);
            ++Frame;

            UpdateFlights(clock, dt);
            UpdateRunningBeams(clock);
            UpdateBuildings(clock);
            UpdateFires(clock, dt);
            UpdateHitEffects(clock, dt);

            for (int i = Beams.Count - 1; i >= 0; --i)
                if (clock - Beams[i].Start > BeamTime)
                    Beams.RemoveAt(i);
            for (int i = Impacts.Count - 1; i >= 0; --i)
                if (clock - Impacts[i].Start > ImpactRecordTime)
                    Impacts.RemoveAt(i);
            for (int i = Scorches.Count - 1; i >= 0; --i)
                if (clock - Scorches[i].Start >= ScorchSeconds)
                    Scorches.RemoveAt(i);
            if (ShieldHits.Count > 0)
            {
                foreach (KeyValuePair<TroopUnit, double> hit in ShieldHits)
                    if (clock - hit.Value > ZoomedTileView.ShieldFlashTime)
                        FadedShields.Add(hit.Key);
                for (int i = 0; i < FadedShields.Count; ++i)
                    ShieldHits.Remove(FadedShields[i]);
                FadedShields.Clear();
            }
        }

        void UpdateFlights(double clock, float dt)
        {
            Array<GroundShotInFlight> shots = FieldState.ShotsInFlight;
            if (shots != null)
            {
                GroundShotInFlight[] items = shots.GetInternalArrayItems();
                int count = Math.Min(shots.Count, items.Length);
                for (int i = 0; i < count; ++i)
                {
                    GroundShotInFlight shot = items[i];
                    if (shot == null || shot.FlightTime <= 0f)
                        continue;
                    IWeaponTemplate weapon = ResourceManager.GetGroundWeaponOrNull(shot.Weapon);
                    if (weapon == null)
                        continue;

                    bool started = !Flights.TryGetValue(shot, out Flight flight);
                    if (started)
                    {
                        flight = new Flight { Weapon = weapon, Target = shot.TargetUnit, TargetBuilding = shot.TargetBuilding };
                        flight.Blind = !TargetStands(flight);
                        flight.FromGround = new Vector2(shot.FromX, shot.FromY);
                        flight.From = ShotStart(shot, flight.FromGround);
                        Flights[shot] = flight;
                        OnFired(weapon, shot.ShooterTroop, flight.From, shot.Silent);
                    }
                    if (!flight.Blind && TargetStands(flight))
                    {
                        flight.To = ShotEnd(shot, weapon, flight.FromGround, out flight.Ground, out flight.Height);
                    }

                    Vector2 before = started ? flight.From : flight.At;
                    float progress = 1f - (shot.TimeLeft / shot.FlightTime).Clamped(0f, 1f);
                    flight.At = flight.From + (flight.To - flight.From) * progress;
                    flight.Frame = Frame;
                    flight.SeenAt = clock;
                    if (!flight.Blind)
                        EmitTrail(flight, before, dt);
                }
            }

            Lost.Clear();
            foreach (KeyValuePair<GroundShotInFlight, Flight> pair in Flights)
                if (pair.Value.Frame != Frame && clock - pair.Value.SeenAt > LostTime)
                    Lost.Add(pair.Key);
            for (int i = 0; i < Lost.Count; ++i)
                Flights.Remove(Lost[i]);
        }

        public void OnShotLanded(in GroundShot shot, double clock)
        {
            IWeaponTemplate weapon = shot.Weapon;
            if (weapon == null)
                return;
            if (weapon.IsBeam)
            {
                OnBeam(shot, weapon, clock);
                return;
            }
            if (shot.Shielded && shot.TargetUnit != null)
                ShieldHits[shot.TargetUnit] = clock;

            Flight flight = null;
            if (shot.Flight != null && Flights.TryGetValue(shot.Flight, out flight))
                Flights.Remove(shot.Flight);

            bool wasted = shot.TargetTroop == null && shot.TargetBuilding == null;
            Vector2 fromGround, from, ground;
            float height;
            if (flight != null && !flight.Blind)
            {
                fromGround = flight.FromGround;
                from = flight.From;
                ground = flight.Ground;
                height = flight.Height;
            }
            else
            {
                if (wasted)
                    return;
                fromGround = new Vector2(shot.ShooterX, shot.ShooterY);
                from = Lifted(fromGround, ShooterHeight(shot.ShooterUnit, shot.ShooterTroop));
                ground = new Vector2(shot.TargetX, shot.TargetY);
                height = shot.TargetUnit != null ? ShotHeight + View.LiftOf(shot.TargetUnit) : BuildingShotHeight;
                if (flight == null)
                    OnFired(weapon, shot.ShooterTroop, from, shot.Silent);
            }

            object side = shot.Flight ?? shot.ShooterUnit ?? (object)shot.ShooterBuilding;
            Vector2 to = shot.Hit ? Lifted(ground, height)
                       : Beside(fromGround, ground, MissSide(weapon, shot.MissLeft, side), GroundFight.MissOffsetFor(shot.BurstRadius));
            if (flight == null && LookOf(weapon) == Look.Beam)
                Beams.Add(new Beam { Weapon = weapon, From = from, To = to, Start = clock });
            Land(weapon, to, shot.Hit, shot.Critical || shot.Killed, KillsVehicle(shot), shot.Hit ? height : 0f, clock, shot.BurstRadius);
        }

        void OnBeam(in GroundShot shot, IWeaponTemplate weapon, double clock)
        {
            if (!shot.Killed)
            {
                Vector2 fromGround = new(shot.ShooterX, shot.ShooterY);
                OnFired(weapon, shot.ShooterTroop, Lifted(fromGround, ShooterHeight(shot.ShooterUnit, shot.ShooterTroop)), shot.Silent);
                return;
            }
            float height = shot.TargetUnit != null ? ShotHeight + View.LiftOf(shot.TargetUnit) : BuildingShotHeight;
            Land(weapon, Lifted(new Vector2(shot.TargetX, shot.TargetY), height), hit: true, big: true, KillsVehicle(shot), height, clock,
                 weapon.ExplosionRadius);
        }

        void UpdateRunningBeams(double clock)
        {
            Array<GroundBeam> beams = FieldState.Beams;
            if (beams == null)
                return;
            GroundBeam[] items = beams.GetInternalArrayItems();
            int count = Math.Min(beams.Count, items.Length);
            for (int i = 0; i < count; ++i)
            {
                GroundBeam beam = items[i];
                if (beam == null || !beam.Hit)
                    continue;
                if (beam.Shielded && beam.TargetUnit != null)
                    ShieldHits[beam.TargetUnit] = clock;
                if (clock - beam.SparkAt < BeamSparkGap && clock >= beam.SparkAt)
                    continue;
                beam.SparkAt = clock;
                RunningBeamEnds(beam, out _, out Vector2 to);
                Emit(Particles?.Manager.Sparks, to, BeamSparkParticles, 1f, Vector2.Zero, Color.White);
            }
        }

        void RunningBeamEnds(GroundBeam beam, out Vector2 from, out Vector2 to)
        {
            GroundFight.BeamSpan(beam, out float fromX, out float fromY, out float toX, out float toY, out _);
            Vector2 fromGround = new(fromX, fromY);
            Vector2 ground = new(toX, toY);
            from = Lifted(fromGround, ShooterHeight(beam.ShooterUnit, beam.ShooterTroop));
            float height = beam.TargetUnit != null ? ShotHeight + View.LiftOf(beam.TargetUnit) : BuildingShotHeight;
            to = beam.Hit ? Lifted(ground, height) : Beside(fromGround, ground, MissSide(beam));
        }

        public static float RunningBeamAlpha(float duration, float timeLeft, double clock)
        {
            float elapsed = duration - timeLeft;
            float fade = Math.Clamp(Math.Min(elapsed, timeLeft) / BeamFade, 0f, 1f);
            return fade * (1f - BeamFlicker * (0.5f + 0.5f * MathF.Sin((float)(clock * BeamFlickerRate))));
        }

        public static float RunningBeamWidth(IWeaponTemplate weapon)
        {
            float thickness = weapon.BeamThickness > 0 ? weapon.BeamThickness / BeamThicknessUnit : 1f;
            return BeamWidth * ScaleOf(weapon) * Math.Clamp(thickness, 0.5f, 3f);
        }

        void DrawRunningBeams(SpriteBatch batch, double clock)
        {
            Array<GroundBeam> beams = FieldState.Beams;
            if (beams == null)
                return;
            GroundBeam[] items = beams.GetInternalArrayItems();
            int count = Math.Min(beams.Count, items.Length);
            for (int i = 0; i < count; ++i)
            {
                GroundBeam beam = items[i];
                IWeaponTemplate weapon = beam != null ? ResourceManager.GetGroundWeaponOrNull(beam.Weapon) : null;
                if (weapon == null)
                    continue;
                RunningBeamEnds(beam, out Vector2 from, out Vector2 to);
                Vector2 dir = to - from;
                float length = dir.Length();
                if (length <= 0f)
                    continue;
                SubTexture texture = BeamTextureOf(weapon);
                Color color = Color.White.Alpha(RunningBeamAlpha(beam.Duration, beam.TimeLeft, clock));
                DrawStretched(batch, texture, (from + to) / 2f, dir / length, length, RunningBeamWidth(weapon), color, foreshorten: true);
            }
        }

        SubTexture BeamTextureOf(IWeaponTemplate weapon)
        {
            if (weapon.BeamTexture.NotEmpty())
            {
                string path = "Beams/" + weapon.BeamTexture;
                if (ProjectileTextures.TryGetValue(path, out SubTexture texture) && texture?.Texture?.IsDisposed == false)
                    return texture;
                texture = ResourceManager.TextureOrNull(path);
                if (texture != null)
                {
                    ProjectileTextures[path] = texture;
                    return texture;
                }
            }
            return ProjectileTexture(weapon.ProjectileTexturePath.NotEmpty() ? weapon.ProjectileTexturePath : Glow);
        }

        void OnFired(IWeaponTemplate weapon, Troop shooterTroop, Vector2 from, bool silent)
        {
            if (weapon.MuzzleFlash.NotEmpty())
                Emit(Particles?.Manager.BeamFlash, from, 1, MuzzleFlashScale, Vector2.Zero, Color.White);

            if (silent)
                return;
            string cue = weapon.FireCueName;
            if (cue.IsEmpty() && shooterTroop != null && ResourceManager.GetTroopTemplate(shooterTroop.Name, out Troop template))
                cue = template.sound_attack;
            if (cue.IsEmpty())
                return;
            ++FireCuesPlayed;
            GameAudio.PlaySfxAsync(cue);
        }

        static bool KillsVehicle(in GroundShot shot) => shot.Killed && shot.TargetUnit != null && shot.TargetTroop?.IsVehicle == true;

        void Land(IWeaponTemplate weapon, Vector2 at, bool hit, bool big, bool wreck, float drop, double clock, float burstRadius = 0f)
        {
            Look look = LookOf(weapon);
            if (look == Look.Strike && !hit)
                return;
            Impact kind = ImpactOf(weapon, hit, big);
            Impacts.Add(new ImpactRecord { Kind = kind, At = at, Start = clock });

            switch (kind)
            {
                case Impact.Hit:
                    StartHitEffect(weapon, at, clock);
                    break;
                case Impact.Explosion:
                    float size = ExplosionSizeOf(burstRadius);
                    StartHitEffect(weapon, at, clock);
                    Emit(Particles?.Manager.Explosion, at, Scaled(ExplosionParticles, size), size, Vector2.Zero, Color.White);
                    Emit(Particles?.Manager.Flash, at, 1, FlashScale * size, Vector2.Zero, Color.White);
                    Emit(Particles?.Smoke, at, Scaled(ExplosionSmokeParticles, size), size, new Vector2(0f, -SmokeRise), Color.White);
                    if (!wreck)
                        AddFire(new Vector2(at.X, at.Y + drop), clock + ExplosionFireTime, size);
                    break;
                case Impact.Strike:
                    Emit(Particles?.Manager.Sparks, at, SparkParticles, 1f, Vector2.Zero, Color.White);
                    break;
                case Impact.Dust:
                    Emit(Particles?.Dust, at, DustParticles, DustScale, Vector2.Zero, Color.White);
                    break;
            }
            if (look == Look.Flame && !wreck)
                AddFire(new Vector2(at.X, at.Y + drop), clock + FlameFireTime, 0.7f);

            if (clock - ImpactSoundAt < SoundInterval)
                return;
            ImpactSounds(weapon, kind, big, out string sound, out string explosion);
            if (sound == null)
                return;
            ImpactSoundAt = clock;
            GameAudio.PlaySfxAsync(sound);
            if (explosion != null)
                GameAudio.PlaySfxAsync(explosion);
        }

        public static void ImpactSounds(IWeaponTemplate weapon, Impact kind, bool big, out string sound, out string explosion)
        {
            explosion = null;
            if (kind == Impact.Dust)
            {
                sound = null;
                return;
            }
            sound = weapon.DieCue.NotEmpty() ? weapon.DieCue : HitSound;
            if (big && Explodes(weapon) && sound != ExplosionSound)
                explosion = ExplosionSound;
        }

        void StartHitEffect(IWeaponTemplate weapon, Vector2 at, double clock)
        {
            ParticleManager manager = Particles?.Manager;
            if (manager == null)
                return;
            string name = weapon.WeaponHitEffect.NotEmpty() ? weapon.WeaponHitEffect : DefaultHitEffect;
            if (!manager.TryGetEffectTemplate(name, out ParticleEffect template)
                && !manager.TryGetEffectTemplate(DefaultHitEffect, out template))
                return;
            Vector3 world = World(at);
            HitEffects.Add(new HitEffect { Effect = new ParticleEffect(template, world, null), At = world,
                                           Scale = HitEffectScale * ZoomedTileView.DepthScale(at.Y), Until = clock + HitEffectTime });
        }

        void UpdateHitEffects(double clock, float dt)
        {
            for (int i = HitEffects.Count - 1; i >= 0; --i)
            {
                HitEffect hit = HitEffects[i];
                if (clock > hit.Until)
                {
                    HitEffects.RemoveAt(i);
                    continue;
                }
                if (dt > 0f)
                    hit.Effect.Update(new FixedSimTime(dt), hit.At, hit.Scale);
            }
        }

        public void AddFire(Vector2 at, double until, float size, bool untilFightEnds = false)
        {
            Fires.Add(new Fire { At = at, Until = until, Size = size, UntilFightEnds = untilFightEnds });
        }

        public void CrashTrail(Vector2 at, int puffs, float size)
        {
            Emit(Particles?.Smoke, at, puffs, TrailScale * size, Vector2.Zero, Color.White);
        }

        public void CrashBlast(Vector2 at, float size, double clock)
        {
            Impacts.Add(new ImpactRecord { Kind = Impact.Explosion, At = at, Start = clock });
            Emit(Particles?.Manager.Explosion, at, ExplosionParticles, size, Vector2.Zero, Color.White);
            Emit(Particles?.Manager.Flash, at, 1, FlashScale * size, Vector2.Zero, Color.White);
            Emit(Particles?.Smoke, at, ExplosionSmokeParticles, size, new Vector2(0f, -SmokeRise), Color.White);
            if (clock - ImpactSoundAt < SoundInterval)
                return;
            ImpactSoundAt = clock;
            GameAudio.PlaySfxAsync(ExplosionSound);
        }

        public void AddWreckFire(Vector2 at, double start, float size, bool heavySmoke = false)
        {
            Fires.Add(new Fire { At = at, Until = double.PositiveInfinity, Size = size, Wreck = true, HeavySmoke = heavySmoke, Start = start });
        }

        public static bool FireEnded(in Fire fire, bool fighting, double clock)
            => fire.Wreck ? !fighting && clock - fire.Start >= WreckBurnTime
             : fire.UntilFightEnds ? !fighting : clock > fire.Until;

        static float DieDown(double age) => (float)((age - WreckBurnTime) / WreckDieDownTime).Clamped(0.0, 1.0);

        public static float WreckFlameShare(double age) => 1f - DieDown(age);

        public static float WreckSmokePerSecond(double age, bool heavySmoke = false)
        {
            float thin = heavySmoke ? 0f : (float)((age - WreckBurnTime - WreckDieDownTime) / WreckThinTime).Clamped(0.0, 1.0);
            return FireSmokeRate.LerpTo(WreckSmokeRate * 1f.LerpTo(WreckLeastSmoke, thin), DieDown(age));
        }

        public static float WreckSmokeSize(double age) => FireSmokeScale.LerpTo(WreckSmokeScale, DieDown(age));

        public static float FlamesPerSecond(in Fire fire, double clock)
            => FireRate * fire.Size * (fire.Wreck ? WreckFlameShare(clock - fire.Start) : 1f);

        public static float SmokePerSecond(in Fire fire, double clock)
            => fire.Size * (fire.Wreck ? WreckSmokePerSecond(clock - fire.Start, fire.HeavySmoke) : FireSmokeRate);

        public static float SmokeSizeOf(in Fire fire, double clock)
            => fire.Size * (fire.Wreck ? WreckSmokeSize(clock - fire.Start) : FireSmokeScale);

        void UpdateBuildings(double clock)
        {
            FieldRuin[] ruins = FieldState.Ruins;
            for (int i = 0; i < ruins.Length; ++i)
            {
                FieldRuin ruin = ruins[i];
                if (ruin.Id <= BurnedRuin)
                    continue;
                if (ruin.Wreck)
                    AddWreckFire(new Vector2(ruin.X, ruin.Y - WreckLift), clock, ZoomedTileCrafts.WreckFireSize(ruin.Shuttle), heavySmoke: true);
                else
                    AddFire(new Vector2(ruin.X, ruin.Y), double.PositiveInfinity, BuildingFireSize, untilFightEnds: true);
                BurnedRuin = ruin.Id;
            }
        }

        public static float ScorchAlpha(double age) => age >= ScorchSeconds ? 0f : ScorchDarkness * (1f - (float)(age / ScorchSeconds));

        public void Burst(Vector2 at, float radius, double clock, bool sound)
        {
            float size = radius * BurstSizePerRadius;
            int particles = Math.Max(1, (int)(radius * BurstParticlesPerRadius));
            Impacts.Add(new ImpactRecord { Kind = Impact.Explosion, At = at, Start = clock });
            Scorches.Add(new Scorch { At = at, Radius = radius, Start = clock });
            Emit(Particles?.Manager.Explosion, at, particles, size, Vector2.Zero, Color.White);
            Emit(Particles?.Manager.Flash, at, 1, FlashScale * size, Vector2.Zero, Color.White);
            Emit(Particles?.Smoke, at, particles, size, new Vector2(0f, -SmokeRise), Color.White);
            if (!sound || clock - ImpactSoundAt < SoundInterval)
                return;
            ImpactSoundAt = clock;
            GameAudio.PlaySfxAsync(ExplosionSound);
        }

        void UpdateFires(double clock, float dt)
        {
            for (int i = Fires.Count - 1; i >= 0; --i)
            {
                Fire fire = Fires[i];
                if (FireEnded(fire, FieldState.Fighting, clock))
                {
                    Fires.RemoveAt(i);
                    continue;
                }

                fire.FlamesOwed += FlamesPerSecond(fire, clock) * dt;
                fire.SmokeOwed += SmokePerSecond(fire, clock) * dt;
                float smokeScale = SmokeSizeOf(fire, clock);
                int flames = (int)fire.FlamesOwed;
                int smoke = (int)fire.SmokeOwed;
                fire.FlamesOwed -= flames;
                fire.SmokeOwed -= smoke;
                Fires[i] = fire;

                for (int f = 0; f < flames; ++f)
                    Emit(Particles?.Manager.Fire, Spread(fire.At, fire.Size), 1, FireScale * fire.Size, new Vector2(0f, -FireRise), Color.White);
                for (int s = 0; s < smoke; ++s)
                    Emit(Particles?.Smoke, Spread(fire.At, fire.Size) - new Vector2(0f, fire.Size), 1,
                         smokeScale, new Vector2(0f, -SmokeRise), Color.White);
            }
        }

        Vector2 Spread(Vector2 at, float size)
        {
            return at + new Vector2((float)(Jitter.NextDouble() - 0.5) * 2f * size, (float)(Jitter.NextDouble() - 0.5) * size);
        }

        void EmitTrail(Flight flight, Vector2 before, float dt)
        {
            Look look = LookOf(flight.Weapon);
            if (look != Look.Rocket && look != Look.Flame)
                return;
            if (look == Look.Rocket && PlayTrailEffect(flight, dt))
                return;
            flight.TrailOwed += (look == Look.Rocket ? TrailRate : JetRate) * dt;
            int count = (int)flight.TrailOwed;
            flight.TrailOwed -= count;
            for (int i = 0; i < count; ++i)
            {
                if (look == Look.Rocket)
                {
                    Vector2 at = before + (flight.At - before) * ((i + 1f) / count);
                    Emit(Particles?.Smoke, at, 1, TrailScale, Vector2.Zero, Color.White);
                }
                else
                {
                    float along = (float)Jitter.NextDouble();
                    Emit(Particles?.Manager.Fire, flight.From + (flight.At - flight.From) * along, 1, JetScale * (0.4f + along), Vector2.Zero, Color.White);
                }
            }
        }

        // a rocket plays its weapon's trail effect from its tail, as a missile does in space, at TrailEffectScale of its size (4050)
        bool PlayTrailEffect(Flight flight, float dt)
        {
            if (flight.NoTrail || Particles?.Manager is not { } manager)
                return false;
            Vector3 tail = World(TailOf(flight));
            if (flight.Trail == null)
            {
                string name = flight.Weapon.WeaponTrailEffect;
                if (name.IsEmpty() || !manager.TryGetEffectTemplate(name, out ParticleEffect template))
                {
                    flight.NoTrail = true;
                    if (name.NotEmpty() && MissingTrails.Add(name))
                        Log.Warning($"Ground weapon {flight.Weapon.UID}: no particle effect '{name}' for its WeaponTrailEffect");
                    return false;
                }
                flight.Trail = new ParticleEffect(template, tail, null);
            }
            else if (dt > 0f)
            {
                Vector3 spray = (tail - flight.TrailAt) * (-TrailSpray / dt);
                flight.Trail.Update(new FixedSimTime(dt), tail, spray, TrailEffectScale * ZoomedTileView.DepthScale(flight.At.Y));
            }
            flight.TrailAt = tail;
            return true;
        }

        static Vector2 TailOf(Flight flight)
            => flight.At - Direction(flight.From, flight.To) * (ProjectileLength(flight.Weapon, Look.Rocket) * 0.5f);

        public Vector3 World(Vector2 at)
        {
            Vector2 screen = View.FieldToScreen(at.X, at.Y);
            float perPixel = WorldPerUnit / View.Scale;
            return new Vector3((screen.X - View.Field.X) * perPixel, (screen.Y - View.Field.Y) * perPixel, 0f);
        }

        void Emit(IParticle pool, Vector2 at, int count, float scale, Vector2 velocity, Color color)
        {
            if (pool == null)
                return;
            Vector3 world = World(at);
            float depth = ZoomedTileView.DepthScale(at.Y);
            var worldVelocity = new Vector3(velocity.X * WorldPerUnit * depth, velocity.Y * WorldPerUnit * depth, 0f);
            for (int i = 0; i < count; ++i)
                pool.AddParticle(world, worldVelocity, scale * depth, color);
        }

        internal ZoomedTileParticles ParticlePools => Particles;

        internal void EmitAtScreen(IParticle pool, Vector2 screen, float depth, int count, float scale, Vector2 velocity, Color color)
        {
            if (pool == null)
                return;
            float perPixel = WorldPerUnit / View.Scale;
            var world = new Vector3((screen.X - View.Field.X) * perPixel, (screen.Y - View.Field.Y) * perPixel, 0f);
            var worldVelocity = new Vector3(velocity.X * WorldPerUnit * depth, velocity.Y * WorldPerUnit * depth, 0f);
            for (int i = 0; i < count; ++i)
                pool.AddParticle(world, worldVelocity, scale * depth, color);
        }

        public void EnsureParticles()
        {
            Particles ??= View.Planet.Universe.Screen?.ZoomedTileParticles;
        }

        public void DrawParticles(GraphicsDevice device)
        {
            if (Particles == null)
                return;
            float worldPerPixel = WorldPerUnit / View.Scale;
            float zoom = View.Zoom;
            Vector2 pan = View.Pan;
            float left = (-pan.X / zoom - View.Field.X) * worldPerPixel;
            float top = (-pan.Y / zoom - View.Field.Y) * worldPerPixel;
            float right = ((device.Viewport.Width / UI.UIScale.Current - pan.X) / zoom - View.Field.X) * worldPerPixel;
            float bottom = ((device.Viewport.Height / UI.UIScale.Current - pan.Y) / zoom - View.Field.Y) * worldPerPixel;
            Matrix projection = Matrix.CreateOrthographicOffCenter(left, right, bottom, top, -1000f, 1000f);
            Particles.Manager.Draw(Matrix.Identity, projection, nearView: true);
        }

        // the rockets' bodies, pictures of their weapons' meshes, made from Update once for each loaded content (4048)
        public void MakeRocketPictures()
        {
            if (RocketPicturesFor == ResourceManager.ContentId)
                return;
            RocketPicturesFor = ResourceManager.ContentId;
            foreach (IWeaponTemplate weapon in ResourceManager.GroundWeapons)
                if (LookOf(weapon) == Look.Rocket)
                    ResourceManager.ProjectileMeshPicture(weapon.ModelPath);
        }

        static SubTexture RocketBody(IWeaponTemplate weapon)
            => LookOf(weapon) == Look.Rocket ? ResourceManager.MadeProjectileMeshPicture(weapon.ModelPath) : null;

        static float ProjectileLength(IWeaponTemplate weapon, Look look)
            => TracerLength * ScaleOf(weapon) * (look == Look.Rocket ? RocketShare : 1f);

        public void DrawRocketBodies(SpriteBatch batch)
        {
            foreach (Flight flight in Flights.Values)
            {
                if (flight.Frame != Frame || flight.Blind || RocketBody(flight.Weapon) is not { } body)
                    continue;
                float length = ProjectileLength(flight.Weapon, Look.Rocket);
                DrawStretched(batch, body, flight.At, Direction(flight.From, flight.To), length,
                              length * body.Width / body.Height, Color.White, foreshorten: true);
            }
        }

        public void DrawProjectiles(SpriteBatch batch, double clock)
        {
            foreach (Flight flight in Flights.Values)
                if (flight.Frame == Frame && !flight.Blind && (flight.Trail == null || RocketBody(flight.Weapon) == null)
                    && LookOf(flight.Weapon) != Look.Flame)
                    DrawProjectile(batch, flight.Weapon, flight.At, Direction(flight.From, flight.To), clock);
            for (int i = 0; i < Beams.Count; ++i)
            {
                Beam beam = Beams[i];
                DrawBeam(batch, beam.Weapon, beam.From, beam.To, 1f - (float)((clock - beam.Start) / BeamTime));
            }
            DrawRunningBeams(batch, clock);
        }

        static Vector2 Direction(Vector2 from, Vector2 to)
        {
            Vector2 dir = to - from;
            float length = dir.Length();
            return length > 0f ? dir / length : new Vector2(1f, 0f);
        }

        void DrawProjectile(SpriteBatch batch, IWeaponTemplate weapon, Vector2 at, Vector2 dir, double clock)
        {
            Look look = LookOf(weapon);
            if (look == Look.Ball)
            {
                TextureAtlas atlas = BallAtlas(weapon.AnimationPath);
                if (atlas != null && atlas.Count > 0)
                {
                    SubTexture frame = atlas[(int)(clock * BallFramesPerSecond) % atlas.Count];
                    float size = BallSize * ScaleOf(weapon);
                    DrawStretched(batch, frame, at, dir, size, size, Color.White, foreshorten: false);
                    return;
                }
            }

            bool tracer = look == Look.Tracer;
            SubTexture texture = ProjectileTexture(tracer ? weapon.ProjectileTexturePath : Glow);
            float length = ProjectileLength(weapon, look);
            float width = Math.Max(length * texture.Width / texture.Height, MinTracerWidth * ScaleOf(weapon));
            if (look == Look.Rocket && RocketBody(weapon) != null)
            {
                at -= dir * (length * 0.5f); // the glow is the engine's flame, at the body's tail
                length *= FlameShare;
                width = length * texture.Width / texture.Height;
            }
            int passes = tracer ? TracerPasses : 1;
            for (int pass = 0; pass < passes; ++pass)
                DrawStretched(batch, texture, at, dir, length, width, Color.White, foreshorten: true);
        }

        void DrawBeam(SpriteBatch batch, IWeaponTemplate weapon, Vector2 from, Vector2 to, float alpha)
        {
            SubTexture texture = ProjectileTexture(weapon.ProjectileTexturePath);
            Vector2 dir = to - from;
            float length = dir.Length();
            if (length <= 0f)
                return;
            for (int pass = 0; pass < TracerPasses; ++pass)
                DrawStretched(batch, texture, (from + to) / 2f, dir / length, length, BeamWidth * ScaleOf(weapon), Color.White.Alpha(alpha), foreshorten: true);
        }

        TextureAtlas BallAtlas(string animationPath)
        {
            if (Atlases.TryGetValue(animationPath, out TextureAtlas atlas) && (atlas == null || !atlas.IsDisposed))
                return atlas;
            atlas = ResourceManager.RootContent.LoadTextureAtlas("Textures/" + Path.GetDirectoryName(animationPath));
            Atlases[animationPath] = atlas;
            return atlas;
        }

        SubTexture ProjectileTexture(string path)
        {
            if (ProjectileTextures.TryGetValue(path, out SubTexture texture) && texture.Texture?.IsDisposed == false)
                return texture;
            texture = ResourceManager.ProjTexture(path);
            ProjectileTextures[path] = texture;
            return texture;
        }

        void DrawStretched(SpriteBatch batch, SubTexture texture, Vector2 at, Vector2 dir, float length, float width, Color color, bool foreshorten)
        {
            Vector2 half = dir * (length / 2f);
            Vector2 back = View.FieldToScreen(at.X - half.X, at.Y - half.Y);
            Vector2 front = View.FieldToScreen(at.X + half.X, at.Y + half.Y);
            Vector2 along = front - back;
            float across = View.ScaleAt(at.Y);
            float onScreen = foreshorten ? along.Length() : length * across;
            float rotation = MathF.Atan2(along.Y, along.X) + MathF.PI / 2f;
            Vector2 screen = (back + front) / 2f;
            Rectangle sub = texture.Rect;
            var scale = new XnaVector2(width * across / sub.Width, onScreen / sub.Height);
            batch.Draw(texture.Texture, new XnaVector2(screen.X, screen.Y), new XnaRect(sub.X, sub.Y, sub.Width, sub.Height),
                       color, rotation, new XnaVector2(sub.Width / 2f, sub.Height / 2f), scale, SpriteEffects.None, 0f);
        }
    }
}
