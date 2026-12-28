using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// How a surface looks. Give it to IRenderer.CreateMaterial, and draw with the handle you get back. The renderer copies
/// the values, so after changing one, call IRenderer.UpdateMaterial.
/// </summary>
public sealed class Material
{
    /// <summary>Lit reacts to the light. Unlit shows the exact colour, and ignores Metallic, Roughness and the glow.</summary>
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

    /// <summary>The colour of the light the surface gives off by itself, also in the dark. EmissiveStrength says how much.</summary>
    public float3 EmissiveColor = new float3(1f, 1f, 1f);

    /// <summary>
    /// 0 = doesn't glow. Above 1 it's brighter than a white surface in the sun, and the bloom puts a glow around it. It
    /// only looks bright: it doesn't light up anything around it.
    /// </summary>
    public float EmissiveStrength = 0f;

    /// <summary>Multiplied with EmissiveColor, so it says where the surface glows: black = nowhere, white = fully.</summary>
    public TextureHandle EmissiveTexture = TextureHandle.White;
}