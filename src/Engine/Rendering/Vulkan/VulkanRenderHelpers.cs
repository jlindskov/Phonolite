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

    /// <summary>
    /// Part of a colour image with mipmaps: <paramref name="levelCount"/> levels, starting at
    /// <paramref name="firstLevel"/> (0 = full size).
    /// </summary>
    public static VkImageSubresourceRange ColorMips(int firstLevel, int levelCount) => new()
    {
        AspectMask = VkImageAspectFlags.ColorBit,
        BaseMipLevel = firstLevel,
        LevelCount = levelCount,
        LayerCount = 1,
    };

    /// <summary>The whole of a depth-only image (D32SFloat has no stencil, so DepthBit alone).</summary>
    public static readonly VkImageSubresourceRange Depth = new()
    {
        AspectMask = VkImageAspectFlags.DepthBit,
        LevelCount = 1,
        LayerCount = 1,
    };
    
    // Deliberately coarse: waits for all earlier GPU work and blocks all later work.
    // Correct for any layout change; narrow the stages per transition if profiling ever shows it matters.
    public static unsafe void TransitionImage(
        CommandBuffer commandBuffer,
        VkImage image,
        VkImageSubresourceRange range,
        VkImageLayout from,
        VkImageLayout to
    )
    {
        var barrier = new VkImageMemoryBarrier2
        {
            SrcStageMask = VkPipelineStageFlags2.AllCommandsBit,
            SrcAccessMask = VkAccessFlags2.MemoryWriteBit,
            DstStageMask = VkPipelineStageFlags2.AllCommandsBit,
            DstAccessMask = VkAccessFlags2.MemoryWriteBit | VkAccessFlags2.MemoryReadBit,
            OldLayout = from,
            NewLayout = to,
            Image = image,
            SubresourceRange = range,
        };

        commandBuffer.PipelineBarrier2(new VkDependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            ImageMemoryBarriers = &barrier,
        });
    }

    // Waits only for what "from" did, and blocks only what "to" does.
    public static unsafe void TransitionImage(
        CommandBuffer commandBuffer,
        VkImage image,
        VkImageSubresourceRange range,
        TextureUse from,
        TextureUse to
    )
    {
        var barrier = new VkImageMemoryBarrier2
        {
            SrcStageMask = from.Stage,
            SrcAccessMask = from.Access,
            DstStageMask = to.Stage,
            DstAccessMask = to.Access,
            OldLayout = from.Layout,
            NewLayout = to.Layout,
            Image = image,
            SubresourceRange = range,
        };

        commandBuffer.PipelineBarrier2(new VkDependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            ImageMemoryBarriers = &barrier,
        });
    }
}
