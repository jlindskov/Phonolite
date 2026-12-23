using Brutal.StbApi;

namespace Phonolite.Rendering;

public static class TextureLoader
{
    public static TextureHandle Load(IRenderer renderer, string path)
    {
        
        var fullPath = Path.Combine(AppContext.BaseDirectory, "assets", path);
        
        using var img = Stb.Load(fullPath, 4);
      
        if (img.IsNull())
        {
            if (Stb.TryGetFailureReason(out var reason))
            {
                throw new InvalidOperationException($"Failed image load. Failure {reason}. Path: {fullPath}"); 
            }

            throw new InvalidOperationException($"Failed image load. Failure Unknown. Path: {fullPath}");
        }
        
        var texture = renderer.CreateTexture(img.AsSpan(), img.Width, img.Height, path);

        return texture; 
    }
}