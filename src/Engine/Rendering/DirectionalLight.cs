using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// A light like the sun: it has a direction but no position, so it shines the same way everywhere.
/// Passed to IRenderContext.BeginScene. In the world, it's a DirectionalLightComponent, which makes one of these.
/// </summary>
public struct DirectionalLight
{
    public DirectionalLight() { }

    /// <summary>The way the light travels, in world space. Any length works.</summary>
    public float3 Direction = new float3(-0.5f, -1f, -0.3f);
    public float3 Color = new float3(1f, 1f, 1f);

    /// <summary>About 3 (pi) lights a white surface fully, because the shader spreads diffuse light over all
    /// directions, which divides it by pi.</summary>
    public float Intensity = 3f;

    /// <summary>Light that reaches every surface, so the side facing away isn't pure black.</summary>
    public float3 Ambient = new float3(0.1f, 0.1f, 0.1f);
}