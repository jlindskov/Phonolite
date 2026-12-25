using Phonolite.Entities;

namespace Phonolite.Rendering;

public sealed class ModelComponent : SpatialComponent
{
    public required Model Model { get; set; }
}