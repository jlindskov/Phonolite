// What every mesh shader shares: the structs that match C#, the bindings, and the vertex shader.
// Not compiled on its own: lit.slang and unlit.slang include it.
//
// Draws a mesh whose vertices are read through a GPU pointer (vertex pulling, as in Crest).
// No vertex buffers are bound: the push constants carry the vertex buffer's address, and the shader
// indexes it with SV_VertexID. With an indexed draw, SV_VertexID is the value read from the index buffer.

// Must match Phonolite.Rendering.Vertex field for field. -fvk-use-scalar-layout (Shaders.targets) packs it
// like C#: float3 = 12 bytes, float2 = 8, float4 = 16, so 60 bytes per vertex with no padding.
struct Vertex
{
    float3 position;
    float3 normal; 
    float3 color;
    float2 uv; 
    float4 tangent;   // offset 44: xyz = the picture's right along the surface, w = -1 where the picture is mirrored
};

// The same for every draw in a frame. Must match SceneData in C#.
struct SceneData
{
    float4x4 viewProjection;   // offset 0
    float3   cameraPosition;   // offset 64, in world space
    float3   lightDirection;   // offset 76, the way the light travels, length 1
    float3   lightColor;       // offset 88, colour * intensity
    float3   ambient;          // offset 100, light that reaches every surface
    int      debugView;        // offset 112, a DebugView: 0 = the normal picture
};

// How a surface looks. Must match MaterialData in C#: 36 bytes.
struct Material
{
    float4 baseColor;      // offset 0
    float  metallic;       // offset 16: 0 = not a metal, 1 = metal
    float  roughness;      // offset 20: 0 = smooth, 1 = rough
    int    textureIndex;   // offset 24: slot in textures[]
    int    roughnessMetallicIndex;   // offset 28: slot in textures[], roughness in green and metallic in blue
    int    normalIndex;    // offset 32: slot in textures[], a direction as red, green and blue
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
    float3 worldPosition : WORLDPOS;
    float3 normal   : NORMAL;   // in world space
    float3 color    : COLOR;
    float2 uv       : UV;
    float4 tangent  : TANGENT;  // xyz in world space, w = the vertex's sign, flipped on mirrored shapes
};

// -1 when the matrix mirrors the shape (e.g. a scale of -1 on one axis), otherwise 1. (The sign of its determinant.)
// Cross products follow the right-hand rule, and in a mirror a right hand becomes a left one: they come out backwards.
float getMirrorSign(float3x3 model)
{
    return sign(dot(model[0], cross(model[1], model[2])));
}

// Turns a normal from the mesh's space to world space. Multiplying by the model matrix would squash the normal along
// with the shape, but on a flattened shape it has to point more upwards, not less. A normal only has to stay at a right
// angle to the surface, and that's what a cross product gives. The length isn't 1 afterwards: lit.slang fixes that.
// (This is the inverse transpose of the matrix, times a number.)
float3 transformNormal(float3x3 model, float3 normal)
{
    float3x3 normalMatrix = float3x3(
        cross(model[1], model[2]),
        cross(model[2], model[0]),
        cross(model[0], model[1]));

    // On a mirrored shape the normal would point inwards, so flip it.
    return mul(normalMatrix, normal) * getMirrorSign(model);
}

[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    Vertex v = pc.vertices[vertexIndex];

    VSOutput output;
    float4 worldPosition = mul(pc.model, float4(v.position, 1.0));
    output.position = mul(pc.scene.viewProjection, worldPosition);
    output.worldPosition = worldPosition.xyz;
    output.normal   = transformNormal((float3x3)pc.model, v.normal);   // float3x3: a direction has no position
    output.color    = v.color;
    output.uv       = v.uv; 
    // Not transformNormal: a tangent lies in the surface, so it stretches along with the shape like any edge of it.
    // The sign corrects the cross product that lit.slang makes the bitangent with.
    output.tangent  = float4(mul((float3x3)pc.model, v.tangent.xyz), v.tangent.w * getMirrorSign((float3x3)pc.model));
    
    return output;
}

// The surface's own colour, before any light.
float3 getBaseColor(Material material, VSOutput input)
{
    return material.baseColor.rgb * textures[material.textureIndex].Sample(input.uv).rgb * input.color;
}
