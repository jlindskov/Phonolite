using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// What every draw in a frame shares, written once per frame by BeginScene. Must match SceneData in
/// shaders/mesh.slang field for field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SceneData
{
    public float4x4 ViewProjection;   // offset 0
    public float3 CameraPosition;     // offset 64, in world space
}