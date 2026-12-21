namespace Phonolite.Rendering;

/// <summary>
/// The engine's view of the GPU. No Vulkan types appear here or anywhere else outside Rendering/Vulkan,
/// which fixes Crest's leak (GPUBufferVulkan in Model, raw GPU addresses in GPUContext).
/// Grows over Step 6: 6.2 adds BeginFrame/EndFrame and a clear colour, 6.3 handles resize.
/// </summary>
public interface IRenderer : IDisposable
{
    /// <summary>The GPU in use, e.g. "NVIDIA GeForce RTX 4070".</summary>
    string DeviceName { get; }

    /// <summary>Blocks until the GPU has finished all submitted work (shutdown, swapchain rebuilds).</summary>
    void WaitIdle();
    
    IRenderContext? BeginFrame();
    void EndFrame();
}
