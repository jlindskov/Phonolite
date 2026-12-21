using Phonolite.Platform;
using Phonolite.Rendering.Vulkan;

namespace Phonolite.Rendering;

/// <summary>The one place that picks the rendering backend, like WindowFactory does for windows.</summary>
public static class RendererFactory
{
    public static IRenderer Create(IWindow window, bool enableFrameCapture)
    {
        // The renderer needs a surface; only windows that can make one implement this (internal) interface.
        if (window is not IVulkanSurfaceSource surfaceSource)
            throw new NotSupportedException($"{window.GetType().Name} can't create a Vulkan surface");

        return new VulkanRenderer(window, surfaceSource, enableFrameCapture);
    }
}
