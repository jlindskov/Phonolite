using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// What every draw in a frame shares, written once per frame by BeginScene. Must match SceneData in
/// shaders/include/mesh_common.slang field for field.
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
}