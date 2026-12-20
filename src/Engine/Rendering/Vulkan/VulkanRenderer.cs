using Brutal.VulkanApi;
using Phonolite.Platform;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan implementation of IRenderer. In 6.1 it only owns the context (instance, device, queue, VMA);
/// 6.2 adds the swapchain and frames in flight here.
/// </summary>
internal sealed class VulkanRenderer : IRenderer
{
    private readonly VulkanContext _context;
    private bool _disposed;

    public VulkanRenderer(IVulkanSurfaceSource surfaceSource)
    {
        _context = new VulkanContext(surfaceSource);
    }

    public string DeviceName => _context.DeviceName;

    public void WaitIdle() => _context.Device.WaitIdle();

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _context.Dispose();
    }
}
