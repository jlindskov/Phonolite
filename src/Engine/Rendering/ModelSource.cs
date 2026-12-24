namespace Phonolite.Rendering;

/// <summary>
/// A model as read from a file, before anything is on the GPU: plain data that any importer can fill in. Model.Load
/// uploads it, and then it can be thrown away.
/// </summary>
internal sealed class ModelSource
{
    public List<MeshSource> Meshes { get; } = [];
}

/// <summary>One piece of a model: the part that's drawn in one go, with one material. glTF calls it a primitive.</summary>
internal sealed class MeshSource
{
    public required Vertex[] Vertices { get; init; }

    /// <summary>Three per triangle. Each is an index into Vertices.</summary>
    public required uint[] Indices { get; init; }
}
