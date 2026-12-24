namespace Phonolite.Rendering;

/// <summary>Reads a model file and uploads it to the GPU. Blocks, so call it at load time (e.g. in OnAttach).</summary>
public static class ModelLoader
{
    /// <param name="renderer">Uploads and owns the meshes and materials.</param>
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

        var materials = new MaterialHandle[source.Materials.Count];
        for (int i = 0; i < materials.Length; i++)
            materials[i] = renderer.CreateMaterial(source.Materials[i]);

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
