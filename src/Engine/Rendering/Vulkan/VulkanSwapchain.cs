using System.Diagnostics.CodeAnalysis;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;
using Phonolite.Core;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The swapchain images, their views and render-finished semaphores, plus the images a frame is
/// drawn into: colour and depth, the same size but with several samples per pixel (MSAA).
/// Recreate() rebuilds all of it in place (resize), so the renderer's reference stays valid.
/// </summary>
internal sealed class VulkanSwapchain : IDisposable
{
    /// <summary>D32 float: guaranteed on desktop GPUs, no stencil. Same as Crest.</summary>
    public const VkFormat DepthFormat = VkFormat.D32SFloat;

    /// <summary>
    /// MSAA: samples per pixel, which smooths the edges of triangles. Every GPU supports 4. The pipelines must use
    /// the same number.
    /// </summary>
    public const VkSampleCountFlags SampleCount = VkSampleCountFlags._4Bit;

    public VkSwapchainKHR Handle { get; private set; }

    public VkFormat Format { get; private set; }        // pipelines need it later (ColorAttachmentFormats)
    public VkExtent2D Extent { get; private set; }      // RenderArea, viewport
    public int ImageCount => _images.Length;
    public VkImage GetImage(int index) => _images[index];
    public VkImageView GetImageView(int index) => _imageViews[index];
    public VkSemaphore GetRenderFinished(int index) => _renderFinished[index];

    /// <summary>
    /// What a frame is drawn into. A window can't show 4 samples per pixel, so it's averaged (resolved)
    /// into the swapchain image at the end.
    /// </summary>
    public VkImage ColorImage => _colorImage;
    public VkImageView ColorView => _colorView;
    public VkImage DepthImage => _depthImage;
    public VkImageView DepthView => _depthView;

    private VkImage[] _images;
    private VkImageView[] _imageViews;
    private VkSemaphore[] _renderFinished;

    // One of each is enough even with 2 frames in flight: the barrier at the start of each frame
    // makes a frame wait until the previous one has finished with them.
    private VkImage _colorImage;
    private VmaAllocation _colorAllocation;
    private VkImageView _colorView;
    private VkImage _depthImage;
    private VmaAllocation _depthAllocation;
    private VkImageView _depthView;

    private readonly VulkanContext _context;
    private bool _disposed;

    public VulkanSwapchain(VulkanContext context, int2 framebufferSize)
    {
        _context = context;
        Create(framebufferSize, VkSwapchainKHR.NullHandle);
    }

    /// <summary>
    /// Rebuilds the swapchain and its colour and depth images at a new size. Waits for the GPU first: a resize is rare,
    /// so the stall is the simple, safe choice.
    /// Returns false, changing nothing, when the surface is currently 0x0 (minimized); try again later.
    /// </summary>
    public bool Recreate(int2 framebufferSize)
    {
        // Ask the surface, not just the window: when minimizing, Windows reports a 0x0 surface before
        // GLFW's framebuffer size catches up, and a 0x0 swapchain is invalid.
        var current = _context.PhysicalDevice.GetSurfaceCapabilitiesKHR(_context.Surface).CurrentExtent;
        if (current.Width == 0 || current.Height == 0)
            return false;

        _context.Device.WaitIdle();

        var oldSwapchain = Handle;
        DestroySizedResources();

        // Passing the old swapchain lets the driver hand its resources over to the new one.
        Create(framebufferSize, oldSwapchain);
        _context.Device.DestroySwapchainKHR(oldSwapchain, null);

        Log.Core.Trace($"Swapchain recreated at {Extent.Width}x{Extent.Height}");
        return true;
    }

    [MemberNotNull(nameof(_images), nameof(_imageViews), nameof(_renderFinished))]
    private void Create(int2 framebufferSize, VkSwapchainKHR oldSwapchain)
    {
        var capabilities = _context.PhysicalDevice.GetSurfaceCapabilitiesKHR(_context.Surface);

        // CurrentExtent is 0xFFFFFFFF (-1 as an int) when the surface lets the swapchain pick its size.
        var extent = capabilities.CurrentExtent;
        if (extent.Width == -1 && extent.Height == -1)
            extent = new VkExtent2D(
                Math.Clamp(framebufferSize.X, capabilities.MinImageExtent.Width, capabilities.MaxImageExtent.Width),
                Math.Clamp(framebufferSize.Y, capabilities.MinImageExtent.Height, capabilities.MaxImageExtent.Height)
            );

        // Ask for double buffering, within the surface's limits (a MaxImageCount of 0 means no limit).
        var imageCount = Math.Max(capabilities.MinImageCount, 2);
        if (capabilities.MaxImageCount > 0)
            imageCount = Math.Min(imageCount, capabilities.MaxImageCount);

        // Opaque if the surface supports it, otherwise the first mode it does support.
        VkCompositeAlphaFlagsKHR[] alphaModes =
        [
            VkCompositeAlphaFlagsKHR.OpaqueBitKHR,
            VkCompositeAlphaFlagsKHR.PreMultipliedBitKHR,
            VkCompositeAlphaFlagsKHR.PostMultipliedBitKHR,
            VkCompositeAlphaFlagsKHR.InheritBitKHR,
        ];
        var compositeAlpha = alphaModes.First(mode => (capabilities.SupportedCompositeAlpha & mode) != 0);

        Span<VkSurfaceFormatKHR> surfaceFormats =
            stackalloc VkSurfaceFormatKHR[_context.PhysicalDevice.GetSurfaceFormatsKHR_Count(_context.Surface)];
        _context.PhysicalDevice.GetSurfaceFormatsKHR_Write(_context.Surface, surfaceFormats);
        var chosen = surfaceFormats[0];
        foreach (var f in surfaceFormats)
        {
            if (f.Format == VkFormat.B8G8R8A8SRGB && f.ColorSpace == VkColorSpaceKHR.SRGBNonlinearKHR)
            {
                chosen = f;
                break;
            }
        }
        Format = chosen.Format;
        Extent = extent;

        Handle = _context.Device.CreateSwapchainKHR(
            new VkSwapchainCreateInfoKHR
            {
                Surface = _context.Surface,
                MinImageCount = imageCount,
                ImageFormat = Format,
                ImageColorSpace = chosen.ColorSpace,
                ImageExtent = extent,
                ImageArrayLayers = 1,
                ImageUsage = VkImageUsageFlags.ColorAttachmentBit,
                ImageSharingMode = VkSharingMode.Exclusive,
                PreTransform = capabilities.CurrentTransform,
                CompositeAlpha = compositeAlpha,
                PresentMode = VkPresentModeKHR.FifoKHR,
                Clipped = true,
                OldSwapchain = oldSwapchain,
            },
            null
        );
        _context.Device.SetDebugName(Handle, "Swapchain");

        _images = new VkImage[_context.Device.GetSwapchainImagesKHR_Count(Handle)];
        _context.Device.GetSwapchainImagesKHR_Write(Handle, _images);

        _imageViews = new VkImageView[_images.Length];
        _renderFinished = new VkSemaphore[_images.Length];
        for (var i = 0; i < _images.Length; i++)
        {
            _context.Device.SetDebugName(_images[i], $"Swapchain image {i}");

            _imageViews[i] = _context.Device.CreateImageView(
                new VkImageViewCreateInfo
                {
                    Image = _images[i],
                    ViewType = VkImageViewType._2D,
                    Format = Format,
                    SubresourceRange = Barriers.Color,
                },
                null
            );
            _context.Device.SetDebugName(_imageViews[i], $"Swapchain view {i}");

            _renderFinished[i] = _context.Device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
            _context.Device.SetDebugName(_renderFinished[i], $"Swapchain render finished {i}");
        }

        CreateRenderTarget(Format, VkImageUsageFlags.ColorAttachmentBit, Barriers.Color, "MSAA colour",
            out _colorImage, out _colorAllocation, out _colorView);
        CreateRenderTarget(DepthFormat, VkImageUsageFlags.DepthStencilAttachmentBit, Barriers.Depth, "Depth",
            out _depthImage, out _depthAllocation, out _depthView);
    }

    /// <summary>An image to draw into, the size of the window, with SampleCount samples per pixel.</summary>
    private void CreateRenderTarget(
        VkFormat format, VkImageUsageFlags usage, VkImageSubresourceRange range, string name,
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
                Samples = SampleCount,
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

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        DestroySizedResources();
        _context.Device.DestroySwapchainKHR(Handle, null);
    }

    /// <summary>
    /// Everything except the swapchain handle itself, which Recreate keeps alive until the new one exists.
    /// (The swapchain images belong to the swapchain, so they go when it's destroyed.)
    /// </summary>
    private void DestroySizedResources()
    {
        _context.Device.DestroyImageView(_colorView, null);
        _context.Allocator.DestroyImage(_colorImage, _colorAllocation);
        _context.Device.DestroyImageView(_depthView, null);
        _context.Allocator.DestroyImage(_depthImage, _depthAllocation);

        foreach (var semaphore in _renderFinished)
            _context.Device.DestroySemaphore(semaphore, null);
        foreach (var imageView in _imageViews)
            _context.Device.DestroyImageView(imageView, null);

        // Forget the destroyed handles, so if Create then throws, Dispose doesn't destroy them a second time.
        // (Destroying a null handle is allowed in Vulkan and VMA, so Dispose is safe either way.)
        _colorView = default;
        _colorImage = default;
        _colorAllocation = default;
        _depthView = default;
        _depthImage = default;
        _depthAllocation = default;
        _renderFinished = [];
        _imageViews = [];
    }
}
