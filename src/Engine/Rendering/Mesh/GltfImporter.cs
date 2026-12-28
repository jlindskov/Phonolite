using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Brutal.GltfApi;
using Brutal.Numerics;
using Phonolite.Core;
using GltfMaterial = Brutal.GltfApi.Material;   // plain "Material" is ours

namespace Phonolite.Rendering;

/// <summary>
/// Reads .glb and .gltf files into a ModelSource. The way to a value in the file is: primitive, accessor (what the
/// data is), buffer view (where it is), bytes.
/// </summary>
internal static class GltfImporter
{
    /// <param name="path">Inside the assets folder, e.g. "models/box.glb".</param>
    public static ModelSource Import(string path)
    {
        var fullPath = Path.Combine(AppContext.BaseDirectory, "assets", path);

        using var loader = new GltfLoader(fullPath);
        var gltf = loader.GltfJson;
        var source = new ModelSource();

        // Lists that aren't in the file are null, not empty.
        var meshes = gltf.Meshes ?? [];

        // Materials can share a texture, so remember which ones have been read: from image and settings to index.
        var knownTextures = new Dictionary<(int Image, TextureSpecification Spec), int>();
        foreach (var material in gltf.Materials ?? [])
        {
            var pbr = material.PbrMetallicRoughness;
            var baseTexture = ReadTexture(loader, source, knownTextures, pbr?.BaseColorTexture, TextureColorSpace.Srgb, path);
            var roughnessMetallicTexture = ReadTexture(loader, source, knownTextures, pbr?.MetallicRoughnessTexture, TextureColorSpace.Linear, path);
            // BRUTAL has a class of its own for normal maps, because they also have a strength (Scale). We don't read that yet.
            var normalInfo = material.NormalTexture is { } map ? new TextureInfo { Index = map.Index, TexCoord = map.TexCoord } : null;
            var normalTexture = ReadTexture(loader, source, knownTextures, normalInfo, TextureColorSpace.Linear, path);
            var emissiveTexture = ReadTexture(loader, source, knownTextures, material.EmissiveTexture, TextureColorSpace.Srgb, path);
            source.Materials.Add(new MaterialSource(
                ReadMaterial(material), baseTexture, roughnessMetallicTexture, normalTexture, emissiveTexture));
        }
        int defaultMaterial = source.Materials.Count;   // added below, but only if a part needs it

        // Then the shapes, each read once. One glTF mesh can become several of ours, so remember which ones it became.
        var primitivesOfMesh = new List<int>[meshes.Length];
        for (int i = 0; i < meshes.Length; i++)
        {
            primitivesOfMesh[i] = [];
            foreach (var primitive in meshes[i].Primitives)
            {
                if (primitive.Mode != MeshPrimitive.ModeEnum.Triangles)
                {
                    Log.Core.Warning($"Model '{path}': skipped a part made of {primitive.Mode}");
                    continue;
                }
                primitivesOfMesh[i].Add(source.Meshes.Count);   // the index it's about to get
                source.Meshes.Add(ReadPrimitive(loader, primitive, path, primitive.Material ?? defaultMaterial));

                // A part without a material gets glTF's default one, which is a material with nothing filled in.
                if (primitive.Material is null && source.Materials.Count == defaultMaterial)
                    source.Materials.Add(new MaterialSource(ReadMaterial(new GltfMaterial()), null, null, null, null));
            }
        }

        // Last, where they go: the node tree, from the top down. A file can hold several scenes and says which one to show.
        if (gltf.Scenes is { Length: > 0 } scenes)
        {
            foreach (int root in scenes[gltf.Scene ?? 0].Nodes ?? [])
                AddNode(source, gltf.Nodes, primitivesOfMesh, root, float4x4.Identity);
        }

        if (source.Parts.Count == 0)
            Log.Core.Warning($"Model '{path}': there's nothing to draw in its scene");

        Log.Core.Trace($"Read model '{path}' ({source.Parts.Count} parts, {source.Meshes.Count} meshes, " +
                       $"{source.Materials.Count} materials, {source.Textures.Count} textures)");
        return source;
    }

    /// <summary>
    /// Adds a part for everything this node draws, then does the same for its children. Each child gets this node's
    /// finished matrix as its parent, so no node ever has to look further up than one step.
    /// </summary>
    private static void AddNode(ModelSource source, Node[] nodes, List<int>[] primitivesOfMesh, int nodeIndex, float4x4 parentWorld)
    {
        var node = nodes[nodeIndex];
        var world = GetLocalMatrix(node) * parentWorld;   // the node's own placement first, then its parent's

        // No mesh: an empty node that only places its children, like an empty GameObject.
        if (node.Mesh is { } meshIndex)
        {
            foreach (int primitive in primitivesOfMesh[meshIndex])
                source.Parts.Add(new PartSource(primitive, world));
        }

        foreach (int child in node.Children ?? [])
            AddNode(source, nodes, primitivesOfMesh, child, world);
    }

    /// <summary>The node's placement relative to its parent.</summary>
    private static float4x4 GetLocalMatrix(Node node)
    {
        // A node has either a matrix or a scale, rotation and translation. BRUTAL fills in the unused ones with values
        // that do nothing, so multiplying them all is right both ways.
        return node.Matrix
               * float4x4.CreateScale(node.Scale)
               * float4x4.CreateFromQuaternion(node.Rotation)
               * float4x4.CreateTranslation(node.Translation);
    }

    /// <summary>Turns a glTF material into ours.</summary>
    private static Material ReadMaterial(GltfMaterial gltfMaterial)
    {
        // Works like a tag: the entry is empty, and having it means unlit. Most materials have no extensions at all.
        bool isUnlit = gltfMaterial.Extensions?.ContainsKey("KHR_materials_unlit") ?? false;
        MaterialShader shader = isUnlit ? MaterialShader.Unlit : MaterialShader.Lit;

        // glTF's own glow colour stops at 1. This extension makes it brighter; without it the strength is 1. A material
        // that doesn't glow has a black glow colour, so the strength does nothing there.
        var glow = gltfMaterial.GetExtension<MaterialsEmissiveStrengthGltfMaterialExtension>("KHR_materials_emissive_strength");

        // A file can leave this block out. A new one holds glTF's defaults: white, metallic 1, roughness 1.
        var pbr = gltfMaterial.PbrMetallicRoughness ?? new MaterialPbrMetallicRoughness();
        return new Material()
        {
            BaseColor = pbr.BaseColorFactor,
            Metallic = pbr.MetallicFactor,
            Roughness = pbr.RoughnessFactor,
            EmissiveColor = gltfMaterial.EmissiveFactor,
            EmissiveStrength = glow?.EmissiveStrength ?? 1f,
            Shader = shader,
        };
    }

    /// <summary>
    /// Adds the texture to the source, unless it's already there. Returns its index, or null for no texture. A glTF
    /// texture is an image (the picture) plus a sampler (how to read it).
    /// </summary>
    private static int? ReadTexture(GltfLoader loader, ModelSource source,
        Dictionary<(int Image, TextureSpecification Spec), int> knownTextures, TextureInfo? info,
        TextureColorSpace colorSpace, string path)
    {
        if (info is null)
            return null;

        var gltf = loader.GltfJson;
        var texture = gltf.Textures[info.Index];
        if (texture.Source is not { } imageIndex)
        {
            Log.Core.Warning($"Model '{path}': skipped a texture that isn't a PNG or JPEG");
            return null;
        }
        if (info.TexCoord != 0)
            Log.Core.Warning($"Model '{path}': a texture uses UV set {info.TexCoord}, but only set 0 is read");

        var spec = ReadSampler(texture.Sampler is { } samplerIndex ? gltf.Samplers[samplerIndex] : new Sampler());
        spec = spec with { ColorSpace = colorSpace };   // not in the file: what the texture is used for decides it
        if (knownTextures.TryGetValue((imageIndex, spec), out int known))
            return known;

        int index = source.Textures.Count;
        source.Textures.Add(new TextureSource
        {
            Bytes = ReadImage(loader, gltf.Images[imageIndex]),
            Name = $"{path} image {imageIndex}",
            Specification = spec,
        });
        knownTextures.Add((imageIndex, spec), index);
        return index;
    }

    /// <summary>The image's PNG or JPEG bytes, from any of the three places glTF can keep them.</summary>
    private static byte[] ReadImage(GltfLoader loader, Image image)
    {
        // Inside the .glb. Copied, because the loader's own memory is gone when the import is done.
        if (image.BufferView is { } viewIndex)
            return loader.GetBufferView(viewIndex).ToArray();

        // Written as text inside the .gltf.
        if (image.IsEmbedded())
            return image.OpenEmbeddedImage(out _);

        // A file next to the .gltf. Special characters in its name are escaped, e.g. a space is %20.
        var folder = Path.GetDirectoryName(loader.FilePath) ?? "";
        return File.ReadAllBytes(Path.Combine(folder, Uri.UnescapeDataString(image.Uri)));
    }

    private static TextureSpecification ReadSampler(Sampler sampler) => new()
    {
        // glTF has a filter for up close and one for far away, and a wrap mode per direction. We have one of each.
        Filter = sampler.MagFilter == Sampler.MagFilterEnum.Nearest ? TextureFilter.Nearest : TextureFilter.Linear,
        WrapMode = sampler.WrapS switch
        {
            Sampler.WrapSEnum.ClampToEdge => TextureWrapMode.Clamp,
            Sampler.WrapSEnum.MirroredRepeat => TextureWrapMode.Mirror,
            _ => TextureWrapMode.Repeat,
        },
    };

    private static MeshSource ReadPrimitive(GltfLoader loader, MeshPrimitive primitive, string path, int materialIndex)
    {
        var attributes = primitive.Attributes;   // from a name to the index of an accessor
        var positions = ReadVectors<float3>(loader, attributes["POSITION"], Accessor.TypeEnum.Vec3);

        // The others are optional in glTF, so these can be null.
        var normals = attributes.TryGetValue("NORMAL", out int normalAccessor)
            ? ReadVectors<float3>(loader, normalAccessor, Accessor.TypeEnum.Vec3) : null;
        var uvs = attributes.TryGetValue("TEXCOORD_0", out int uvAccessor)
            ? ReadVectors<float2>(loader, uvAccessor, Accessor.TypeEnum.Vec2) : null;
        var tangents = attributes.TryGetValue("TANGENT", out int tangentAccessor)
            ? ReadVectors<float4>(loader, tangentAccessor, Accessor.TypeEnum.Vec4) : null;

        if (normals is null)
            Log.Core.Warning($"Model '{path}': a part has no normals, so its light will be wrong. Export it with normals.");

        var up = new float3(0f, 1f, 0f);
        var white = new float3(1f, 1f, 1f);
        var vertices = new Vertex[positions.Length];
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = new Vertex(positions[i], normals?[i] ?? up, white, uvs?[i] ?? float2.Zero, tangents?[i] ?? default);

        var indices = primitive.Indices is { } indexAccessor
            ? ReadIndices(loader, indexAccessor)
            : CountUp(vertices.Length);   // no index list: the vertices are already in triangle order

        // The file's own tangents are better when it has them: they're the ones its normal map was made for.
        if (tangents is null)
            Tangents.Generate(vertices, indices);

        return new MeshSource
        {
            MaterialIndex = materialIndex,
            Vertices = vertices,
            Indices = indices,
        };
    }

    /// <summary>Reads an accessor of float2, float3 or float4 values.</summary>
    private static T[] ReadVectors<T>(GltfLoader loader, int accessorIndex, Accessor.TypeEnum type) where T : unmanaged
    {
        var accessor = loader.GltfJson.Accessors[accessorIndex];
        if (accessor.ComponentType != Accessor.ComponentTypeEnum.Float || accessor.Type != type)
            throw new NotSupportedException($"Expected {type} of Float, but the file has {accessor.Type} of {accessor.ComponentType}");

        var bytes = GetBytes(loader, accessor, out int? byteStride);

        // The distance from one value to the next. Often just the size of a value, but position, normal and UV can also
        // take turns in one buffer view, and then it's the size of the whole group.
        int stride = byteStride ?? Unsafe.SizeOf<T>();

        var values = new T[accessor.Count];
        for (int i = 0; i < values.Length; i++)
            values[i] = MemoryMarshal.Read<T>(bytes[(i * stride)..]);
        return values;
    }

    /// <summary>Reads an index list. Files use the smallest type that fits; the renderer always uses uint.</summary>
    private static uint[] ReadIndices(GltfLoader loader, int accessorIndex)
    {
        var accessor = loader.GltfJson.Accessors[accessorIndex];
        var bytes = GetBytes(loader, accessor, out _);   // indices are always packed tightly

        var indices = new uint[accessor.Count];
        for (int i = 0; i < indices.Length; i++)
        {
            indices[i] = accessor.ComponentType switch
            {
                Accessor.ComponentTypeEnum.UnsignedByte => bytes[i],
                Accessor.ComponentTypeEnum.UnsignedShort => MemoryMarshal.Read<ushort>(bytes[(i * sizeof(ushort))..]),
                Accessor.ComponentTypeEnum.UnsignedInt => MemoryMarshal.Read<uint>(bytes[(i * sizeof(uint))..]),
                _ => throw new NotSupportedException($"Indices can't be {accessor.ComponentType}"),
            };
        }
        return indices;
    }

    /// <summary>The bytes from the accessor's first value to the end of its buffer view.</summary>
    private static ReadOnlySpan<byte> GetBytes(GltfLoader loader, Accessor accessor, out int? byteStride)
    {
        // Not BRUTAL's GetAccessorBufferSpan: it throws when attributes take turns in one buffer view.
        if (accessor.BufferView is not { } viewIndex || accessor.Sparse is not null)
            throw new NotSupportedException("Sparse or compressed glTF data isn't supported. Export without compression.");

        byteStride = loader.GltfJson.BufferViews[viewIndex].ByteStride;
        return loader.GetBufferView(viewIndex)[accessor.ByteOffset..];
    }

    private static uint[] CountUp(int count)
    {
        var indices = new uint[count];
        for (int i = 0; i < count; i++)
            indices[i] = (uint)i;
        return indices;
    }
}
