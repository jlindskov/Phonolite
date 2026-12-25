// Surfaces that react to the light: PBR with metallic and roughness.

#include "include/mesh_common.slang"

static const float PI = 3.14159265359;

// Must match DebugView in C#.
static const int DEBUG_VIEW_NORMALS = 1;
static const int DEBUG_VIEW_TANGENTS = 2;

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
    float3 baseColor = getBaseColor(material, input);

    Sampler2D roughnessMetallic = textures[material.roughnessMetallicIndex];
    float4 roughnessMetallicValue = roughnessMetallic.Sample(input.uv);
    float metallic = saturate(material.metallic * roughnessMetallicValue.b);
    // At 0 the highlight is infinitely small and bright, which can't be drawn.
    float roughness = clamp(material.roughness * roughnessMetallicValue.g, 0.045, 1.0);

    // Blending between vertices makes normals slightly too short, so make the length 1 again.
    float3 normal = normalize(input.normal);

    // The normal map: a small tilt per pixel. Colours go from 0 to 1 and directions from -1 to 1, so stretch it back.
    float3 tilt = textures[material.normalIndex].Sample(input.uv).rgb * 2.0 - 1.0;

    // Which way the picture's right and up point on this surface. Blending between vertices can bend the tangent towards
    // the normal, so take that part out again. w is -1 where the picture is mirrored, and then up is the other way.
    float3 tangent = normalize(input.tangent.xyz);
    tangent = normalize(tangent - normal * dot(tangent, normal));
    float3 bitangent = cross(normal, tangent) * input.tangent.w;

    // Go right by the red, up by the green and straight out by the blue. That's the new normal.
    normal = normalize(tangent * tilt.x + bitangent * tilt.y + normal * tilt.z);

    // A direction goes from -1 to 1 and a colour from 0 to 1, so halve it and move it up.
    if (pc.scene.debugView == DEBUG_VIEW_NORMALS)
        return float4(normal * 0.5 + 0.5, 1.0);
    if (pc.scene.debugView == DEBUG_VIEW_TANGENTS)
        return float4(normalize(input.tangent.xyz) * 0.5 + 0.5, 1.0);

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
    //return float4(input.uv, 0.0, 1.0);
    //return float4(baseColor, 1.0);
}
