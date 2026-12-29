//-----------------------------------------------------------------------------
// MeshLighting.fx
//
// Phase 3.7 step 4 (Phase A + B + C: full per-mesh lighting) drop-in
// replacement for BasicEffect's per-pixel lighting path, plus per-pixel
// emissive (`_g` glow), specular (`_s`), and tangent-space normal (`_n`)
// map sampling.
//
// Lighting model (per-pixel):
//   ambient = AmbientLightColor * DiffuseColor
//   diffuse = sum_i(N·L_i_clamped * LightDiffuse_i) * DiffuseColor
//   specul. = sum_i((N·H_i)^SpecularPower * LightSpecular_i) * SpecularColor
//                                                            * SpecularMap.rgb
//   emiss.  = EmissiveMap.rgb (if bound) else EmissiveColor
//   color   = (ambient + diffuse) * tex.rgb + specul. + emiss.
//   alpha   = Alpha * tex.a
//
// Where N (the surface normal) is, when NormalMapEnabled:
//   sampled = tex2D(NormalSampler, uv).rgb * 2 - 1   // [0,1]→[-1,1]
//   N       = normalize(sampled.x * T + sampled.y * B + sampled.z * VN)
// And the vertex normal otherwise. T, B, VN are the world-space tangent,
// binormal, and vertex normal (computed at mesh-load time by
// SDNative/SdMesh/SdMeshGroup::ComputeTangentSpace, transformed into world
// space here in the VS).
//
// The "ambient/emissive multiplied by texture, specular not" split is the
// BasicEffect convention — keeps highlights reading as reflections rather
// than tinted-diffuse. Phase B added emissive/specular map sampling;
// Phase C adds normal-mapping for hull surface detail.
//
// Map fall-back semantics: each `*MapEnabled` flag gates the map sample.
// When false, the shader uses the per-material constant (or vertex normal,
// for normal mapping). This keeps the shader compatible with meshes that
// lack tangents in their vertex declaration (test cubes, possible XNB
// stragglers without `_n` content) — the flag stays false, the VS reads
// zero for the missing tangent/binormal but they're never used.
//
// All parameters are named so callers can use Effect.Parameters[name].
// LightingEffect (Ship_Game/Graphics/Scene/LightingEffect.cs) caches
// EffectParameter handles and exposes BasicEffect-shaped properties for
// LightingEffectBinder, StaticMesh, etc.
//-----------------------------------------------------------------------------

float4x4 World;
float4x4 View;
float4x4 Projection;

// Phase 3.8.B: receiver-side shadow sampling. ShadowParams packs the
// per-frame state into a single float4: .x = enable flag (0/1), .y =
// constant depth bias. Packed instead of using two scalars because solo
// float uniforms appear to be at risk of being dropped or not pushed by
// MGFX 3.8.1 under ps_4_0_level_9_3 in some shader-layout configurations
// (observed in §3.8.B development; reproducible if a single-float uniform
// with a 0.0 default sits at the cbuffer tail). A float4 sidesteps that
// entirely. The matrix sits at the top of the cbuffer so neither uniform
// is the trailing entry.
//
// When .x = 1, the receiver re-projects its world position through
// LightViewProjection, looks up the occluder depth at the resulting NDC
// UV, and modulates diffuse + specular by 0/1 based on whether the
// comparison plus .y (bias) places the receiver behind the occluder.
// Ambient + emissive are NOT shadow-masked (ambient stands in for
// indirect light that fills shadows; emissive is the surface's own
// emission).
//
// Bias starts at 0.001 (matches the §3.8.B plan); tune in §3.8.C if
// acne / Peter-Panning surfaces. Single-caster scope: only the dominant
// directional / sun-anchor light drives the shadow texture (see
// LightingEffectBinder + ShadowMapComponent on the C# side).
float4x4 LightViewProjection;
float4   ShadowParams = float4(0.0, 0.001, 0.0, 0.0);

texture ShadowMap;
sampler2D ShadowSampler = sampler_state
{
    Texture   = (ShadowMap);
    // 1-tap point sampling: §3.8.B's MVP. PCF / soft edges are §3.8.C.
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = None;
    AddressU  = Clamp;
    AddressV  = Clamp;
};

float3 DiffuseColor    = float3(1, 1, 1);
float3 EmissiveColor   = float3(0, 0, 0);
float3 SpecularColor   = float3(1, 1, 1);
float  SpecularPower   = 16.0;
// §4.6.B(b) follow-up: SpecularAmount restores the per-material gloss
// multiplier that SunBurn-Pro's forward shader applied. The C# side reads
// it from FBX via MeshInterface (`6.0 * mat->Specular`) and the migrated
// shader was silently dropping the multiplier — Cordrazine and other
// chrome-style materials (intentionally-dark diffuse, spec-dominated
// hull) read flat-black post-migration because their 6× spec gain was
// being multiplied by 0. Default 1.0 keeps existing materials unchanged
// when Specular wasn't set in the source FBX.
float  SpecularAmount  = 1.0;
// Per-draw scale of the glow map: a ship's lights go dark without power and stutter under EMP or while dying.
float  EmissiveScale   = 1.0;
// Per-material average OKLab lightness of the paint the tint map marks, measured as its model loads; 1 leaves the paint's lightness as it is.
float  PaintLightness  = 1.0;
// Per-material share of the owner's color's lightness the paint is lifted to, from HullPaintLift.yaml by tint map; 0 leaves the paint's lightness as it is.
float  PaintLiftShare  = 0.85;
// Per-draw owner's color for the hull paint the tint map (`_t`) marks; .w = 0 leaves the paint as it is.
float4 HullTint        = float4(1, 1, 1, 0);
// Per-draw look of a model cut into parts: .x share of a part coming back drawn; .y = 1 shades back faces as the insides, burnt but for a part coming back's; .z how hot their embers still glow; .w = 1 shows the insides as bare steel, as a model being built.
float4 PartLook        = float4(1, 0, 1, 0);
// Per-draw reach of a part coming back from the model's middle, .x its nearest point, .y its farthest; it grows out from the near side.
float4 PartReach       = float4(0, 1, 0, 0);
// The model's middle in .xy and one over its half size in .zw, which the reach is measured by.
float4 ReachShape      = float4(0, 0, 1, 1);
float  Alpha           = 1.0;
float3 EyePosition     = float3(0, 0, 0);

bool   LightingEnabled        = false;
bool   TextureEnabled         = false;
bool   EmissiveMapEnabled     = false;
bool   SpecularMapEnabled     = false;
bool   NormalMapEnabled       = false;
bool   TintMapEnabled         = false;
bool   FogEnabled             = false;

float3 AmbientLightColor = float3(0, 0, 0);

float3 DirLight0Direction      = float3(0, -1, 0);
float3 DirLight0DiffuseColor   = float3(0, 0, 0);
float3 DirLight0SpecularColor  = float3(0, 0, 0);

float3 DirLight1Direction      = float3(0, -1, 0);
float3 DirLight1DiffuseColor   = float3(0, 0, 0);
float3 DirLight1SpecularColor  = float3(0, 0, 0);

float3 DirLight2Direction      = float3(0, -1, 0);
float3 DirLight2DiffuseColor   = float3(0, 0, 0);
float3 DirLight2SpecularColor  = float3(0, 0, 0);

// Per-pixel point-light slots (3 sun-anchor + 8 dynamic). Each shaded pixel
// computes its own direction to each point and applies smooth-quadratic
// radius falloff (`saturate(1 - (d/Radius)^2)`). That gives automatic
// per-ship parallax AND faithful SunBurn-style multi-light scenes (a
// system's Key / OverSaturationKey / LocalFill all affect the hull, with
// each light's radius determining its reach — OverSaturationKey's small
// radius means it only oversaturates ships near the sun, not the whole
// hull). LightingEffectBinder populates the sun-anchor slots from the
// closest system's 3 PointLights, the dynamic slots from the closest 8
// small-radius lights (Radius < 1000f) — projectile glow, explosions,
// shield impacts.
//
// Packed layout (3 float4s/slot now that §4.6.B FL10.0 lifted the FL9.3
// 32-vec4 PS const cap and there's room to restore specular):
//   PositionAndRadius:  .xyz = world Position, .w = Radius
//   DiffuseAndEnabled:  .xyz = DiffuseColor (premul Intensity), .w = Enabled (0/1)
//   SpecularColor:      .xyz = SpecularColor (BasicEffect-style highlight tint)
//
// History: §4.6 #2 dropped specular and capped dynamics at 2 to fit FL9.3's
// 32-register PS pool. §4.6.B (and the §4.6.B(b) follow-up that introduced
// this 8-slot/specular-restored layout) bumped to ps_4_0 / FL10.0 and
// regained both the specular contribution AND 6 more dynamic slots.
float4 PointLight0PositionAndRadius = float4(0, 0, 0, 1);
float4 PointLight0DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 PointLight0SpecularColor     = float3(0, 0, 0);

float4 PointLight1PositionAndRadius = float4(0, 0, 0, 1);
float4 PointLight1DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 PointLight1SpecularColor     = float3(0, 0, 0);

float4 PointLight2PositionAndRadius = float4(0, 0, 0, 1);
float4 PointLight2DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 PointLight2SpecularColor     = float3(0, 0, 0);

// 8 dynamic-light slots — replaces the §4.6 #2 cap of 2. The binder still
// picks the N closest to the camera by XY distance (off-screen / far-field
// lights contribute nothing visible), so 8 covers any plausible busy-fleet
// engagement near the active view. Per-pixel cost is roughly linear in
// slot count (each ComputePoint call is one branch + a few muls + a
// pow()); 8 slots is comfortable on integrated GPUs that meet the new
// FL10.0 floor.
float4 DynamicLight0PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight0DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight0SpecularColor     = float3(0, 0, 0);
float4 DynamicLight1PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight1DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight1SpecularColor     = float3(0, 0, 0);
float4 DynamicLight2PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight2DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight2SpecularColor     = float3(0, 0, 0);
float4 DynamicLight3PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight3DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight3SpecularColor     = float3(0, 0, 0);
float4 DynamicLight4PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight4DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight4SpecularColor     = float3(0, 0, 0);
float4 DynamicLight5PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight5DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight5SpecularColor     = float3(0, 0, 0);
float4 DynamicLight6PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight6DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight6SpecularColor     = float3(0, 0, 0);
float4 DynamicLight7PositionAndRadius = float4(0, 0, 0, 1);
float4 DynamicLight7DiffuseAndEnabled = float4(0, 0, 0, 0);
float3 DynamicLight7SpecularColor     = float3(0, 0, 0);

// FogStart+FogEnd packed into a single float2; kept from §4.6 #2 because
// the packing is ergonomic regardless of register pressure (one SetValue
// per frame, .x/.y access in the shader).
float3 FogColor    = float3(0, 0, 0);
float2 FogStartEnd = float2(0.0, 1.0);

texture Texture;
sampler2D TextureSampler = sampler_state
{
    Texture   = (Texture);
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU  = Wrap;
    AddressV  = Wrap;
};

texture EmissiveMap;
sampler2D EmissiveSampler = sampler_state
{
    Texture   = (EmissiveMap);
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU  = Wrap;
    AddressV  = Wrap;
};

texture SpecularMap;
sampler2D SpecularSampler = sampler_state
{
    Texture   = (SpecularMap);
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU  = Wrap;
    AddressV  = Wrap;
};

texture NormalMap;
sampler2D NormalSampler = sampler_state
{
    Texture   = (NormalMap);
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU  = Wrap;
    AddressV  = Wrap;
};

texture TintMap;
sampler2D TintSampler = sampler_state
{
    Texture   = (TintMap);
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU  = Wrap;
    AddressV  = Wrap;
};

struct VSInput
{
    float4 Position : POSITION0;
    float3 Normal   : NORMAL0;
    float2 TexCoord : TEXCOORD0;
    // SdMeshGroup writes Tangent+Binormal whenever the FBX has UVs, and
    // MeshInterface.TranslateNativeUsage maps them to TANGENT0/BINORMAL0 in
    // the VertexDeclaration. Meshes without these elements bind zero here —
    // the NormalMapEnabled flag gates whether they're consumed.
    float3 Tangent  : TANGENT0;
    float3 Binormal : BINORMAL0;
};

struct VSOutput
{
    float4 PositionPS : SV_POSITION;
    float2 TexCoord   : TEXCOORD0;
    float3 PositionWS : TEXCOORD1;
    float3 NormalWS   : TEXCOORD2;
    float3 TangentWS  : TEXCOORD3;
    float3 BinormalWS : TEXCOORD4;
    float  FogFactor  : TEXCOORD5;
    // Phase 3.8.B: light-clip-space position for receiver-side shadow
    // sampling. Computed in VS so we don't redo the matrix mul per pixel.
    // Always emitted; PS gates on ShadowMapEnabled before sampling.
    float4 PositionLS : TEXCOORD6;
    // the model's own position, so the burnt and dissolve patterns stay on the hull as it moves, turns or shrinks
    float3 PositionOS : TEXCOORD7;
};

float ComputeFogFactor(float dist)
{
    return saturate((dist - FogStartEnd.x) / (FogStartEnd.y - FogStartEnd.x));
}

// Mirrors BasicEffect's per-light contribution. Returns (diffuse, specular).
// `lightDir` is the SunBurn / BasicEffect convention: direction the light
// travels (so toLight = -lightDir).
struct LightTerms { float3 Diffuse; float3 Specular; };
// the specular power of the surface being shaded, the material's or the burnt insides'
static float Shininess;
// set by the Dissolve pass: how much a part coming back still shows bare, 1 under construction down to 0 painted, and 1 on the girders of its frame
static float Building = 0.0;
static float Girder = 0.0;
LightTerms ComputeDirectional(
    float3 normalWS, float3 viewDirWS,
    float3 lightDir, float3 lightDiffuse, float3 lightSpecular)
{
    float3 toLight = -lightDir;
    float ndl = saturate(dot(normalWS, toLight));

    LightTerms terms;
    terms.Diffuse = lightDiffuse * ndl;

    // Half-vector specular, BasicEffect style. Skip when ndl<=0 to avoid the
    // "specular wraps onto the back side" artefact — BasicEffect masks specular
    // by `step(0, ndl)` for the same reason.
    float3 halfWay = normalize(toLight + viewDirWS);
    float ndh = saturate(dot(normalWS, halfWay));
    float specMask = ndl > 0 ? 1.0 : 0.0;
    terms.Specular = lightSpecular * pow(ndh, Shininess) * specMask;

    return terms;
}

// Per-pixel point-light contribution with smooth-quadratic radius falloff.
// Direction is recomputed from world position so each shaded pixel sees the
// light from its own angle (parallax). Falloff is `saturate(1 - (d/R)^2)`,
// full at d=0 and zero at d=R — close enough to SunBurn's deferred falloff
// that the OverSaturationKey (R=7.5k) only over-saturates hulls near the
// sun while the Key (R=150k) lights the whole orbit.
//
// Returns LightTerms (diffuse + specular) — same shape as ComputeDirectional
// so PSDefault can sum them uniformly. Specular uses BasicEffect's half-
// vector model and the per-light SpecularColor; multiplied by the per-light
// radius attenuation so distant lights don't streak hulls.
//
// §4.6.B follow-up: restored the specular term that §4.6 #2 dropped to fit
// FL9.3's register cap. With FL10.0 there's headroom; sun PointLights now
// contribute the SunBurn-style highlight that's visible in pre-migration
// screenshots, and dynamic projectile glow can carry a tinted highlight on
// nearby hulls.
LightTerms ComputePoint(
    float3 normalWS, float3 positionWS, float3 viewDirWS,
    float4 positionAndRadius, float4 diffuseAndEnabled, float3 specularColor)
{
    LightTerms terms;
    terms.Diffuse  = float3(0, 0, 0);
    terms.Specular = float3(0, 0, 0);

    if (diffuseAndEnabled.w < 0.5) return terms;

    float3 toLightVec = positionAndRadius.xyz - positionWS;
    float dist = length(toLightVec);
    float3 toLight = toLightVec / max(dist, 0.0001);

    float ratio = saturate(dist / max(positionAndRadius.w, 0.0001));
    float atten = saturate(1.0 - ratio * ratio);
    if (atten <= 0.0) return terms;

    float ndl = saturate(dot(normalWS, toLight));
    terms.Diffuse = diffuseAndEnabled.xyz * ndl * atten;

    float3 halfWay = normalize(toLight + viewDirWS);
    float ndh = saturate(dot(normalWS, halfWay));
    float specMask = ndl > 0 ? 1.0 : 0.0;
    terms.Specular = specularColor * pow(ndh, Shininess) * specMask * atten;

    return terms;
}


VSOutput VSDefault(VSInput input)
{
    VSOutput output;
    float4 worldPos = mul(input.Position, World);
    float4 viewPos  = mul(worldPos, View);
    output.PositionPS = mul(viewPos, Projection);
    output.PositionWS = worldPos.xyz;
    // World-space normal/tangent/binormal. We use World3x3 directly (not
    // inverse-transpose) — this matches BasicEffect's behavior and is correct
    // under uniform scale, which all StarDrive meshes use. Non-uniform scale
    // would skew the basis, but no current content requires it.
    output.NormalWS   = normalize(mul(input.Normal,   (float3x3)World));
    output.TangentWS  = normalize(mul(input.Tangent,  (float3x3)World));
    output.BinormalWS = normalize(mul(input.Binormal, (float3x3)World));
    output.TexCoord   = input.TexCoord;
    output.FogFactor  = ComputeFogFactor(length(viewPos.xyz));
    // Phase 3.8.B: world-space → light-clip-space for the shadow lookup.
    // Under the depth pass's orthographic projection w==1, but compute the
    // full mul so a future move to a perspective light still works.
    output.PositionLS = mul(worldPos, LightViewProjection);
    output.PositionOS = input.Position.xyz;
    return output;
}

// Returns 1 if the surface is lit, 0 if shadowed. Falls through to 1 for
// any of: the shader has no shadow map bound, the surface projects outside
// the light frustum (UV clamp would otherwise sample the edge texel and
// produce phantom shadows along scene edges), or the depth comparison
// places the receiver in front of the occluder.
float SampleShadowFactor(float4 positionLS)
{
    if (ShadowParams.x < 0.5) return 1.0;

    // Perspective divide. Under the §3.8.A ortho projection w == 1, so
    // this is a no-op today; spelled out for the eventual perspective case.
    float invW = 1.0 / positionLS.w;
    float2 ndcXY = positionLS.xy * invW;
    float  receiverDepth = positionLS.z * invW;

    // NDC [-1,1] → texture UV [0,1] with the standard Y flip (DirectX
    // top-left origin vs NDC bottom-left).
    float2 uv = float2(ndcXY.x * 0.5 + 0.5, -ndcXY.y * 0.5 + 0.5);

    // Reject samples outside the light frustum so receivers behind the
    // light camera, off to the side, or beyond the far plane stay lit.
    // Without this, AddressU/V=Clamp would re-use the border occluder
    // depth and shadow the entire off-frustum half-space.
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0 ||
        receiverDepth < 0.0 || receiverDepth > 1.0)
        return 1.0;

    float occluderDepth = tex2D(ShadowSampler, uv).r;
    return (occluderDepth + ShadowParams.y < receiverDepth) ? 0.0 : 1.0;
}

float Luminance(float3 c)
{
    return dot(c, float3(0.3, 0.59, 0.11));
}

// a color in OKLab, where lightness and hue read as the eye sees them
float3 OklabOf(float3 srgb)
{
    float3 c = srgb <= 0.04045 ? srgb / 12.92 : pow(max(srgb + 0.055, 0.0) / 1.055, 2.4);
    float3 lms = float3(dot(c, float3(0.4122214708, 0.5363325363, 0.0514459929)),
                        dot(c, float3(0.2119034982, 0.6806995451, 0.1073969566)),
                        dot(c, float3(0.0883024619, 0.2817188376, 0.6299787005)));
    lms = pow(max(lms, 0.0), 1.0 / 3.0);
    return float3(dot(lms, float3(0.2104542553, 0.7936177850, -0.0040720468)),
                  dot(lms, float3(1.9779984951, -2.4285922050, 0.4505937099)),
                  dot(lms, float3(0.0259040371, 0.7827717662, -0.8086757660)));
}

// an OKLab color in linear RGB, outside 0..1 where the screen cannot show it
float3 LinearOfOklab(float3 lab)
{
    float3 lms = float3(dot(lab, float3(1.0, 0.3963377774, 0.2158037573)),
                        dot(lab, float3(1.0, -0.1055613458, -0.0638541728)),
                        dot(lab, float3(1.0, -0.0894841775, -1.2914855480)));
    lms = lms * lms * lms;
    return float3(dot(lms, float3(4.0767416621, -3.3077115913, 0.2309699292)),
                  dot(lms, float3(-1.2684380046, 2.6097574011, -0.3413193965)),
                  dot(lms, float3(-0.0041960863, -0.7034186147, 1.7076147010)));
}

// the exponent k of the curve 1 - (1 - L)^k that brings a texel at the paint's average lightness up to PaintLiftShare of the owner's color's, 1 when it is there already
float PaintLift(float colorLightness)
{
    float target = PaintLiftShare * colorLightness;
    return target > PaintLightness ? log(1.0 - target) / log(1.0 - PaintLightness) : 1.0;
}

// the hue of a color's OKLab a and b at the given lightness, its chroma cut back to what the screen shows there and then scaled by the strength to the power 0.6
float3 PaintAt(float lightness, float2 tint, float strength)
{
    float chroma = length(tint);
    float2 hue = chroma > 0.0001 ? tint / chroma : float2(0.0, 0.0);
    float shown = 0.0;
    [unroll] for (int i = 0; i < 7; ++i)
    {
        float tried = shown + chroma * exp2(-1.0 - i);
        float3 c = LinearOfOklab(float3(lightness, hue * tried));
        if (min(c.r, min(c.g, c.b)) >= 0.0 && max(c.r, max(c.g, c.b)) <= 1.0)
            shown = tried;
    }
    float3 c = saturate(LinearOfOklab(float3(lightness, hue * shown * pow(max(strength, 0.0), 0.6))));
    return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
}

// three random numbers in [0,1) for a lattice cell
float3 CellRandom(int3 cell)
{
    uint3 v = (uint3)cell * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return float3(v >> 8u) * (1.0 / 16777216.0);
}

// smooth noise in [0,1]
float ValueNoise(float3 p)
{
    float3 fl = floor(p);
    int3 c = (int3)fl;
    float3 f = p - fl;
    f = f * f * (3.0 - 2.0 * f);
    float a = CellRandom(c).x,                  b = CellRandom(c + int3(1, 0, 0)).x;
    float d = CellRandom(c + int3(0, 1, 0)).x,  e = CellRandom(c + int3(1, 1, 0)).x;
    float g = CellRandom(c + int3(0, 0, 1)).x,  h = CellRandom(c + int3(1, 0, 1)).x;
    float k = CellRandom(c + int3(0, 1, 1)).x,  m = CellRandom(c + int3(1, 1, 1)).x;
    return lerp(lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y),
                lerp(lerp(g, h, f.x), lerp(k, m, f.x), f.y), f.z);
}

// the specks along the ragged edge of a part coming back
float SpeckNoise(float3 p)
{
    float n = 0.65 * ValueNoise(p / 7.0) + 0.35 * ValueNoise(p / 2.5);
    return saturate((n - 0.5) * 2.2 + 0.5);
}

// the nearest of the seeds scattered one to a lattice cell: its distance and its random
struct CellHit { float Distance; float Id; };
CellHit NearestSeed(float3 p)
{
    float3 fl = floor(p);
    int3 cell = (int3)fl;
    float3 f = p - fl;
    CellHit hit;
    hit.Distance = 8.0;
    hit.Id = 0.0;
    [loop] for (int z = -1; z <= 1; ++z)
    [loop] for (int y = -1; y <= 1; ++y)
    [loop] for (int x = -1; x <= 1; ++x)
    {
        int3 o = int3(x, y, z);
        float3 r = CellRandom(cell + o);
        float3 d = float3(o) + r - f;
        float dd = dot(d, d);
        if (dd < hit.Distance)
        {
            hit.Distance = dd;
            hit.Id = frac(r.x * 13.37 + r.y * 7.91 + r.z * 3.17);
        }
    }
    hit.Distance = sqrt(hit.Distance);
    return hit;
}

// the inside of a hull torn open: charred metal with red and orange embers glowing into it, as hot as heat says; its own shine and power on any hull
struct Burnt { float3 Color; float3 Glow; float Shine; float Power; };
Burnt BurntInside(float3 p, float heat)
{
    Burnt b;
    b.Color = float3(0.0245, 0.02275, 0.021) * lerp(0.6, 1.2, ValueNoise(p / 10.0));
    b.Shine = 0.12;
    b.Power = 16.0;

    // embers too small to see blend into their mean glow, so they don't shimmer, and need no search
    float pixel = max(length(ddx(p)), length(ddy(p)));
    float blur = saturate(pixel * 0.75 - 0.3);
    b.Glow = float3(1.0, 0.315, 0.0525) * 0.1875 * blur;
    [branch] if (blur < 1.0)
    {
        CellHit ember = NearestSeed(p / 2.0);
        float lit = step(0.25, ember.Id); // three seeds in four
        float r = lerp(0.08, 0.28, frac(ember.Id * 3.1));
        float spot = 1.0 - smoothstep(r * 0.4, r + pixel * 0.5, ember.Distance);
        float soft = 1.0 - smoothstep(r, r * 2.8, ember.Distance);
        float3 color = frac(ember.Id * 7.3) < 0.5 ? float3(1.0, 0.48, 0.07) : float3(1.0, 0.15, 0.035);
        b.Glow += color * (spot * 1.6 + soft * 0.4) * lit * (1.0 - blur);
    }
    b.Glow *= heat;
    return b;
}

float4 PSDefault(VSOutput input, bool isFront : SV_IsFrontFace) : SV_TARGET
{
    // seen from inside a model with a part off its insides are burnt, but a part under construction shows its steel and girders from inside too, and a model being built bare steel
    bool fromInside = !isFront && PartLook.y > 0.5;
    bool building = Building > 0.0 || Girder > 0.0 || fromInside && PartLook.w > 0.5;
    bool burnt = fromInside && !building;
    Burnt inside = (Burnt)0;
    if (burnt)
        inside = BurntInside(input.PositionOS, PartLook.z);
    Shininess = burnt ? inside.Power : SpecularPower;
    float3 diffuseColor = burnt ? float3(1, 1, 1) : DiffuseColor;

    float4 texColor = TextureEnabled ? tex2D(TextureSampler, input.TexCoord) : float4(1, 1, 1, 1);
    float shade = Luminance(texColor.rgb);

    // the owner's color takes the paint the tint map marks at the paint's lightness, a dark paint brightened toward the color's; paint marked at half or more loses its own hue
    if (TintMapEnabled)
    {
        float paint = tex2D(TintSampler, input.TexCoord).r * HullTint.w;
        [branch] if (paint > 0.0)
        {
            float grayed = saturate(paint * 2.0);
            float3 tint = OklabOf(HullTint.rgb);
            float lightness = saturate(OklabOf(texColor.rgb).x);
            lightness = lerp(lightness, 1.0 - pow(1.0 - lightness, PaintLift(tint.x)), grayed);
            texColor.rgb = lerp(texColor.rgb, PaintAt(lightness, tint.yz, paint), grayed);
        }
    }

    // Per-pixel emissive: glow map (`_g`) is the source of truth when bound;
    // it carries the full emissive color in its RGB channels (cockpit windows,
    // engine bells, panel lights). When no map is bound, fall back to the
    // per-material EmissiveColor constant.
    //
    // Why not multiply by EmissiveColor: FBX-imported ships go through
    // MeshInterface.CreateMaterialEffect which doesn't currently set
    // EmissiveColor (commented-out line, defaults to Vector3.Zero). The map
    // would silently render black if multiplied. SunBurn's original behavior
    // when an emissive map was present was effectively "the map IS the
    // emissive" — multiplication added per-material tint that almost never
    // diverged from white in practice.
    float3 glow = EmissiveMapEnabled ? tex2D(EmissiveSampler, input.TexCoord).rgb : float3(0, 0, 0);
    float3 emissive = EmissiveMapEnabled ? glow * EmissiveScale : EmissiveColor;

    // Per-pixel specular mask: `_s` map controls specularity. Chrome panels
    // → bright; matte hull paint → dim. Sampled into a single multiplier
    // applied to the per-light specular accumulation.
    float3 specularMask = SpecularMapEnabled
        ? tex2D(SpecularSampler, input.TexCoord).rgb
        : float3(1, 1, 1);

    float3 specularGain = SpecularColor * specularMask * SpecularAmount;
    if (burnt)
    {
        texColor.rgb = inside.Color;
        emissive = inside.Glow;
        specularGain = float3(inside.Shine, inside.Shine, inside.Shine);
    }

    // a part under construction is bare steel shaded as its texture, its frame dark girders, neither painted nor lit up
    float build = !building ? 0.0 : fromInside ? 1.0 : max(Building, Girder);
    if (build > 0.0)
    {
        float3 steel = Girder > 0.0 ? float3(0.20, 0.21, 0.23) : float3(0.30, 0.315, 0.335) * lerp(0.6, 1.35, shade);
        texColor.rgb = lerp(texColor.rgb, steel, build);
        emissive *= 1.0 - build;
        specularGain = lerp(specularGain, Girder > 0.0 ? float3(0.25, 0.25, 0.25) : float3(0.35, 0.35, 0.35), build);
    }

    float3 rgb;
    if (LightingEnabled)
    {
        // Per-pixel surface normal: when a normal map is bound, decode the
        // tangent-space sample (RGB encodes [-1,1] via *2-1) and rotate into
        // world space using the TBN basis. Otherwise fall back to the
        // interpolated vertex normal — same as Phase A behavior.
        float3 normalWS;
        if (fromInside)
        {
            normalWS = -normalize(input.NormalWS);
        }
        else if (NormalMapEnabled)
        {
            float3 tangentSpaceN = tex2D(NormalSampler, input.TexCoord).rgb * 2.0 - 1.0;
            float3 T = normalize(input.TangentWS);
            float3 B = normalize(input.BinormalWS);
            float3 N = normalize(input.NormalWS);
            // Mat-mul form: rotated = sampled.x*T + sampled.y*B + sampled.z*N
            normalWS = normalize(tangentSpaceN.x * T + tangentSpaceN.y * B + tangentSpaceN.z * N);
        }
        else
        {
            normalWS = normalize(input.NormalWS);
        }
        float3 viewDirWS = normalize(EyePosition - input.PositionWS);

        float3 ambient = AmbientLightColor * diffuseColor;

        LightTerms l0 = ComputeDirectional(normalWS, viewDirWS,
            DirLight0Direction, DirLight0DiffuseColor, DirLight0SpecularColor);
        LightTerms l1 = ComputeDirectional(normalWS, viewDirWS,
            DirLight1Direction, DirLight1DiffuseColor, DirLight1SpecularColor);
        LightTerms l2 = ComputeDirectional(normalWS, viewDirWS,
            DirLight2Direction, DirLight2DiffuseColor, DirLight2SpecularColor);

        // Per-pixel point lights — direction recomputed per pixel from
        // world position, smooth-quadratic radius falloff. All 11 (3 sun
        // anchors + 8 dynamic) contribute to both diffuse and specular
        // accumulators. §4.6.B follow-up: specular term restored on point
        // lights, dynamic slot count expanded from 2 → 8.
        LightTerms p0 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            PointLight0PositionAndRadius, PointLight0DiffuseAndEnabled, PointLight0SpecularColor);
        LightTerms p1 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            PointLight1PositionAndRadius, PointLight1DiffuseAndEnabled, PointLight1SpecularColor);
        LightTerms p2 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            PointLight2PositionAndRadius, PointLight2DiffuseAndEnabled, PointLight2SpecularColor);
        LightTerms d0 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight0PositionAndRadius, DynamicLight0DiffuseAndEnabled, DynamicLight0SpecularColor);
        LightTerms d1 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight1PositionAndRadius, DynamicLight1DiffuseAndEnabled, DynamicLight1SpecularColor);
        LightTerms d2 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight2PositionAndRadius, DynamicLight2DiffuseAndEnabled, DynamicLight2SpecularColor);
        LightTerms d3 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight3PositionAndRadius, DynamicLight3DiffuseAndEnabled, DynamicLight3SpecularColor);
        LightTerms d4 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight4PositionAndRadius, DynamicLight4DiffuseAndEnabled, DynamicLight4SpecularColor);
        LightTerms d5 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight5PositionAndRadius, DynamicLight5DiffuseAndEnabled, DynamicLight5SpecularColor);
        LightTerms d6 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight6PositionAndRadius, DynamicLight6DiffuseAndEnabled, DynamicLight6SpecularColor);
        LightTerms d7 = ComputePoint(normalWS, input.PositionWS, viewDirWS,
            DynamicLight7PositionAndRadius, DynamicLight7DiffuseAndEnabled, DynamicLight7SpecularColor);

        float3 diffuseAcc  = (l0.Diffuse  + l1.Diffuse  + l2.Diffuse
                            + p0.Diffuse  + p1.Diffuse  + p2.Diffuse
                            + d0.Diffuse  + d1.Diffuse  + d2.Diffuse + d3.Diffuse
                            + d4.Diffuse  + d5.Diffuse  + d6.Diffuse + d7.Diffuse) * diffuseColor;
        float3 specularAcc = (l0.Specular + l1.Specular + l2.Specular
                            + p0.Specular + p1.Specular + p2.Specular
                            + d0.Specular + d1.Specular + d2.Specular + d3.Specular
                            + d4.Specular + d5.Specular + d6.Specular + d7.Specular)
                            * specularGain;

        // Phase 3.8.B: receiver-side shadow gate. Multiplies wholesale into
        // the direct-light accumulators; ambient + emissive remain to fill
        // the shadowed region (same convention BasicEffect's would-be
        // shadow extension used). Branch-free: SampleShadowFactor returns
        // 1.0 when ShadowParams.x is 0, so meshes drawn in scenes without
        // a shadow caster pay only the static-uniform cost.
        float shadowFactor = SampleShadowFactor(input.PositionLS);
        diffuseAcc  *= shadowFactor;
        specularAcc *= shadowFactor;

        // Texture modulates ambient + diffuse but NOT specular (BasicEffect
        // convention — keeps highlights reading like reflections). Emissive
        // is added on top, unmodulated by per-pixel lighting.
        rgb = (ambient + diffuseAcc) * texColor.rgb + specularAcc + emissive;
    }
    else
    {
        // No lighting: just diffuse * texture + emissive.
        rgb = diffuseColor * texColor.rgb + emissive;
    }

    if (FogEnabled)
        rgb = lerp(rgb, FogColor, input.FogFactor);

    return float4(rgb, texColor.a * Alpha);
}

technique Default
{
    pass Pass1
    {
        // §4.6.B: bumped from FL9.3 → FL10.0. The 32-vec4 PS const-register
        // cap on FL9.3 was the binding constraint behind multiple §4.6
        // limitations (dynamic light cap of 2, point-light specular dropped,
        // packed FogStartEnd, packed PointLight slots). FL10.0's ~4096-register
        // pool removes that cap entirely. Hardware floor moves from pre-2008
        // to GeForce 8400+ / Radeon HD 2400+ / Intel HD 4000+ (DX10 / 2008+).
        VertexShader = compile vs_4_0 VSDefault();
        PixelShader  = compile ps_4_0 PSDefault();
    }
}

// how far a part's frame runs ahead of its plating, in shares of its reach, and the frame's girder spacing and half width in model units
static const float FrameLead = 0.25;
static const float GirderSpacing = 8.0;
static const float GirderHalfWidth = 0.9;

// a part coming back, as much as its share shown, growing out from the model's middle behind a ragged edge, a frame of girders running ahead of bare steel that takes its paint over the last tenth; its own technique so the whole-model shader keeps early depth
float4 PSDissolve(VSOutput input, bool isFront : SV_IsFrontFace) : SV_TARGET
{
    float2 d = (input.PositionOS.xy - ReachShape.xy) * ReachShape.zw;
    float reach = saturate((length(d) - PartReach.x) / max(PartReach.y - PartReach.x, 0.0001));
    float ahead = lerp(reach, SpeckNoise(input.PositionOS), 0.3) - PartLook.x;
    if (ahead > 0.0)
    {
        clip(FrameLead - ahead);
        float2 g = abs(frac(input.PositionOS.xy / GirderSpacing + 0.5) - 0.5) * GirderSpacing;
        clip(GirderHalfWidth - min(g.x, g.y));
        Girder = 1.0;
    }
    Building = 1.0 - smoothstep(0.9, 1.0, PartLook.x);
    return PSDefault(input, isFront);
}

technique Dissolve
{
    pass Pass1
    {
        VertexShader = compile vs_4_0 VSDefault();
        PixelShader  = compile ps_4_0 PSDissolve();
    }
}
