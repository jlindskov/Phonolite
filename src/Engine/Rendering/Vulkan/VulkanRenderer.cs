using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Phonolite.Platform;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan implementation of IRenderer. In 6.1 it only owns the context (instance, device, queue, VMA);
/// 6.2 adds the swapchain and frames in flight here.
/// </summary>
internal sealed class VulkanRenderer : IRenderer
{
    private readonly VulkanContext _context;
    private bool _disposed;
    
    private const int FramesInFlight = 2;
    private readonly FrameData[] _frames;
    private int _frameIndex;
    private VulkanSwapchain _swapchain;
    private int _imageIndex = 0;
    
    FrameData GetCurrentFrame() { return _frames[_frameIndex]; }


    public VulkanRenderer(IWindow window, IVulkanSurfaceSource surfaceSource)
    {
        _context = new VulkanContext(surfaceSource);
        
        _frames = new FrameData[FramesInFlight];
        for (int i = 0; i < FramesInFlight; i++)
            _frames[i] = new FrameData(_context, i);

        _frameIndex = 0;
        _swapchain = new VulkanSwapchain(_context, window.FrameBufferSize);
     
    }

    public string DeviceName => _context.DeviceName;

    public void WaitIdle() => _context.Device.WaitIdle();
    public unsafe bool BeginFrame()
    { 
        var frame = GetCurrentFrame();
        _context.Device.WaitForFence(frame.InFlight, -1);
        
        var result = _context.Device.AcquireNextImageKHR(_swapchain.Handle, -1, frame.ImageAvailable, VkFence.NullHandle, out _imageIndex);
        
        if (result is not (VkResult.Success or VkResult.SuboptimalKHR))
            return false;

        var extent = _swapchain.Extent; 
        
        _context.Device.ResetFences([frame.InFlight]);
        frame.CommandBuffer.Reset();
        frame.CommandBuffer.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        TransitionImage(
            frame.CommandBuffer,
            _swapchain.GetImage(_imageIndex),
            VkImageLayout.Undefined,
            VkImageLayout.ColorAttachmentOptimal
        );
        
        var colorAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _swapchain.GetImageView(_imageIndex),
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            ClearValue = new VkClearColorValue { Float32 = new float4(0.1f, 0.1f, 0.1f, 1.0f) },
        };
        
        frame.CommandBuffer.BeginRendering(
            new VkRenderingInfo
            {
                RenderArea = new VkRect2D(extent),
                LayerCount = 1,
                ColorAttachmentCount = 1,
                ColorAttachments = &colorAttachment,
            }
        );

        
        return true;
    }

    public unsafe void EndFrame()
    {
        var frame = GetCurrentFrame();
        
        frame.CommandBuffer.EndRendering();
        
        TransitionImage(
            frame.CommandBuffer,
            _swapchain.GetImage(_imageIndex),
            VkImageLayout.ColorAttachmentOptimal,
            VkImageLayout.PresentSrcKHR
        );

        frame.CommandBuffer.End();
       
        var signalSemaphore =  _swapchain.GetRenderFinished(_imageIndex);
        
        var wait = new VkSemaphoreSubmitInfo
        {
            Semaphore = frame.ImageAvailable,
            StageMask = VkPipelineStageFlags2.ColorAttachmentOutputBit,   // hold the colour writes until the image is ours
        };
        var commandBuffer = new VkCommandBufferSubmitInfo
        {
            CommandBuffer = frame.CommandBuffer,   // implicit conversion: wrapper → raw VkCommandBuffer
        };
        var signal = new VkSemaphoreSubmitInfo
        {
            Semaphore = signalSemaphore,
            StageMask = VkPipelineStageFlags2.ColorAttachmentOutputBit,   // signal once the colour writes are done
        };

        var submit = new VkSubmitInfo2
        {
            WaitSemaphoreInfoCount = 1,
            WaitSemaphoreInfos = &wait,
            CommandBufferInfoCount = 1,
            CommandBufferInfos = &commandBuffer,
            SignalSemaphoreInfoCount = 1,
            SignalSemaphoreInfos = &signal,
        };
        
        var swapchain = _swapchain.Handle;
        var imageIndex = _imageIndex;

        
        _context.GraphicsQueue.Submit2([submit], frame.InFlight);

        _context.GraphicsQueue.PresentKHR(
            new VkPresentInfoKHR
            {
                WaitSemaphoreCount = 1,
                WaitSemaphores = &signalSemaphore,
                SwapchainCount = 1,
                Swapchains = &swapchain,
                ImageIndices = &imageIndex,
            }
        );
        
        _frameIndex = (_frameIndex + 1) % FramesInFlight;
        
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        
        _context.Device.WaitIdle();


        foreach (var frame in _frames)
            frame.Dispose();
        
        _swapchain.Dispose();
        _context.Dispose();

    }
    
    // Deliberately coarse: waits for all earlier GPU work and blocks all later work.
    // Correct for any layout change; narrow the stages per transition if profiling ever shows it matters.
    private static unsafe void TransitionImage(
        CommandBuffer commandBuffer,
        VkImage image,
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
            SubresourceRange = Barriers.Color,
        };
        
        commandBuffer.PipelineBarrier2(new VkDependencyInfo
        {
            ImageMemoryBarrierCount = 1, 
            ImageMemoryBarriers = &barrier
        });
    }
}