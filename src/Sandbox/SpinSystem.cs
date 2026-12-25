using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>Turns every SpinComponent on its entity.</summary>
public sealed class SpinSystem : EntitySystem
{
    private readonly List<SpinComponent> _spins = new();

    protected override void RegisterComponent(Component component)
    {
        if (component is SpinComponent spin)
            _spins.Add(spin);
    }

    protected override void UnregisterComponent(Component component)
    {
        if (component is SpinComponent spin)
            _spins.Remove(spin);
    }

    protected override void Update(float deltaTime)
    {
        // Wrapped at a full turn, so the number stays small and precise.
        foreach (var spin in _spins)
            spin.Angle = (spin.Angle + spin.Speed * deltaTime) % MathF.Tau;
    }
}
