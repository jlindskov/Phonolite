// Draws a mesh whose vertices are read through a GPU pointer (vertex pulling, as in Crest).
// No vertex buffers are bound: the push constants carry the vertex buffer's address, and the shader
// indexes it with SV_VertexID. With an indexed draw, SV_VertexID is the value read from the index buffer.

// Must match Phonolite.Rendering.Vertex field for field. -fvk-use-scalar-layout (Shaders.targets) packs it
// like C#: float3 = 12 bytes, float2 = 8, so 44 bytes per vertex with no padding.
struct Vertex
{
    float3 position;
    float3 normal; 
    float3 color;
    float2 uv; 
};

// The same for every draw in a frame. Must match SceneData in C#.
struct SceneData
{
    float4x4 viewProjection;   // offset 0
    float3   cameraPosition;   // offset 64, in world space
};

// Different for every draw. Must match MeshPushConstants in C#: a GPU pointer is a ulong (VkDeviceAddress) there.
// The C# struct is 88 bytes.
struct PushConstants
{
    Vertex*    vertices;       // offset 0
    SceneData* scene;          // offset 8
    float4x4   model;          // offset 16: places the mesh in the world
    int        textureIndex;   // offset 80: slot in textures[]
};

// Every texture there is: VulkanBindlessTextures' array. A texture's slot number is its index here.
[[vk::binding(0, 0)]] Sampler2D textures[];

[[vk::push_constant]] PushConstants pc;

struct VSOutput
{
    float4 position : SV_Position;
    float3 normal    : NORMAL; 
    float3 color    : COLOR;
    float2 uv       : UV;
};

[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    Vertex v = pc.vertices[vertexIndex];

    VSOutput output;
    float4 worldPosition = mul(pc.model, float4(v.position, 1.0));
    output.position = mul(pc.scene.viewProjection, worldPosition);
    output.normal      = v.normal; 
    output.color    = v.color;
    output.uv       = v.uv; 
    
    return output;
}

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    float3 normal = normalize(input.normal);
    //return textures[pc.textureIndex].Sample(input.uv);
    //return float4(input.uv, 0.0, 1.0);
    //return float4(input.color, 1.0);
    
    // Shows the normal as a colour: a direction goes from -1 to 1, a colour from 0 to 1.
    return float4(normal * 0.5 + 0.5, 1.0);
}
