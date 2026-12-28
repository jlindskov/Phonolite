using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>Makes tangents for meshes that come without them (see Vertex.Tangent).</summary>
internal static class Tangents
{
    /// <summary>
    /// Fills in the tangent of every vertex, from its position, normal and UV. Where the UVs say nothing about a
    /// direction (e.g. a mesh without UVs), the vertex gets a placeholder.
    /// </summary>
    /// <param name="vertices">Changed in place.</param>
    /// <param name="indices">Three per triangle.</param>
    public static void Generate(Vertex[] vertices, uint[] indices)
    {
        // For each vertex, the sum of what its triangles say: which way U grows (right) and which way V grows (down).
        var rightSums = new float3[vertices.Length];
        var downSums = new float3[vertices.Length];

        for (int i = 0; i < indices.Length; i += 3)
        {
            uint a = indices[i], b = indices[i + 1], c = indices[i + 2];

            // The way from corner a to the other two, on the surface and in the picture.
            var edge1 = vertices[b].Position - vertices[a].Position;
            var edge2 = vertices[c].Position - vertices[a].Position;
            var uv1 = vertices[b].UV - vertices[a].UV;
            var uv2 = vertices[c].UV - vertices[a].UV;

            // Each edge is a bit of right and a bit of down: edge1 = right * uv1.X + down * uv1.Y, and the same for
            // edge2. Two equations with two unknowns, solved for right and down.
            float determinant = uv1.X * uv2.Y - uv2.X * uv1.Y;
            if (determinant == 0f)
                continue;   // the triangle is only a line or a point in the picture, so it has no direction
            var right = (edge1 * uv2.Y - edge2 * uv1.Y) / determinant;
            var down = (edge2 * uv1.X - edge1 * uv2.X) / determinant;

            rightSums[a] += right; rightSums[b] += right; rightSums[c] += right;
            downSums[a] += down; downSums[b] += down; downSums[c] += down;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            var normal = vertices[i].Normal;

            // Take out the part along the normal, so what's left lies along the surface.
            var right = rightSums[i] - normal * float3.Dot(rightSums[i], normal);
            float length = right.Length();

            // Nothing left, or not a number (from broken positions or UVs in a file). "length > x" is false for both.
            if (!(length > 1e-6f && float.IsFinite(length)))
            {
                vertices[i].Tangent = Placeholder(normal);
                continue;
            }
            var tangent = right / length;

            // The shader makes the picture's up with a cross product. It should point away from down. If it doesn't, the
            // picture is mirrored here, and -1 tells the shader to flip it.
            var up = float3.Cross(normal, tangent);
            vertices[i].Tangent = new float4(tangent, float3.Dot(up, downSums[i]) < 0f ? 1f : -1f);
        }
    }

    /// <summary>
    /// Some direction along the surface. It doesn't follow the picture, so a normal map would tilt the wrong way, but
    /// it's safe: a zero tangent, or one along the normal, would turn into NaN (not a number) in the shader.
    /// </summary>
    private static float4 Placeholder(float3 normal)
    {
        // The cross product is at a right angle to both. It only fails if they point the same way, so then use X.
        var other = MathF.Abs(normal.Y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
        return new float4(float3.NormalizeOrZero(float3.Cross(other, normal)), 1f);
    }
}
