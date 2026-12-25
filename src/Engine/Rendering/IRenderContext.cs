using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// What a layer draws with, handed to Layer.OnRender. Only valid inside OnRender: it records into this frame's
/// command buffer, so don't keep it and call it later.
/// </summary>
public interface IRenderContext
{
    /// <summary>Sets what every draw in the frame shares (the camera and the light). Call it once per frame, before any DrawMesh.
    /// A <paramref name="debugView"/> shows one thing as colours, on everything drawn with the Lit shader.</summary>
    void BeginScene(CameraView camera, DirectionalLight directionalLight, DebugView debugView = DebugView.None);

    /// <summary>Draws a mesh made with IRenderer.CreateMesh, placed in the world by <paramref name="model"/>.
    /// Without a material it gets the default one, which shows the checkerboard.</summary>
    void DrawMesh(MeshHandle mesh, float4x4 model, MaterialHandle material = default);
}
