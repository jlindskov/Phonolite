using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// What a layer draws with, handed to Layer.OnRender. Only valid inside OnRender: it collects this frame's
/// draws, and the renderer draws them once every layer is done. So don't keep it and call it later.
/// </summary>
public interface IRenderContext
{
    /// <summary>Sets what every draw in the frame shares (the camera and the lights). Call it once per frame, before any DrawMesh.
    /// The point lights are copied, so the span only has to be valid during the call. At most 64.
    /// A <paramref name="debugView"/> shows one thing as colours, on everything drawn with the Lit shader.</summary>
    void BeginScene(CameraView camera, DirectionalLight directionalLight, ReadOnlySpan<PointLight> pointLights,
        DebugView debugView = DebugView.None);

    /// <summary>Draws a mesh made with IRenderer.CreateMesh, placed in the world by <paramref name="model"/>.
    /// Without a material it gets the default one, which shows the checkerboard.</summary>
    void DrawMesh(MeshHandle mesh, float4x4 model, MaterialHandle material = default);
}
