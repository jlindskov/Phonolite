// Turns the HDR image of the scene, where brightness has no upper limit, into colours a screen can show.
// Draws one triangle over the whole screen: Draw(3), with no vertex or index buffer.

#include "include/fullscreen.slang"

// Must match TonemapPushConstants in C#: 24 bytes.
struct PushConstants
{
    int   sceneTextureIndex;   // offset 0: the HDR image's slot in textures[]
    float exposure;            // offset 4, in stops: 0 = unchanged, +1 = twice as bright, -1 = half
    int   debugView;           // offset 8, a DebugView: 0 = the normal picture
    int   tonemapper;          // offset 12, a Tonemapper: which curve
    int   bloomTextureIndex;   // offset 16: the finished bloom's slot in textures[]
    float bloomStrength;       // offset 20: 0 = no bloom, 1 = only the bloom
};

// Must match Tonemapper in C#.
static const int TONEMAPPER_ACES = 1;
static const int TONEMAPPER_AGX = 2;

// Must match DebugView in C#.
static const int DEBUG_VIEW_BLOOM = 4;

// Must match LevelCount in VulkanBloom.cs.
static const int BLOOM_LEVEL_COUNT = 5;

// The same array as in mesh_common.slang.
[[vk::binding(0, 0)]] Sampler2D textures[];

[[vk::push_constant]] PushConstants pc;

// Reinhard: 0 stays 0, 1 becomes 0.5, and very bright values get close to 1 but never reach it.
float3 tonemapReinhard(float3 color)
{
    return color / (color + 1.0);
}

// ACES, the film industry's standard. This is a short fit of it by Stephen Hill, from
// https://github.com/TheRealMJP/BakingLab/blob/master/BakingLab/ACES.hlsl (MIT licence).
float3 tonemapAces(float3 color)
{
    // Mixes the channels a little, so a very bright red also raises green and blue, and moves towards white.
    static const float3x3 mixIn = float3x3(
        0.59719, 0.35458, 0.04823,
        0.07600, 0.90834, 0.01566,
        0.02840, 0.13383, 0.83777);
    // Undoes most of the mixing afterwards.
    static const float3x3 mixOut = float3x3(
         1.60475, -0.53108, -0.07367,
        -0.10208,  1.10813, -0.00605,
        -0.00327, -0.07276,  1.07602);

    color = mul(mixIn, color);
    // The curve: dark values get darker, and bright ones level off. That's where the contrast comes from.
    color = (color * (color + 0.0245786) - 0.000090537) / (color * (0.983729 * color + 0.4329510) + 0.238081);
    return saturate(mul(mixOut, color));
}

// AgX by Troy Sobotka, with the matrices from Blender and a short fit of the curve by Benjamin Wrensch. This version is
// from three.js (MIT licence, Copyright three.js authors):
// https://github.com/mrdoob/three.js/blob/dev/src/renderers/shaders/ShaderChunk/tonemapping_pars_fragment.glsl.js
float3 tonemapAgX(float3 color)
{
    // The other matrices expect Rec. 2020, a colour space with stronger colours than the screen's sRGB.
    static const float3x3 srgbToRec2020 = float3x3(
        0.6274, 0.3293, 0.0433,
        0.0691, 0.9195, 0.0113,
        0.0164, 0.0880, 0.8956);
    static const float3x3 rec2020ToSrgb = float3x3(
         1.6605, -0.5876, -0.0728,
        -0.1246,  1.1329, -0.0083,
        -0.0182, -0.1006,  1.1187);

    // Mix the channels, and undo most of it afterwards, as in ACES.
    static const float3x3 mixIn = float3x3(
        0.856627153315983, 0.0951212405381588, 0.0482516061458583,
        0.137318972929847, 0.761241990602591,  0.101439036467562,
        0.11189821299995,  0.0767994186031903, 0.811302368396859);
    static const float3x3 mixOut = float3x3(
         1.1271005818144368,  -0.11060664309660323, -0.016493938717834573,
        -0.1413297634984383,   1.157823702216272,   -0.016493938717834257,
        -0.14132976349843826, -0.11060664309660294,  1.2519364065950405);

    // The curve works in stops: from 10 below middle grey (0.18) to 6.5 above it, stretched to 0-1.
    static const float minStops = -12.47393;
    static const float maxStops = 4.026069;

    color = mul(mixIn, mul(srgbToRec2020, color));
    color = log2(max(color, 1e-10));   // log2(0) is minus infinity
    color = saturate((color - minStops) / (maxStops - minStops));

    // An S-shaped curve, written as a polynomial.
    float3 x = color;
    float3 x2 = x * x;
    float3 x4 = x2 * x2;
    color = 15.5 * x4 * x2 - 40.14 * x4 * x + 31.96 * x4 - 6.868 * x2 * x + 0.4298 * x2 + 0.1191 * x - 0.00232;

    color = mul(mixOut, color);
    // AgX's result already has gamma. The swapchain adds it too, so take it off here, or the picture looks washed out.
    color = pow(max(color, 0.0), 2.2);
    return saturate(mul(rec2020ToSrgb, color));
}

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    // The bloom is smaller than the screen, so read by UV (0 to 1), which stretches it over the screen. All its levels
    // are added together, so divide by how many there are, or it'd be 5 times too bright.
    float3 bloom = textures[pc.bloomTextureIndex].SampleLevel(input.uv, 0.0).rgb / BLOOM_LEVEL_COUNT;
    if (pc.debugView == DEBUG_VIEW_BLOOM)
        return float4(bloom, 1.0);

    // In a fragment shader, SV_Position is the pixel being drawn. The HDR image has the same size as the screen, so read
    // exactly that pixel. Load does no filtering, so there are no UVs and the sampler's settings don't matter.
    int2 pixel = int2(input.position.xy);
    float3 color = textures[pc.sceneTextureIndex].Load(int3(pixel, 0)).rgb;

    // Debug views show directions as colours, so exposure and the curve would make them wrong.
    if (pc.debugView != 0)
        return float4(color, 1.0);

    // Dry and wet, as in a reverb. Before the curve, while bright things are still as bright as they really are: that's
    // why only they get a glow you can see.
    color = color * (1.0 - pc.bloomStrength) + bloom * pc.bloomStrength;

    color *= exp2(pc.exposure);
    // One shader for all three: every pixel takes the same case, so the GPU loses nothing on the choice.
    switch (pc.tonemapper)
    {
        case TONEMAPPER_ACES: color = tonemapAces(color); break;
        case TONEMAPPER_AGX:  color = tonemapAgX(color); break;
        default:              color = tonemapReinhard(color); break;
    }

    // Still linear light. The sRGB swapchain does the gamma when this is written.
    return float4(color, 1.0);
}
