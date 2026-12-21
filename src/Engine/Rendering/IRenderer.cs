namespace Phonolite.Rendering;

/// <summary>
/// The engine's view of the GPU. No Vulkan types appear here or anywhere else outside Rendering/Vulkan,
/// which fixes Crest's leak (GPUBufferVulkan in Model, raw GPU addresses in GPUContext): game code gets
/// handles (MeshHandle) and an IRenderContext to draw with, never buffers or command buffers.
/// </summary>
public interface IRenderer : IDisposable
{
    /// <summary>The GPU in use, e.g. "NVIDIA GeForce RTX 4070".</summary>
    string DeviceName { get; }

    /// <summary>Blocks until the GPU has finished all submitted work (shutdown, swapchain rebuilds).</summary>
    void WaitIdle();

    /// <summary>
    /// Starts a frame and returns the context layers draw with, or null when there's nothing to draw this frame
    /// (minimized, or the swapchain is being rebuilt). Call EndFrame only if this returned a context.
    /// </summary>
    IRenderContext? BeginFrame();

    /// <summary>Submits the frame's commands and presents the image.</summary>
    void EndFrame();

    /// <summary>
    /// Uploads a mesh to the GPU and returns its handle. Blocks until the upload has finished, so call it at load
    /// time (e.g. OnAttach), not every frame. The renderer owns the mesh until shutdown. Indices form a triangle list.
    /// </summary>
    MeshHandle CreateMesh(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices);
}
