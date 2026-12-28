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

    /// <summary>The pictures. Each is here once, however many materials use it.</summary>
    public List<TextureSource> Textures { get; } = [];

    public List<MaterialSource> Materials { get; } = [];

    /// <summary>What to draw, and where.</summary>
    public List<PartSource> Parts { get; } = [];
}

/// <summary>A picture that's still packed as PNG or JPEG.</summary>
internal sealed class TextureSource
{
    public required byte[] Bytes { get; init; }

    /// <summary>Shown in validation messages and RenderDoc.</summary>
    public required string Name { get; init; }

    public required TextureSpecification Specification { get; init; }
}

/// <param name="Material">Everything except the textures, which have no handles until they're uploaded.</param>
/// <param name="BaseTextureIndex">An index into ModelSource.Textures, or null for no texture.</param>
/// <param name="RoughnessMetallicTextureIndex">The same, for roughness and metallic.</param>
/// <param name="NormalTextureIndex">The same, for the normal map.</param>
/// <param name="EmissiveTextureIndex">The same, for where it glows.</param>
internal readonly record struct MaterialSource(Material Material, int? BaseTextureIndex, int? RoughnessMetallicTextureIndex,
    int? NormalTextureIndex, int? EmissiveTextureIndex);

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
