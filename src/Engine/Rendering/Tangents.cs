using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>Makes tangents for vertices that have none (see Vertex.Tangent).</summary>
internal static class Tangents
{
    /// <summary>
    /// Some direction along the surface. It doesn't follow the picture, so a normal map would tilt the wrong way, but
    /// it's safe: a zero tangent, or one along the normal, would turn into NaN (not a number) in the shader.
    /// </summary>
    public static float4 Placeholder(float3 normal)
    {
        // The cross product is at a right angle to both. It only fails if they point the same way, so then use X.
        var other = MathF.Abs(normal.Y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
        return new float4(float3.NormalizeOrZero(float3.Cross(other, normal)), 1f);
    }
}
