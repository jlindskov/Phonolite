using Brutal.VulkanApi;

namespace Phonolite.Rendering.Vulkan;

internal static class Barriers
{
    /// <summary>The whole of a colour image with one mip level and one layer (swapchain images).</summary>
    public static readonly VkImageSubresourceRange Color = new()
    {
        AspectMask = VkImageAspectFlags.ColorBit,
        LevelCount = 1,
        LayerCount = 1,
    };

    /// <summary>The whole of a depth-only image (D32SFloat has no stencil, so DepthBit alone).</summary>
    public static readonly VkImageSubresourceRange Depth = new()
    {
        AspectMask = VkImageAspectFlags.DepthBit,
        LevelCount = 1,
        LayerCount = 1,
    };
}
