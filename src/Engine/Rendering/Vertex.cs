using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// One mesh vertex, as game code builds it and as the shader reads it (mesh_common.slang's Vertex).
/// The two layouts must match byte for byte: Sequential keeps the fields in this order with C-style packing,
/// and Slang's -fvk-use-scalar-layout (Shaders.targets) packs the same way. 44 bytes: no padding anywhere.
/// Change a field here and change it in the shader too, or the mesh turns into garbage with no error.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct Vertex(float3 position, float3 normal ,float3 color, float2 uv)
{
    public float3 Position = position;  // offset 0
    public float3 Normal = normal;      // offset 12
    public float3 Color = color;        // offset 24
    public float2 UV = uv;              // offset 36
}
