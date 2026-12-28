using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// How a surface looks. Give it to IRenderer.CreateMaterial, and draw with the handle you get back. The renderer copies
/// the values, so after changing one, call IRenderer.UpdateMaterial.
/// </summary>
public sealed class Material
{
    /// <summary>Lit reacts to the light. Unlit shows the exact colour, and ignores Metallic and Roughness.</summary>
    public MaterialShader Shader = MaterialShader.Lit;

    /// <summary>Multiplied with the texture.</summary>
    public float4 BaseColor = new float4(1f, 1f, 1f, 1f);
    public TextureHandle BaseTexture = TextureHandle.White;

    public float Metallic = 0f;       // 0 = plastic, wood, stone; 1 = metal
    public float Roughness = 0.5f;    // 0 = mirror, 1 = chalk

    /// <summary>Multiplied with Roughness (its green) and Metallic (its blue), the way glTF packs them. Load it with
    /// TextureColorSpace.Linear, or the values will be wrong.</summary>
    public TextureHandle RoughnessMetallicTexture = TextureHandle.White;

    /// <summary>Small tilts per pixel, so a flat surface is lit as if it had bumps. Load it with TextureColorSpace.Linear.
    /// It needs a mesh with tangents that follow the picture.</summary>
    public TextureHandle NormalTexture = TextureHandle.FlatNormal;
}