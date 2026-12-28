// The data every shader that draws meshes needs: the structs that match C#, and the bindings.
// Not compiled on its own: mesh_common.slang and shadow.slang include it.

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

// A lamp: it shines in all directions from one point. Must match PointLightData in C#: 28 bytes.
struct PointLight
{
    float3 position;   // offset 0, in world space
    float  range;      // offset 12: no light from here on
    float3 color;      // offset 16, colour * intensity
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
    float4x4 lightViewProjection;   // offset 116, from the world to the shadow map
    int      shadowMapIndex;   // offset 180, the shadow map's slot in textures[]
    float    shadowBias;       // offset 184, towards the light, in world units
    float    shadowNormalBias; // offset 188, away from the surface, in world units
    int      softShadows;      // offset 192, 1 = on
    int      pointLightCount;  // offset 196, how many of pointLights are in use
    PointLight* pointLights;   // offset 200
};

// How a surface looks. Must match MaterialData in C#: 52 bytes.
struct Material
{
    float4 baseColor;      // offset 0
    float  metallic;       // offset 16: 0 = not a metal, 1 = metal
    float  roughness;      // offset 20: 0 = smooth, 1 = rough
    int    textureIndex;   // offset 24: slot in textures[]
    int    roughnessMetallicIndex;   // offset 28: slot in textures[], roughness in green and metallic in blue
    int    normalIndex;    // offset 32: slot in textures[], a direction as red, green and blue
    float3 emissive;       // offset 36: light the surface gives off by itself, can be brighter than 1
    int    emissiveIndex;  // offset 48: slot in textures[], multiplied with emissive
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
