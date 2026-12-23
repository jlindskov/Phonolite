using Brutal.Numerics;

namespace Phonolite.Rendering;

public sealed class Camera
{
    public float3 Position;
    public float Yaw; 
    public float Pitch;

    public float FieldOfView = MathF.PI / 4f;   // 45 degrees, in radians
    public float Near = 0.1f;
    public float Far = 1000f;
    
    

    public float4x4 GetViewProjection(float aspectRatio)
    {
        return GetView() * GetProjection(aspectRatio);
    }
    
    private float4x4 GetRotation() =>
        float4x4.CreateRotationX(Pitch) * float4x4.CreateRotationY(Yaw);
    
    /// <summary>The way the camera looks, in world space. Unrotated, that's -Z.</summary>
    public float3 Forward => float3.Transform(new float3(0f, 0f, -1f), GetRotation());

    /// <summary>The camera's right, in world space. Unrotated, that's +X.</summary>
    public float3 Right => float3.Transform(new float3(1f, 0f, 0f), GetRotation());

    public float4x4 GetView()
    {
        var world = GetRotation() * float4x4.CreateTranslation(Position);
        float4x4.Invert(world, out var view);
        return view; 
    }

    /// <summary>
    /// Reversed depth: 1 at the near plane, 0 at the far plane. Perspective squeezes everything far away into a tiny
    /// range of depth values, and floats are most precise near 0, so that's where the far end goes.
    /// The renderer's depth clear and the pipeline's depth test have to match this.
    /// </summary>
    public float4x4 GetProjection(float aspect)
    {
        var projection = float4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, Near, Far);

        // Only these two numbers decide the depth. BRUTAL refuses a near plane behind the far plane, so instead of
        // swapping the arguments, this writes what the formula gives with Near and Far swapped.
        projection.Z.Z = Near / (Far - Near);
        projection.W.Z = Near * Far / (Far - Near);
        return projection;
    }
}
