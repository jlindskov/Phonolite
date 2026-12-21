// Draws a mesh whose vertices are read through a GPU pointer (vertex pulling, as in Crest).
// No vertex buffers are bound: the push constants carry the vertex buffer's address, and the shader
// indexes it with SV_VertexID. With an indexed draw, SV_VertexID is the value read from the index buffer.

// Must match Phonolite.Rendering.Vertex field for field. -fvk-use-scalar-layout (Shaders.targets) packs it
// like C#: float3 = 12 bytes, so 24 bytes per vertex with no padding.
struct Vertex
{
    float3 position;
    float3 color;
};

// Must match MeshPushConstants in C#: a GPU pointer is a ulong (VkDeviceAddress) there. 16 bytes.
struct PushConstants
{
    Vertex* vertices;   // offset 0
    float2  offset;     // offset 8: added to the position, in clip space for now (a camera comes in 2.3)
};

[[vk::push_constant]] PushConstants pc;

struct VSOutput
{
    float4 position : SV_Position;
    float3 color    : COLOR;
};

[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    Vertex v = pc.vertices[vertexIndex];

    VSOutput output;
    output.position = float4(v.position.xy + pc.offset, v.position.z, 1.0);
    output.color    = v.color;
    return output;
}

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    return float4(input.color, 1.0);
}
