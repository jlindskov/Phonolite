using System.Runtime.InteropServices;

namespace Phonolite.Rendering;

/// <summary>
/// One texture used by a pass: what it was last used for, what the pass uses it for, and whether that needed a barrier.
/// Discarded: the pass didn't need what was in it.
/// </summary>
public readonly record struct PassTexture(string Name, string From, string To, bool HasBarrier, bool Discarded);

/// <summary>One pass of the last frame, with the textures it used.</summary>
public sealed class PassReport
{
    private readonly List<PassTexture> _textures = [];

    public string Name { get; private set; } = "";

    /// <summary>A span, so looping over it every frame doesn't allocate.</summary>
    public ReadOnlySpan<PassTexture> Textures => CollectionsMarshal.AsSpan(_textures);

    internal void Reset(string name)
    {
        Name = name;
        _textures.Clear();
    }

    internal void Add(PassTexture texture) => _textures.Add(texture);
}

/// <summary>
/// What the render graph did in the last frame, as plain names and numbers, so a panel can show it without knowing
/// anything about Vulkan.
/// </summary>
public sealed class RenderGraphReport
{
    // Passes are kept and used again next frame, so writing the report doesn't allocate.
    private readonly List<PassReport> _passes = [];
    private int _passCount;

    /// <summary>In the order they ran.</summary>
    public ReadOnlySpan<PassReport> Passes => CollectionsMarshal.AsSpan(_passes)[.._passCount];

    /// <summary>Call at the start of a frame's graph.</summary>
    internal void Clear() => _passCount = 0;

    internal PassReport AddPass(string name)
    {
        if (_passCount == _passes.Count)
            _passes.Add(new PassReport());

        var pass = _passes[_passCount++];
        pass.Reset(name);
        return pass;
    }
}
