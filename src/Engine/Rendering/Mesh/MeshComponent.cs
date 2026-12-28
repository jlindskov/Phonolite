using Phonolite.Entities;

namespace Phonolite.Rendering;

public sealed class MeshComponent : SpatialComponent
{
    public required MeshHandle Mesh { get; set; }
    public MaterialHandle Material { get; set; }
}