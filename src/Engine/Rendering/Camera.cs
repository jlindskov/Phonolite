using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// A camera outside the world, steered with yaw and pitch: the fly camera, like Unity's Scene view.
/// A camera that belongs to the game is a CameraComponent.
/// </summary>
public sealed class Camera
{
    public float3 Position;
    public float Yaw; 
    public float Pitch;

    public CameraLens Lens = new();
    
    private float4x4 GetRotation() =>
        float4x4.CreateRotationX(Pitch) * float4x4.CreateRotationY(Yaw);
    
    /// <summary>The way the camera looks, in world space. Unrotated, that's -Z.</summary>
    public float3 Forward => float3.Transform(new float3(0f, 0f, -1f), GetRotation());

    /// <summary>The camera's right, in world space. Unrotated, that's +X.</summary>
    public float3 Right => float3.Transform(new float3(1f, 0f, 0f), GetRotation());

    public CameraView GetView() => new(GetRotation() * float4x4.CreateTranslation(Position), Lens);
}
