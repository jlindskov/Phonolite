namespace Phonolite.Rendering;

/// <summary>
/// Game code's reference to a texture on the GPU, from IRenderer.CreateTexture. Holds no Vulkan types: Id is the
/// texture's slot in the bindless array, which the shader uses directly. Unlike MeshHandle, the default handle
/// (Id 0) is fine to draw with: slot 0 is the magenta and black checkerboard.
/// </summary>
public readonly record struct TextureHandle(int Id);
