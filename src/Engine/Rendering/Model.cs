namespace Phonolite.Rendering;

/// <summary>
/// A loaded model, from ModelLoader.Load: the handles of its parts. Load it once and draw it as often as you like. The
/// renderer owns the meshes, so there's nothing to dispose.
/// </summary>
public sealed class Model
{
    private readonly MeshHandle[] _meshes;

    internal Model(MeshHandle[] meshes) => _meshes = meshes;

    /// <summary>One mesh per part. A span, so looping over it every frame doesn't allocate.</summary>
    public ReadOnlySpan<MeshHandle> Meshes => _meshes;
}
