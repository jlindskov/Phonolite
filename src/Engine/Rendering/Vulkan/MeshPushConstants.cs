using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Per-draw data pushed straight into the command buffer. Must match PushConstants in shaders/mesh.slang:
/// a Slang pointer (Vertex*) is a ulong here. 16 bytes; Vulkan guarantees at least 128.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MeshPushConstants
{
    public ulong Vertices;   // offset 0: VkDeviceAddress.Value of the vertex buffer
    public float2 Offset;    // offset 8: where to draw (clip space, for now)
}  