using System.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanTexture : IDisposable
{
    public VkImage Image { get; }
    public VkImageView View { get; }
    
    public int MipLevels { get; }
    
    private readonly VulkanContext _context;
    private readonly VmaAllocation _allocation;
    private bool _disposed;

    public VulkanTexture(VulkanContext context, int width, int height, string debugName, TextureSpecification spec = default)
    {
        _context = context;
        
        MipLevels = BitOperations.Log2((uint)Math.Max(width, height)) + 1; 
        
        var format = spec.ColorSpace switch
        {
            TextureColorSpace.Linear => VkFormat.R8G8B8A8UNorm,
            _ => VkFormat.R8G8B8A8SRGB,   // _ means anything else
        };
        
        var result = _context.Allocator.CreateImage(
            new VkImageCreateInfo
            {
                ImageType = VkImageType._2D,
                Format = format,
                Extent = new VkExtent3D(width, height, 1),
                MipLevels = MipLevels,
                ArrayLayers = 1,
                Samples = VkSampleCountFlags._1Bit,
                Tiling = VkImageTiling.Optimal,
                Usage = VkImageUsageFlags.SampledBit | VkImageUsageFlags.TransferDstBit | VkImageUsageFlags.TransferSrcBit,
                SharingMode = VkSharingMode.Exclusive,
                InitialLayout = VkImageLayout.Undefined,
            },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
            },
            out var image,
            out _allocation,
            out _
        );
        
        Image = image;
        
        if (result != VkResult.Success)
            throw new InvalidOperationException($"Creating texture failed: {result}");
        _context.Device.SetDebugName(Image, debugName);
        
       

        View = _context.Device.CreateImageView(
            new VkImageViewCreateInfo
            {
                Image = Image,
                ViewType = VkImageViewType._2D,
                Format = format,
                SubresourceRange = Barriers.ColorMips(0, MipLevels),
            },
            null
        );
        
        _context.Device.SetDebugName(View, $"{debugName} View");

    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _context.Device.DestroyImageView(View, null); 
        _context.Allocator.DestroyImage(Image, _allocation);
    }
}