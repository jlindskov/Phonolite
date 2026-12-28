// Bloom, on the way down: draws a texture at half its size, a little blurry. Run several times, each time on the result
// of the last one, it makes the small pictures the glow is built from.

#include "include/fullscreen.slang"

// Must match what C# pushes: 4 bytes.
struct PushConstants
{
    int sourceTextureIndex;   // offset 0: the larger texture's slot in textures[]. Its sampler must be Linear and Clamp.
};

// The same array as in mesh_common.slang.
[[vk::binding(0, 0)]] Sampler2D textures[];

[[vk::push_constant]] PushConstants pc;

// The image's 16-bit floats go up to about 65000, and anything above that is infinite. One infinite pixel would spread
// over the whole screen, so stop well below, with room to add all 5 levels together.
static const float MAX_BRIGHTNESS = 10000.0;

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    float2 size;
    textures[pc.sourceTextureIndex].GetDimensions(size.x, size.y);
    float2 pixelSize = 1.0 / size;   // one pixel of the larger texture, in UVs

    // The middle of our pixel is where four of the larger ones meet. One pixel further out diagonally is such a corner
    // too, and there the sampler averages the four around it. So 4 reads cover 4 x 4 pixels. Only averaging the 2 x 2
    // below us would be sharper, but then small bright things flicker when they move.
    float3 color = 0.0;
    for (int y = -1; y <= 1; y += 2)
    {
        for (int x = -1; x <= 1; x += 2)
        {
            float3 sample = textures[pc.sourceTextureIndex].SampleLevel(input.uv + float2(x, y) * pixelSize, 0.0).rgb;
            color += min(sample, MAX_BRIGHTNESS);
        }
    }
    // Alpha must be 1: on the way up, the blending multiplies this colour by it before adding to it.
    return float4(color / 4.0, 1.0);
}
