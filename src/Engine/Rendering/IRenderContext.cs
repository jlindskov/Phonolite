using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// What a layer draws with, handed to Layer.OnRender. Only valid inside OnRender: it records into this frame's
/// command buffer, so don't keep it and call it later.
/// </summary>
public interface IRenderContext
{
    /// <summary>Draws a mesh made with IRenderer.CreateMesh, moved by <paramref name="offset"/> (clip space for now).</summary>
    void DrawMesh(MeshHandle mesh, float2 offset);
}
