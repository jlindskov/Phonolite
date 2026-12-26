using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Phonolite.Entities;

/// <summary>
/// A component with a place in the world. Meshes, lights and sound sources inherit from it. Used on its own, it's an
/// empty point to attach other things to.
///
/// They form a tree: a child follows its parent. The first one added to an entity is its root, and the others go below
/// it. Only the root can be attached to another entity, so an entity always moves as one thing.
/// </summary>
public class SpatialComponent : Component
{
    private readonly List<SpatialComponent> _children = new();
    private Transform _localTransform = new();

    public SpatialComponent? Parent { get; private set; }

    /// <summary>A span, so looping over it every frame doesn't allocate. Don't attach or detach while looping.</summary>
    public ReadOnlySpan<SpatialComponent> Children => CollectionsMarshal.AsSpan(_children);

    /// <summary>
    /// The place in the world, with all parents included. Always up to date. A matrix, because a position, rotation and
    /// scale can't describe every mix of turned and unevenly scaled parents.
    /// </summary>
    public float4x4 WorldMatrix { get; private set; } = float4x4.Identity;

    public float3 WorldPosition => new(WorldMatrix.M41, WorldMatrix.M42, WorldMatrix.M43);

    // The rows of the matrix are where the X, Y and Z axes point. Length 1 whatever the scale, or zero if it's scaled to 0.
    /// <summary>The way it faces, in the world. Not turned, that's -Z, as for a camera.</summary>
    public float3 WorldForward => float3.NormalizeOrZero(-new float3(WorldMatrix.M31, WorldMatrix.M32, WorldMatrix.M33));

    /// <summary>Its own up, in the world. Not turned, that's +Y.</summary>
    public float3 WorldUp => float3.NormalizeOrZero(new float3(WorldMatrix.M21, WorldMatrix.M22, WorldMatrix.M23));

    /// <summary>The place relative to the parent, or to the world without one. Setting it moves all children too.</summary>
    public Transform LocalTransform
    {
        get => _localTransform;
        set
        {
            _localTransform = value;
            UpdateWorldMatrix();
        }
    }

    // To change one part. To change several at once, set LocalTransform, so the children are only updated once.
    public float3 LocalPosition
    {
        get => _localTransform.Position;
        set { _localTransform.Position = value; UpdateWorldMatrix(); }
    }

    public floatQuat LocalRotation
    {
        get => _localTransform.Rotation;
        set { _localTransform.Rotation = value; UpdateWorldMatrix(); }
    }

    public float3 LocalScale
    {
        get => _localTransform.Scale;
        set { _localTransform.Scale = value; UpdateWorldMatrix(); }
    }

    /// <summary>
    /// Attaches this to another component. With null, a root lets go of the entity it was attached to, and any other
    /// component goes back below its own root.
    /// </summary>
    /// <param name="keepWorldPlace">
    /// True: it stays where it is in the world. False: it keeps its local transform, so it jumps to that place at the
    /// new parent.
    /// </param>
    public void SetParent(SpatialComponent? parent, bool keepWorldPlace = false)
    {
        if (Entity is null)
            throw new InvalidOperationException($"Add the {GetType().Name} to an entity before you attach it.");

        bool isRoot = Entity.RootSpatial == this;
        if (parent is null && !isRoot)
            parent = Entity.RootSpatial;

        if (parent is not null)
        {
            if (parent.Entity is null)
                throw new InvalidOperationException($"Add the parent {parent.GetType().Name} to an entity before you attach to it.");
            if (parent.Entity != Entity && !isRoot)
                throw new InvalidOperationException("Only the root component of an entity can be attached to another entity.");
            if (parent.Entity.World is { } parentWorld && Entity.World is { } world && parentWorld != world)
                throw new InvalidOperationException("Can't attach to an entity in another world.");

            for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
                if (ancestor == this)
                    throw new InvalidOperationException("Can't attach a component to itself or to something below it.");
        }

        Attach(parent, keepWorldPlace);
    }

    /// <summary>Called by the entity when this is added.</summary>
    internal void JoinEntity()
    {
        if (Entity!.RootSpatial is { } root)
            Attach(root, keepWorldPlace: false);
        else
            Entity.RootSpatial = this;
    }

    /// <summary>
    /// Called by the entity when this is removed. The children stay where they are in the world and move up to this
    /// one's parent. If this was the root, its first child in the same entity becomes the new root.
    /// </summary>
    internal void LeaveEntity()
    {
        var newParent = Parent;
        if (Entity!.RootSpatial == this)
        {
            SpatialComponent? newRoot = null;
            foreach (var child in _children)
            {
                if (child.Entity != Entity)
                    continue;
                newRoot = child;
                break;
            }

            newRoot?.Attach(Parent, keepWorldPlace: true);
            newParent = newRoot ?? Parent;
            Entity.RootSpatial = newRoot;
        }

        while (_children.Count > 0)
            _children[0].Attach(newParent, keepWorldPlace: true);
        Attach(null, keepWorldPlace: true);
    }

    /// <summary>Moves the children that belong to other entities to a new parent, without moving them in the world.</summary>
    internal void HandOverOtherEntities(SpatialComponent? newParent)
    {
        for (int i = _children.Count - 1; i >= 0; i--)
            if (_children[i].Entity != Entity)
                _children[i].Attach(newParent, keepWorldPlace: true);
    }

    /// <summary>Does the work of SetParent, without the checks.</summary>
    internal void Attach(SpatialComponent? parent, bool keepWorldPlace)
    {
        if (parent == Parent)
        {
            if (!keepWorldPlace)
                UpdateWorldMatrix();
            return;
        }

        // Parents update before what's attached to them, so the world has to sort its entities again.
        if ((Parent is not null && Parent.Entity != Entity) || (parent is not null && parent.Entity != Entity))
            Entity?.World?.EntityOrderChanged();

        Parent?._children.Remove(this);
        Parent = parent;
        parent?._children.Add(this);

        if (keepWorldPlace)
        {
            // world = local * parentWorld, so local = world * the opposite of parentWorld.
            // A parent scaled to 0 has no opposite: then it keeps its local transform.
            if (parent is null)
                _localTransform = Transform.FromMatrix(WorldMatrix);
            else if (float4x4.Invert(parent.WorldMatrix, out var parentInverse))
                _localTransform = Transform.FromMatrix(WorldMatrix * parentInverse);
        }
        UpdateWorldMatrix();
    }

    private void UpdateWorldMatrix()
    {
        var local = _localTransform.ToMatrix();
        WorldMatrix = Parent is null ? local : local * Parent.WorldMatrix;   // own place first, then the parent's

        foreach (var child in _children)
            child.UpdateWorldMatrix();
    }
}
