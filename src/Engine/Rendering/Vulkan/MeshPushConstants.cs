using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Per-draw data pushed straight into the command buffer. Must match PushConstants in shaders/mesh.slang:
/// a Slang pointer (Vertex*) is a ulong here. 80 bytes (76, rounded up to a multiple of the ulong's 8); Vulkan guarantees at least 128.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MeshPushConstants
{
    public ulong Vertices;   // offset 0: VkDeviceAddress.Value of the vertex buffer
    public float4x4 Mvp;     // offset 8: model * view * projection
    public int TextureIndex; // offset 72: slot in the bindless array
}  