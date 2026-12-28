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

    /// <summary>
    /// How far a point is moved towards the light before it's looked up in the shadow map, in world units. Too little and
    /// surfaces get stripes, because they shadow themselves. Too much and shadows come loose from their objects.
    /// </summary>
    public float ShadowBias = 0.005f;

    /// <summary>The same, but away from the surface. This helps most where the light hits at a low angle.</summary>
    public float ShadowNormalBias = 0.02f;

    /// <summary>Blurs the edges of the shadows a little (PCF). Without it you see the pixels of the shadow map.</summary>
    public bool SoftShadows = true;

    /// <summary>How wide and high the area with shadows is, in world units. Larger makes the shadows blockier.</summary>
    private const float ShadowAreaSize = 30f;

    /// <summary>How deep the area is, along the light. Things further towards the sun than half of this cast no shadow.</summary>
    private const float ShadowAreaDepth = 100f;

    /// <summary>
    /// The sun as a camera, for the shadow map: moves the world into a box that looks along the light. Everything outside
    /// the box is left out. Direction must have length 1.
    /// </summary>
    /// <param name="centre">The middle of the box, in the world.</param>
    /// <param name="mapSize">Pixels along each side of the shadow map.</param>
    public readonly float4x4 GetViewProjection(float3 centre, int mapSize)
    {
        // A sun has no position, so make one up: go back from the centre towards the light, until the centre is halfway.
        var position = centre - Direction * (ShadowAreaDepth / 2f);

        // "Up" only decides how the map is turned, but it can't point the same way as the light: then there's no telling
        // which way is right, and BRUTAL throws. So use another one when the sun is almost straight above or below.
        var up = MathF.Abs(Direction.Y) > 0.99f ? float3.UnitZ : float3.UnitY;
        var view = float4x4.CreateLookTo(position, Direction, up);

        // The last row of the view says how far the world is moved along the map's right (X) and up (Y). Only move it in
        // whole pixels of the map, like snapping to a grid. Otherwise the pixels slide over the world when the centre
        // moves, and the edges of the shadows crawl.
        float pixelSize = ShadowAreaSize / mapSize;
        view.W.X = MathF.Round(view.W.X / pixelSize) * pixelSize;
        view.W.Y = MathF.Round(view.W.Y / pixelSize) * pixelSize;

        // Far and near are swapped on purpose: reversed depth, as in CameraLens.
        return view * float4x4.CreateOrthographic(ShadowAreaSize, ShadowAreaSize, ShadowAreaDepth, 0f);
    }
}
