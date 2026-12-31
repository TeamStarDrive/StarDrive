using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Data.Serialization;
using Ship_Game.Data.Yaml;
using Ship_Game.Graphics;
using Ship_Game.Graphics.Particles;
using Ship_Game.Graphics.Scene;
using SDUtils;
// MonoGame defines a DirectionalLight too; this is the scene's.
using DirectionalLight = Ship_Game.Graphics.Scene.DirectionalLight;
using Vector3 = SDGraphics.Vector3;
using Matrix = SDGraphics.Matrix;
using Ship_Game.Utils;

namespace Ship_Game.GameScreens.Scene
{
    [StarDataType]
    public sealed class SceneInstance : IDisposable
    {
        #pragma warning disable 649
        [StarData] public Vector3 SunPos = new Vector3(26000, -26000, 32000);
        [StarData] public Vector3 SunTarget = new Vector3(0, 0, 0);
        [StarData] public Color SunColor = new Color(255,254,224);
        [StarData] public float SunIntensity = 2f;
        [StarData] public Vector3 FillPos = new Vector3(0, -30000, -30000);
        [StarData] public Color FillColor = new Color(255, 255, 255);
        [StarData] public float FillIntensity; // no fill light at 0 (4081)
        [StarData] public Color AmbientColor = new Color(40, 60, 110); // dark violet
        [StarData] public float AmbientIntensity = 0.75f;
        [StarData] public Vector3 CameraPos = new Vector3(0, 0, -1000);
        [StarData] public Vector3 LookAt = new Vector3(0, 0, 10000f);
        [StarData] public SceneGroup[] Groups = new SceneGroup[0];
        [StarData] public string[] Waves = Empty<string>.Array; // groups that fly one at a time, in this order (4049)
        [StarData] public float WaveGap = 10f; // seconds from one wave's last ship leaving to the next wave
        #pragma warning restore 649

        public GameScreen Screen;
        public ParticleManager Particles;
        readonly Array<SceneGroup> WaveGroups = new();
        int Wave = -1;
        float WaveWait;

        Map<string, EmpireData> Empires = new();

        public readonly SeededRandom Random = new();

        public static SceneInstance FromFile(GameScreen screen, string relativePath)
        {
            FileInfo file = screen.ScreenManager.AddHotLoadTarget(screen, relativePath);
            var scene = YamlParser.Deserialize<SceneInstance>(file);
            scene.Initialize(screen);
            return scene;
        }

        public void Initialize(GameScreen screen)
        {
            Screen = screen;
            screen.ScreenManager.RemoveAllLights(LightRigIdentity.MainMenu);

            // Phase 3.7: BasicEffect (forward path) doesn't support PointLights, so
            // the SunBurn-era PointLight was filtered out by LightingEffectBinder and
            // every ship/asteroid in the MainMenu scene rendered with ambient only —
            // i.e. invisible against the dark space background. Add a DirectionalLight
            // pointing from SunPos toward SunTarget alongside the legacy PointLight
            // (which is now harmless: still warned-and-ignored, but mods/tooling that
            // inspect ActiveLights still see it).
            AddDirectionalLight("Scene Sun", SunColor, SunIntensity, SunPos, SunTarget);
            AddLight("Scene Sun", SunColor, SunIntensity, SunPos);

            // a second directional light from FillPos toward SunTarget (4081)
            if (FillIntensity > 0f)
                AddDirectionalLight("Scene Fill", FillColor, FillIntensity, FillPos, SunTarget);

            screen.AddLight(new AmbientLight
            {
                Name = "Scene Ambient",
                DiffuseColor = AmbientColor.ToVector3(),
                Intensity = AmbientIntensity,
            }, dynamic:false);

            screen.SetViewPerspective(Matrix.CreateLookAt(CameraPos, LookAt, Vector3.Down), maxDistance: 35000);

            // always reload because we might have switched mods (which unloaded the content)
            FTLManager.LoadContent(screen, reload:true);

            Particles = new ParticleManager(screen.TransientContent);

            FindWaves();
            foreach (SceneGroup fleet in Groups)
            {
                if (!fleet.InWaves)
                    fleet.CreateShips(this, screen);
            }
        }

        // the group of this name, null if none (4095)
        public SceneGroup FindGroup(string name)
        {
            if (name.IsEmpty())
                return null;
            for (int g = 0; g < Groups.Length; ++g)
                if (Groups[g].GroupName == name)
                    return Groups[g];
            return null;
        }

        void FindWaves()
        {
            for (int i = 0; i < Waves.Length; ++i)
            {
                SceneGroup group = FindGroup(Waves[i]);
                if (group == null)
                {
                    Log.Warning($"Main menu scene: wave '{Waves[i]}' names no group");
                    continue;
                }
                group.InWaves = true;
                WaveGroups.Add(group);
            }
        }

        // the next wave comes WaveGap seconds after the one before has gone, and after the last the first again
        void UpdateWaves(float dt)
        {
            if (WaveGroups.IsEmpty || (Wave >= 0 && !WaveGroups[Wave].Gone))
                return;
            WaveWait += dt;
            if (WaveWait < WaveGap)
                return;
            WaveWait = 0f;
            Wave = (Wave + 1) % WaveGroups.Count;
            WaveGroups[Wave].CreateShips(this, Screen);
        }

        public void Dispose()
        {
            Mem.Dispose(ref Particles);
        }

        void AddDirectionalLight(string name, Color color, float intensity, Vector3 source, Vector3 target)
        {
            var light = new DirectionalLight
            {
                Name                = name,
                DiffuseColor        = color.ToVector3(),
                Intensity           = intensity,
                ObjectType          = ObjectType.Static,
                Direction           = source.DirectionToTarget(target),
                Enabled             = true,
            };
            Screen.AddLight(light, dynamic:false);
        }

        void AddLight(string name, Color color, float intensity, Vector3 position)
        {
            var light = new PointLight
            {
                Name                = name,
                DiffuseColor        = color.ToVector3(),
                Intensity           = intensity,
                ObjectType          = ObjectType.Static,
                Radius              = 100000,
                Position            = position,
                Enabled             = true,
            };
            Screen.AddLight(light, dynamic:false);
        }

        public EmpireData GetEmpire(string name)
        {
            if (name.NotEmpty() && name != "Random")
            {
                IEmpireData e = ResourceManager.AllRaces.Filter(
                    p => p.Name.Contains(name)).FirstOrDefault();
                if (e != null) return GetCachedEmpire(e.CreateInstance());
            }
            return GetCachedEmpire(Random.Item(ResourceManager.MajorRaces));
        }

        EmpireData GetCachedEmpire(IEmpireData e)
        {
            if (!Empires.TryGetValue(e.Name, out EmpireData empire))
            {
                empire = e.CreateInstance();
                Empires[e.Name] = empire;
            }
            return empire;
        }

        public bool HandleInput(InputState input)
        {
            foreach (var fleet in Groups)
            {
                fleet.HandleInput(input, Screen);
            }

            //if (input.RightMouseHeldDown)
            //{
            //    Vector2 delta = (input.StartRightHold - input.EndRightHold);
            //    LookAt.X += delta.X.Clamped(-50, 50);
            //    LookAt.Y += delta.Y.Clamped(-50, 50);
            //    Screen.SetViewMatrix(Matrix.CreateLookAt(CameraPos, LookAt, Vector3.Down));
            //}
            return false;
        }

        public void Update(FixedSimTime timeStep)
        {
            foreach (SceneGroup fleet in Groups)
            {
                fleet.Update(Screen, timeStep);
            }
            UpdateWaves(timeStep.FixedTime);
        }

        public void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            batch.SafeBegin();
            foreach (var fleet in Groups)
            {
                fleet.Draw(batch, Screen);
            }
            batch.SafeEnd();

            Particles.Draw(Screen.View, Screen.Projection, nearView: true);
            Particles.Update(elapsed.CurrentGameTime);
        }

        public void DrawThrusters()
        {
            RenderStates.BasicBlendMode(Screen.Device, additive:true, depthWrite:false);
            foreach (SceneGroup fleet in Groups)
            {
                fleet.DrawThrusters(ref Screen.View, ref Screen.Projection);
            }
        }
    }
}
