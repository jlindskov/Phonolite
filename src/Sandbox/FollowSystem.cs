using Brutal.Numerics;
using Phonolite.Entities;

namespace Phonolite.Sandbox;

/// <summary>
/// Moves the root of its entity towards its target. In LateUpdate, when everything has finished moving: in Update, the
/// target might not have moved yet, and the follower would be a frame behind it.
/// </summary>
public sealed class FollowSystem : EntitySystem
{
    private readonly List<FollowComponent> _follows = new();

    public override UpdateStage Stage => UpdateStage.LateUpdate;

    protected override void RegisterComponent(Component component)
    {
        if (component is FollowComponent follow)
            _follows.Add(follow);
    }

    protected override void UnregisterComponent(Component component)
    {
        if (component is FollowComponent follow)
            _follows.Remove(follow);
    }

    protected override void Update(float deltaTime)
    {
        foreach (var follow in _follows)
        {
            // A target that left the world stops being followed.
            if (follow.Entity?.RootSpatial is not { } root || follow.Target is not { Entity.IsActive: true } target)
                continue;

            // A low-pass filter on the position: each frame goes a part of the way that's left. With Exp, the part fits
            // the length of the frame, so it moves the same at 30 and 120 fps.
            float part = 1f - MathF.Exp(-follow.Speed * deltaTime);
            root.LocalPosition += (target.WorldPosition + follow.Offset - root.LocalPosition) * part;
        }
    }
}
