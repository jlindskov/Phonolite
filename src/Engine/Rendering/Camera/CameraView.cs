using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// All the renderer needs to know about a camera, for IRenderContext.BeginScene. Made fresh every frame, by the fly
/// camera (Camera) or by a camera in the world (CameraComponent). It's a struct, so that doesn't allocate.
/// </summary>
public readonly struct CameraView
{
    /// <summary>Moves the world so the camera is at zero and looks along -Z.</summary>
    public float4x4 View { get; }
    public float3 Position { get; }

    /// <summary>The way it looks, length 1.</summary>
    public float3 Forward { get; }
    public CameraLens Lens { get; }

    /// <param name="cameraToWorld">
    /// Where the camera is and how it's turned. Its scale is ignored: a camera attached to something stretched
    /// shouldn't stretch the picture.
    /// </param>
    public CameraView(float4x4 cameraToWorld, CameraLens lens)
    {
        // The rows of the matrix are the camera's right, up and backward, then its position.
        var up = float3.NormalizeOrZero(new float3(cameraToWorld.M21, cameraToWorld.M22, cameraToWorld.M23));
        var forward = float3.NormalizeOrZero(-new float3(cameraToWorld.M31, cameraToWorld.M32, cameraToWorld.M33));

        // Scaled to 0, there's no direction left to look in. Look straight ahead instead of filling the view with NaN.
        if (float3.Cross(forward, up).LengthSquared() < 1e-6f)
        {
            up = float3.UnitY;
            forward = -float3.UnitZ;
        }

        Position = new float3(cameraToWorld.M41, cameraToWorld.M42, cameraToWorld.M43);
        Forward = forward;
        View = float4x4.CreateLookTo(Position, forward, up);
        Lens = lens;
    }

    public float4x4 GetViewProjection(float aspect) => View * Lens.GetProjection(aspect);
}
