using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// A model as read from a file, before anything is on the GPU: plain data that any importer can fill in.
/// ModelLoader uploads it, and then it can be thrown away.
/// </summary>
internal sealed class ModelSource
{
    /// <summary>The shapes. Each is here once, however many parts use it.</summary>
    public List<MeshSource> Meshes { get; } = [];

    public List<Material> Materials { get; } = [];

    /// <summary>What to draw, and where.</summary>
    public List<PartSource> Parts { get; } = [];
}

/// <param name="MeshIndex">An index into ModelSource.Meshes.</param>
/// <param name="Transform">Places the part inside the model.</param>
internal readonly record struct PartSource(int MeshIndex, float4x4 Transform);

/// <summary>A shape that's drawn in one go, with one material. glTF calls it a primitive.</summary>
internal sealed class MeshSource
{
    /// <summary>An index into ModelSource.Materials.</summary>
    public required int MaterialIndex { get; init; }

    public required Vertex[] Vertices { get; init; }

    /// <summary>Three per triangle. Each is an index into Vertices.</summary>
    public required uint[] Indices { get; init; }
}
