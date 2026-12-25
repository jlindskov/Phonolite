using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>
/// Data for an entity that follows another one softly, without turning with it. FollowSystem does the work.
/// The follower itself shouldn't be attached to anything.
/// </summary>
public sealed class FollowComponent : Component
{
    public SpatialComponent? Target;

    /// <summary>Where it wants to be, seen from the target. In world directions, so it doesn't turn with the target.</summary>
    public float3 Offset;

    /// <summary>How quickly it catches up. Higher is tighter.</summary>
    public float Speed = 4f;
}
