using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Draws ImGui on top of the finished frame.
/// BRUTAL's ImGui backend doesn't support dynamic rendering (which the rest of Phonolite uses), so the UI gets its own
/// old-style render pass, with one framebuffer per swapchain image. It keeps what's already in the image and has no depth.
/// </summary>
internal sealed class VulkanImGui : IDisposable
{
    private readonly VulkanContext _context;
    private readonly VulkanSwapchain _swapchain;
    private readonly VkRenderPass _renderPass;
    private readonly VulkanBackend _backend;
    private VkFramebuffer[] _framebuffers = [];
    private bool _disposed;

    /// <param name="context">The device to draw with.</param>
    /// <param name="swapchain">Whose images to draw on.</param>
    /// <param name="framesInFlight">How many copies of the UI's vertex data are needed, so the GPU never reads one being written.</param>
    public VulkanImGui(VulkanContext context, VulkanSwapchain swapchain, int framesInFlight)
    {
        _context = context;
        _swapchain = swapchain;
        _renderPass = CreateRenderPass(context, swapchain.Format);
        context.Device.SetDebugName(_renderPass, "ImGui render pass");
        CreateFramebuffers();

        _backend = new VulkanBackend(new VulkanBackend.CreateInfo
        {
            Device = context.Device,
            GraphicsQueue = context.GraphicsQueue,
            RenderPass = _renderPass,
            MinImageCount = framesInFlight,
            ImageCount = framesInFlight,
            SampleCount = VkSampleCountFlags._1Bit,
            DescriptorPoolSize = 64,   // fonts, plus any textures shown in the UI later
        });

        if (swapchain.Format is VkFormat.B8G8R8A8SRGB or VkFormat.R8G8B8A8SRGB)
            ConvertStyleToLinear();
    }

    /// <summary>
    /// Records the UI. Call outside BeginRendering, with the swapchain image in ColorAttachmentOptimal; it stays there.
    /// </summary>
    public void Draw(CommandBuffer commandBuffer, int imageIndex)
    {
        commandBuffer.BeginRenderPass(
            new VkRenderPassBeginInfo
            {
                RenderPass = _renderPass,
                Framebuffer = _framebuffers[imageIndex],
                RenderArea = new VkRect2D(_swapchain.Extent),
            },
            VkSubpassContents.Inline
        );
        _backend.RenderDrawData(ImGui.GetDrawData(), commandBuffer);
        commandBuffer.EndRenderPass();
    }

    /// <summary>Call after the swapchain was rebuilt (which leaves the GPU idle): its images are new ones.</summary>
    public void OnSwapchainRecreated()
    {
        DestroyFramebuffers();
        CreateFramebuffers();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _backend.Dispose();
        DestroyFramebuffers();
        _context.Device.DestroyRenderPass(_renderPass, null);
    }

    private static unsafe VkRenderPass CreateRenderPass(VulkanContext context, VkFormat format)
    {
        var attachment = new VkAttachmentDescription
        {
            Format = format,
            Samples = VkSampleCountFlags._1Bit,
            LoadOp = VkAttachmentLoadOp.Load,   // keep the scene that's already there
            StoreOp = VkAttachmentStoreOp.Store,
            StencilLoadOp = VkAttachmentLoadOp.DontCare,
            StencilStoreOp = VkAttachmentStoreOp.DontCare,
            InitialLayout = VkImageLayout.ColorAttachmentOptimal,
            FinalLayout = VkImageLayout.ColorAttachmentOptimal,   // EndFrame moves it to PresentSrc, UI or not
        };
        var colorReference = new VkAttachmentReference
        {
            Attachment = 0,
            Layout = VkImageLayout.ColorAttachmentOptimal,
        };
        var subpass = new VkSubpassDescription
        {
            PipelineBindPoint = VkPipelineBindPoint.Graphics,
            ColorAttachmentCount = 1,
            ColorAttachments = &colorReference,
        };
        // Wait until the scene's colours are written before blending the UI over them.
        var dependency = new VkSubpassDependency
        {
            SrcSubpass = VK.SUBPASS_EXTERNAL,
            DstSubpass = 0,
            SrcStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit,
            DstStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit,
            SrcAccessMask = VkAccessFlags.ColorAttachmentWriteBit,
            DstAccessMask = VkAccessFlags.ColorAttachmentReadBit | VkAccessFlags.ColorAttachmentWriteBit,
        };

        return context.Device.CreateRenderPass(
            new VkRenderPassCreateInfo
            {
                AttachmentCount = 1,
                Attachments = &attachment,
                SubpassCount = 1,
                Subpasses = &subpass,
                DependencyCount = 1,
                Dependencies = &dependency,
            },
            null
        );
    }

    private unsafe void CreateFramebuffers()
    {
        _framebuffers = new VkFramebuffer[_swapchain.ImageCount];
        for (int i = 0; i < _framebuffers.Length; i++)
        {
            var view = _swapchain.GetImageView(i);
            _framebuffers[i] = _context.Device.CreateFramebuffer(
                new VkFramebufferCreateInfo
                {
                    RenderPass = _renderPass,
                    AttachmentCount = 1,
                    Attachments = &view,
                    Width = _swapchain.Extent.Width,
                    Height = _swapchain.Extent.Height,
                    Layers = 1,
                },
                null
            );
            _context.Device.SetDebugName(_framebuffers[i], $"ImGui framebuffer {i}");
        }
    }

    private void DestroyFramebuffers()
    {
        foreach (var framebuffer in _framebuffers)
            _context.Device.DestroyFramebuffer(framebuffer, null);
        _framebuffers = [];
    }

    /// <summary>
    /// ImGui's colours are meant to go to the screen as they are, but an sRGB swapchain brightens everything written to
    /// it, which would make the UI look washed out. Darkening the colours first cancels that out.
    /// </summary>
    private static void ConvertStyleToLinear()
    {
        ref var colors = ref ImGui.GetStyle().Colors;
        for (int i = 0; i < (int)ImGuiCol.COUNT; i++)
        {
            var c = colors[i];
            colors[i] = new(ToLinear(c.X), ToLinear(c.Y), ToLinear(c.Z), c.W);
        }

        static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }
}
