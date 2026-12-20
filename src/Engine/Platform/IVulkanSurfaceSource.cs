namespace Phonolite.Platform;

/// <summary>
/// What the Vulkan renderer needs from a window, without knowing which windowing library made it.
/// A window backend (GLFW today, maybe SDL later) implements this; the renderer asks for it with
/// `window as IVulkanSurfaceSource`. Internal: game code never sees it.
/// Only raw numbers cross this line (nint instance, ulong surface), so Platform needs no Vulkan types
/// and Rendering needs no GLFW types.
/// </summary>
internal interface IVulkanSurfaceSource
{
    /// <summary>Instance extensions the window system needs (e.g. VK_KHR_surface, VK_KHR_win32_surface).</summary>
    IReadOnlyCollection<string> RequiredVulkanInstanceExtensions { get; }

    /// <summary>Creates a VkSurfaceKHR for this window. The caller owns it and destroys it.</summary>
    ulong CreateVulkanSurface(nint vkInstance);
}
