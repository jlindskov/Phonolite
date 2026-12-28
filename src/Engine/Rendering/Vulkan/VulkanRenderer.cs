using System.Diagnostics;
using System.Runtime.CompilerServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Phonolite.Core;
using Phonolite.Platform;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan implementation of IRenderer. Owns the context, the swapchain, the scene's render target, the
/// frames in flight, the pipeline, the uploader and every mesh; records and presents one frame per
/// BeginFrame/EndFrame pair, and rebuilds the swapchain itself when the window's framebuffer changes size.
/// </summary>
internal sealed class VulkanRenderer : IRenderer, IImGuiRenderer
{
    private const int FramesInFlight = 2;

    /// <summary>
    /// HDR: 16-bit floats, so the scene can be brighter than 1. The tonemap pass turns it into what the window can show.
    /// </summary>
    private const VkFormat SceneColorFormat = VkFormat.R16G16B16A16SFloat;

    private readonly IWindow _window;
    private readonly VulkanContext _context;
    private readonly FrameData[] _frames;
    private readonly VulkanGpuTimer _gpuTimer;
    private readonly VulkanSwapchain _swapchain;
    private readonly VulkanSceneRenderTarget _sceneTarget;
    private readonly VulkanShadowMap _shadowMap;
    private readonly VulkanBindlessTextures _bindlessTextures;
    private readonly VulkanTexture _defaultTexture;   // slot 0
    private readonly VulkanTexture _whiteTexture;     // slot 1, TextureHandle.White
    private readonly VulkanTexture _normalTexture;     // slot 2, TextureHandle.FlatNormal
    private readonly MaterialTable _materials = new();
    private readonly VulkanPipeline _litPipeline;
    private readonly VulkanPipeline _unlitPipeline;
    private readonly VulkanPipeline _shadowPipeline;
    private readonly VulkanPipeline _tonemapPipeline;
    private readonly int _sceneTextureSlot;   // where the tonemap pass finds the scene in the bindless array
    private readonly VulkanRenderContext _renderContext;
    private readonly VulkanUploader _uploader;

    private readonly RenderGraph _graph = new();
    private readonly GraphTexture _shadowMapTexture = new(Barriers.Depth);
    private readonly GraphTexture _sceneColorTexture = new(Barriers.Color);
    private readonly GraphTexture _sceneDepthTexture = new(Barriers.Depth);
    private readonly GraphTexture _sceneResolvedTexture = new(Barriers.Color);
    private readonly GraphTexture _windowTexture = new(Barriers.Color);   // another swapchain image every frame

    // The passes' functions, kept here so that adding them to the graph doesn't make new objects every frame.
    private readonly Action<CommandBuffer> _drawShadowPass;
    private readonly Action<CommandBuffer> _drawScenePass;
    private readonly Action<CommandBuffer> _drawTonemapPass;
    private readonly Action<CommandBuffer> _drawUiPass;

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
        _sceneTarget = new VulkanSceneRenderTarget(_context, _swapchain.Extent, SceneColorFormat);
        _shadowMap = new VulkanShadowMap(_context);
        _bindlessTextures = new VulkanBindlessTextures(_context);
        // Same push constants and textures, so a draw only has to bind the pipeline to switch between them.
        _litPipeline = new VulkanPipeline(_context, _sceneTarget.ColorFormat, "lit", Unsafe.SizeOf<MeshPushConstants>(),
            _bindlessTextures.Layout, VulkanSceneRenderTarget.DepthFormat, VulkanSceneRenderTarget.SampleCount);
        _unlitPipeline = new VulkanPipeline(_context, _sceneTarget.ColorFormat, "unlit", Unsafe.SizeOf<MeshPushConstants>(),
            _bindlessTextures.Layout, VulkanSceneRenderTarget.DepthFormat, VulkanSceneRenderTarget.SampleCount);
        // The same push constants again, but no colour: only the depth is kept.
        _shadowPipeline = new VulkanPipeline(_context, VkFormat.Undefined, "shadow", Unsafe.SizeOf<MeshPushConstants>(),
            _bindlessTextures.Layout, VulkanShadowMap.Format, VkSampleCountFlags._1Bit);
        // Draws into the window's image, which has one sample per pixel and no depth.
        _tonemapPipeline = new VulkanPipeline(_context, _swapchain.Format, "tonemap", Unsafe.SizeOf<TonemapPushConstants>(),
            _bindlessTextures.Layout, VkFormat.Undefined, VkSampleCountFlags._1Bit);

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

        // After the three above, because their slot numbers are fixed.
        _sceneTextureSlot = _bindlessTextures.Register(_sceneTarget.ResolvedView);
        // Nearest: a blend of two depths is a depth where there's nothing at all.
        int shadowMapSlot = _bindlessTextures.Register(_shadowMap.View,
            new TextureSpecification { Filter = TextureFilter.Nearest, WrapMode = TextureWrapMode.Clamp });

        _renderContext = new VulkanRenderContext(
            _litPipeline, _unlitPipeline, _shadowPipeline, _bindlessTextures, _meshes, _materials, shadowMapSlot);

        // Added first, so it gets Id 0: what a draw uses when it has no material of its own.
        _materials.Add(new Material { BaseTexture = default });

        _drawShadowPass = DrawShadowPass;
        _drawScenePass = DrawScenePass;
        _drawTonemapPass = DrawTonemapPass;
        _drawUiPass = DrawUiPass;

        _shadowMapTexture.SetImage(_shadowMap.Image);
        SetSceneImages();
    }

    /// <summary>Tells the graph about the scene's images. Call it again when they've been made again.</summary>
    private void SetSceneImages()
    {
        _sceneColorTexture.SetImage(_sceneTarget.ColorImage);
        _sceneDepthTexture.SetImage(_sceneTarget.DepthImage);
        _sceneResolvedTexture.SetImage(_sceneTarget.ResolvedImage);
    }

    public string DeviceName => _context.DeviceName;

    public void WaitIdle() => _context.Device.WaitIdle();

    public IRenderContext? BeginFrame()
    {
        // Minimized: the framebuffer is 0x0, and Vulkan can't make a swapchain that size. Skip the frame.
        var size = _window.FrameBufferSize;
        if (size.X == 0 || size.Y == 0)
            return null;

        if (_swapchainOutOfDate || size != _swapchainSize)
        {
            if (!_swapchain.Recreate(size))
                return null;   // the surface is 0x0 right now (minimizing); try again next frame
            _sceneTarget.Recreate(_swapchain.Extent);   // the swapchain has already waited for the GPU
            SetSceneImages();
            _bindlessTextures.Update(_sceneTarget.ResolvedView, default, _sceneTextureSlot);   // it's a new image now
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

        
        var extent = _sceneTarget.Extent;
        float aspect = (float)extent.Width / extent.Height;
        _renderContext.Begin(frameData, aspect);
        return _renderContext;

    }

    public unsafe void EndFrame()
    {
        var frame = CurrentFrame;

        _renderContext.End();
        
        // Which image of the window we got changes every frame. It was last shown on screen.
        _windowTexture.SetImage(_swapchain.GetImage(_imageIndex), TextureUse.Present);

        BuildGraph();
        _graph.Execute(frame.CommandBuffer);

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

    /// <summary>The frame's passes, in order, with the textures each one uses. The graph works out the barriers.</summary>
    private void BuildGraph()
    {
        _graph.AddPass(_drawShadowPass)
            .Overwrites(_shadowMapTexture, TextureUse.DepthWrite);

        _graph.AddPass(_drawScenePass)
            .Uses(_shadowMapTexture, TextureUse.ShaderRead)
            .Overwrites(_sceneColorTexture, TextureUse.ColorWrite)
            .Overwrites(_sceneResolvedTexture, TextureUse.ColorWrite)
            .Overwrites(_sceneDepthTexture, TextureUse.DepthWrite);

        _graph.AddPass(_drawTonemapPass)
            .Uses(_sceneResolvedTexture, TextureUse.ShaderRead)
            .Overwrites(_windowTexture, TextureUse.ColorWrite);

        if (_imGui is not null)
        {
            _graph.AddPass(_drawUiPass)
                .Uses(_windowTexture, TextureUse.ColorWrite);   // on top of the picture, so it needs what's there
        }

        // Draws nothing: it's only here to make the window's image ready to be shown.
        _graph.AddPass(null)
            .Uses(_windowTexture, TextureUse.Present);
    }

    /// <summary>
    /// Draws the depth of the scene as the sun sees it into the shadow map. Runs every frame, also when nothing casts a
    /// shadow: then the clear leaves an empty map, which means everything is lit.
    /// </summary>
    private unsafe void DrawShadowPass(CommandBuffer commandBuffer)
    {
        using var scope = Profiler.Scope("Record shadows");

        var depthAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _shadowMap.View,
            ImageLayout = VkImageLayout.DepthAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,   // unlike the scene's depth, this is what the pass is for
            ClearValue = new VkClearDepthStencilValue { Depth = 0.0f },   // 0 = far away, reversed like the scene's
        };

        var extent = _shadowMap.Extent;
        _gpuTimer.BeginPass(commandBuffer, "Shadow");
        commandBuffer.BeginRendering(
            new VkRenderingInfo
            {
                RenderArea = new VkRect2D(extent),
                LayerCount = 1,
                DepthAttachment = &depthAttachment,
            }
        );

        // Not flipped like the scene's: only a shader looks at the map. So it's upside down in RenderDoc.
        commandBuffer.SetViewport(0, [new VkViewport { Width = extent.Width, Height = extent.Height, MaxDepth = 1 }]);
        commandBuffer.SetScissor(0, [new VkRect2D(extent)]);

        _renderContext.RecordShadows(commandBuffer);

        commandBuffer.EndRendering();
        _gpuTimer.EndPass(commandBuffer);
    }

    /// <summary>Draws everything the layers asked for this frame into the HDR scene image.</summary>
    private unsafe void DrawScenePass(CommandBuffer commandBuffer)
    {
        using var scope = Profiler.Scope("Record scene");

        // Draw into the MSAA image. EndRendering then averages the samples of each pixel into the resolved image.
        var colorAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _sceneTarget.ColorView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            ResolveMode = VkResolveModeFlags.AverageBit,
            ResolveImageView = _sceneTarget.ResolvedView,
            ResolveImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.DontCare,   // only the averaged result is kept, and that's always stored
            ClearValue = new VkClearColorValue { Float32 = new float4(0.1f, 0.1f, 0.1f, 1.0f) },
        };
        var depthAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _sceneTarget.DepthView,
            ImageLayout = VkImageLayout.DepthAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.DontCare,   // nobody reads depth after the frame, so don't write it back
            ClearValue = new VkClearDepthStencilValue { Depth = 0.0f },   // 0 = far plane (reversed, see CameraLens.GetProjection)
        };

        _gpuTimer.BeginPass(commandBuffer, "Scene");
        commandBuffer.BeginRendering(
            new VkRenderingInfo
            {
                RenderArea = new VkRect2D(_sceneTarget.Extent),
                LayerCount = 1,
                ColorAttachmentCount = 1,
                ColorAttachments = &colorAttachment,
                DepthAttachment = &depthAttachment,
            }
        );
        
        
        var extent = _sceneTarget.Extent;
        var viewport = new VkViewport
            { Y = extent.Height, Width = extent.Width, Height = -(float)extent.Height, MaxDepth = 1 };

        commandBuffer.SetViewport(0, [viewport]);
        commandBuffer.SetScissor(0, [new VkRect2D(extent)]);
        
        _renderContext.RecordScene(commandBuffer);
        
        
        commandBuffer.EndRendering();
        _gpuTimer.EndPass(commandBuffer);

    }

    /// <summary>Turns the HDR scene into colours the window can show, and draws them into the swapchain image.</summary>
    private unsafe void DrawTonemapPass(CommandBuffer commandBuffer)
    {
        var colorAttachment = new VkRenderingAttachmentInfo
        {
            ImageView = _swapchain.GetImageView(_imageIndex),
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.DontCare,   // the triangle covers every pixel, so there's nothing to clear
            StoreOp = VkAttachmentStoreOp.Store,
        };

        _gpuTimer.BeginPass(commandBuffer, "Tonemap");
        commandBuffer.BeginRendering(
            new VkRenderingInfo
            {
                RenderArea = new VkRect2D(_swapchain.Extent),
                LayerCount = 1,
                ColorAttachmentCount = 1,
                ColorAttachments = &colorAttachment,
            }
        );

        // Not flipped like the scene's: the shader reads the pixel it's drawing, so the picture is already the right way up.
        var extent = _swapchain.Extent;
        commandBuffer.SetViewport(0, [new VkViewport { Width = extent.Width, Height = extent.Height, MaxDepth = 1 }]);
        commandBuffer.SetScissor(0, [new VkRect2D(extent)]);

        commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, _tonemapPipeline.Handle);
        // Again, because the scene's binding doesn't carry over: this pipeline has other push constants.
        commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, _tonemapPipeline.Layout, 0, [_bindlessTextures.Set], []);
        commandBuffer.PushConstants(_tonemapPipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            new TonemapPushConstants
            {
                SceneTextureIndex = _sceneTextureSlot,
                Exposure = _renderContext.Exposure,
                DebugView = _renderContext.DebugView,
                Tonemapper = _renderContext.Tonemapper,
            });
        commandBuffer.Draw(3, 1, 0, 0);

        commandBuffer.EndRendering();
        _gpuTimer.EndPass(commandBuffer);
    }

    /// <summary>Draws ImGui on top of everything. Only added to the graph when there is an ImGui.</summary>
    private void DrawUiPass(CommandBuffer commandBuffer)
    {
        _gpuTimer.BeginPass(commandBuffer, "UI");
        _imGui!.Draw(commandBuffer, _imageIndex);
        _gpuTimer.EndPass(commandBuffer);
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
        _shadowPipeline.Dispose();
        _tonemapPipeline.Dispose();
        _bindlessTextures.Dispose();
        _gpuTimer.Dispose();
        foreach (var frame in _frames)
        {
            frame.Dispose();
        }
          
        _shadowMap.Dispose();
        _sceneTarget.Dispose();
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
