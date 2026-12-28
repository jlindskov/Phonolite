using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// One material as the shader reads it. Must match Material in shaders/include/mesh_common.slang field for field. 52 bytes: every
/// field is 4 bytes or made of 4-byte floats, so there's no padding, also not between materials in the array.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MaterialData
{
    public float4 BaseColor;   // offset 0
    public float Metallic;     // offset 16
    public float Roughness;    // offset 20
    public int TextureIndex;   // offset 24: slot in the bindless array
    public int RoughnessMetallicIndex;   // offset 28: also a slot
    public int NormalIndex;   // offset 32: also a slot
    public float3 Emissive;   // offset 36: colour times strength
    public int EmissiveIndex;   // offset 48: also a slot
}