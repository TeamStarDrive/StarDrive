using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Ship_Game.Graphics.Scene
{
    public enum ObjectType { Static, Dynamic }

    public interface ISceneObject { }

    public interface ISubmit<T>
    {
        void Submit(T item);
        bool Remove(T item);
    }

    public interface IObjectManager : ISubmit<ISceneObject>
    {
        void Clear();
    }

    public interface IRenderManager
    {
        void Render();
    }

    public class ObjectManager : IObjectManager
    {
        readonly List<ISceneObject> Objects = new();
        public IReadOnlyList<ISceneObject> ActiveObjects => Objects;
        public void Submit(ISceneObject obj) { if (obj != null) Objects.Add(obj); }
        public bool Remove(ISceneObject obj) => obj != null && Objects.Remove(obj);
        public void Clear() => Objects.Clear();
    }

    public class RenderManager : IRenderManager
    {
        // Phase 2.8 sub-phase B3: back-ref to SceneInterface so the parameterless
        // Render() method can pull GraphicsDevice / lights / objects / state from
        // a single owner. The legacy parameterless ctor stays for any tooling that
        // constructs the manager standalone (defensive — there's no live caller
        // doing this today).
        SceneInterface Owner;
        public RenderManager() { }
        public RenderManager(SceneInterface owner) { Owner = owner; }
        public void Render() => Owner?.RenderScene();
    }

    public class SceneObject : ISceneObject
    {
        public SceneObject() { }
        public SceneObject(string name) { Name = name; }
        public string Name { get; set; }
        public ObjectType ObjectType { get; set; }
        public BoundingBox WorldBoundingBox { get; set; }
        public BoundingSphere ObjectBoundingSphere { get; set; }
        public Matrix World { get; set; } = Matrix.Identity;
        // brightness of the model's glow map, e.g. 0 for a ship without power
        public float EmissiveScale { get; set; } = 1f;
        // the owner's color on the model's tint-mapped paint, W = 0 for the bare texture
        public Vector4 HullTint { get; set; }
        // how much of each part of a model cut into parts is shown, 1 whole, below 1 left out; null draws the model whole
        public float[] PartShown { get; set; }
        // how hot the embers in the burnt insides of a model with a part off still glow, 1 just torn open, 0 cold
        public float InsidesHeat { get; set; } = 1f;
        // the insides a model with a part off shows are bare steel, as a model being built, not burnt
        public bool InsidesBare { get; set; }
        public ObjectVisibility Visibility { get; set; }

        // Phase 3.10.B.6/B.7: matrix-palette skinning state. Created by
        // StaticMesh.CreateSceneObject when the source mesh has skin data.
        // Static SOs leave this null and pay zero cost. UpdateAnimation
        // ticks the active clip; the renderer downcasts the per-mesh effect
        // to SkinnedLightingEffect and pushes the palette before each draw.
        public Ship_Game.Data.Mesh.BoneAnimationPlayer AnimationPlayer { get; set; }
        public bool IsSkinned => AnimationPlayer != null && AnimationPlayer.HasBones;

        readonly List<RenderableMesh> Renderables = new();
        readonly List<(ModelMesh Mesh, Effect Effect)> ModelMeshes = new();

        public IReadOnlyList<RenderableMesh> RenderableMeshes => Renderables;
        public IReadOnlyList<(ModelMesh Mesh, Effect Effect)> AddedModelMeshes => ModelMeshes;
        public bool HasMeshes => Renderables.Count > 0 || ModelMeshes.Count > 0;

        public void Add(ModelMesh m, Effect e) { if (m != null) ModelMeshes.Add((m, e)); }
        public void Add(RenderableMesh m) { if (m != null) Renderables.Add(m); }

        // another object drawing the same meshes, placed and shown on its own, as a hull part flying off its ship
        public SceneObject CopyMeshes()
        {
            var copy = new SceneObject(Name)
            {
                ObjectType = ObjectType,
                WorldBoundingBox = WorldBoundingBox,
                ObjectBoundingSphere = ObjectBoundingSphere,
                World = World,
                EmissiveScale = EmissiveScale,
                HullTint = HullTint,
                InsidesHeat = InsidesHeat,
                InsidesBare = InsidesBare,
                Visibility = Visibility,
                AnimationPlayer = AnimationPlayer,
            };
            foreach (RenderableMesh rm in Renderables)
            {
                copy.Add(new RenderableMesh(copy, rm.Effect, rm.World, rm.BoundingSphere, rm.IndexBuffer, rm.VertexBuffer,
                                            rm.VertexDeclaration, rm.StreamOffset, rm.PrimitiveType, rm.PrimitiveCount,
                                            rm.BaseVertex, rm.NumVertices, rm.StartIndex, rm.VertexStride)
                {
                    PartStart = rm.PartStart,
                    PartPrimitives = rm.PartPrimitives,
                    PartReach = rm.PartReach,
                    ReachShape = rm.ReachShape,
                    DiffuseTexture = rm.DiffuseTexture,
                });
            }
            foreach ((ModelMesh mesh, Effect effect) in ModelMeshes)
                copy.Add(mesh, effect);
            return copy;
        }
        public void UpdateAnimation(float deltaTime)
        {
            AnimationPlayer?.Update(deltaTime);
        }
    }

    public class RenderableMesh
    {
        // Phase 2.8 sub-phase A1: ctor args promoted from /dev/null to real storage
        // so the forward renderer can iterate SceneObject.RenderableMeshes and feed
        // the bound VB/IB into device.DrawIndexedPrimitives.
        public SceneObject Owner { get; }
        public Effect Effect { get; set; }   // setter so renderer can swap to a shared LightingEffect
        public Matrix World { get; set; }
        public BoundingSphere BoundingSphere { get; }
        public IndexBuffer IndexBuffer { get; }
        public VertexBuffer VertexBuffer { get; }
        public VertexDeclaration VertexDeclaration { get; }
        public int StreamOffset { get; }
        public PrimitiveType PrimitiveType { get; }
        public int PrimitiveCount { get; }
        public int BaseVertex { get; }
        public int NumVertices { get; }
        public int StartIndex { get; }
        public int VertexStride { get; }
        // a model cut into parts: each part's first index and triangle count, in part order; null for a model in one piece
        public int[] PartStart { get; init; }
        public int[] PartPrimitives { get; init; }
        // each part's nearest and farthest reach from the model's middle, which a part coming back grows out along, and the middle and size it is measured by
        public Vector2[] PartReach { get; init; }
        public Vector4 ReachShape { get; init; }

        public Texture2D DiffuseTexture { get; set; }

        public RenderableMesh(SceneObject o, Effect e, Matrix world, BoundingSphere s,
                              IndexBuffer ib, VertexBuffer vb, VertexDeclaration vd,
                              int streamOffset, PrimitiveType pt,
                              int primitiveCount, int baseVertex, int numVertices,
                              int startIndex, int vertexStride)
        {
            Owner = o;
            Effect = e;
            World = world;
            BoundingSphere = s;
            IndexBuffer = ib;
            VertexBuffer = vb;
            VertexDeclaration = vd;
            StreamOffset = streamOffset;
            PrimitiveType = pt;
            PrimitiveCount = primitiveCount;
            BaseVertex = baseVertex;
            NumVertices = numVertices;
            StartIndex = startIndex;
            VertexStride = vertexStride;
        }

        // the next run of shown parts from part on, as one index range, since the parts lie in part order; a model in one piece is one run
        public bool NextShownRun(float[] shown, ref int part, out int startIndex, out int primitives)
        {
            if (PartStart == null || shown == null)
            {
                startIndex = StartIndex;
                primitives = PrimitiveCount;
                bool first = part == 0;
                part = int.MaxValue;
                return first && primitives > 0;
            }

            startIndex = 0;
            primitives = 0;
            for (; part < PartStart.Length; ++part)
            {
                if (PartPrimitives[part] == 0)
                    continue;
                if (part < shown.Length && shown[part] < 1f)
                {
                    if (primitives > 0)
                    {
                        ++part;
                        return true;
                    }
                    continue;
                }
                if (primitives == 0)
                    startIndex = PartStart[part];
                primitives += PartPrimitives[part];
            }
            return primitives > 0;
        }

        // the next part from part on that is coming back, neither whole nor gone, and the share of it shown
        public bool NextPartComingBack(float[] shown, ref int part, out int startIndex, out int primitives, out float share)
        {
            startIndex = 0;
            primitives = 0;
            share = 0f;
            if (PartStart == null || shown == null)
                return false;
            for (; part < PartStart.Length && part < shown.Length; ++part)
            {
                float s = shown[part];
                if (s <= 0f || s >= 1f || PartPrimitives[part] == 0)
                    continue;
                startIndex = PartStart[part];
                primitives = PartPrimitives[part];
                share = s;
                ++part;
                return true;
            }
            return false;
        }
    }

    public sealed class MeshData : IDisposable
    {
        public string Name { get; set; }
        public Matrix MeshToObject { get; set; } = Matrix.Identity;
        public bool InfiniteBounds { get; set; }
        public int PrimitiveCount { get; set; }
        public int VertexCount { get; set; }
        public int VertexStride { get; set; }
        public BoundingSphere ObjectSpaceBoundingSphere { get; set; }
        public VertexDeclaration VertexDeclaration { get; set; }
        public VertexBuffer VertexBuffer { get; set; }
        public IndexBuffer IndexBuffer { get; set; }
        public Effect Effect { get; set; }
        // a model cut into parts: each part's first index and triangle count, in part order; null for a model in one piece
        public int[] PartStart { get; set; }
        public int[] PartPrimitives { get; set; }
        public void Dispose()
        {
            VertexDeclaration?.Dispose(); VertexDeclaration = null;
            VertexBuffer?.Dispose(); VertexBuffer = null;
            IndexBuffer?.Dispose(); IndexBuffer = null;
            Effect?.Dispose(); Effect = null;
        }
    }
}
