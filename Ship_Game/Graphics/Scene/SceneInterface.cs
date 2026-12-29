using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Ship_Game.Graphics.Scene
{
    // Order is load-bearing: GlobalStats.SetShadowDetail / GetShadowQuality /
    // OptionsScreen.ShadowQuality_OnClick all assume High=0, Medium=1, Low=2,
    // Off=3 (matching the original SunBurn enum). Saved StarDrive.user.config
    // values use these integer indices; reordering or renaming silently flips
    // every existing user's shadow-quality preference.
    public enum DetailPreference { High, Medium, Low, Off }

    [Flags]
    public enum ObjectVisibility
    {
        None = 0,
        Rendered = 1,
        CastShadows = 2,
        ReceiveShadows = 4,
        RenderedAndCastShadows = Rendered | CastShadows,
        RenderedAndReceiveShadows = Rendered | ReceiveShadows,
        All = Rendered | CastShadows | ReceiveShadows,
    }

    public struct VertexPositionNormalTextureBump
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 TextureCoordinate;
        public Vector3 Tangent;
        public Vector3 Binormal;
        public static int SizeInBytes => 56;

        // Phase 3.7 step 4 (Phase C): VertexDeclaration so this struct can
        // back tangent-bearing VertexBuffers used by code that doesn't go
        // through SDNative's SdMeshGroup layout builder (test scaffolding,
        // procedurally-generated geometry, etc.). Layout matches the
        // SD-emitted decoration in MeshInterface.TranslateNativeUsage:
        // Position(0) → Normal(12) → TexCoord(24) → Tangent(32) → Binormal(44).
        public static readonly VertexElement[] VertexElements =
        {
            new VertexElement(0,  VertexElementFormat.Vector3, VertexElementUsage.Position,          0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal,            0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector3, VertexElementUsage.Tangent,           0),
            new VertexElement(44, VertexElementFormat.Vector3, VertexElementUsage.Binormal,          0),
        };
        public static readonly VertexDeclaration VertexDeclaration = new VertexDeclaration(56, VertexElements);
    }

    public class SceneEnvironment
    {
        // Phase 3.7: was (0.2, 0.2, 0.2) which leaks neutral-gray ambient onto
        // every scene that doesn't explicitly override it — including MainMenu's
        // submitted violet AmbientLight, which turned the carefully-authored cool
        // ambient into a washed-out blue-gray. Default to zero; rely on
        // scene-submitted AmbientLights for the actual ambient term.
        public Vector3 AmbientLightColor = Vector3.Zero;
        public bool FogEnabled;
        public Vector3 FogColor = Vector3.Zero;
        public float FogStart = 1000f;
        public float FogEnd = 10000f;
    }

    // Phase 2.8 sub-phase B1: SceneState stores the per-frame view/proj/env/elapsed
    // values that the renderer needs. ScreenManager.BeginFrameRendering populates
    // it; SceneInterface.RenderScene (B3) reads from it.
    public class SceneState
    {
        public Matrix View { get; private set; } = Matrix.Identity;
        public Matrix Projection { get; private set; } = Matrix.Identity;
        public float ElapsedSeconds { get; private set; }
        public SceneEnvironment Environment { get; private set; }

        public void BeginFrameRendering(ref Matrix view, ref Matrix proj, float elapsed,
                                        SceneEnvironment env, bool b)
        {
            View = view;
            Projection = proj;
            ElapsedSeconds = elapsed;
            Environment = env;
        }

        public void EndFrameRendering() { }
    }

    public class SceneInterface : IDisposable
    {
        public ILightManager LightManager { get; }
        public IObjectManager ObjectManager { get; }
        public IRenderManager RenderManager { get; }

        // Phase 2.8 sub-phase B2: SceneInterface owns the GraphicsDevice + a
        // lazy SharedLightingEffect that's re-bound from submitted lights every
        // frame. RenderScene (B3) is the single forward pass.
        public GraphicsDevice GraphicsDevice { get; }
        SceneState LastFrameState;
        LightingEffect SharedFx;

        // a face is drawn only where strictly nearer than what is there, so one at the same depth step never shows through
        static readonly DepthStencilState NearerOnly = new() { DepthBufferFunction = CompareFunction.Less };

        // Phase 3.8.B: optional per-frame shadow map. Owner (UniverseScreen
        // / future ShipDesigner) constructs the component, calls
        // LoadContent, and assigns here. RenderScene runs the depth pre-
        // pass against this component before binder.Apply, then leaves the
        // shadow texture + light-clip matrix on SharedFx so per-mesh
        // effects pick them up via CopySharedLighting. Null = unshadowed
        // forward path (the existing Phase 2.8/3.7 behavior).
        public Ship_Game.Graphics.ShadowMapComponent ShadowMap { get; set; }

        public SceneInterface(IGraphicsDeviceService gfx)
        {
            GraphicsDevice = gfx?.GraphicsDevice;
            LightManager = new LightManager();
            ObjectManager = new ObjectManager();
            RenderManager = new RenderManager(this);
        }

        public SceneInterface(GraphicsDeviceManager gfx)
        {
            GraphicsDevice = gfx?.GraphicsDevice;
            LightManager = new LightManager();
            ObjectManager = new ObjectManager();
            RenderManager = new RenderManager(this);
        }

        public void BeginFrameRendering(SceneState s) { LastFrameState = s; }
        public void EndFrameRendering() { }

        public void Unload()
        {
            SharedFx?.Dispose();
            SharedFx = null;
        }

        public void Dispose()
        {
            Unload();
            (LightManager as IDisposable)?.Dispose();
            (ObjectManager as IDisposable)?.Dispose();
        }

        // Phase 2.8 sub-phase B3: actual forward-render pass.
        // Iterates ObjectManager.ActiveObjects, applies submitted lights to the
        // shared LightingEffect, and draws each SceneObject's RenderableMeshes
        // and AddedModelMeshes. Per-mesh `Effect` overrides the shared effect
        // (e.g., planet-halo custom shader paths). No-op when device or state
        // unavailable, or no objects submitted.
        public void RenderScene()
        {
            if (GraphicsDevice == null || LastFrameState == null) return;
            if (ObjectManager is not ObjectManager om) return;
            if (om.ActiveObjects.Count == 0) return;

            SharedFx ??= new LightingEffect(GraphicsDevice);

            // Match the original SunBurn RenderManager default (Forward/RenderManager.cs:271).
            // Without this, ships and stations inherit whatever rasterizer state the previous
            // pass (background, sprite batch, BasicBlendMode-with-CullNone) left behind, and
            // back-facing polygons render visibly — making meshes look "inside-out".
            Ship_Game.Graphics.RenderStates.SetCullMode(
                GraphicsDevice, CullMode.CullCounterClockwiseFace);
            Ship_Game.Graphics.RenderStates.EnableDepthWrite(GraphicsDevice);
            // Phase 3.7: same hazard for BlendState — the MainMenu's BackAdditive
            // sprite pass leaves SoftAdditive (InverseDestColor + One) bound, which
            // would make ships/stations/asteroids render with a screen blend and
            // appear translucent over the planet. Force opaque before the 3D pass.
            GraphicsDevice.BlendState = BlendState.Opaque;

            // Apply lights + ambient + fog from submitted state ONCE per frame.
            // Camera position is needed so the binder can pick the PointLight
            // closest to the active view as the scene "sun" (per-system Key
            // suns each submit their own PointLight; globally-brightest can
            // pick a sun from a different system across the universe and
            // light the ship from the wrong direction).
            Vector3 cameraPos = Matrix.Invert(LastFrameState.View).Translation;

            // Phase 3.8.B: shadow pre-pass. Runs BEFORE binder.Apply so the
            // resulting RT + light-clip matrix flow through the binder onto
            // SharedFx alongside the lights, and CopySharedLighting picks
            // them up for per-mesh effects. The pre-pass dirties the
            // device's render target + raster/blend/depth state, but the
            // lit pass below re-sets all three explicitly so we don't need
            // to restore here.
            Texture2D shadowTex = null;
            Matrix    shadowVP  = Matrix.Identity;
            RunShadowPrePass(om, cameraPos, ref shadowTex, ref shadowVP);

            Ship_Game.Data.Mesh.LightingEffectBinder.Apply(
                SharedFx, LightManager.ActiveLights, LastFrameState.Environment, cameraPos,
                shadowTex, shadowVP);
            SharedFx.View = LastFrameState.View;
            SharedFx.Projection = LastFrameState.Projection;

            float halfHeight = GraphicsDevice.Viewport.Height * 0.5f;
            WithInsides.Clear();
            foreach (ISceneObject iso in om.ActiveObjects)
            {
                if (iso is not SceneObject so || !so.HasMeshes) continue;
                if (so.Visibility == ObjectVisibility.None) continue;

                float[] shown = so.PartShown; // read once, as the sim thread swaps it
                Matrix world = so.World; // and moves it
                DrawRenderables(so, world, shown, insides: false);
                if (shown != null && BigEnoughForInsides(so, world, LastFrameState.View, LastFrameState.Projection, halfHeight))
                {
                    // an animated model's insides go right after its outside, in the same pose
                    if (so.AnimationPlayer is { HasBones: true })
                        DrawInsides(so, world, shown);
                    else
                        WithInsides.Add((so, world, shown));
                }
                DrawModelMeshes(so, world);
            }

            if (WithInsides.Count > 0)
            {
                BeginInsides();
                foreach ((SceneObject so, Matrix world, float[] shown) in WithInsides)
                    DrawRenderables(so, world, shown, insides: true);
                EndInsides();
                WithInsides.Clear();
            }
        }

        // a model with a part off shows its insides only where they are nearer than what is drawn there: through the gap, burnt but for a part coming back's
        void BeginInsides()
        {
            Ship_Game.Graphics.RenderStates.SetCullMode(GraphicsDevice, CullMode.CullClockwiseFace);
            GraphicsDevice.DepthStencilState = NearerOnly;
        }

        void EndInsides()
        {
            Ship_Game.Graphics.RenderStates.SetCullMode(GraphicsDevice, CullMode.CullCounterClockwiseFace);
            Ship_Game.Graphics.RenderStates.EnableDepthWrite(GraphicsDevice);
        }

        void DrawInsides(SceneObject so, in Matrix world, float[] shown)
        {
            BeginInsides();
            DrawRenderables(so, world, shown, insides: true);
            EndInsides();
        }

        // the models with a part off whose insides show this frame, with the place and parts their outsides were drawn with
        readonly List<(SceneObject So, Matrix World, float[] Shown)> WithInsides = new();

        // a gap in a model drawn smaller than this radius on screen is too small to see into
        internal const float InsidesMinPixels = 8f;

        // whether a model shows on screen big enough to see its insides through a gap, in a perspective or an orthographic view; one whose bounds are unknown, or at or behind the eye, always is
        internal static bool BigEnoughForInsides(SceneObject so, in Matrix world, in Matrix view, in Matrix projection, float halfHeight)
        {
            BoundingSphere bounds = so.ObjectBoundingSphere;
            if (bounds.Radius <= 0f)
                return true;
            Vector3 center = Vector3.Transform(world.Translation + bounds.Center, view);
            float w = center.Z * projection.M34 + projection.M44;
            return w <= 0f || bounds.Radius * projection.M22 * halfHeight >= InsidesMinPixels * w;
        }

        // Phase 3.8.B: depth-only pass into ShadowMap.ShadowMap from the
        // dominant directional / sun-anchor light's POV. Iterates the
        // SAME caster set as the lit pass so shadows project from the
        // exact geometry the receiver sees lit. No-op when:
        //   - no ShadowMap component is wired up (most non-universe scenes),
        //   - the ObjectManager has no meshed casters with non-zero bounds,
        //   - no usable directional light could be derived from the
        //     submitted light list.
        void RunShadowPrePass(ObjectManager om, Vector3 cameraPos,
                              ref Texture2D shadowTex, ref Matrix shadowVP)
        {
            if (ShadowMap == null || ShadowMap.ShadowMap == null) return;

            BoundingSphere bounds = ComputeCasterBounds(om);
            if (bounds.Radius <= 0f) return;

            if (!TryPickShadowDirection(LightManager.ActiveLights, cameraPos, bounds.Center, out Vector3 lightDir))
                return;

            ShadowMap.BeginShadowPass(lightDir, bounds);
            try
            {
                foreach (ISceneObject iso in om.ActiveObjects)
                {
                    if (iso is not SceneObject so || !so.HasMeshes) continue;
                    if (so.Visibility == ObjectVisibility.None) continue;

                    float[] shown = so.PartShown;
                    foreach (RenderableMesh rm in so.RenderableMeshes)
                    {
                        if (rm.PrimitiveCount == 0 || rm.VertexBuffer == null || rm.IndexBuffer == null)
                            continue;
                        for (int part = 0; rm.NextShownRun(shown, ref part, out int start, out int primitives);)
                            ShadowMap.DrawCaster(so.World * rm.World, rm.VertexBuffer, rm.IndexBuffer,
                                rm.PrimitiveType, rm.BaseVertex, start, primitives);
                    }

                    foreach ((ModelMesh mesh, Effect _) in so.AddedModelMeshes)
                    {
                        foreach (ModelMeshPart part in mesh.MeshParts)
                        {
                            if (part.PrimitiveCount == 0 || part.VertexBuffer == null || part.IndexBuffer == null)
                                continue;
                            ShadowMap.DrawCaster(so.World, part.VertexBuffer, part.IndexBuffer,
                                PrimitiveType.TriangleList,
                                part.VertexOffset, part.StartIndex, part.PrimitiveCount);
                        }
                    }
                }
            }
            finally
            {
                ShadowMap.EndShadowPass();
            }

            shadowTex = ShadowMap.ShadowMap;
            shadowVP  = ShadowMap.LightView * ShadowMap.LightProjection;
        }

        // Merge the world-space bounding spheres of every meshed,
        // non-hidden caster. Falls back to BoundingSphere(zero, 0) when no
        // SO contributes — the caller's `bounds.Radius <= 0` early-out
        // handles that case. Uses ObjectBoundingSphere over WorldBoundingBox
        // because most StarDrive SOs (ships, planets, asteroids) populate
        // the sphere via SceneObject.UpdateAnimation but not the box.
        static BoundingSphere ComputeCasterBounds(ObjectManager om)
        {
            BoundingSphere result = default;
            bool any = false;
            foreach (ISceneObject iso in om.ActiveObjects)
            {
                if (iso is not SceneObject so || !so.HasMeshes) continue;
                if (so.Visibility == ObjectVisibility.None) continue;

                BoundingSphere s = so.ObjectBoundingSphere;
                if (s.Radius <= 0f) continue;
                // Translate object-space sphere into world space. SceneObject
                // doesn't currently apply scale to ObjectBoundingSphere, so
                // we just translate by the world position.
                s.Center += so.World.Translation;

                if (!any) { result = s; any = true; }
                else      { result = BoundingSphere.CreateMerged(result, s); }
            }
            return any ? result : default;
        }

        // Mirror LightingEffectBinder.Apply's dominant-light selection
        // BEFORE the binder runs (the binder hasn't populated SharedFx yet
        // when we need the light direction for the depth pass). Priority:
        //   1. First enabled DirectionalLight.
        //   2. Closest sun-anchor PointLight (XY-distance to camera, with
        //      the same radius bounds the binder uses to filter scene
        //      lights from global ambient proxies).
        // Returns false when neither is available — caller skips the pass.
        static bool TryPickShadowDirection(IReadOnlyList<ILight> lights, Vector3 cameraPos,
                                           Vector3 sceneCenter, out Vector3 direction)
        {
            if (lights != null)
            {
                for (int i = 0; i < lights.Count; ++i)
                {
                    if (lights[i] is DirectionalLight d && d.Enabled
                        && d.Direction.LengthSquared() > 1e-6f)
                    {
                        direction = Vector3.Normalize(d.Direction);
                        return true;
                    }
                }

                PointLight bestSun = null;
                float bestSunDist2 = float.MaxValue;
                for (int i = 0; i < lights.Count; ++i)
                {
                    if (lights[i] is PointLight p && p.Enabled
                        && p.Radius >= 1000f && p.Radius < 1_000_000f)
                    {
                        float dx = p.Position.X - cameraPos.X;
                        float dy = p.Position.Y - cameraPos.Y;
                        float dist2 = dx * dx + dy * dy;
                        if (dist2 < bestSunDist2) { bestSun = p; bestSunDist2 = dist2; }
                    }
                }
                if (bestSun != null)
                {
                    Vector3 toCenter = sceneCenter - bestSun.Position;
                    if (toCenter.LengthSquared() > 1e-6f)
                    {
                        direction = Vector3.Normalize(toCenter);
                        return true;
                    }
                }
            }

            direction = -Vector3.UnitY;
            return false;
        }

        // Phase B refactor: per-mesh LightingEffects are constructed with
        // EnableDefaultLighting (BasicEffect's hardcoded 3-light setup), and
        // LightingEffectBinder.Apply only touches SharedFx. Copy SharedFx's
        // resolved lights onto the per-mesh effect so all SOs (ships, planets,
        // asteroids, launching ships, debris) get the same scene-wide lighting
        // — replaces the per-SO PrimaryLight* hotfix that only fixed visible
        // ships/planets and missed everything else.
        void CopySharedLighting(LightingEffect fx)
        {
            fx.LightingEnabled = SharedFx.LightingEnabled;
            fx.AmbientLightColor = SharedFx.AmbientLightColor;
            CopyDirectional(fx.DirectionalLight0, SharedFx.DirectionalLight0);
            CopyDirectional(fx.DirectionalLight1, SharedFx.DirectionalLight1);
            CopyDirectional(fx.DirectionalLight2, SharedFx.DirectionalLight2);
            fx.PointLight0 = SharedFx.PointLight0;
            fx.PointLight1 = SharedFx.PointLight1;
            fx.PointLight2 = SharedFx.PointLight2;
            // §4.6.B follow-up: propagate all 8 dynamic transient slots —
            // every per-mesh effect should see the same projectile / explosion
            // / shield glow set as SharedFx.
            fx.DynamicLight0 = SharedFx.DynamicLight0;
            fx.DynamicLight1 = SharedFx.DynamicLight1;
            fx.DynamicLight2 = SharedFx.DynamicLight2;
            fx.DynamicLight3 = SharedFx.DynamicLight3;
            fx.DynamicLight4 = SharedFx.DynamicLight4;
            fx.DynamicLight5 = SharedFx.DynamicLight5;
            fx.DynamicLight6 = SharedFx.DynamicLight6;
            fx.DynamicLight7 = SharedFx.DynamicLight7;
            // Phase 3.8.B: propagate shadow state alongside the lights so
            // per-mesh effects (planet halos, ship Materials, etc.) sample
            // the same shadow RT the SharedFx is bound to. ShadowBias is
            // also copied because §3.8.C may end up tuning it per-scene.
            fx.ShadowMapEnabled    = SharedFx.ShadowMapEnabled;
            fx.ShadowMap           = SharedFx.ShadowMap;
            fx.LightViewProjection = SharedFx.LightViewProjection;
            fx.ShadowBias          = SharedFx.ShadowBias;
        }

        static void CopyDirectional(Microsoft.Xna.Framework.Graphics.DirectionalLight dst,
                                    Microsoft.Xna.Framework.Graphics.DirectionalLight src)
        {
            dst.Enabled = src.Enabled;
            dst.Direction = src.Direction;
            dst.DiffuseColor = src.DiffuseColor;
            dst.SpecularColor = src.SpecularColor;
        }

        // insides: draw a model's back faces as its insides, burnt but for a part coming back's, else its outside
        void DrawRenderables(SceneObject so, in Matrix world, float[] shown, bool insides)
        {
            foreach (RenderableMesh rm in so.RenderableMeshes)
            {
                if (rm.PrimitiveCount == 0 || rm.VertexBuffer == null || rm.IndexBuffer == null)
                    continue;

                // Per-mesh effect override; LightingEffect-typed effects are
                // bound to the same shared light set; non-LightingEffect (e.g.,
                // planet-halo custom shader) are passed through with caller-set
                // matrices (stays the legacy contract).
                var fx = (rm.Effect as LightingEffect) ?? SharedFx;
                fx.World = world * rm.World;
                fx.EmissiveScale = so.EmissiveScale; // effects are shared by every ship of a model
                fx.HullTint = so.HullTint;
                fx.InsidesBurnt = insides;
                fx.InsidesHeat = so.InsidesHeat;
                fx.InsidesBare = so.InsidesBare;

                // Phase 2.8.C hotfix #5: per-mesh effects (PlanetType.Material,
                // ship Materials, etc.) need View/Projection from the current
                // frame too — only SharedFx gets them in RenderScene at lines
                // 154-155. Without these, the per-mesh effect renders with
                // stale/default Identity matrices, putting the geometry far
                // outside the camera frustum (planets disappeared this way
                // even with textures bound and lighting enabled).
                if (fx != SharedFx)
                {
                    fx.View = SharedFx.View;
                    fx.Projection = SharedFx.Projection;
                    CopySharedLighting(fx);
                }

                // Phase 2.8.C hotfix #3: planet bodies (and other SO consumers
                // that wire textures via the LightingEffect's own DiffuseMapTexture
                // — see PlanetType.CreateMaterial) had their textures stranded on
                // the LightingEffect's `new`-shadowed slot because ApplyToBasicEffect
                // was only called when the renderable carried its own
                // rm.DiffuseTexture override. Result: BasicEffect.Texture stayed
                // null → planet rendered as an unlit dark sphere against the
                // dark space background → invisible. Always pull from the shadow
                // slots; rm.DiffuseTexture (when set) overrides only the texture.
                if (rm.DiffuseTexture != null)
                    fx.DiffuseMapTexture = rm.DiffuseTexture;
                fx.ApplyToBasicEffect();

                // Phase 3.10.B.6: matrix-palette upload for skinned hulls.
                // SkinnedLightingEffect : LightingEffect, so the per-mesh effect
                // assignment in MeshImporter (when mesh->NumSkinnedBones > 0)
                // already lands on the skin VS. The only remaining piece is
                // pushing the BoneAnimationPlayer's palette per draw.
                if (fx is SkinnedLightingEffect skinned
                    && so.AnimationPlayer != null && so.AnimationPlayer.HasBones)
                {
                    skinned.SetBoneTransforms(so.AnimationPlayer.SkinningPalette);
                }

                GraphicsDevice.SetVertexBuffer(rm.VertexBuffer);
                GraphicsDevice.Indices = rm.IndexBuffer;
                foreach (EffectPass pass in fx.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    for (int part = 0; rm.NextShownRun(shown, ref part, out int start, out int primitives);)
                        GraphicsDevice.DrawIndexedPrimitives(rm.PrimitiveType, rm.BaseVertex, start, primitives);
                }
                DrawPartsComingBack(fx, rm, shown);
            }
        }

        // each part coming back is drawn as much as its share shown, grown out from the model's middle as bare steel behind a frame of girders
        void DrawPartsComingBack(LightingEffect fx, RenderableMesh rm, float[] shown)
        {
            EffectTechnique dissolve = fx.DissolveTechnique;
            if (dissolve == null)
                return;
            fx.ReachShape = rm.ReachShape;
            for (int part = 0; rm.NextPartComingBack(shown, ref part, out int start, out int primitives, out float share);)
            {
                fx.ShareShown = share;
                fx.PartReach = rm.PartReach != null ? rm.PartReach[part - 1] : new(0f, 1f); // the part just found
                foreach (EffectPass pass in dissolve.Passes)
                {
                    pass.Apply();
                    GraphicsDevice.DrawIndexedPrimitives(rm.PrimitiveType, rm.BaseVertex, start, primitives);
                }
            }
            fx.ShareShown = 1f;
        }

        void DrawModelMeshes(SceneObject so, in Matrix world)
        {
            foreach ((ModelMesh mesh, Effect effect) in so.AddedModelMeshes)
            {
                var fx = (effect as LightingEffect) ?? SharedFx;
                // Note: parent-bone hierarchy walk omitted for Phase 2 simplicity.
                // Submeshes inherit SceneObject.World only; bone-aware composite
                // is a Phase 3 cleanup if/when skeletal hierarchies return.
                fx.World = world;
                fx.EmissiveScale = so.EmissiveScale;
                fx.HullTint = so.HullTint;
                fx.InsidesBurnt = false;
                if (fx != SharedFx) // see DrawRenderables for hotfix #5
                {
                    fx.View = SharedFx.View;
                    fx.Projection = SharedFx.Projection;
                    CopySharedLighting(fx);
                }
                fx.ApplyToBasicEffect(); // see DrawRenderables for the why

                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    if (part.PrimitiveCount == 0) continue;
                    GraphicsDevice.SetVertexBuffer(part.VertexBuffer);
                    GraphicsDevice.Indices = part.IndexBuffer;
                    foreach (EffectPass pass in fx.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList,
                            part.VertexOffset, part.StartIndex, part.PrimitiveCount);
                    }
                }
            }
        }
    }
}
