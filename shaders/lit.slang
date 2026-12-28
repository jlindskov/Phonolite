// Surfaces that react to the light: PBR with metallic and roughness.

#include "include/mesh_common.slang"

static const float PI = 3.14159265359;

// Must match DebugView in C#.
static const int DEBUG_VIEW_NORMALS = 1;
static const int DEBUG_VIEW_TANGENTS = 2;
static const int DEBUG_VIEW_SHADOW_MAP = 3;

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

// What a light needs to know about the point it shines on.
struct Surface
{
    float3 baseColor;
    float  metallic;
    float  roughness;
    float3 normal;     // with the normal map
    float3 toCamera;   // direction from the point to the camera
};

// The light one lamp sends from this point to the camera. The same for every kind of light: they only differ in where
// the light comes from and how much of it arrives.
float3 getLight(Surface surface, float3 toLight, float3 lightColor)
{
    float3 halfway = normalize(toLight + surface.toCamera);   // a mirror facing this way sends the light to the camera

    // saturate clamps to 0-1, so surfaces facing away don't get negative light.
    float ndotl = saturate(dot(surface.normal, toLight));
    float ndotv = saturate(dot(surface.normal, surface.toCamera));

    // What's reflected head-on: 4% for everything that isn't metal, and the metal's own colour for metals.
    float3 f0 = lerp(float3(0.04), surface.baseColor, surface.metallic);

    float  distribution = DistributionGGX(saturate(dot(surface.normal, halfway)), surface.roughness);
    float  geometry = GeometrySchlickGGX(ndotv, surface.roughness) * GeometrySchlickGGX(ndotl, surface.roughness);
    float3 fresnel = FresnelSchlick(saturate(dot(halfway, surface.toCamera)), f0);

    float3 specular = distribution * geometry * fresnel / max(4.0 * ndotv * ndotl, 1e-4);
    // Light that wasn't reflected goes into the surface and comes out coloured. Metals swallow it instead.
    float3 diffuse = (1.0 - fresnel) * (1.0 - surface.metallic) * surface.baseColor / PI;

    return (diffuse + specular) * lightColor * ndotl;
}

// The light one lamp sends from this point to the camera.
float3 getPointLight(Surface surface, float3 worldPosition, PointLight light)
{
    float3 offset = light.position - worldPosition;
    float distanceSquared = dot(offset, offset);

    // The light spreads out over a larger area the further it gets: twice as far away is a quarter of the light. That's
    // the inverse square law, the same as for sound. The minimum stops it from becoming endless right at the lamp.
    float fade = 1.0 / max(distanceSquared, 0.01);

    // By itself that never reaches 0. So multiply it with a curve that stays close to 1 and then drops smoothly to
    // exactly 0 at the range.
    float distanceInRange = distanceSquared / (light.range * light.range);   // 0 = at the lamp, 1 = at its range
    float window = saturate(1.0 - distanceInRange * distanceInRange);
    fade *= window * window;

    // Not normalize: that divides by zero when the point is exactly at the lamp.
    float3 toLight = offset / sqrt(max(distanceSquared, 1e-8));
    return getLight(surface, toLight, light.color * fade);
}

// Where a point in the world is in the shadow map: xy = the place in the picture, from 0 to 1, and z = how close it is
// to the sun (1 = close, 0 = far). Outside 0 to 1, it isn't on the map.
float3 getShadowPosition(float3 worldPosition)
{
    // No divide by w, as a camera needs: the sun's rays are parallel, so w is always 1.
    float3 position = mul(pc.scene.lightViewProjection, float4(worldPosition, 1.0)).xyz;
    return float3(position.xy * 0.5 + 0.5, position.z);   // xy goes from -1 to 1, and a picture from 0 to 1
}

bool isOnShadowMap(float3 shadowPosition)
{
    return all(shadowPosition >= 0.0) && all(shadowPosition <= 1.0);
}

// How close to the sun the first thing its light hits is, at this place in the map.
float readShadowMap(float2 uv)
{
    // SampleLevel: always the full-size picture. The map has no smaller copies.
    return textures[pc.scene.shadowMapIndex].SampleLevel(uv, 0.0).r;
}

// 1 if the sun reaches a point this close to it, 0 if the map has something closer at this place. Closer is larger
// (reversed depth).
float compareWithShadowMap(float2 uv, float depth)
{
    return readShadowMap(uv) > depth ? 0.0 : 1.0;
}

// How much of the sun's light gets here: 1 = all of it, 0 = something is in the way.
// The normal is the surface's own, without the normal map: the shadow map only knows the real shape.
float getShadow(float3 worldPosition, float3 surfaceNormal)
{
    // A pixel of the map covers a small patch of the surface, but holds only one depth. So parts of the patch seem to be
    // behind themselves, which gives stripes (shadow acne). Moving the point off the surface first prevents that.
    float3 toLight = -pc.scene.lightDirection;
    float3 position = worldPosition + toLight * pc.scene.shadowBias + surfaceNormal * pc.scene.shadowNormalBias;

    float3 shadowPosition = getShadowPosition(position);
    if (!isOnShadowMap(shadowPosition))
        return 1.0;   // the map doesn't know, so assume there's nothing in the way

    if (pc.scene.softShadows == 0)
        return compareWithShadowMap(shadowPosition.xy, shadowPosition.z);

    // PCF: ask the 3 x 3 pixels of the map around this point, and average the answers. Averaging the depths instead would
    // give a depth where there's nothing at all.
    float width, height;
    textures[pc.scene.shadowMapIndex].GetDimensions(width, height);
    float2 pixelSize = 1.0 / float2(width, height);

    float lit = 0.0;
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float2 offset = float2(x, y) * pixelSize;
            lit += compareWithShadowMap(shadowPosition.xy + offset, shadowPosition.z);
        }
    }
    return lit / 9.0;
}

// What the sun sees at this place, as a shade of grey.
float3 showShadowMap(float3 worldPosition)
{
    float3 shadowPosition = getShadowPosition(worldPosition);
    if (!isOnShadowMap(shadowPosition))
        return float3(1.0, 0.0, 0.0);

    float depth = readShadowMap(shadowPosition.xy);
    // The box is 100 units deep, but the scene only fills a little of it. Show the middle 20, or it's all the same grey.
    return float3(saturate((depth - 0.5) * 5.0 + 0.5));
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
    if (pc.scene.debugView == DEBUG_VIEW_SHADOW_MAP)
        return float4(showShadowMap(input.worldPosition), 1.0);

    Surface surface;
    surface.baseColor = baseColor;
    surface.metallic = metallic;
    surface.roughness = roughness;
    surface.normal = normal;
    surface.toCamera = normalize(pc.scene.cameraPosition - input.worldPosition);

    // Only the sun is blocked. The ambient light below comes from all around, so it still gets there.
    float3 color = getLight(surface, -pc.scene.lightDirection, pc.scene.lightColor);
    color *= getShadow(input.worldPosition, normalize(input.normal));
    // The lamps add up. They have no shadow maps, so their light goes through things.
    for (int i = 0; i < pc.scene.pointLightCount; i++)
        color += getPointLight(surface, input.worldPosition, pc.scene.pointLights[i]);
    color += baseColor * pc.scene.ambient;   // a stand-in for light from the surroundings
    // Its own light, so the sun and the shadows don't matter. The texture says which parts of the surface glow.
    color += material.emissive * textures[material.emissiveIndex].Sample(input.uv).rgb;

    // Can be brighter than 1. tonemap.slang makes it fit the screen.
    return float4(color, 1.0);

    // Other views, for debugging:
    //return float4(input.uv, 0.0, 1.0);
    //return float4(baseColor, 1.0);
}
