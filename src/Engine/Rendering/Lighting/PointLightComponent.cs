using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Rendering;

public class PointLightComponent : SpatialComponent
{
    
    public float3 Color = new(1f, 1f, 1f);
    public float Intensity = 3f;
    public float Range = 10f; 
    
    
    public PointLight GetLight() => new()
    {
        Position = WorldPosition,
        Color = Color,
        Intensity = Intensity,
        Range = Range,
    };

}