namespace Phonolite.Rendering;

/// <summary>
/// Game code's reference to a mesh on the GPU, from IRenderer.CreateMesh. Holds no Vulkan types: the renderer
/// looks the real buffers up by Id. Ids start at 1, so default(MeshHandle) (Id 0) means "no mesh" and is
/// caught by an assert instead of silently drawing the first mesh.
/// </summary>
public readonly record struct MeshHandle(int Id)
{
    public bool IsValid => Id > 0;
}
