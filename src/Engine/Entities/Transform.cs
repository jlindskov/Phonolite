using Brutal.Numerics;

namespace Phonolite.Entities;

/// <summary>
/// A place, a rotation and a size. "new Transform()" does nothing to what it's used on. Don't use "default": C# then
/// skips the constructor, and the scale is 0.
/// </summary>
public struct Transform
{
    public float3 Position;
    public floatQuat Rotation;
    /// <summary>1 is the normal size. A negative number mirrors that axis.</summary>
    public float3 Scale;

    public Transform()
    {
        Position = float3.Zero;
        Rotation = floatQuat.Identity;
        Scale = new float3(1f, 1f, 1f);
    }

    /// <summary>
    /// Scale first, then rotate, then move: the same order as in GltfImporter. The same as multiplying a scale, a rotation
    /// and a translation matrix, but written out, because most numbers in those are 0 or 1.
    /// </summary>
    public readonly float4x4 ToMatrix()
    {
        // The first three rows are where the X, Y and Z axes point, so scaling an axis is scaling its row.
        var matrix = float4x4.CreateFromQuaternion(Rotation);
        matrix.X *= Scale.X;
        matrix.Y *= Scale.Y;
        matrix.Z *= Scale.Z;
        matrix.W = new float4(Position, 1f);   // the last row is the place
        return matrix;
    }

    /// <summary>
    /// Splits a matrix into its parts. A skewed one (made by turning something inside an unevenly scaled parent) has no
    /// exact answer, so that gives the closest one without the skew.
    /// </summary>
    internal static Transform FromMatrix(float4x4 matrix)
    {
        var result = new Transform();
        if (!float4x4.Decompose(matrix, out result.Scale, out result.Rotation, out result.Position))
            float4x4.Decompose(RemoveSkew(matrix), out result.Scale, out result.Rotation, out result.Position);
        return result;
    }

    // The first three rows are where the X, Y and Z axes end up. Turns Y and Z so all three are at right angles again.
    private static float4x4 RemoveSkew(float4x4 matrix)
    {
        var x = new float3(matrix.M11, matrix.M12, matrix.M13);
        var y = new float3(matrix.M21, matrix.M22, matrix.M23);
        var z = new float3(matrix.M31, matrix.M32, matrix.M33);
        float lengthX = x.Length(), lengthY = y.Length(), lengthZ = z.Length();
        if (lengthX < 0.0001f || lengthY < 0.0001f || lengthZ < 0.0001f)
            return matrix;   // scaled to nothing: there's no direction to repair

        x /= lengthX;
        y = float3.Normalize(y - x * float3.Dot(x, y));
        var straightZ = float3.Cross(x, y);
        if (float3.Dot(straightZ, z) < 0f)
            straightZ = -straightZ;   // mirrored, and it should stay that way

        matrix.X = new float4(x * lengthX, 0f);
        matrix.Y = new float4(y * lengthY, 0f);
        matrix.Z = new float4(straightZ * lengthZ, 0f);
        return matrix;
    }
}
