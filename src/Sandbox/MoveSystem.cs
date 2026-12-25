using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>Moves the root of its entity in the direction its MoveComponent asks for.</summary>
public sealed class MoveSystem : EntitySystem
{
    private readonly List<MoveComponent> _moves = new();

    protected override void RegisterComponent(Component component)
    {
        if (component is MoveComponent move)
            _moves.Add(move);
    }

    protected override void UnregisterComponent(Component component)
    {
        if (component is MoveComponent move)
            _moves.Remove(move);
    }

    protected override void Update(float deltaTime)
    {
        // Normalised, so two keys together aren't faster than one.
        foreach (var move in _moves)
            if (move.Entity?.RootSpatial is { } root)
                root.LocalPosition += float3.NormalizeOrZero(move.Direction) * move.Speed * deltaTime;
    }
}
