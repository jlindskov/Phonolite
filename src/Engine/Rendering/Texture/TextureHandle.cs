namespace Phonolite.Rendering;

/// <summary>
/// Game code's reference to a texture on the GPU, from IRenderer.CreateTexture. Holds no Vulkan types: Id is the
/// texture's slot in the bindless array, which the shader uses directly. Unlike MeshHandle, the default handle
/// (Id 0) is fine to draw with: slot 0 is the magenta and black checkerboard.
/// </summary>
public readonly record struct TextureHandle(int Id)
{
    /// <summary>Plain white: what a material uses when it only has a colour. The renderer keeps it in slot 1.</summary>
    public static readonly TextureHandle White = new(1);

    /// <summary>A normal map without any tilt: what a material uses when it has none of its own. Slot 2.</summary>
    public static readonly TextureHandle FlatNormal = new(2);
}

