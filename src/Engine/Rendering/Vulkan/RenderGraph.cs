using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// A texture as the render graph sees it: the image, and what it was last used for. That memory lasts from frame to
/// frame, because the previous frame may still be using the image when the next one starts.
/// </summary>
internal sealed class GraphTexture(VkImageSubresourceRange range)
{
    public VkImage Image { get; private set; }
    public VkImageSubresourceRange Range { get; } = range;
    public TextureUse LastUse { get; set; }

    /// <summary>
    /// Points it at another image. <paramref name="lastUse"/> is what that image was last used for; leave it out for
    /// a new image, which hasn't been used at all.
    /// </summary>
    public void SetImage(VkImage image, TextureUse lastUse = default)
    {
        Image = image;
        LastUse = lastUse;
    }
}

/// <summary>
/// The passes of one frame. Each pass says which textures it uses and how, and the graph puts the barriers between them.
/// Passes run in the order they were added. Add them again every frame: Execute empties the graph.
/// </summary>
internal sealed class RenderGraph
{
    private readonly record struct Use(GraphTexture Texture, TextureUse How, bool Overwrite);

    /// <summary>One pass, returned by AddPass so you can say which textures it uses.</summary>
    public sealed class Pass
    {
        private readonly List<Use> _uses = [];
        private Action<CommandBuffer>? _record;

        /// <summary>The pass needs what's in the texture.</summary>
        public Pass Uses(GraphTexture texture, TextureUse how)
        {
            _uses.Add(new Use(texture, how, Overwrite: false));
            return this;
        }

        /// <summary>The pass draws over the whole texture, so what's in it may be thrown away.</summary>
        public Pass Overwrites(GraphTexture texture, TextureUse how)
        {
            _uses.Add(new Use(texture, how, Overwrite: true));
            return this;
        }

        internal void Reset(Action<CommandBuffer>? record)
        {
            _uses.Clear();
            _record = record;
        }

        internal void Execute(CommandBuffer commandBuffer)
        {
            foreach (var use in _uses)
            {
                var texture = use.Texture;
                var from = use.Overwrite ? texture.LastUse.Discard() : texture.LastUse;

                if (NeedsBarrier(from, use.How))
                    Barriers.TransitionImage(commandBuffer, texture.Image, texture.Range, from, use.How);

                texture.LastUse = use.How;
            }

            _record?.Invoke(commandBuffer);
        }
    }

    // Passes are kept and used again next frame, so building the graph doesn't allocate.
    private readonly List<Pass> _passes = [];
    private int _passCount;

    /// <summary>
    /// Adds a pass. <paramref name="record"/> records its drawing, after its barriers. Null: it only has barriers.
    /// Keep the function in a field: passing a method directly makes a new object every frame.
    /// </summary>
    public Pass AddPass(Action<CommandBuffer>? record)
    {
        if (_passCount == _passes.Count)
            _passes.Add(new Pass());

        var pass = _passes[_passCount++];
        pass.Reset(record);
        return pass;
    }

    /// <summary>Records every pass with its barriers, then empties the graph for the next frame.</summary>
    public void Execute(CommandBuffer commandBuffer)
    {
        for (int i = 0; i < _passCount; i++)
            _passes[i].Execute(commandBuffer);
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
