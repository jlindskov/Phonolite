using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The shadow map: a depth image of the scene as the sun sees it. Each pixel holds how close the first thing the light
/// hits is. Its size has nothing to do with the window, so it's made once and never again.
/// </summary>
internal sealed class VulkanShadowMap : IDisposable
{
    /// <summary>The same as the scene's depth, and reversed like it: 1 = close to the sun, 0 = far away or nothing.</summary>
    public const VkFormat Format = VkFormat.D32SFloat;

    /// <summary>Pixels along each side. More makes the shadows sharper, but doubling it takes 4 times the memory.</summary>
    private const int Size = 2048;

    // One is enough even with 2 frames in flight, as in VulkanSceneRenderTarget: the barrier before the shadow pass waits
    // until the previous frame has finished reading it.
    public VkImage Image { get; }
    public VkImageView View { get; }
    public VkExtent2D Extent { get; } = new(Size, Size);

    private readonly VulkanContext _context;
    private readonly VmaAllocation _allocation;
    private bool _disposed;

    public VulkanShadowMap(VulkanContext context)
    {
        _context = context;

        var result = context.Allocator.CreateImage(
            new VkImageCreateInfo
            {
                ImageType = VkImageType._2D,
                Format = Format,
                Extent = new VkExtent3D(Size, Size, 1),
                MipLevels = 1,
                ArrayLayers = 1,
                Samples = VkSampleCountFlags._1Bit,
                Tiling = VkImageTiling.Optimal,
                // Drawn into by the shadow pass, then read by a shader.
                Usage = VkImageUsageFlags.DepthStencilAttachmentBit | VkImageUsageFlags.SampledBit,
                SharingMode = VkSharingMode.Exclusive,
                InitialLayout = VkImageLayout.Undefined,
            },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
                Flags = VmaAllocationCreateFlags.DedicatedMemoryBit,   // VMA's advice for render targets
            },
            out var image,
            out _allocation,
            out _
        );
        if (result != VkResult.Success)
            throw new InvalidOperationException($"Creating the shadow map failed: {result}");
        Image = image;
        context.Device.SetDebugName(Image, "Shadow map image");

        View = context.Device.CreateImageView(
            new VkImageViewCreateInfo
            {
                Image = Image,
                ViewType = VkImageViewType._2D,
                Format = Format,
                SubresourceRange = Barriers.Depth,
            },
            null
        );
        context.Device.SetDebugName(View, "Shadow map view");
    }

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _context.Device.DestroyImageView(View, null);
        _context.Allocator.DestroyImage(Image, _allocation);
    }
}
