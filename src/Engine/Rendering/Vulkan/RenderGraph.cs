using System.Diagnostics;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// A texture as the render graph sees it: the image, and what it was last used for. That memory lasts from frame to
/// frame, because the previous frame may still be using the image when the next one starts.
/// </summary>
internal sealed class GraphTexture(string name, VkImageSubresourceRange range)
{
    public string Name { get; } = name;
    public VkImage Image { get; private set; }
    public VkImageView View { get; private set; }
    public VkExtent2D Extent { get; private set; }
    public VkImageSubresourceRange Range { get; } = range;
    public TextureUse LastUse { get; set; }

    /// <summary>
    /// Points it at another image. <paramref name="lastUse"/> is what that image was last used for; leave it out for
    /// a new image, which hasn't been used at all.
    /// </summary>
    public void SetImage(VkImage image, VkImageView view, VkExtent2D extent, TextureUse lastUse = default)
    {
        Image = image;
        View = view;
        Extent = extent;
        LastUse = lastUse;
    }
}

/// <summary>
/// The passes of one frame. Each pass says which textures it uses and how. The graph puts the barriers between them,
/// starts and ends the rendering, and measures each pass on the GPU.
/// Passes run in the order they were added. Add them again every frame: Execute empties the graph.
/// </summary>
internal sealed class RenderGraph(VulkanGpuTimer gpuTimer)
{
    private readonly record struct Use(GraphTexture Texture, TextureUse How, bool Overwrite);

    /// <summary>One pass, returned by AddPass so you can say which textures it uses.</summary>
    public sealed class Pass
    {
        private readonly List<Use> _uses = [];
        private string _name = "";
        private Action<CommandBuffer>? _record;

        // What it draws into. Null: nothing, or the pass starts its own rendering, as ImGui does.
        private GraphTexture? _color;
        private VkAttachmentLoadOp _colorLoad;
        private float4 _clearColor;
        private GraphTexture? _resolve;
        private GraphTexture? _depth;
        private VkAttachmentLoadOp _depthLoad;
        private bool _keepDepth;

        /// <summary>The pass needs what's in the texture. This only places the barrier: to draw into it, use DrawsColor or DrawsDepth.</summary>
        public Pass Uses(GraphTexture texture, TextureUse how)
        {
            _uses.Add(new Use(texture, how, Overwrite: false));
            return this;
        }

        /// <summary>
        /// The pass draws colours into the texture. <paramref name="load"/> says how it starts: Clear (with
        /// <paramref name="clearColor"/>), DontCare (the pass covers every pixel) or Load (draw on top of what's there).
        /// With MSAA, the samples are averaged into <paramref name="resolveTo"/> at the end, and only that is kept.
        /// </summary>
        public Pass DrawsColor(
            GraphTexture texture, VkAttachmentLoadOp load, float4 clearColor = default, GraphTexture? resolveTo = null)
        {
            Debug.Assert(_color is null, "A pass can only draw into one colour texture for now");
            _color = texture;
            _colorLoad = load;
            _clearColor = clearColor;
            _resolve = resolveTo;

            _uses.Add(new Use(texture, TextureUse.ColorWrite, Overwrite: load != VkAttachmentLoadOp.Load));
            if (resolveTo is not null)
                _uses.Add(new Use(resolveTo, TextureUse.ColorWrite, Overwrite: true));
            return this;
        }

        /// <summary>
        /// The pass tests and writes depth. Clear makes everything far away. <paramref name="keep"/>: false when nobody
        /// needs the depth after this pass, so the GPU doesn't have to save it.
        /// </summary>
        public Pass DrawsDepth(GraphTexture texture, VkAttachmentLoadOp load, bool keep)
        {
            Debug.Assert(_depth is null, "A pass can only have one depth texture");
            _depth = texture;
            _depthLoad = load;
            _keepDepth = keep;

            _uses.Add(new Use(texture, TextureUse.DepthWrite, Overwrite: load != VkAttachmentLoadOp.Load));
            return this;
        }

        internal void Reset(string name, Action<CommandBuffer>? record)
        {
            _uses.Clear();
            _name = name;
            _record = record;
            _color = null;
            _resolve = null;
            _depth = null;
        }

        internal void Execute(CommandBuffer commandBuffer, VulkanGpuTimer gpuTimer, RenderGraphReport report)
        {
            PlaceBarriers(commandBuffer, report.AddPass(_name));
            if (_record is null)
                return;

            gpuTimer.BeginPass(commandBuffer, _name);
            var target = _color ?? _depth;
            if (target is not null)
            {
                BeginRendering(commandBuffer, target.Extent);
                _record(commandBuffer);
                commandBuffer.EndRendering();
            }
            else
            {
                _record(commandBuffer);
            }
            gpuTimer.EndPass(commandBuffer);
        }

        private void PlaceBarriers(CommandBuffer commandBuffer, PassReport report)
        {
            foreach (var use in _uses)
            {
                var texture = use.Texture;
                var from = use.Overwrite ? texture.LastUse.Discard() : texture.LastUse;

                bool needsBarrier = NeedsBarrier(from, use.How);
                if (needsBarrier)
                    Barriers.TransitionImage(commandBuffer, texture.Image, texture.Range, from, use.How);

                // No name: a new image, which hasn't been used yet.
                report.Add(new PassTexture(
                    texture.Name, from.Name ?? "New", use.How.Name, needsBarrier, Discarded: use.Overwrite));
                texture.LastUse = use.How;
            }
        }

        /// <summary>Starts drawing into the pass's textures, with the viewport and scissor covering all of them.</summary>
        private unsafe void BeginRendering(CommandBuffer commandBuffer, VkExtent2D extent)
        {
            var color = new VkRenderingAttachmentInfo();
            if (_color is not null)
            {
                color.ImageView = _color.View;
                color.ImageLayout = VkImageLayout.ColorAttachmentOptimal;
                color.LoadOp = _colorLoad;
                color.StoreOp = VkAttachmentStoreOp.Store;
                color.ClearValue = new VkClearColorValue { Float32 = _clearColor };
                if (_resolve is not null)
                {
                    color.ResolveMode = VkResolveModeFlags.AverageBit;
                    color.ResolveImageView = _resolve.View;
                    color.ResolveImageLayout = VkImageLayout.ColorAttachmentOptimal;
                    color.StoreOp = VkAttachmentStoreOp.DontCare;   // only the averaged result is kept, and that's always stored
                }
            }

            var depth = new VkRenderingAttachmentInfo();
            if (_depth is not null)
            {
                depth.ImageView = _depth.View;
                depth.ImageLayout = VkImageLayout.DepthAttachmentOptimal;
                depth.LoadOp = _depthLoad;
                depth.StoreOp = _keepDepth ? VkAttachmentStoreOp.Store : VkAttachmentStoreOp.DontCare;
                depth.ClearValue = new VkClearDepthStencilValue { Depth = 0.0f };   // 0 = far away (reversed, see CameraLens.GetProjection)
            }

            commandBuffer.BeginRendering(
                new VkRenderingInfo
                {
                    RenderArea = new VkRect2D(extent),
                    LayerCount = 1,
                    ColorAttachmentCount = _color is null ? 0 : 1,
                    ColorAttachments = _color is null ? null : &color,
                    DepthAttachment = _depth is null ? null : &depth,
                }
            );

            commandBuffer.SetViewport(0, [new VkViewport { Width = extent.Width, Height = extent.Height, MaxDepth = 1 }]);
            commandBuffer.SetScissor(0, [new VkRect2D(extent)]);
        }
    }

    // Passes are kept and used again next frame, so building the graph doesn't allocate.
    private readonly List<Pass> _passes = [];
    private int _passCount;

    /// <summary>What the last Execute did.</summary>
    public RenderGraphReport Report { get; } = new();

    /// <summary>
    /// Adds a pass. <paramref name="name"/> is what the profiler shows. <paramref name="record"/> records its drawing,
    /// after its barriers. Null: it only has barriers.
    /// Keep the function in a field: passing a method directly makes a new object every frame.
    /// </summary>
    public Pass AddPass(string name, Action<CommandBuffer>? record)
    {
        if (_passCount == _passes.Count)
            _passes.Add(new Pass());

        var pass = _passes[_passCount++];
        pass.Reset(name, record);
        return pass;
    }

    /// <summary>Records every pass with its barriers, then empties the graph for the next frame.</summary>
    public void Execute(CommandBuffer commandBuffer)
    {
        Report.Clear();
        for (int i = 0; i < _passCount; i++)
            _passes[i].Execute(commandBuffer, gpuTimer, Report);
        _passCount = 0;
    }

    /// <summary>Whether the GPU has to wait, or change the layout, between two uses of the same texture.</summary>
    private static bool NeedsBarrier(TextureUse from, TextureUse to)
    {
        if (from.Layout != to.Layout)
        {
            return true;
        }

        const VkAccessFlags2 writeFlags =
            VkAccessFlags2.DepthStencilAttachmentWriteBit | VkAccessFlags2.ColorAttachmentWriteBit;

        return ((from.Access | to.Access) & writeFlags) != 0;
    }
}
