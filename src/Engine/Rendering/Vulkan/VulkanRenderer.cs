using System.Diagnostics;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Phonolite.Core;
using Phonolite.Platform;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan implementation of IRenderer. Owns the context, the swapchain (with its depth image), the
/// frames in flight, the pipeline, the uploader and every mesh; records and presents one frame per
/// BeginFrame/EndFrame pair, and rebuilds the swapchain itself when the window's framebuffer changes size.
/// </summary>
internal sealed class VulkanRenderer : IRenderer, IImGuiRenderer
{
    private const int FramesInFlight = 2;

    private readonly IWindow _window;
    private readonly VulkanContext _context;
    private readonly FrameData[] _frames;
    private readonly VulkanGpuTimer _gpuTimer;
    private readonly VulkanSwapchain _swapchain;
    private readonly VulkanBindlessTextures _bindlessTextures;
    private readonly VulkanTexture _defaultTexture;   // slot 0
    private readonly VulkanTexture _whiteTexture;     // slot 1, TextureHandle.White
    private readonly VulkanTexture _normalTexture;     // slot 2, TextureHandle.FlatNormal
    private readonly MaterialTable _materials = new();
    private readonly VulkanPipeline _litPipeline;
    private readonly VulkanPipeline _unlitPipeline;
    private readonly VulkanRenderContext _renderContext;
    private readonly VulkanUploader _uploader;
    private readonly List<VulkanMesh> _meshes = [];   // index = MeshHandle.Id - 1; the render context reads the same list
    private readonly List<VulkanTexture> _textures = [];   // from CreateTexture; kept only to dispose them

    private VulkanImGui? _imGui;   // null until ImGuiSystem asks for it

    private int _frameIndex;   // which FrameData (0..FramesInFlight-1)
    private int _imageIndex;   // which swapchain image AcquireNextImageKHR gave us this frame

    // The size the swapchain was last built for. Compared with the window's size every frame; we keep our own
    // copy rather than comparing with Extent, because the surface may clamp Extent to something slightly
    // different, and that would trigger a rebuild every frame.
    private int2 _swapchainSize;
    private bool _swapchainOutOfDate;
    private bool _disposed;

    private FrameData CurrentFrame => _frames[_frameIndex];

    public VulkanRenderer(IWindow window, IVulkanSurfaceSource surfaceSource, bool enableFrameCapture)
    {
        _window = window;

        // Must come before the context: RenderDoc has to be loaded when the Vulkan instance is created.
        if (enableFrameCapture)
            RenderDocCapture.Initialize();

        _context = new VulkanContext(surfaceSource);

        _frames = new FrameData[FramesInFlight];
        for (var i = 0; i < FramesInFlight; i++)
            _frames[i] = new FrameData(_context, i);
        _gpuTimer = new VulkanGpuTimer(_context, FramesInFlight);

        _swapchainSize = window.FrameBufferSize;
        _swapchain = new VulkanSwapchain(_context, _swapchainSize);
        _bindlessTextures = new VulkanBindlessTextures(_context);
        // Same push constants and textures, so a draw only has to bind the pipeline to switch between them.
        _litPipeline = new VulkanPipeline(_context, _swapchain.Format, "lit", Unsafe.SizeOf<MeshPushConstants>(),
            _bindlessTextures.Layout);
        _unlitPipeline = new VulkanPipeline(_context, _swapchain.Format, "unlit", Unsafe.SizeOf<MeshPushConstants>(),
            _bindlessTextures.Layout);
        _renderContext = new VulkanRenderContext(_litPipeline, _unlitPipeline, _bindlessTextures, _meshes, _materials);

        _uploader = new VulkanUploader(_context);
        

        // Registered first, so it gets slot 0: what a draw shows when it has no texture of its own.
        _defaultTexture = CreateCheckerboard(_uploader);
        
        int slot = _bindlessTextures.Register(_defaultTexture);
        Debug.Assert(slot == 0, "The default texture must be in slot 0");

        _whiteTexture = _uploader.UploadTexture([255, 255, 255, 255], 1, 1, "White texture");
        slot = _bindlessTextures.Register(_whiteTexture);
        Debug.Assert(slot == TextureHandle.White.Id, "The white texture must be in TextureHandle.White's slot");
        
        _normalTexture = _uploader.UploadTexture([128, 128, 255, 255], 1, 1, "Normal Default texture", new TextureSpecification()
        {
            ColorSpace = TextureColorSpace.Linear,
        });
        
        slot = _bindlessTextures.Register(_normalTexture);
        Debug.Assert(slot == TextureHandle.FlatNormal.Id, "The flat normal texture must be in TextureHandle.FlatNormal's slot");

        // Added first, so it gets Id 0: what a draw uses when it has no material of its own.
        _materials.Add(new Material { BaseTexture = default });
    }

    public string DeviceName => _context.DeviceName;

    public void WaitIdle() => _context.Device.WaitIdle();

    public unsafe IRenderContext? BeginFrame()
    {
        // Minimized: the framebuffer is 0x0, and Vulkan can't make a swapchain that size. Skip the frame.
        var size = _window.FrameBufferSize;
        if (size.X == 0 || size.Y == 0)
            return null;

        if (_swapchainOutOfDate || size != _swapchainSize)
        {
            if (!_swapchain.Recreate(size))
                return null;   // the surface is 0x0 right now (minimizing); try again next frame
            _swapchainSize = size;
            _swapchainOutOfDate = false;
            _imGui?.OnSwapchainRecreated();
        }

        var frameData = CurrentFrame;
        using (Profiler.Scope("Wait for GPU"))
            _context.Device.WaitForFence(frameData.InFlight, -1);

        VkResult result;
        try
        {
            using (Profiler.Scope("Wait for screen"))
                result = _context.Device.AcquireNextImageKHR(
                    _swapchain.Handle, -1, frameData.ImageAvailable, VkFence.NullHandle, out _imageIndex);
        }
        catch (VkResultError e) when (e.Result == VkResult.ErrorOutOfDateKHR)
        {
            // Nothing was acquired and the fence is still signalled (we haven't reset it yet),
            // so it's safe to skip this frame and rebuild at the start of the next one.
            _swapchainOutOfDate = true;
            return null;
        }

        // Suboptimal still gave us an image (and signalled ImageAvailable), so draw this frame and rebuild after.
        if (result == VkResult.SuboptimalKHR)
            _swapchainOutOfDate = true;
        else if (result != VkResult.Success)
            return null;

        // Only now that we're sure to submit: the submit is what signals the fence again.
        _context.Device.ResetFences([frameData.InFlight]);
        frameData.CommandBuffer.Reset();
        frameData.CommandBuffer.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        _gpuTimer.BeginFrame(frameData.CommandBuffer, _frameIndex);

        Barriers.TransitionImage(frameData.CommandBuffer, _swapchain.GetImage(_imageIndex), Barriers.Color,
            VkImageLayout.Undefined, VkImageLayout.ColorAttachmentOptimal);
        // Undefined each frame: last frame's colours and depth are thrown away, and the clears below rewrite them.
        Barriers.TransitionImage(frameData.CommandBuffer, _swapchain.ColorImage, Barriers.Color,
            VkImageLayout.Undefined, VkImageLayout.ColorAttachmentOptimal);
        Barriers.TransitionImage(frameData.CommandBuffer, _swapchain.DepthImage, Barriers.Depth,
            VkImageLayout.Undefined, VkImageLayout.DepthAttachmentOptimal);

        // Draw into the MSAA image. EndRendering then averages the samples of each pixel into the swapchain image.
        var colorAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _swapchain.ColorView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            ResolveMode = VkResolveModeFlags.AverageBit,
            ResolveImageView = _swapchain.GetImageView(_imageIndex),
            ResolveImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.DontCare,   // only the averaged result is kept, and that's always stored
            ClearValue = new VkClearColorValue { Float32 = new float4(0.1f, 0.1f, 0.1f, 1.0f) },
        };
        var depthAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _swapchain.DepthView,
            ImageLayout = VkImageLayout.DepthAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.DontCare,   // nobody reads depth after the frame, so don't write it back
            ClearValue = new VkClearDepthStencilValue { Depth = 0.0f },   // 0 = far plane (reversed, see CameraLens.GetProjection)
        };

        _gpuTimer.BeginPass(frameData.CommandBuffer, "Scene");
        frameData.CommandBuffer.BeginRendering(
            new VkRenderingInfo
            {
                RenderArea = new VkRect2D(_swapchain.Extent),
                LayerCount = 1,
                ColorAttachmentCount = 1,
                ColorAttachments = &colorAttachment,
                DepthAttachment = &depthAttachment,
            }
        );
        

        var extent = _swapchain.Extent;
        var viewport = new VkViewport
            { Y = extent.Height, Width = extent.Width, Height = -(float)extent.Height, MaxDepth = 1 };

        frameData.CommandBuffer.SetViewport(0, [viewport]);
        frameData.CommandBuffer.SetScissor(0, [new VkRect2D(extent)]);

        float aspect = (float)extent.Width / extent.Height;
        _renderContext.Begin(frameData, aspect);
        return _renderContext;

    }

    public unsafe void EndFrame()
    {
        var frame = CurrentFrame;

        _renderContext.End();
        frame.CommandBuffer.EndRendering();
        _gpuTimer.EndPass(frame.CommandBuffer);

        if (_imGui is not null)
        {
            _gpuTimer.BeginPass(frame.CommandBuffer, "UI");
            _imGui.Draw(frame.CommandBuffer, _imageIndex);   // on top of everything
            _gpuTimer.EndPass(frame.CommandBuffer);
        }

        Barriers.TransitionImage(frame.CommandBuffer, _swapchain.GetImage(_imageIndex), Barriers.Color,
            VkImageLayout.ColorAttachmentOptimal, VkImageLayout.PresentSrcKHR);

        frame.CommandBuffer.End();

        var renderFinished = _swapchain.GetRenderFinished(_imageIndex);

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
            Semaphore = renderFinished,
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

        // On a Mac, waiting for the screen (vsync) happens in here. Elsewhere it's usually in one of the other waits.
        using (Profiler.Scope("Submit and wait"))
            _context.GraphicsQueue.Submit2([submit], frame.InFlight);

        var swapchain = _swapchain.Handle;
        var imageIndex = _imageIndex;
        try
        {
            using var scope = Profiler.Scope("Present");   // without a block, it lasts until the end of the "try"
            var result = _context.GraphicsQueue.PresentKHR(
                new VkPresentInfoKHR
                {
                    WaitSemaphoreCount = 1,
                    WaitSemaphores = &renderFinished,
                    SwapchainCount = 1,
                    Swapchains = &swapchain,
                    ImageIndices = &imageIndex,
                }
            );
            if (result == VkResult.SuboptimalKHR)
                _swapchainOutOfDate = true;
        }
        catch (VkResultError e) when (e.Result == VkResult.ErrorOutOfDateKHR)
        {
            // The submit already happened, so the fence and semaphores are in a normal state:
            // just rebuild next frame. (Only the present is in the try, on purpose.)
            _swapchainOutOfDate = true;
        }

        _frameIndex = (_frameIndex + 1) % FramesInFlight;
    }

    public IDisposable CreateImGuiBackend() => _imGui = new VulkanImGui(_context, _swapchain, FramesInFlight);

    public MeshHandle CreateMesh(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices)
    {
        Debug.Assert(vertices.Length > 0, "CreateMesh needs at least one vertex");
        Debug.Assert(indices.Length > 0 && indices.Length % 3 == 0, "CreateMesh needs whole triangles (indices in 3s)");

        int id = _meshes.Count + 1;   // 1-based, see MeshHandle

        // Vertices are read through their address in the shader (vertex pulling); indices are bound the usual way.
        var vertexBuffer = _uploader.Upload(vertices,
            VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit, $"Mesh {id} vertices");
        var indexBuffer = _uploader.Upload(indices, VkBufferUsageFlags.IndexBufferBit, $"Mesh {id} indices");

        _meshes.Add(new VulkanMesh(vertexBuffer, indexBuffer, indices.Length));
        return new MeshHandle(id);
    }

    public TextureHandle CreateTexture(ReadOnlySpan<byte> pixels, int width, int height, string name, TextureSpecification spec = default)
    {
        var texture = _uploader.UploadTexture(pixels, width, height, name, spec);
        int id = _bindlessTextures.Register(texture, spec);
        _textures.Add(texture);
        return new TextureHandle(id);
    }

    public MaterialHandle CreateMaterial(Material material) => _materials.Add(material);

    public void UpdateMaterial(MaterialHandle handle, Material material) => _materials.Update(handle, material);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _context.Device.WaitIdle();   // the last frames may still be running on the GPU

        // Everything holding VMA memory goes before the context, which destroys the allocator.
        foreach (var mesh in _meshes)
            mesh.Dispose();
        foreach (var texture in _textures)
            texture.Dispose();
        _defaultTexture.Dispose();
        _whiteTexture.Dispose();
        _normalTexture.Dispose();

        _litPipeline.Dispose();
        _unlitPipeline.Dispose();
        _bindlessTextures.Dispose();
        _gpuTimer.Dispose();
        foreach (var frame in _frames)
        {
            frame.Dispose();
        }
          
        _swapchain.Dispose();
        _uploader.Dispose();
        _context.Dispose();
    }

    /// <summary>Magenta and black, as in Crest: impossible to mistake for a real texture.</summary>
    private static VulkanTexture CreateCheckerboard(VulkanUploader uploader)
    {
        const int size = 512;        // large, so the blended edges between squares stay narrow
        const int squareSize = 64;   // 8x8 squares

        var pixels = new byte[size * size * 4];   // RGBA, one byte each. All zero to begin with, so black.
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;   // where this pixel starts
                bool magenta = (x / squareSize + y / squareSize) % 2 == 0;
                if (magenta)
                {
                    pixels[i] = 255;       // R
                    pixels[i + 2] = 255;   // B
                }
                pixels[i + 3] = 255;       // A
            }
        }
        return uploader.UploadTexture(pixels, size, size, "Default texture");
    }
}
