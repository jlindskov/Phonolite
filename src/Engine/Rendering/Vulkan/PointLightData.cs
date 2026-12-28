using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// One point light as the shader reads it. Must match PointLight in shaders/include/mesh_data.slang field for field.
/// 28 bytes, with no padding.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PointLightData
{
    /// <summary>How many fit in a frame. Every pixel loops over all of them, so more also costs more.</summary>
    public const int MaxLights = 64;

    public float3 Position;   // offset 0, in world space
    public float Range;       // offset 12, above 0
    public float3 Color;      // offset 16, colour * intensity
}
