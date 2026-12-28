// Draws the scene as the sun sees it, for the shadow map. Only the depth is kept, so there are no colours.

#include "include/mesh_data.slang"

struct VSOutput
{
    float4 position : SV_Position;
};

[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    float4 worldPosition = mul(pc.model, float4(pc.vertices[vertexIndex].position, 1.0));

    VSOutput output;
    output.position = mul(pc.scene.lightViewProjection, worldPosition);
    return output;
}

// Empty on purpose: the GPU writes the depth by itself. Every .slang file needs one (see Shaders.targets), and leaves
// with holes in their texture will need it later, to skip the pixels in the holes.
[shader("fragment")]
void fragmentMain(VSOutput input)
{
}
