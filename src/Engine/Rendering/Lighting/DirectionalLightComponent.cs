using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Rendering;

/// <summary>
/// A sun in the world. It shines along its own -Z, the same way a camera looks. Only how it's turned matters,
/// not where it is.
/// </summary>
public sealed class DirectionalLightComponent : SpatialComponent
{
    public float3 Color = new(1f, 1f, 1f);

    /// <summary>See DirectionalLight.Intensity: about 3 lights a white surface fully.</summary>
    public float Intensity = 3f;

    /// <summary>Light that reaches every surface, so the side facing away isn't pure black.</summary>
    public float3 Ambient = new(0.1f, 0.1f, 0.1f);

    /// <summary>See DirectionalLight.ShadowBias: too little gives stripes, too much and shadows come loose.</summary>
    public float ShadowBias = 0.005f;

    /// <summary>See DirectionalLight.ShadowNormalBias.</summary>
    public float ShadowNormalBias = 0.02f;

    /// <summary>See DirectionalLight.SoftShadows.</summary>
    public bool SoftShadows = true;

    public DirectionalLight GetLight() => new()
    {
        Direction = WorldForward,
        Color = Color,
        Intensity = Intensity,
        Ambient = Ambient,
        ShadowBias = ShadowBias,
        ShadowNormalBias = ShadowNormalBias,
        SoftShadows = SoftShadows,
    };
}
