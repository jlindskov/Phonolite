using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// What every draw in a frame shares, written once per frame by BeginScene. Must match SceneData in
/// shaders/include/mesh_data.slang field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SceneData
{
    public float4x4 ViewProjection;   // offset 0
    public float3 CameraPosition;     // offset 64, in world space
    public float3 LightDirection;     // offset 76, the way the light travels, length 1
    public float3 LightColor;         // offset 88, colour * intensity
    public float3 Ambient;            // offset 100
    public DebugView DebugView;       // offset 112, an enum is an int
    public float4x4 LightViewProjection;   // offset 116, from the world to the shadow map
    public int ShadowMapIndex;        // offset 180, the shadow map's slot in the bindless array
    public float ShadowBias;          // offset 184, towards the light, in world units
    public float ShadowNormalBias;    // offset 188, away from the surface, in world units
    public int SoftShadows;           // offset 192, 1 = on. Not a bool: that's 1 byte in C#, but 4 in the shader
    public int PointLightCount;       // offset 196, how many of PointLights are in use
    public ulong PointLights;         // offset 200, a GPU pointer to this frame's PointLightData. Must be on a multiple of 8
}