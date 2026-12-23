using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// What a layer draws with, handed to Layer.OnRender. Only valid inside OnRender: it records into this frame's
/// command buffer, so don't keep it and call it later.
/// </summary>
public interface IRenderContext
{
    /// <summary>Sets the camera for the draws that follow. Call it before DrawMesh.</summary>
    void SetCamera(Camera camera);

    /// <summary>Draws a mesh made with IRenderer.CreateMesh, placed in the world by <paramref name="model"/>.
    /// Without a texture it gets the default checkerboard.</summary>
    void DrawMesh(MeshHandle mesh, float4x4 model, TextureHandle texture = default);
}
