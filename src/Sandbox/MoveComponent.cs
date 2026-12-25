using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>Data for an entity that can be steered. MoveSystem does the work.</summary>
public sealed class MoveComponent : Component
{
    /// <summary>World units per second.</summary>
    public float Speed = 2f;

    /// <summary>Where it should go, set from outside. The layer fills it from the keyboard, but anything could.</summary>
    public float3 Direction;
}
