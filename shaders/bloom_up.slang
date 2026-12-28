// Bloom, on the way back up: draws a texture at twice its size, softly blurred. The pipeline adds the result to what's
// already there, so the wide glow of the small textures ends up on top of the tighter glow of the larger ones.

#include "include/fullscreen.slang"

// Must match what C# pushes: 4 bytes.
struct PushConstants
{
    int sourceTextureIndex;   // offset 0: the smaller texture's slot in textures[]. Its sampler must be Linear and Clamp.
};

// The same array as in mesh_common.slang.
[[vk::binding(0, 0)]] Sampler2D textures[];

[[vk::push_constant]] PushConstants pc;

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    float2 size;
    textures[pc.sourceTextureIndex].GetDimensions(size.x, size.y);
    float2 pixelSize = 1.0 / size;   // one pixel of the smaller texture, in UVs

    // 3 x 3 reads, like the soft shadows, but the middle counts more: 1 2 1, 2 4 2, 1 2 1. Without that, stretching the
    // texture would show its pixels as squares.
    float3 color = 0.0;
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float weight = (2 - abs(x)) * (2 - abs(y));
            color += weight * textures[pc.sourceTextureIndex].SampleLevel(input.uv + float2(x, y) * pixelSize, 0.0).rgb;
        }
    }
    // The weights add up to 16. Alpha must be 1: the blending multiplies the old colour by the old alpha.
    return float4(color / 16.0, 1.0);
}
