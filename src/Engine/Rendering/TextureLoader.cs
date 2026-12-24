using Brutal.StbApi;

namespace Phonolite.Rendering;

public static class TextureLoader
{
    public static TextureHandle Load(IRenderer renderer, string path, TextureSpecification spec = default)
    {
        var fullPath = Path.Combine(AppContext.BaseDirectory, "assets", path);
        using var img = Stb.Load(fullPath, 4);
        return LoadTexture(renderer, img, path, spec);
    }
    
    public static TextureHandle LoadFromMemory(IRenderer renderer, ReadOnlySpan<byte> bytes, string name,
        TextureSpecification spec = default)
    {
        using var img = Stb.LoadFromMemory(bytes, 4);
        return LoadTexture(renderer, img, name, spec);
    }
    
    private static TextureHandle LoadTexture(IRenderer renderer, StbImage8 img, string name, TextureSpecification spec)
    {
        if (img.IsNull())
        {
            if (Stb.TryGetFailureReason(out var reason))
            {
                throw new InvalidOperationException($"Failed to load texture '{name}': {reason}");
            }

            throw new InvalidOperationException($"Failed to load texture '{name}': unknown reason");
        }
        
        return renderer.CreateTexture(img.AsSpan(), img.Width, img.Height, name, spec);
    }
}