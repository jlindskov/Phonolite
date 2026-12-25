using Phonolite.Entities;

namespace Phonolite.Rendering;

/// <summary>A camera in the world. It looks along its own -Z, and moves with whatever it's attached to.</summary>
public sealed class CameraComponent : SpatialComponent
{
    public CameraLens Lens = new();   // a field, so an ImGui slider can change it with "ref"

    public CameraView GetView() => new(WorldMatrix, Lens);
}
