using System.Diagnostics.CodeAnalysis;
using Brutal.Numerics;
using Brutal.VulkanApi;

namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanSwapchain : IDisposable
{
    public VkSwapchainKHR Handle { get; private set; } 
    
    public VkFormat Format { get; private set; }        // pipelines need it later (ColorAttachmentFormats)
    public VkExtent2D Extent { get; private set; }      // RenderArea, viewport
    public int ImageCount => _images.Length;
    public VkImage GetImage(int index) => _images[index];
    public VkImageView GetImageView(int index) => _imageViews[index];
    public VkSemaphore GetRenderFinished(int index) => _renderFinished[index];
    VkImage[] _images;
    VkImageView[] _imageViews;
    VkSemaphore[] _renderFinished;
    
    private readonly VulkanContext _context;
    
    public VulkanSwapchain(VulkanContext context, int2 framebufferSize)
    {
        _context = context;
        Create(framebufferSize);
        
    }

    [MemberNotNull(nameof(_images), nameof(_imageViews), nameof(_renderFinished))]
    private void Create(int2 framebufferSize)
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
            },
            null
        );

        _images = new VkImage[_context.Device.GetSwapchainImagesKHR_Count(Handle)];
        _context.Device.GetSwapchainImagesKHR_Write(Handle, _images);
        
        _imageViews = new VkImageView[_images.Length];
        for (var i = 0; i < _images.Length; i++)
            _imageViews[i] = _context.Device.CreateImageView(
                new VkImageViewCreateInfo
                {
                    Image = _images[i],
                    ViewType = VkImageViewType._2D,
                    Format = chosen.Format,
                    SubresourceRange = Barriers.Color,
                },
                null
            );

      
        _renderFinished = _images.Select(_ => _context.Device.CreateSemaphore(new VkSemaphoreCreateInfo(), null)).ToArray();
    }

    public void Dispose()
    {
        DestroyResources();
    }

    private void DestroyResources()
    {
        foreach (var semaphore in _renderFinished)
            _context.Device.DestroySemaphore(semaphore, null);
        foreach (var imageView in _imageViews)
            _context.Device.DestroyImageView(imageView, null);
        _context.Device.DestroySwapchainKHR(Handle, null);
    }
}