using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The images the scene is drawn into: colour and depth, with several samples per pixel (MSAA), and the resolved image
/// with one. Has its own size, so it knows nothing about the window. Recreate() makes the images again in place, so the renderer's reference stays valid.
/// </summary>
internal sealed class VulkanSceneRenderTarget : IDisposable
{
    /// <summary>D32 float: guaranteed on desktop GPUs, no stencil. Same as Crest.</summary>
    public const VkFormat DepthFormat = VkFormat.D32SFloat;

    /// <summary>
    /// MSAA: samples per pixel, which smooths the edges of triangles. Every GPU supports 4. The pipelines must use
    /// the same number.
    /// </summary>
    public const VkSampleCountFlags SampleCount = VkSampleCountFlags._4Bit;

    /// <summary>
    /// What a frame is drawn into. The next pass needs one colour per pixel, so at the end the samples are averaged
    /// into ResolvedImage.
    /// </summary>
    public VkImage ColorImage => _colorImage;
    public VkImageView ColorView => _colorView;
    public VkImage DepthImage => _depthImage;
    public VkImageView DepthView => _depthView;

    /// <summary>
    /// The averaged colours, with one sample per pixel. Unlike the other two, a shader can read it: the tonemap pass does.
    /// </summary>
    public VkImage ResolvedImage => _resolvedImage;
    public VkImageView ResolvedView => _resolvedView;
    
    // One of each is enough even with 2 frames in flight: the barrier at the start of each frame
    // makes a frame wait until the previous one has finished with them.
    private VkImage _colorImage;
    private VmaAllocation _colorAllocation;
    private VkImageView _colorView;
    private VkImage _depthImage;
    private VmaAllocation _depthAllocation;
    private VkImageView _depthView;
    private VkImage _resolvedImage;
    private VmaAllocation _resolvedAllocation;
    private VkImageView _resolvedView;
    
    private readonly VulkanContext _context;
    private bool _disposed;
    
    public VkExtent2D Extent { get; private set; }   // RenderArea, viewport
    public VkFormat ColorFormat { get; }             // the pipelines that draw the scene must use the same

    public VulkanSceneRenderTarget(VulkanContext context, VkExtent2D extent, VkFormat colorFormat)
    {
        _context = context;
        ColorFormat = colorFormat;
        Create(extent);
    }

    /// <summary>Makes the images again at a new size. The GPU must be idle.</summary>
    public void Recreate(VkExtent2D extent)
    {
        DestroyImages();
        Create(extent);
    }

    private void Create(VkExtent2D extent)
    {
        Extent = extent;
        CreateRenderTarget(ColorFormat, VkImageUsageFlags.ColorAttachmentBit, Barriers.Color, "MSAA colour", SampleCount,
            out _colorImage, out _colorAllocation, out _colorView);
        CreateRenderTarget(DepthFormat, VkImageUsageFlags.DepthStencilAttachmentBit, Barriers.Depth, "Depth", SampleCount,
            out _depthImage, out _depthAllocation, out _depthView);
        // Same format as the MSAA colour: Vulkan can only average into an image of the same format.
        CreateRenderTarget(ColorFormat, VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.SampledBit,
            Barriers.Color, "Resolved colour", VkSampleCountFlags._1Bit,
            out _resolvedImage, out _resolvedAllocation, out _resolvedView);
    }

    /// <summary>An image to draw into, the size of Extent.</summary>
    private void CreateRenderTarget(
        VkFormat format, VkImageUsageFlags usage, VkImageSubresourceRange range, string name, VkSampleCountFlags sampleCount,
        out VkImage image, out VmaAllocation allocation, out VkImageView view)
    {
        var result = _context.Allocator.CreateImage(
            new VkImageCreateInfo
            {
                ImageType = VkImageType._2D,
                Format = format,
                Extent = new VkExtent3D(Extent.Width, Extent.Height, 1),
                MipLevels = 1,
                ArrayLayers = 1,
                Samples = sampleCount,
                Tiling = VkImageTiling.Optimal,
                Usage = usage,
                SharingMode = VkSharingMode.Exclusive,
                InitialLayout = VkImageLayout.Undefined,
            },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
                // VMA's advice for render targets: their own memory block, since they're big and get recreated.
                Flags = VmaAllocationCreateFlags.DedicatedMemoryBit,
            },
            out image,
            out allocation,
            out _
        );
        if (result != VkResult.Success)
            throw new InvalidOperationException($"Creating the {name} image failed: {result}");
        _context.Device.SetDebugName(image, $"{name} image");

        view = _context.Device.CreateImageView(
            new VkImageViewCreateInfo
            {
                Image = image,
                ViewType = VkImageViewType._2D,
                Format = format,
                SubresourceRange = range,
            },
            null
        );
        _context.Device.SetDebugName(view, $"{name} view");
    }

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        DestroyImages();
    }

    private void DestroyImages()
    {
        _context.Device.DestroyImageView(_colorView, null);
        _context.Allocator.DestroyImage(_colorImage, _colorAllocation);
        _context.Device.DestroyImageView(_depthView, null);
        _context.Allocator.DestroyImage(_depthImage, _depthAllocation);
        _context.Device.DestroyImageView(_resolvedView, null);
        _context.Allocator.DestroyImage(_resolvedImage, _resolvedAllocation);

        // Forget the destroyed handles, so if Create then throws, Dispose doesn't destroy them a second time.
        // (Destroying a null handle is allowed in Vulkan and VMA, so Dispose is safe either way.)
        _colorView = default;
        _colorImage = default;
        _colorAllocation = default;
        _depthView = default;
        _depthImage = default;
        _depthAllocation = default;
        _resolvedView = default;
        _resolvedImage = default;
        _resolvedAllocation = default;
    }
}