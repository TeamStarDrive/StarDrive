using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Data.Mesh;
using Ship_Game.Ships;
using Ship_Game.Graphics.Scene;
using Vector3 = SDGraphics.Vector3;
using Vector2 = SDGraphics.Vector2;
using Matrix = SDGraphics.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using Ship_Game.Utils;

namespace Ship_Game.GameScreens.Scene
{
    /**
     * A sort of generic scene object for Scenes
     */
    public class SceneObj
    {
        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 Scale = Vector3.One;
        public float Radius { get; private set; }
        public float HalfLength { get; private set; }
        public float Speed;
        float BaseScale;

        // StarDrive Meshes are oriented towards -Y, which is Vector3.Down
        public Vector3 Forward => Rotation.DegsToRad().RotateVector(Spun(Vector3.Down));
        // And the Up is oriented to -Z, which is Vector3.Forward
        public Vector3 Up => Rotation.DegsToRad().RotateVector(Vector3.Forward);
        public Vector3 Right => Rotation.DegsToRad().RotateVector(Spun(Vector3.Right));

        // a direction on the model as it has turned about its own up axis
        Vector3 Spun(in Vector3 v) => SpinDegrees == 0f ? v : v.Transform(Matrix.CreateRotationZ(SpinDegrees.ToRadians()));

        public readonly SceneShipAI AI;
        SceneObject SO;
        ShipHull Hull; // if this is a ship, for asteroids etc it will be null

        bool DebugMeshRotate = false;
        bool DebugMeshInspect = false; // for debugging mesh loader
        static int LastDebugFrameId;

        public readonly ObjectSpawnInfo Spawn;
        public int HullSize { get; private set; } = 100;

        public SceneInstance Scene;
        public bool EngineTrails;
        public bool DustTrails;
        ParticleEmitter DustEmitter;
        public bool DebugTrail;
        Color ThrustColor1;
        Color EmpireColor;
        Thruster[] Thrusters = Empty<Thruster>.Array;

        // degrees it has turned about its own up axis
        float SpinDegrees;

        // degrees it has banked to its right about its own nose, in its drawing only, so its course stays the same (4096)
        public float BankDegrees;

        // flashes a second on each section being built, evenly spaced: three quarters of the run a repair sets off in the game each second (4067)
        const float SectionFlashesPerSecond = Ship.RepairFlashes * 0.75f;
        const float SectionFlashGap = 1f / SectionFlashesPerSecond;

        // each section's share built, the model's PartShown while it builds; null once whole or for a model not built
        float[] SectionsShown;
        uint SectionsBuilt; // a bit each
        uint SectionsStarted;
        public bool BuildingSections => SectionsShown != null;
        float BuildTime;
        float NextStart;
        float[] SectionStarts;
        float[] NextFlashes;

        public SceneObj(SceneInstance scene, ObjectSpawnInfo spawn)
        {
            Scene = scene;
            Spawn = spawn;
            Position = spawn.Position;
            Rotation = spawn.Rotation;
            Speed = spawn.Speed;
            BaseScale = spawn.Scale;
            AI = spawn.AI.GetClone(spawn.StartDelay);

            ThrustColor1 = new Color(spawn.Empire.ThrustColor1R, spawn.Empire.ThrustColor1G, spawn.Empire.ThrustColor1B);
            EmpireColor = spawn.Empire.Traits.Color;
        }

        public void AxisRotate(float ax, float ay, float az)
        {
            AxisRotate(new Vector3(ax, ay, az));
        }

        public void AxisRotate(in Vector3 localRotation)
        {
            Vector3 dir = localRotation.DegsToRad().RotateVector(Forward);
            Rotation = dir.ToEulerAngles2();
        }

        // turns it about its own up axis (yaw, + to its right) and right axis (pitch, + up), in degrees (4094)
        public void TurnBy(float yawDegrees, float pitchDegrees)
        {
            Matrix m = Matrix.CreateRotationZ(yawDegrees.ToRadians()) * Matrix.CreateRotationX(pitchDegrees.ToRadians())
                     * Rotation.DegsToRad().RadiansToRotMatrix();
            // back to Euler angles in the X, then Y, then Z order of RadiansToRotMatrix
            float x = MathF.Atan2(m.M23, m.M33);
            float y = MathF.Asin(Math.Clamp(-m.M13, -1f, 1f));
            float z = MathF.Atan2(m.M12, m.M11);
            Rotation = new Vector3(x, y, z) * RadMath.RadianToDegree;
        }

        public void HandleInput(InputState input, GameScreen screen)
        {
            // Use these controls to reorient the ship and planet in the menu. The new rotation
            // is logged into debug console and can be set as default values later
            if (DebugMeshInspect || DebugMeshRotate)
            {
                if (input.IsKeyDown(Keys.W)) Position += Forward * 10;
                if (input.IsKeyDown(Keys.S)) Position -= Forward * 10;
                if (input.IsKeyDown(Keys.A)) Position -= Forward.RightVector(Up) * 10;
                if (input.IsKeyDown(Keys.D)) Position += Forward.RightVector(Up) * 10;
                if (input.IsKeyDown(Keys.Z)) Position += Forward.UpVector(Up) * 10;
                if (input.IsKeyDown(Keys.X)) Position -= Forward.UpVector(Up) * 10;

                if (input.IsKeyDown(Keys.Up))    Rotation.X += 1; // Pitch craft Up/Down
                if (input.IsKeyDown(Keys.Down))  Rotation.X -= 1;
                if (input.IsKeyDown(Keys.Left))  Rotation.Y -= 1; // Yaw craft Left/Right 
                if (input.IsKeyDown(Keys.Right)) Rotation.Y += 1;
                if (input.IsKeyDown(Keys.Q))     Rotation.Z -= 1; // Roll craft
                if (input.IsKeyDown(Keys.E))     Rotation.Z += 1;

                
                if (input.IsKeyDown(Keys.NumPad8)) AxisRotate(+1,0,0); // Pitch craft Up/Down
                if (input.IsKeyDown(Keys.NumPad2)) AxisRotate(-1,0,0);
                if (input.IsKeyDown(Keys.NumPad4)) AxisRotate(0,+1,0); // Yaw craft Left/Right 
                if (input.IsKeyDown(Keys.NumPad6)) AxisRotate(0,-1,0);
                if (input.IsKeyDown(Keys.NumPad7)) AxisRotate(0,0,+1); // Roll craft
                if (input.IsKeyDown(Keys.NumPad9)) AxisRotate(0,0,-1);


                if (input.ScrollIn)  BaseScale += 0.1f;
                if (input.ScrollOut) BaseScale -= 0.1f;

                // if new keypress, spawn random ship
                if (input.KeyPressed(Keys.Space))
                    LoadContent(screen);

                if (input.WasAnyKeyPressed)
                {
                    if (LastDebugFrameId != StarDriveGame.Instance.FrameId)
                    {
                        Log.Info($"Position: {Position.String()}  Rotation: {Rotation.String()}");
                    }
                    LastDebugFrameId = StarDriveGame.Instance.FrameId;
                }
            }
        }

        public void Destroy()
        {
            if (SO != null)
            {
                ScreenManager.Instance.RemoveObject(SO);
                SO = null;
            }
        }

        public void LoadContent(GameScreen screen)
        {
            Destroy(); // Allow multiple init

            Hull = null;
            if (DebugMeshInspect)
            {
                StaticMesh mesh = StaticMesh.LoadMesh(screen.ContentManager, "Model/TestShips/Soyo/Soyo.obj");
                SO = mesh!.CreateSceneObject();
                //ShipObj = StaticMesh.GetSceneMesh("Model/TestShips/SciFi-MK6/MK6_OBJ.obj");
            }
            else
            {
                SO = ChooseObject(Spawn.Type, Scene.Random);
                if (SO == null)
                {
                    Hull = ChooseHull(Spawn.Hulls, Spawn.Empire, Scene.Random) ?? ChooseShip(Spawn.Empire, Spawn.Type, Scene.Random);
                    Hull.LoadModel(out SO, screen.ContentManager, findPartLinks: Spawn.SectionSeconds > 0f);
                }
            }

            var bounds = SO.WorldBoundingBox;
            Radius = bounds.Radius();
            HalfLength = (bounds.Max.Y - bounds.Min.Y) * 0.5f;
            HullSize = Hull?.HullSlots.Length ?? (int)(Radius * 4);

            if (DebugMeshInspect)
            {
                Radius *= 4;
                HalfLength *= 4;
            }

            // Phase 3.7: ObjectVisibility defaults to None (enum 0), and the forward
            // renderer skips any SO with Visibility==None (SceneInterface.RenderScene).
            // Universe ships/asteroids set this from GlobalStats.AsteroidVisibility/
            // ShipVisibility; MainMenu SceneObjs were missing the same step, so all
            // 1400+ MainMenu asteroids and freighters submitted to ObjectManager
            // were silently culled out of the render pass.
            SO.Visibility = (Hull == null) ? GlobalStats.AsteroidVisibility
                                           : GlobalStats.ShipVisibility;

            StartBuilding();
            ScreenManager.Instance.AddObject(SO);
            Thrusters = Spawn.ThrusterFlashes && Hull != null ? CreateThrusters(Hull) : Empty<Thruster>.Array;
            // Do a first dummy update with deltaTime 0
            // to make sure we have correct position at first frame
            AI.Update(this, FixedSimTime.Zero/*paused during load*/);
            UpdateTransform();
            UpdateThrusters();
        }

        static Thruster[] CreateThrusters(ShipHull hull)
        {
            var thrusters = new Thruster[hull.Thrusters.Length];
            for (int i = 0; i < thrusters.Length; ++i)
            {
                thrusters[i] = new Thruster();
                thrusters[i].LoadAndAssignDefaultEffects(ResourceManager.RootContent);
            }
            return thrusters;
        }

        static SceneObject ChooseObject(string type, RandomBase random)
        {
            if (type == "asteroid")
            {
                int id = random.InRange(ResourceManager.NumAsteroidModels);
                var model = ResourceManager.GetAsteroidModel(id);
                return model.CreateSceneObject();
            }
            if (type == "spacejunk")
            {
                int id = random.InRange(ResourceManager.NumJunkModels);
                var model = ResourceManager.GetJunkModel(id);
                return model.CreateSceneObject();
            }
            return null;
        }

        // one of the named hulls, of its empire's race when one is, so a station is of the race it flies for (4095)
        static ShipHull ChooseHull(string[] names, IEmpireData empire, RandomBase random)
        {
            if (names == null || names.Length == 0)
                return null;
            var found = new Array<ShipHull>(names.Length);
            var own = new Array<ShipHull>();
            for (int i = 0; i < names.Length; ++i)
            {
                if (ResourceManager.Hull(names[i], out ShipHull hull))
                {
                    found.Add(hull);
                    if (hull.Style == empire.ShipType)
                        own.Add(hull);
                }
                else
                {
                    Log.Warning($"Main menu scene: no hull '{names[i]}'");
                }
            }
            Array<ShipHull> pick = own.Count != 0 ? own : found;
            return pick.Count == 0 ? null : pick[random.InRange(pick.Count)];
        }

        // a model cut into sections starts with nothing built, its core started first and each next section SectionGap later (4066)
        void StartBuilding()
        {
            SectionsShown = null;
            SO.InsidesBare = false;
            if (Spawn.SectionSeconds <= 0f || Hull == null || Hull.NumParts < 2)
                return;

            int numParts = Math.Min(Hull.NumParts, StaticMesh.MaxParts);
            SectionsShown = new float[numParts];
            SectionStarts = new float[numParts];
            NextFlashes = new float[numParts];
            SectionsBuilt = 0u;
            for (int part = 0; part < numParts; ++part)
                if (!Hull.GetPartBounds(part, out _, out _, out _))
                    SectionsBuilt |= 1u << part; // a section number the model has no section for
            if ((SectionsBuilt & 1u) != 0)
                SectionsShown[0] = 1f;
            SectionsStarted = SectionsBuilt;
            SO.PartShown = SectionsShown;
            SO.InsidesBare = true;
            BuildTime = 0f;
            NextStart = 0f;
            StartDueSections();
        }

        float SectionGap => Spawn.SectionGap > 0f ? Spawn.SectionGap : Spawn.SectionSeconds;
        float SecondsOf(int part) => part == 0 && Spawn.CoreSeconds > 0f ? Spawn.CoreSeconds : Spawn.SectionSeconds;

        void StartDueSections()
        {
            while (BuildTime >= NextStart && NextSection() is int part and >= 0)
            {
                SectionsStarted |= 1u << part;
                SectionStarts[part] = NextStart;
                NextFlashes[part] = Scene.Random.Float(0f, SectionFlashGap); // each section at its own point in the rhythm
                NextStart += SectionGap;
            }
        }

        // the core first, then a section at random among those touching one already started; -1 once all are started
        int NextSection()
        {
            int numParts = SectionsShown.Length;
            if ((SectionsStarted & 1u) == 0)
                return 0;
            uint[] links = Hull.PartLinks;
            bool linked = links?.Length == numParts;
            Span<int> next = stackalloc int[numParts];
            int count = 0;
            for (int part = 1; part < numParts; ++part)
                if ((SectionsStarted & 1u << part) == 0 && (!linked || (links[part] & SectionsStarted) != 0))
                    next[count++] = part;
            for (int part = 1; count == 0 && part < numParts; ++part)
                if ((SectionsStarted & 1u << part) == 0)
                    next[count++] = part;
            return count > 0 ? next[Scene.Random.InRange(count)] : -1;
        }

        void UpdateSections(float dt)
        {
            if (SectionsShown == null || dt <= 0f)
                return;
            BuildTime += dt;
            StartDueSections();
            int numParts = SectionsShown.Length;
            for (int part = 0; part < numParts; ++part)
            {
                uint bit = 1u << part;
                if ((SectionsStarted & bit) == 0 || (SectionsBuilt & bit) != 0)
                    continue;
                float share = (BuildTime - SectionStarts[part]) / SecondsOf(part);
                if (share >= 1f)
                {
                    SectionsShown[part] = 1f;
                    SectionsBuilt |= bit;
                    continue;
                }
                SectionsShown[part] = Math.Max(share, 0f);
                UpdateSectionFlashes(part, dt);
            }
            uint all = numParts >= 32 ? uint.MaxValue : (1u << numParts) - 1u;
            if ((SectionsBuilt & all) == all)
            {
                SectionsShown = null;
                SO.PartShown = null;
            }
        }

        // a flash every SectionFlashGap seconds on each section being built, the game's repair flashes, steady (4067)
        void UpdateSectionFlashes(int part, float dt)
        {
            for (NextFlashes[part] -= dt; NextFlashes[part] <= 0f; NextFlashes[part] += SectionFlashGap)
                RepairFlash(part);
        }

        void RepairFlash(int part)
        {
            if (!Hull.RandomPointOnPart(part, Scene.Random, out XnaVector3 p, out float radius))
                return;
            XnaVector3 at = XnaVector3.Transform(p, SO.World);
            Scene.Particles.Flash.AddParticle(new Vector3(at.X, at.Y, at.Z), Forward * Speed, HullPartDebris.FlashScale(radius) * BaseScale, Color.White);
        }

        static ShipHull ChooseShip(IEmpireData empire, string type, RandomBase random)
        {
            string shipType = empire.ShipType;

            ShipHull[] empireShips = ResourceManager.Hulls.Filter(s => s.Style == shipType);
            if (empireShips.Length == 0)
            {
                Log.Error($"Failed to select '{type}' or 'fighter' Hull for '{shipType}'. Choosing a random ship.");
                return random.ItemFilter(ResourceManager.Hulls, s => s.Role.ToString() == type);
            }

            ShipHull[] roleHulls = empireShips.Filter(s => s.Role.ToString() == type);
            if (roleHulls.Length != 0)
            {
                return random.Item(roleHulls);
            }

            // a race with none of that role takes a shared Misc hull of it, as the Terrans' freighters are (4098)
            ShipHull[] shared = ResourceManager.Hulls.Filter(s => s.Style == "Misc" && s.Role.ToString() == type);
            if (shared.Length != 0)
            {
                return random.Item(shared);
            }

            ShipHull[] fighters = empireShips.Filter(s => s.Role == RoleName.fighter);
            if (fighters.Length != 0)
            {
                return random.Item(fighters);
            }

            return random.Item(empireShips); // whatever!
        }

        public const float MenuSfxVolume = 0.5f;
        internal readonly AudioEmitter SoundEmitter = new(maxDistance: GameAudio.ShipSfxDistance, volumeScale: MenuSfxVolume);

        public void PlaySfx(string sfx)
        {
            GameAudio.PlaySfxAsync(sfx, SoundEmitter);
        }

        void UpdateTransform()
        {
            if (SpinDegrees == 0f && BankDegrees == 0f)
            {
                SO.AffineTransform(Position, Rotation.DegsToRad(), Scale*BaseScale);
                return;
            }
            SO.World = Matrix.CreateScale(Scale*BaseScale)
                     * Matrix.CreateRotationZ(SpinDegrees.ToRadians())
                     * Matrix.CreateRotationY(-BankDegrees.ToRadians())
                     * Rotation.DegsToRad().RadiansToRotMatrix()
                     * Matrix.CreateTranslation(Position);
        }

        // its up as drawn, with its bank (4096)
        Vector3 DrawnUp => BankDegrees == 0f ? Up
            : Vector3.Forward.Transform(Matrix.CreateRotationY(-BankDegrees.ToRadians()) * Rotation.DegsToRad().RadiansToRotMatrix());

        // hull thrusters are placed around the ship's center, which is MeshOffset away from the mesh origin
        Vector3 ThrusterWorldPos(in ShipHull.ThrusterZone zone)
        {
            var meshPos = new Vector3(zone.Position.X - Hull.MeshOffset.X, zone.Position.Y - Hull.MeshOffset.Y, zone.Position.Z);
            return meshPos.Transform(SO.World);
        }

        void UpdateThrusters()
        {
            if (Thrusters.Length == 0)
                return;

            float heat = AI.ThrusterHeat;
            float length = AI.ThrusterLength;
            float scale = BaseScale * AI.ThrusterScale;
            float tickSpeed = length > 1f ? 0.004f : 0.002f;
            Vector3 forward = Forward;
            Vector3 up = -DrawnUp; // in-game thrusters take the mesh's +Z as up
            for (int i = 0; i < Thrusters.Length; ++i)
            {
                Thruster thruster = Thrusters[i];
                thruster.WorldPos = ThrusterWorldPos(Hull.Thrusters[i]);
                thruster.Scale = Hull.Thrusters[i].Scale * scale;
                thruster.Update(forward, up, heat, tickSpeed, EmpireColor, EmpireColor, length);
            }
        }

        public void Update(FixedSimTime timeStep)
        {
            if (DebugMeshInspect)
            {
                Position = Vector3.Zero;
            }
            else
            {
                AI.Update(this, timeStep);
            }

            SoundEmitter.Position = Position;

            // shipObj can be modified while mod is loading
            if (SO != null)
            {
                SpinDegrees = (SpinDegrees + Spawn.Spin * timeStep.FixedTime) % 360f;
                UpdateTransform();
                SO.UpdateAnimation(timeStep.FixedTime);
                UpdateThrusters();
                UpdateSections(timeStep.FixedTime);
            }

            if (DebugTrail)
            {
                Scene.Particles.EngineTrail.AddParticle(Position, Vector3.Zero, BaseScale * 2, Color.WhiteSmoke);
            }
            if (EngineTrails)
            {
                if (Hull != null && SO != null)
                {
                    Vector3 forward = Forward;
                    for (int i = 0; i < Hull.Thrusters.Length; ++i)
                    {
                        Vector3 pos = ThrusterWorldPos(Hull.Thrusters[i]);
                        EngineTrail.Update(Scene.Particles, pos, forward, BaseScale, 1f, ThrustColor1, EmpireColor);
                    }
                }
                else
                {
                    EngineTrail.Update(Scene.Particles, Position, Forward, BaseScale, 1f, ThrustColor1, EmpireColor);
                }
            }
            if (DustTrails)
            {
                if (DustEmitter == null)
                {
                    DustEmitter = Scene.Particles.AsteroidParticles.NewEmitter(1.0f, Position);
                }
                DustEmitter.Update(timeStep.FixedTime, Position, BaseScale, Color.White);
            }
        }

        public void DrawThrusters(ref Matrix view, ref Matrix projection)
        {
            if (AI.ThrusterHeat <= 0f)
                return;
            // drawn twice, as in-game ships draw theirs
            for (int i = 0; i < Thrusters.Length; ++i)
            {
                Thrusters[i].Draw(ref view, ref projection);
                Thrusters[i].Draw(ref view, ref projection);
            }
        }

        public void Draw(SpriteBatch batch, GameScreen screen)
        {
            if (DebugMeshRotate || DebugMeshInspect)
            {
                void DrawLine(Vector3 a, Vector3 b, Color color)
                {
                    Vector2d sa = screen.ProjectToScreenPosition(a);
                    Vector2d sb = screen.ProjectToScreenPosition(b);
                    batch.DrawLine(sa, sb, color, 2f);
                }

                DrawLine(Position, Position + Right*100, Color.Red);
                DrawLine(Position, Position + Forward*100, Color.Green);
                DrawLine(Position, Position + Up*100, Color.Blue);
            }
            AI.Draw();
        }
    }
}
