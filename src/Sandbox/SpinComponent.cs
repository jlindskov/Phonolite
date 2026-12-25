using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>Data for something that spins around its Y axis. SpinSystem does the work.</summary>
public sealed class SpinComponent : Component
{
    /// <summary>Radians per second. A field, so an ImGui slider can change it directly with "ref".</summary>
    public float Speed = 1f;

    /// <summary>How far it has turned, in radians. Moves to the entity's transform when we have one.</summary>
    public float Angle;
}
