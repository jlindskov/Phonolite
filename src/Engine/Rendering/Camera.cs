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
    
    public float4x4 GetView()
    {
        var world = GetRotation() * float4x4.CreateTranslation(Position);
        float4x4.Invert(world, out var view);
        return view; 
    }

    
    public float4x4 GetProjection(float aspect) =>
        float4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, Near, Far);
}
