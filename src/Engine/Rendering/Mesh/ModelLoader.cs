namespace Phonolite.Rendering;

/// <summary>Reads a model file and uploads it to the GPU. Blocks, so call it at load time (e.g. in OnAttach).</summary>
public static class ModelLoader
{
    /// <param name="renderer">Uploads and owns the meshes, textures and materials.</param>
    /// <param name="path">A .glb or .gltf file inside the assets folder, e.g. "models/box.glb".</param>
    public static Model Load(IRenderer renderer, string path)
    {
        var source = GltfImporter.Import(path);

        var meshes = new MeshHandle[source.Meshes.Count];
        for (int i = 0; i < meshes.Length; i++)
        {
            var mesh = source.Meshes[i];
            meshes[i] = renderer.CreateMesh(mesh.Vertices, mesh.Indices);
        }

        var textures = new TextureHandle[source.Textures.Count];
        for (int i = 0; i < textures.Length; i++)
        {
            var texture = source.Textures[i];
            textures[i] = TextureLoader.LoadFromMemory(renderer, texture.Bytes, texture.Name, texture.Specification);
        }

        var materials = new MaterialHandle[source.Materials.Count];
        for (int i = 0; i < materials.Length; i++)
        {
            // A material without a texture keeps the default one (plain white or a flat normal), which changes nothing.
            var (material, baseIndex, roughnessMetallicIndex, normalIndex, emissiveIndex) = source.Materials[i];
            if (baseIndex is { } b)
                material.BaseTexture = textures[b];
            if (roughnessMetallicIndex is { } rm)
                material.RoughnessMetallicTexture = textures[rm];
            if (normalIndex is { } n)
                material.NormalTexture = textures[n];
            if (emissiveIndex is { } e)
                material.EmissiveTexture = textures[e];
            materials[i] = renderer.CreateMaterial(material);
        }

        // Parts with the same mesh get the same handle, so nothing is uploaded twice.
        var parts = new ModelPart[source.Parts.Count];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = source.Parts[i];
            parts[i] = new ModelPart(meshes[part.MeshIndex], materials[source.Meshes[part.MeshIndex].MaterialIndex], part.Transform);
        }
        return new Model(parts);
    }
}
