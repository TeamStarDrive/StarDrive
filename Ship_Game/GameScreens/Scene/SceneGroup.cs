using System;
using Microsoft.Xna.Framework.Graphics;
using SDUtils;
using Ship_Game.AI.ShipMovement;
using Ship_Game.Data;
using Ship_Game.Data.Serialization;
using Ship_Game.Data.Serialization.Types;
using Ship_Game.ExtensionMethods;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using Matrix = SDGraphics.Matrix;

namespace Ship_Game.GameScreens.Scene
{
    [StarDataType]
    public class SceneGroup
    {
        #pragma warning disable 649
        [StarData] readonly string Name;
        [StarData] readonly string Empire;
        [StarData] readonly bool DiverseShipEmpires;
        [StarData] readonly object[][] AI;
        [StarData] readonly bool DisableJumpSfx;
        [StarData] readonly bool EngineTrails;
        [StarData] readonly bool DustTrails;
        [StarData] readonly bool DebugTrail;
        [StarData] readonly bool? ThrusterFlashes;
        [StarData] readonly ObjectSpawnInfo[] Objects = Empty<ObjectSpawnInfo>.Array;
        [StarData] readonly ObjectGroupInfo[] ObjectGroups = Empty<ObjectGroupInfo>.Array;
        #pragma warning restore 649

        public Array<SceneObj> AllObjects = new Array<SceneObj>();
        public SceneInstance Scene;
        internal bool InWaves; // the scene starts it again, one wave after another, in place of the group itself
        public string GroupName => Name;
        public bool Gone => AllObjects.IsEmpty;
        readonly Array<string> UnknownSteps = new(); // AI step names already warned about (4099)

        SceneAction CreateAction(object[] descriptor)
        {
            string name = descriptor != null && descriptor.Length > 0 ? descriptor[0] as string : null;
            if (name == null)
                return PassOver("", $"Main Menu group '{Name}' has an AI step with no name, passed over");

            object GetArgument(int arg)
            {
                if (arg >= descriptor.Length)
                {
                    Log.Error($"AI Action '{name}' missing argument at index: {arg}");
                    return 0;
                }
                return descriptor[arg];
            }

            Vector3 Vec3(int arg) => Vector3Serializer.ToVector(GetArgument(arg));
            Vector3 RandVec3(int arg) => Scene.Random.Vector3D(Vector3Serializer.ToVector(GetArgument(arg)));
            float Range(int arg) => RangeSerializer.ToRange(GetArgument(arg)).Generate(Scene.Random);
            float Float(int arg) => FloatSerializer.ToFloat(GetArgument(arg));
            int Int(int arg) => (int)Math.Round(FloatSerializer.ToFloat(GetArgument(arg)));
            string Str(int arg) => GetArgument(arg) as string ?? "";

            switch (name)
            {
                case "IdlingInDeepSpace": return new IdlingInDeepSpace(Range(1));
                case "WarpingIn":         return new WarpingIn(Range(1));
                case "WarpingOut":        return new WarpingOut(Range(1));
                case "ForwardCoast":      return new ForwardCoast(Range(1));
                case "CoastWithRotate":   return new CoastWithRotate(Range(1), Vec3(2));
                case "Turn":              return new Turn(Range(1), Float(2), Float(3), descriptor.Length > 4 ? Float(4) : 0f);
                case "Orbit":             return new Orbit(Range(1), Vec3(2), (Str(3).ToLower() == "right" ? OrbitPlan.OrbitDirection.Right : OrbitPlan.OrbitDirection.Left), RandVec3(4));
                case "GoToState":         return new GoToState(Float(1), Int(2));
                case "SetSpawnPos":       return new SetSpawnPos();
                case "BuildSections":     return new BuildSections();
                default: return PassOver(name, $"Unrecognized AI State: '{name}' in group '{Name}', passed over");
            }
        }

        // the ship's AI passes over a step it cannot make, with one warning a group for each (4099)
        SceneAction PassOver(string step, string warning)
        {
            if (!UnknownSteps.Contains(step))
            {
                UnknownSteps.Add(step);
                Log.Warning(warning);
            }
            return null;
        }

        ISceneShipAI CreateAI()
        {
            var states = new Array<Func<SceneAction>>();

            // warns of a group with no AI steps, whose ships then stay where they spawn (4100)
            object[][] steps = AI ?? Empty<object[]>.Array;
            if (steps.Length == 0)
                Log.Warning($"Main Menu group '{Name}' has no AI steps: its ships stay where they spawn");
            foreach (object[] state in steps)
            {
                states.Add(() => CreateAction(state));
            }

            return new SceneShipAI(states.ToArray());
        }

        // the empire its ships fly for now, which another group can take by naming this group as its Empire (4095)
        public EmpireData CurrentEmpire { get; private set; }

        EmpireData GetEmpire()
        {
            if (DiverseShipEmpires)
                return Scene.GetEmpire("Random");
            SceneGroup lender = Scene.FindGroup(Empire);
            if (lender != null && lender != this && lender.CurrentEmpire != null)
                return lender.CurrentEmpire;
            return Scene.GetEmpire(Empire);
        }

        public void CreateShips(SceneInstance scene, GameScreen screen)
        {
            Scene = scene;
            foreach (var obj in AllObjects)
                obj.Destroy();
            AllObjects.Clear();

            if (Objects.Length == 0 && ObjectGroups.Length == 0)
            {
                Log.Warning($"No ships in Main Menu fleet: {Name}");
                return;
            }

            EmpireData empire = GetEmpire();
            CurrentEmpire = empire;
            ISceneShipAI ai = CreateAI();

            var objects = new Array<ObjectSpawnInfo>(Objects);
            foreach (ObjectGroupInfo group in ObjectGroups)
            {
                for (int i = 0; i < group.Count; ++i)
                {
                    var spawn = new ObjectSpawnInfo
                    {
                        Type = group.Type,
                        Speed = group.Speed.Generate(Scene.Random),
                        Scale = group.Scale.Generate(Scene.Random)
                    };
                    if (group.MinPos != null && group.MaxPos != null)
                        spawn.Position = Scene.Random.Vector3D(group.MinPos.Value, group.MaxPos.Value);
                    if (group.Orbit != null)
                        spawn.Position = GenerateOrbitPos(ai, group.Orbit.Value, group.Offset);
                    if (group.Rotation != null)
                        spawn.Rotation = group.Rotation.Value;
                    if (group.RandRot != null)
                        spawn.Rotation = Scene.Random.Vector3D(group.RandRot.Value);
                    objects.Add(spawn);
                }
            }

            for (int i = 0; i < objects.Count; ++i)
            {
                ObjectSpawnInfo spawn = objects[i];
                spawn.AI = ai;
                spawn.Empire = empire;
                spawn.DisableJumpSfx = DisableJumpSfx;
                // ships placed one by one show their thrusters, ships spawned in bulk do not
                spawn.ThrusterFlashes = ThrusterFlashes ?? (i < Objects.Length);

                if (DiverseShipEmpires)
                    empire = GetEmpire();

                var obj = new SceneObj(scene, spawn);
                obj.LoadContent(screen);
                obj.EngineTrails = EngineTrails;
                obj.DustTrails = DustTrails;
                obj.DebugTrail = DebugTrail;
                AllObjects.Add(obj);
            }
        }

        Orbit OrbitOrder;
        Orbit FindOrbitOrder(ISceneShipAI ai)
        {
            if (OrbitOrder != null)
                return OrbitOrder;
            for (int i = 0; i < ai.States.Length; ++i)
                if (ai.States[i]() is Orbit o)
                    return o;
            Log.Error($"Failed to find required Orbit order! Group: {Name}");
            return null;
        }

        Vector3 GenerateOrbitPos(ISceneShipAI ai, Vector3 orbit, Vector3 offset)
        {
            OrbitOrder = FindOrbitOrder(ai);
            if (OrbitOrder == null)
                return Vector3.Zero;

            float radius = orbit.X;
            float angle = Scene.Random.Float(orbit.Y, orbit.Z);
            Vector3 randDispersion = Scene.Random.Vector3D(offset);

            Vector3 orbitCenter = OrbitOrder.OrbitCenter;
            Vector2 pos = orbitCenter.ToVec2().PointFromAngle(angle, radius);
            return orbitCenter + new Vector3(pos.X, orbitCenter.Y, pos.Y) + randDispersion;
        }

        public void Update(GameScreen screen, FixedSimTime timeStep)
        {
            foreach (var ship in AllObjects)
                ship.Update(timeStep);

            // if all ship AI's have finished, create a new one
            for (int i = AllObjects.Count - 1; i >= 0; --i)
            {
                SceneObj ship = AllObjects[i];
                // a wave parked for want of steps it knows ends at once, so the next wave comes (4100)
                if (ship.AI.Finished || InWaves && ship.AI.Parked)
                {
                    ship.Destroy();
                    AllObjects.RemoveAt(i);
                }
            }
            if (AllObjects.IsEmpty && !InWaves)
                CreateShips(Scene, screen);
        }

        public void HandleInput(InputState input, GameScreen screen)
        {
            foreach (var ship in AllObjects)
                ship.HandleInput(input, screen);
        }

        public void Draw(SpriteBatch batch, GameScreen screen)
        {
            foreach (var ship in AllObjects)
                ship.Draw(batch, screen);
        }

        public void DrawThrusters(ref Matrix view, ref Matrix projection)
        {
            foreach (var ship in AllObjects)
                ship.DrawThrusters(ref view, ref projection);
        }
    }
}
