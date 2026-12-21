using Brutal.VulkanApi;

namespace Phonolite.Rendering.Vulkan;

internal static class Barriers
{
    public static readonly VkImageSubresourceRange Color = new()
    {
        AspectMask = VkImageAspectFlags.ColorBit,
        LevelCount = 1,
        LayerCount = 1,
    };
}