using System.Runtime.InteropServices;

namespace Phonolite.Core;

/// <summary>
/// One line in the profiler: a scope, or a pass on the GPU. Made the first time its name is used in that place, and then
/// kept, so only the first frame allocates.
/// </summary>
public sealed class ProfilerNode
{
    private readonly List<ProfilerNode> _children = new();
    private double _thisFrame;

    public string Name { get; }
    public ProfilerNode? Parent { get; }

    /// <summary>In milliseconds, smoothed so it's readable. It sinks to 0 when the scope isn't used any more.</summary>
    public double Average { get; private set; }

    /// <summary>A span, so looping over it every frame doesn't allocate.</summary>
    public ReadOnlySpan<ProfilerNode> Children => CollectionsMarshal.AsSpan(_children);

    internal ProfilerNode(string name, ProfilerNode? parent)
    {
        Name = name;
        Parent = parent;
    }

    /// <summary>Only a few children each, so looking through all of them is quick.</summary>
    internal ProfilerNode GetChild(string name)
    {
        foreach (var child in _children)
            if (child.Name == name)
                return child;

        var node = new ProfilerNode(name, this);
        _children.Add(node);
        return node;
    }

    internal void Add(double milliseconds) => _thisFrame += milliseconds;

    internal void FinishFrame(double part)
    {
        Average += (_thisFrame - Average) * part;
        _thisFrame = 0.0;
        foreach (var child in _children)
            child.FinishFrame(part);
    }
}
