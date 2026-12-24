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
    float3   lightDirection;   // offset 76, the way the light travels, length 1
    float3   lightColor;       // offset 88, colour * intensity
    float3   ambient;          // offset 100, light that reaches every surface
};

// How a surface looks. Must match MaterialData in C#: 28 bytes.
struct Material
{
    float4 baseColor;      // offset 0
    float  metallic;       // offset 16, not used yet
    float  roughness;      // offset 20, not used yet
    int    textureIndex;   // offset 24: slot in textures[]
};

// Different for every draw. Must match MeshPushConstants in C#: a GPU pointer is a ulong (VkDeviceAddress) there.
// The C# struct is 96 bytes.
struct PushConstants
{
    Vertex*    vertices;       // offset 0
    SceneData* scene;          // offset 8
    Material*  materials;      // offset 16: every material there is
    float4x4   model;          // offset 24: places the mesh in the world
    int        materialIndex;  // offset 88: which one this draw uses
};

// Every texture there is: VulkanBindlessTextures' array. A texture's slot number is its index here.
[[vk::binding(0, 0)]] Sampler2D textures[];

[[vk::push_constant]] PushConstants pc;

struct VSOutput
{
    float4 position : SV_Position;
    float3 normal   : NORMAL;   // in world space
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
    // 0.0, not 1.0: a direction has no position, so only the rotation counts. Correct while objects are scaled
    // evenly on all axes.
    output.normal   = mul(pc.model, float4(v.normal, 0.0)).xyz;
    output.color    = v.color;
    output.uv       = v.uv; 
    
    return output;
}

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    Material material = pc.materials[pc.materialIndex];
    float3 baseColor = material.baseColor.rgb * textures[material.textureIndex].Sample(input.uv).rgb * input.color;

    // Blending between vertices makes normals slightly too short, so make the length 1 again.
    float3 normal = normalize(input.normal);
    float3 toLight = -pc.scene.lightDirection;

    // 1 facing the light, 0 side-on. saturate clamps to 0-1, so surfaces facing away don't get negative light.
    float facing = saturate(dot(normal, toLight));
    float3 light = pc.scene.ambient + pc.scene.lightColor * facing;

    return float4(baseColor * light, 1.0);

    // Other views, for debugging:
    //return float4(normal * 0.5 + 0.5, 1.0);
    //return float4(input.uv, 0.0, 1.0);
    //return float4(baseColor, 1.0);
}
