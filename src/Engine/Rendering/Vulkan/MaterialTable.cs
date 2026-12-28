using System.Diagnostics;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Every material, in the form the shader reads. A MaterialHandle's Id is the index here. The render context copies
/// the used part to the GPU at the end of each frame.
/// </summary>
internal sealed class MaterialTable
{
    public const int MaxMaterials = 1024;

    private readonly MaterialData[] _data = new MaterialData[MaxMaterials];
    private readonly MaterialShader[] _shaderData = new MaterialShader[MaxMaterials];
    private int _count;

    /// <summary>The used part of the table. A view, not a copy.</summary>
    public ReadOnlySpan<MaterialData> GetData() => _data.AsSpan(0, _count);

    public bool Contains(MaterialHandle handle) => handle.Id >= 0 && handle.Id < _count;

    public MaterialHandle Add(Material material)
    {
        Debug.Assert(_count < MaxMaterials, "Material limit reached");
        var handle = new MaterialHandle(_count++);   // counted first, because Update only accepts known handles
        Update(handle, material);
        return handle;
    }

    public MaterialShader GetShader(MaterialHandle handle)
    {
        return _shaderData[handle.Id];
    }

    public void Update(MaterialHandle handle, Material material)
    {
        Debug.Assert(Contains(handle), "Update with an unknown MaterialHandle");
        _data[handle.Id] = new MaterialData
        {
            BaseColor = material.BaseColor,
            Metallic = material.Metallic,
            Roughness = material.Roughness,
            TextureIndex = material.BaseTexture.Id,
            RoughnessMetallicIndex = material.RoughnessMetallicTexture.Id,
            NormalIndex = material.NormalTexture.Id,
            Emissive = material.EmissiveColor * material.EmissiveStrength,
            EmissiveIndex = material.EmissiveTexture.Id,
        };
        
        _shaderData[handle.Id] =  material.Shader;
    }
}
