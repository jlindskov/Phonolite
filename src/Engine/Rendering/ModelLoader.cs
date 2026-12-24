namespace Phonolite.Rendering;

/// <summary>Reads a model file and uploads it to the GPU. Blocks, so call it at load time (e.g. in OnAttach).</summary>
public static class ModelLoader
{
    /// <param name="renderer">Uploads and owns the meshes.</param>
    /// <param name="path">A .glb or .gltf file inside the assets folder, e.g. "models/box.glb".</param>
    public static Model Load(IRenderer renderer, string path)
    {
        var source = GltfImporter.Import(path);

        var handles = new MeshHandle[source.Meshes.Count];
        for (int i = 0; i < handles.Length; i++)
        {
            var mesh = source.Meshes[i];
            handles[i] = renderer.CreateMesh(mesh.Vertices, mesh.Indices);
        }
        return new Model(handles);
    }
}
