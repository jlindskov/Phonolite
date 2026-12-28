using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>How a camera sees, without where it is. Use "new CameraLens()", never "default", or every value is 0.</summary>
public struct CameraLens
{
    /// <summary>How much it sees from top to bottom, in radians.</summary>
    public float FieldOfView = MathF.PI / 4f;   // 45 degrees
    public float Near = 0.1f;
    public float Far = 1000f;

    /// <summary>
    /// How bright the picture is, in stops: 0 = unchanged, +1 = twice the light, -1 = half. Like a fader in dB, equal
    /// steps look about equally big.
    /// </summary>
    public float Exposure = 0f;

    /// <summary>
    /// How much bloom, the glow around bright things, is mixed into the picture: 0 = none, 1 = only the bloom. Like the
    /// dry/wet knob on a reverb, a little is enough.
    /// </summary>
    public float Bloom = 0.04f;

    /// <summary>The curve that makes the picture fit the screen, after the exposure.</summary>
    public Tonemapper Tonemapper = Tonemapper.AgX;

    public CameraLens() { }

    /// <summary>
    /// Reversed depth: 1 at the near plane, 0 at the far plane. Perspective squeezes everything far away into a tiny
    /// range of depth values, and floats are most precise near 0, so that's where the far end goes.
    /// The renderer's depth clear and the pipeline's depth test have to match this.
    /// </summary>
    public readonly float4x4 GetProjection(float aspect)
    {
        var projection = float4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, Near, Far);

        // Only these two numbers decide the depth. BRUTAL refuses a near plane behind the far plane, so instead of
        // swapping the arguments, this writes what the formula gives with Near and Far swapped.
        projection.Z.Z = Near / (Far - Near);
        projection.W.Z = Near * Far / (Far - Near);
        return projection;
    }
}
