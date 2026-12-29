using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using XnaDirectionalLight = Microsoft.Xna.Framework.Graphics.DirectionalLight;

namespace Ship_Game.Graphics.Scene
{
    // Phase 3.7 step 4 (Phase A): material data carrier. Pre-§3.7 this
    // extended BasicEffect to piggy-back its lighting; LightingEffect now
    // extends Effect directly via the MeshLighting.mgfxo shader so this
    // class is reduced to a pure data-carrier base, filled in by
    // MeshInterface.CreateMaterialEffect and PlanetType.CreateMaterial.
    public abstract class BaseMaterialEffect : Effect
    {
        protected BaseMaterialEffect(GraphicsDevice device, byte[] effectCode) : base(device, effectCode)
        {
        }

        public string MaterialName { get; set; }
        public string DiffuseMapFile { get; set; }
        public string EmissiveMapFile { get; set; }
        public string NormalMapFile { get; set; }
        public string SpecularColorMapFile { get; set; }
        public string TintMapFile { get; set; }

        // Map-texture data carriers. Phase A samples DiffuseMapTexture only;
        // the others land in Phase B.
        public Texture2D DiffuseMapTexture { get; set; }
        public Texture2D EmissiveMapTexture { get; set; }
        public Texture2D NormalMapTexture { get; set; }
        public Texture2D SpecularColorMapTexture { get; set; }
        // marks the hull paint that takes its owner's color
        public Texture2D TintMapTexture { get; set; }
        // the average OKLab lightness of the paint the tint map marks, measured as the model loads; 0 with none, and under 0.01 counts as none
        public float PaintLightness { get; set; }
        // the share of the owner's color's lightness a texel at the paint's average lightness is lifted to, set per tint map from HullPaintLift.yaml
        public float PaintLiftShare { get; set; } = Ship_Game.Data.Mesh.HullPaintLift.DefaultShare;

        public Vector3 DiffuseColor   { get; set; } = Vector3.One;
        public Vector3 EmissiveColor  { get; set; } = Vector3.Zero;
        public Vector3 SpecularColor  { get; set; } = Vector3.One;
        public float   SpecularPower  { get; set; } = 16f;
        public float   Alpha          { get; set; } = 1f;

        public float SpecularAmount { get; set; }

        // Diffuse texture — exposed BasicEffect-style so call sites that did
        // `effect.Texture = X; effect.TextureEnabled = true;` keep compiling
        // (Projectile.DrawMesh, etc.). Setters cache; OnApply pushes.
        public Texture2D Texture { get; set; }
        public bool TextureEnabled { get; set; }
    }

    // Phase 3.7 step 4 (Phase A): replaces the BasicEffect-backed stub with
    // a custom MGFX (game/Content/Effects/MeshLighting.fx → .mgfxo) that
    // mirrors BasicEffect's per-pixel-lighting model. Phase A is a wiring
    // change only — visually a no-op for ships/planets/stations. Phase B
    // adds normal/specular/emissive map sampling.
    //
    // The public surface preserves BasicEffect's shape (DirectionalLight0/1/2,
    // AmbientLightColor, FogEnabled, Texture, etc.) so LightingEffectBinder,
    // SceneInterface.RenderScene, and other consumers keep compiling unchanged.
    public class LightingEffect : BaseMaterialEffect
    {
        // ── Shared shader bytes, loaded once at startup ─────────────────────
        // ResourceManager.CreateCoreGfxResources calls TryLoadShared to populate
        // this. If the .mgfxo is missing we fall back to BasicEffect-equivalent
        // bytes (set by TryLoadShared) so existing tests don't crash.
        static byte[] s_meshLightingBytes;
        static readonly object s_loadLock = new object();

        public static bool TryLoadShared(string contentPath)
        {
            lock (s_loadLock)
            {
                if (s_meshLightingBytes != null) return true;
                try
                {
                    if (System.IO.File.Exists(contentPath))
                    {
                        s_meshLightingBytes = System.IO.File.ReadAllBytes(contentPath);
                        return true;
                    }
                }
                catch { /* fall through; ctor will throw */ }
                return false;
            }
        }

        static byte[] GetEffectBytes()
        {
            if (s_meshLightingBytes == null)
                throw new InvalidOperationException(
                    "LightingEffect: MeshLighting.mgfxo bytes not loaded. Call " +
                    "LightingEffect.TryLoadShared() during startup (e.g. from " +
                    "ResourceManager.CreateCoreGfxResources).");
            return s_meshLightingBytes;
        }

        // ── EffectParameter handles (cached at ctor) ────────────────────────
        readonly EffectParameter pWorld, pView, pProjection;
        readonly EffectParameter pDiffuseColor, pEmissiveColor, pSpecularColor;
        readonly EffectParameter pSpecularPower, pSpecularAmount, pEmissiveScale, pPaintLightness, pPaintLiftShare, pHullTint, pPartLook, pPartReach, pReachShape, pAlpha, pEyePosition;
        readonly EffectParameter pLightingEnabled, pTextureEnabled, pFogEnabled;
        readonly EffectParameter pEmissiveMapEnabled, pSpecularMapEnabled, pNormalMapEnabled, pTintMapEnabled;
        readonly EffectParameter pAmbientLightColor;
        // §4.6 #2: FogStart+FogEnd packed into a float2 (FogStartEnd) on the
        // GPU — see MeshLighting.fx — to free a const register. C# surface
        // keeps the BasicEffect-shaped FogStart/FogEnd properties; OnApply
        // assembles them into the float2 push.
        readonly EffectParameter pFogColor, pFogStartEnd;
        readonly EffectParameter pTexture, pEmissiveMap, pSpecularMap, pNormalMap, pTintMap;

        readonly EffectParameter pDl0Direction, pDl0Diffuse, pDl0Specular;
        readonly EffectParameter pDl1Direction, pDl1Diffuse, pDl1Specular;
        readonly EffectParameter pDl2Direction, pDl2Diffuse, pDl2Specular;

        // 3 per-pixel sun-anchor PointLight slots. Each shaded pixel computes
        // its own direction + smooth-quadratic radius falloff against
        // PointLightN*. Replaces SunBurn's deferred per-system Key /
        // OverSaturationKey / LocalFill — each light keeps its native radius
        // so the small-radius OverSaturationKey only over-brightens hulls
        // near the sun while Key + LocalFill light the whole orbit.
        // §4.6.B follow-up: SpecularColor restored after FL10.0 lifted the
        // FL9.3 PS const-register cap. Packed layout retained (PositionAndRadius
        // + DiffuseAndEnabled), specular is a separate float3 uniform.
        readonly EffectParameter pPl0PosRad, pPl0DiffEna, pPl0SpecCol;
        readonly EffectParameter pPl1PosRad, pPl1DiffEna, pPl1SpecCol;
        readonly EffectParameter pPl2PosRad, pPl2DiffEna, pPl2SpecCol;

        // 8 dynamic transient point-light slots — projectile <Light> glow,
        // explosion flashes, shield impacts. Filled by LightingEffectBinder
        // from Radius < 1000f enabled point lights sorted by XY distance to
        // camera. §4.6.B follow-up: expanded from 2 → 8 slots (FL10.0
        // register pool removed the cap) and specular restored.
        // Naming: `pDyn` to disambiguate from `pDl0..2` directional handles.
        readonly EffectParameter pDyn0PosRad, pDyn0DiffEna, pDyn0SpecCol;
        readonly EffectParameter pDyn1PosRad, pDyn1DiffEna, pDyn1SpecCol;
        readonly EffectParameter pDyn2PosRad, pDyn2DiffEna, pDyn2SpecCol;
        readonly EffectParameter pDyn3PosRad, pDyn3DiffEna, pDyn3SpecCol;
        readonly EffectParameter pDyn4PosRad, pDyn4DiffEna, pDyn4SpecCol;
        readonly EffectParameter pDyn5PosRad, pDyn5DiffEna, pDyn5SpecCol;
        readonly EffectParameter pDyn6PosRad, pDyn6DiffEna, pDyn6SpecCol;
        readonly EffectParameter pDyn7PosRad, pDyn7DiffEna, pDyn7SpecCol;

        // Phase 3.8.B: receiver-side shadow uniforms. Bound by
        // LightingEffectBinder.Apply when the renderer drove a depth pre-
        // pass; default-disabled (ShadowMapEnabled=false) so meshes drawn
        // outside a shadow-aware scene fall through to the unshadowed
        // path without paying any sampling cost.
        readonly EffectParameter pShadowParams, pShadowMap, pLightViewProjection;

        // ── World/View/Projection ───────────────────────────────────────────
        public Matrix World      { get; set; } = Matrix.Identity;
        public Matrix Projection { get; set; } = Matrix.Identity;

        // scales the glow map for the next draw; the renderer sets it from each SceneObject
        public float EmissiveScale { get; set; } = 1f;

        // the owner's color for the next draw's tint-mapped paint, W = 0 for none; the renderer sets it from each SceneObject
        public Vector4 HullTint { get; set; }

        // a color's OKLab lightness, as the eye sees it: 0 for black, 1 for white
        public static float LightnessOf(float red, float green, float blue)
            => LightnessOfLinear(Linear(red), Linear(green), Linear(blue));

        public static float LightnessOf(Color c)
            => LightnessOfLinear(LinearOfByte[c.R], LinearOfByte[c.G], LinearOfByte[c.B]);

        static double Linear(float c) => c <= 0.04045f ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        static readonly double[] LinearOfByte = LinearOfBytes();

        static double[] LinearOfBytes()
        {
            var linear = new double[256];
            for (int i = 0; i < linear.Length; ++i)
                linear[i] = Linear(i / 255f);
            return linear;
        }

        static float LightnessOfLinear(double r, double g, double b)
        {
            double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            return (float)(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s);
        }

        // the share of a part coming back the next draw shows, 1 for a whole model; the renderer sets it per part
        public float ShareShown { get; set; } = 1f;

        // the next draw shades back faces as the insides of a hull torn open, burnt but for a part coming back's
        public bool InsidesBurnt { get; set; }

        // how hot the next draw's burnt insides still glow, 1 just torn open, 0 cold; the renderer sets it from each SceneObject
        public float InsidesHeat { get; set; } = 1f;

        // the next draw shades the insides as bare steel, as a model being built, not burnt; the renderer sets it from each SceneObject
        public bool InsidesBare { get; set; }

        // the next draw's part coming back grows out across this reach from the model's middle, measured by its middle and size; the renderer sets both
        public Vector2 PartReach { get; set; } = new(0f, 1f);
        public Vector4 ReachShape { get; set; } = new(0f, 0f, 1f, 1f);

        // draws a part coming back as bare steel behind a frame of girders, as much as its share shown; null for a shader without it
        public EffectTechnique DissolveTechnique { get; }

        // View setter caches the inverse-view eye position so OnApply doesn't
        // re-invert per drawn mesh. View typically changes once per frame
        // (camera) while OnApply fires per mesh per pass — without the cache,
        // a 1000-mesh scene paid ~1000 redundant Matrix.Invert calls.
        Matrix _view = Matrix.Identity;
        Vector3 _eyePosition = Vector3.Zero;
        public Matrix View
        {
            get => _view;
            set
            {
                _view = value;
                _eyePosition = Matrix.Invert(value).Translation;
            }
        }

        // ── Lighting state ──────────────────────────────────────────────────
        public bool    LightingEnabled  { get; set; }
        public Vector3 AmbientLightColor { get; set; }
        public XnaDirectionalLight DirectionalLight0 { get; }
        public XnaDirectionalLight DirectionalLight1 { get; }
        public XnaDirectionalLight DirectionalLight2 { get; }

        // PointLight slots — see field declaration above. SpecularColor is
        // pushed to the GPU as of §4.6.B (the §4.6 #2 register-cap workaround
        // dropped it; FL10.0 has the headroom to bring it back).
        public struct PointLightSlot
        {
            public bool    Enabled;
            public Vector3 Position;
            public Vector3 DiffuseColor;
            public Vector3 SpecularColor;
            public float   Radius;
        }
        public PointLightSlot PointLight0;
        public PointLightSlot PointLight1;
        public PointLightSlot PointLight2;

        // 8 dynamic-light slots — projectile <Light> color, explosion flashes,
        // shield impacts. Filled by LightingEffectBinder from Radius < 1000f
        // enabled point lights nearest the camera. §4.6.B follow-up: expanded
        // from 2 → 8 slots; SpecularColor pushed to GPU.
        public PointLightSlot DynamicLight0;
        public PointLightSlot DynamicLight1;
        public PointLightSlot DynamicLight2;
        public PointLightSlot DynamicLight3;
        public PointLightSlot DynamicLight4;
        public PointLightSlot DynamicLight5;
        public PointLightSlot DynamicLight6;
        public PointLightSlot DynamicLight7;

        // Phase 3.8.B: receiver-side shadow state. The renderer drives the
        // depth pre-pass into ShadowMapComponent and then calls
        // LightingEffectBinder.Apply, which pushes the resulting RT +
        // light-clip matrix here; CopySharedLighting then propagates to
        // per-mesh effects in lockstep with the existing light slots.
        public bool      ShadowMapEnabled    { get; set; }
        public Texture2D ShadowMap           { get; set; }
        public Matrix    LightViewProjection { get; set; } = Matrix.Identity;
        public float     ShadowBias          { get; set; } = 0.001f;

        // ── Fog state ───────────────────────────────────────────────────────
        public bool    FogEnabled { get; set; }
        public Vector3 FogColor   { get; set; }
        public float   FogStart   { get; set; }
        public float   FogEnd     { get; set; }

        public LightingEffect(GraphicsDevice device) : this(device, GetEffectBytes()) { }

        // Phase 3.10.B.5: subclass hook so SkinnedEffect can hand its own
        // .mgfxo bytes to the base Effect ctor while inheriting the full
        // parameter-cache + lighting-state surface.
        protected LightingEffect(GraphicsDevice device, byte[] effectBytes) : base(device, effectBytes)
        {
            // Cache parameter handles. .Parameters[] returns null for missing
            // parameters; we don't null-guard on every push because the FX
            // declares each name explicitly — a missing one means the .mgfxo
            // is out of date and that's a build error, not a runtime hazard.
            pWorld              = Parameters["World"];
            pView               = Parameters["View"];
            pProjection         = Parameters["Projection"];
            pDiffuseColor       = Parameters["DiffuseColor"];
            pEmissiveColor      = Parameters["EmissiveColor"];
            pSpecularColor      = Parameters["SpecularColor"];
            pSpecularPower      = Parameters["SpecularPower"];
            pSpecularAmount     = Parameters["SpecularAmount"];
            pEmissiveScale      = Parameters["EmissiveScale"];
            pPaintLightness     = Parameters["PaintLightness"];
            pPaintLiftShare     = Parameters["PaintLiftShare"];
            pHullTint           = Parameters["HullTint"];
            pPartLook           = Parameters["PartLook"];
            pPartReach          = Parameters["PartReach"];
            pReachShape         = Parameters["ReachShape"];
            pAlpha              = Parameters["Alpha"];
            pEyePosition        = Parameters["EyePosition"];
            pLightingEnabled    = Parameters["LightingEnabled"];
            pTextureEnabled     = Parameters["TextureEnabled"];
            pEmissiveMapEnabled = Parameters["EmissiveMapEnabled"];
            pSpecularMapEnabled = Parameters["SpecularMapEnabled"];
            pNormalMapEnabled   = Parameters["NormalMapEnabled"];
            pTintMapEnabled     = Parameters["TintMapEnabled"];
            pFogEnabled         = Parameters["FogEnabled"];
            pAmbientLightColor  = Parameters["AmbientLightColor"];
            pFogColor           = Parameters["FogColor"];
            pFogStartEnd        = Parameters["FogStartEnd"];
            pTexture            = Parameters["Texture"];
            pEmissiveMap        = Parameters["EmissiveMap"];
            pSpecularMap        = Parameters["SpecularMap"];
            pNormalMap          = Parameters["NormalMap"];
            pTintMap            = Parameters["TintMap"];

            pDl0Direction = Parameters["DirLight0Direction"];
            pDl0Diffuse   = Parameters["DirLight0DiffuseColor"];
            pDl0Specular  = Parameters["DirLight0SpecularColor"];
            pDl1Direction = Parameters["DirLight1Direction"];
            pDl1Diffuse   = Parameters["DirLight1DiffuseColor"];
            pDl1Specular  = Parameters["DirLight1SpecularColor"];
            pDl2Direction = Parameters["DirLight2Direction"];
            pDl2Diffuse   = Parameters["DirLight2DiffuseColor"];
            pDl2Specular  = Parameters["DirLight2SpecularColor"];

            pPl0PosRad  = Parameters["PointLight0PositionAndRadius"];
            pPl0DiffEna = Parameters["PointLight0DiffuseAndEnabled"];
            pPl0SpecCol = Parameters["PointLight0SpecularColor"];

            pPl1PosRad  = Parameters["PointLight1PositionAndRadius"];
            pPl1DiffEna = Parameters["PointLight1DiffuseAndEnabled"];
            pPl1SpecCol = Parameters["PointLight1SpecularColor"];

            pPl2PosRad  = Parameters["PointLight2PositionAndRadius"];
            pPl2DiffEna = Parameters["PointLight2DiffuseAndEnabled"];
            pPl2SpecCol = Parameters["PointLight2SpecularColor"];

            pDyn0PosRad  = Parameters["DynamicLight0PositionAndRadius"];
            pDyn0DiffEna = Parameters["DynamicLight0DiffuseAndEnabled"];
            pDyn0SpecCol = Parameters["DynamicLight0SpecularColor"];

            pDyn1PosRad  = Parameters["DynamicLight1PositionAndRadius"];
            pDyn1DiffEna = Parameters["DynamicLight1DiffuseAndEnabled"];
            pDyn1SpecCol = Parameters["DynamicLight1SpecularColor"];

            pDyn2PosRad  = Parameters["DynamicLight2PositionAndRadius"];
            pDyn2DiffEna = Parameters["DynamicLight2DiffuseAndEnabled"];
            pDyn2SpecCol = Parameters["DynamicLight2SpecularColor"];

            pDyn3PosRad  = Parameters["DynamicLight3PositionAndRadius"];
            pDyn3DiffEna = Parameters["DynamicLight3DiffuseAndEnabled"];
            pDyn3SpecCol = Parameters["DynamicLight3SpecularColor"];

            pDyn4PosRad  = Parameters["DynamicLight4PositionAndRadius"];
            pDyn4DiffEna = Parameters["DynamicLight4DiffuseAndEnabled"];
            pDyn4SpecCol = Parameters["DynamicLight4SpecularColor"];

            pDyn5PosRad  = Parameters["DynamicLight5PositionAndRadius"];
            pDyn5DiffEna = Parameters["DynamicLight5DiffuseAndEnabled"];
            pDyn5SpecCol = Parameters["DynamicLight5SpecularColor"];

            pDyn6PosRad  = Parameters["DynamicLight6PositionAndRadius"];
            pDyn6DiffEna = Parameters["DynamicLight6DiffuseAndEnabled"];
            pDyn6SpecCol = Parameters["DynamicLight6SpecularColor"];

            pDyn7PosRad  = Parameters["DynamicLight7PositionAndRadius"];
            pDyn7DiffEna = Parameters["DynamicLight7DiffuseAndEnabled"];
            pDyn7SpecCol = Parameters["DynamicLight7SpecularColor"];

            // Phase 3.8.B shadow uniforms (see field declarations above).
            pShadowParams        = Parameters["ShadowParams"];
            pShadowMap           = Parameters["ShadowMap"];
            pLightViewProjection = Parameters["LightViewProjection"];

            // XnaDirectionalLight binds direction/diffuse/specular parameters and
            // auto-pushes on property assignment. Enabled is a C# bool that we
            // honor manually in OnApply (writing zeros for disabled lights).
            DirectionalLight0 = new XnaDirectionalLight(pDl0Direction, pDl0Diffuse, pDl0Specular, null);
            DirectionalLight1 = new XnaDirectionalLight(pDl1Direction, pDl1Diffuse, pDl1Specular, null);
            DirectionalLight2 = new XnaDirectionalLight(pDl2Direction, pDl2Diffuse, pDl2Specular, null);
            DissolveTechnique = Techniques["Dissolve"];

            EnableDefaultLighting();
        }

        // BasicEffect's hardcoded 3-light setup, ported byte-for-byte. Used
        // by every per-mesh effect ctor that doesn't get explicit lighting
        // overrides from the renderer.
        public void EnableDefaultLighting()
        {
            LightingEnabled = true;
            AmbientLightColor = new Vector3(0.05333332f, 0.09882354f, 0.1819608f);
            SpecularColor = new Vector3(1, 1, 1);
            SpecularPower = 16;

            DirectionalLight0.Enabled = true;
            DirectionalLight0.Direction     = new Vector3(-0.5265408f, -0.5735765f, -0.6275069f);
            DirectionalLight0.DiffuseColor  = new Vector3(1f, 0.9607844f, 0.8078432f);
            DirectionalLight0.SpecularColor = new Vector3(1f, 0.9607844f, 0.8078432f);

            DirectionalLight1.Enabled = true;
            DirectionalLight1.Direction     = new Vector3(0.7198464f, 0.3420201f, 0.6040227f);
            DirectionalLight1.DiffuseColor  = new Vector3(0.9647059f, 0.7607844f, 0.4078432f);
            DirectionalLight1.SpecularColor = Vector3.Zero;

            DirectionalLight2.Enabled = true;
            DirectionalLight2.Direction     = new Vector3(0.4545195f, -0.7660444f, 0.4545195f);
            DirectionalLight2.DiffuseColor  = new Vector3(0.3231373f, 0.3607844f, 0.3937255f);
            DirectionalLight2.SpecularColor = Vector3.Zero;
        }

        // Push every CPU-side cached value onto the GPU's constant buffers.
        // Called explicitly by SceneInterface.RenderScene before pass.Apply,
        // and also by OnApply as a safety net (so callers who set properties
        // and pass-Apply directly get a consistent push).
        public void ApplyToBasicEffect()
        {
            // Texture preference: DiffuseMapTexture (data carrier from XNB
            // material reader) wins over the explicit Texture override. Pre-
            // §3.7 logic: DrawRenderables sets DiffuseMapTexture first, then
            // calls ApplyToBasicEffect which used to bridge to BasicEffect.Texture.
            if (DiffuseMapTexture != null)
            {
                Texture = DiffuseMapTexture;
                TextureEnabled = true;
            }
        }

        // Push all CPU state to GPU just before each pass renders. Called by
        // EffectPass.Apply() through the base implementation.
        protected override void OnApply()
        {
            base.OnApply();

            pWorld?.SetValue(World);
            pView?.SetValue(View);
            pProjection?.SetValue(Projection);

            // SunBurn applies the material DiffuseColor only when no diffuse map is bound
            pDiffuseColor?.SetValue(TextureEnabled && Texture != null ? Vector3.One : DiffuseColor);
            pEmissiveColor?.SetValue(EmissiveColor);
            pSpecularColor?.SetValue(SpecularColor);
            pSpecularPower?.SetValue(SpecularPower);
            // §4.6.B(b) follow-up: SpecularAmount is the FBX-declared gloss
            // gain (`6.0 * mat->Specular` from MeshInterface) — was set on the
            // C# struct but never pushed to GPU, silently dropping the
            // multiplier on every material. Default 1.0 in the shader keeps
            // legacy XNB materials (which never wrote Specular) unchanged.
            pSpecularAmount?.SetValue(SpecularAmount > 0 ? SpecularAmount : 1.0f);
            pEmissiveScale?.SetValue(EmissiveScale);
            pPartLook?.SetValue(new Vector4(ShareShown, InsidesBurnt ? 1f : 0f, InsidesHeat, InsidesBare ? 1f : 0f));
            pPartReach?.SetValue(new Vector4(PartReach, 0f, 0f));
            pReachShape?.SetValue(ReachShape);
            pAlpha?.SetValue(Alpha);

            // EyePosition is cached on the View setter — see _view/_eyePosition
            // for why we don't re-invert per OnApply.
            pEyePosition?.SetValue(_eyePosition);

            pLightingEnabled?.SetValue(LightingEnabled);
            pAmbientLightColor?.SetValue(AmbientLightColor);

            // Disabled lights contribute zero — push (0,0,0) for diffuse + specular
            // to mirror BasicEffect's zero-when-disabled convention. Direction is
            // left at the user's value (not used when both colors are zero).
            ApplyDirectional(DirectionalLight0, pDl0Diffuse, pDl0Specular);
            ApplyDirectional(DirectionalLight1, pDl1Diffuse, pDl1Specular);
            ApplyDirectional(DirectionalLight2, pDl2Diffuse, pDl2Specular);

            ApplyPointLight(PointLight0, pPl0PosRad, pPl0DiffEna, pPl0SpecCol);
            ApplyPointLight(PointLight1, pPl1PosRad, pPl1DiffEna, pPl1SpecCol);
            ApplyPointLight(PointLight2, pPl2PosRad, pPl2DiffEna, pPl2SpecCol);

            // §4.6.B follow-up: 8 dynamic transient slots (projectile glow,
            // explosion, shield) — expanded from 2 + restored specular.
            ApplyPointLight(DynamicLight0, pDyn0PosRad, pDyn0DiffEna, pDyn0SpecCol);
            ApplyPointLight(DynamicLight1, pDyn1PosRad, pDyn1DiffEna, pDyn1SpecCol);
            ApplyPointLight(DynamicLight2, pDyn2PosRad, pDyn2DiffEna, pDyn2SpecCol);
            ApplyPointLight(DynamicLight3, pDyn3PosRad, pDyn3DiffEna, pDyn3SpecCol);
            ApplyPointLight(DynamicLight4, pDyn4PosRad, pDyn4DiffEna, pDyn4SpecCol);
            ApplyPointLight(DynamicLight5, pDyn5PosRad, pDyn5DiffEna, pDyn5SpecCol);
            ApplyPointLight(DynamicLight6, pDyn6PosRad, pDyn6DiffEna, pDyn6SpecCol);
            ApplyPointLight(DynamicLight7, pDyn7PosRad, pDyn7DiffEna, pDyn7SpecCol);

            pFogEnabled?.SetValue(FogEnabled);
            pFogColor?.SetValue(FogColor);
            pFogStartEnd?.SetValue(new Vector2(FogStart, FogEnd));

            pTextureEnabled?.SetValue(TextureEnabled && Texture != null);
            if (Texture != null)
                pTexture?.SetValue(Texture);

            // Phase 3.7 step 4 (Phase B): emissive (`_g`) and specular (`_s`)
            // map sampling. The flag tells the shader whether to sample at all
            // — bound but null/disabled textures fall back to the per-material
            // EmissiveColor / unit specular respectively.
            bool emissiveMapBound = EmissiveMapTexture != null;
            pEmissiveMapEnabled?.SetValue(emissiveMapBound);
            if (emissiveMapBound)
                pEmissiveMap?.SetValue(EmissiveMapTexture);

            bool specularMapBound = SpecularColorMapTexture != null;
            pSpecularMapEnabled?.SetValue(specularMapBound);
            if (specularMapBound)
                pSpecularMap?.SetValue(SpecularColorMapTexture);

            // Phase 3.7 step 4 (Phase C): tangent-space normal (`_n`) map.
            // Enables per-pixel hull surface detail — recessed panels, rivets,
            // weld seams. Vertex format must carry Tangent + Binormal for the
            // TBN basis; SdMeshGroup writes these for any mesh with UVs.
            bool normalMapBound = NormalMapTexture != null;
            pNormalMapEnabled?.SetValue(normalMapBound);
            if (normalMapBound)
                pNormalMap?.SetValue(NormalMapTexture);

            bool tintMapBound = TintMapTexture != null && HullTint.W > 0f;
            pTintMapEnabled?.SetValue(tintMapBound);
            pHullTint?.SetValue(HullTint);
            pPaintLightness?.SetValue(PaintLightness >= 0.01f ? PaintLightness : 1f);
            pPaintLiftShare?.SetValue(PaintLiftShare);
            if (tintMapBound)
                pTintMap?.SetValue(TintMapTexture);

            // Phase 3.8.B: shadow uniforms. ShadowParams.x is the
            // enable flag (0/1); .y carries the depth bias. Packed into
            // a float4 instead of two separate scalars to dodge an MGFX
            // 3.8.1 constant-folding quirk that drops solo-float uniforms
            // declared with a 0.0 default. See MeshLighting.fx header.
            bool shadowBound = ShadowMapEnabled && ShadowMap != null;
            pShadowParams?.SetValue(new Vector4(shadowBound ? 1f : 0f, ShadowBias, 0f, 0f));
            if (shadowBound)
                pShadowMap?.SetValue(ShadowMap);
            pLightViewProjection?.SetValue(LightViewProjection);
        }

        static void ApplyDirectional(XnaDirectionalLight light, EffectParameter diffuseParam, EffectParameter specularParam)
        {
            if (light.Enabled) return;   // user-set diffuse/specular already pushed via property setters
            diffuseParam?.SetValue(Vector3.Zero);
            specularParam?.SetValue(Vector3.Zero);
        }

        // §4.6.B follow-up: pushes 3 float4-aligned uniforms per slot.
        //   posRadParam   ← float4(slot.Position, slot.Radius)
        //   diffEnaParam  ← float4(slot.DiffuseColor, slot.Enabled ? 1 : 0)
        //   specColParam  ← float3(slot.SpecularColor)
        // SpecularColor is honored on both sun PointLights and dynamic slots.
        // Disabled slots clear DiffuseAndEnabled.w (the shader gate) and zero
        // SpecularColor so a stale-frame value doesn't bleed through.
        static void ApplyPointLight(PointLightSlot slot,
            EffectParameter posRadParam, EffectParameter diffEnaParam, EffectParameter specColParam)
        {
            if (slot.Enabled)
            {
                posRadParam?.SetValue(new Vector4(slot.Position, slot.Radius));
                diffEnaParam?.SetValue(new Vector4(slot.DiffuseColor, 1f));
                specColParam?.SetValue(slot.SpecularColor);
            }
            else
            {
                diffEnaParam?.SetValue(Vector4.Zero);
                specColParam?.SetValue(Vector3.Zero);
            }
        }
    }
}
