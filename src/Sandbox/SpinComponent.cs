using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>Data for an entity that spins around its Y axis. SpinSystem does the work.</summary>
public sealed class SpinComponent : Component
{
    /// <summary>Radians per second. A field, so an ImGui slider can change it directly with "ref".</summary>
    public float Speed = 1f;

    /// <summary>How far it has turned, in radians.</summary>
    public float Angle;
}
