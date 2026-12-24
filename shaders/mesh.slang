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
    float  metallic;       // offset 16: 0 = not a metal, 1 = metal
    float  roughness;      // offset 20: 0 = smooth, 1 = rough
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
    float3 worldPosition : WORLDPOS;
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
    output.worldPosition = worldPosition.xyz;
    // 0.0, not 1.0: a direction has no position, so only the rotation counts. Correct while objects are scaled
    // evenly on all axes.
    output.normal   = mul(pc.model, float4(v.normal, 0.0)).xyz;
    output.color    = v.color;
    output.uv       = v.uv; 
    
    return output;
}

static const float PI = 3.14159265359;

// The three parts of a highlight, ported from Crest (the usual Cook-Torrance / GGX model).

// How many of the surface's tiny bumps point exactly halfway between the light and the camera, and so reflect the
// light at you. Smooth: nearly all in one spot (small, bright highlight). Rough: spread out (wide, dim).
float DistributionGGX(float ndoth, float roughness)
{
    float a = roughness * roughness;
    float a2 = a * a;
    float d = ndoth * ndoth * (a2 - 1.0) + 1.0;
    // No minimum here (Crest had 1e-7, which dimmed highlights below a roughness of about 0.1). It can't divide by
    // zero, because fragmentMain keeps the roughness above 0.
    return a2 / (PI * d * d);
}

// How much the bumps block each other's light: once on the way in, once on the way out.
float GeometrySchlickGGX(float cosAngle, float roughness)
{
    float r = roughness + 1.0;
    float k = (r * r) / 8.0;
    return cosAngle / (cosAngle * (1.0 - k) + k);
}

// How much is reflected at this angle. Everything gets closer to a mirror when seen from the side.
float3 FresnelSchlick(float cosAngle, float3 f0)
{
    return f0 + (1.0 - f0) * pow(saturate(1.0 - cosAngle), 5.0);
}

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    Material material = pc.materials[pc.materialIndex];
    float3 baseColor = material.baseColor.rgb * textures[material.textureIndex].Sample(input.uv).rgb * input.color;
    float metallic = saturate(material.metallic);
    // At 0 the highlight is infinitely small and bright, which can't be drawn.
    float roughness = clamp(material.roughness, 0.045, 1.0);

    // Blending between vertices makes normals slightly too short, so make the length 1 again.
    float3 normal = normalize(input.normal);
    float3 toLight = -pc.scene.lightDirection;
    float3 toCamera = normalize(pc.scene.cameraPosition - input.worldPosition);
    float3 halfway = normalize(toLight + toCamera);   // a mirror facing this way sends the light to the camera

    // saturate clamps to 0-1, so surfaces facing away don't get negative light.
    float ndotl = saturate(dot(normal, toLight));
    float ndotv = saturate(dot(normal, toCamera));

    // What's reflected head-on: 4% for everything that isn't metal, and the metal's own colour for metals.
    float3 f0 = lerp(float3(0.04), baseColor, metallic);

    float  distribution = DistributionGGX(saturate(dot(normal, halfway)), roughness);
    float  geometry = GeometrySchlickGGX(ndotv, roughness) * GeometrySchlickGGX(ndotl, roughness);
    float3 fresnel = FresnelSchlick(saturate(dot(halfway, toCamera)), f0);

    float3 specular = distribution * geometry * fresnel / max(4.0 * ndotv * ndotl, 1e-4);
    // Light that wasn't reflected goes into the surface and comes out coloured. Metals swallow it instead.
    float3 diffuse = (1.0 - fresnel) * (1.0 - metallic) * baseColor / PI;

    float3 color = (diffuse + specular) * pc.scene.lightColor * ndotl;
    color += baseColor * pc.scene.ambient;   // a stand-in for light from the surroundings

    // Tonemapping (Reinhard): squeezes any brightness into 0-1, so highlights roll off instead of clipping.
    // Moves to its own pass with HDR, in the lighting stage. The sRGB swapchain does the gamma.
    color = color / (color + 1.0);

    return float4(color, 1.0);

    // Other views, for debugging:
    //return float4(normal * 0.5 + 0.5, 1.0);
    //return float4(input.uv, 0.0, 1.0);
    //return float4(baseColor, 1.0);
}
