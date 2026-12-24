using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Per-draw data pushed straight into the command buffer. Must match PushConstants in shaders/mesh.slang:
/// a Slang pointer (Vertex*) is a ulong here. 88 bytes (84, rounded up to a multiple of the ulong's 8); Vulkan guarantees at least 128.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MeshPushConstants
{
    public ulong Vertices;   // offset 0: VkDeviceAddress.Value of the vertex buffer
    public ulong Scene;      // offset 8: VkDeviceAddress.Value of the frame's scene buffer
    public float4x4 Model;   // offset 16: places the mesh in the world
    public int TextureIndex; // offset 80: slot in the bindless array
}  