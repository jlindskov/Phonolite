using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Bloom: the glow around very bright things. Draws the scene smaller and smaller, because a small blur on a small
/// picture is a wide blur once it's stretched over the screen. Then goes back up, adding each level to the larger one.
/// </summary>
internal sealed class VulkanBloom : IDisposable
{
    private const int LevelCount = 5;

    // Clamp: with Repeat, the glow at one edge of the screen would come from the opposite edge.
    private static readonly TextureSpecification Sampling = new() { WrapMode = TextureWrapMode.Clamp };

    // Fixed texts, so that adding the passes doesn't make new strings every frame.
    private static readonly string[] TextureNames =
        ["Bloom 1/2", "Bloom 1/4", "Bloom 1/8", "Bloom 1/16", "Bloom 1/32"];
    private static readonly string[] DownNames =
        ["Bloom down 1/2", "Bloom down 1/4", "Bloom down 1/8", "Bloom down 1/16", "Bloom down 1/32"];
    private static readonly string[] UpNames =
        ["Bloom up 1/2", "Bloom up 1/4", "Bloom up 1/8", "Bloom up 1/16"];   // nothing is below 1/32, so it has no up pass

    /// <summary>One of the smaller pictures, half the size of the one before it.</summary>
    private sealed class Level
    {
        public required GraphTexture Texture;
        public required Action<CommandBuffer> DrawDown;   // draws into this level, reads the larger one (or the scene)
        public required Action<CommandBuffer> DrawUp;     // draws into this level, reads the smaller one
        public VmaAllocation Allocation;
        public int Slot;                                  // in the bindless array
    }

    private readonly VulkanContext _context;
    private readonly VulkanBindlessTextures _textures;
    private readonly VkFormat _format;
    private readonly VulkanPipeline _downPipeline;
    private readonly VulkanPipeline _upPipeline;
    private readonly Level[] _levels = new Level[LevelCount];
    private bool _disposed;

    /// <summary>The largest level, which has all the others added to it at the end.</summary>
    public GraphTexture Result => _levels[0].Texture;
    public int ResultSlot => _levels[0].Slot;

    /// <param name="format">The scene's: it has to hold colours brighter than 1 as well.</param>
    /// <param name="sceneSlot">The scene's slot in the bindless array. Its sampler must be Clamp too.</param>
    public VulkanBloom(VulkanContext context, VulkanBindlessTextures textures, VkFormat format,
        VkExtent2D sceneExtent, int sceneSlot)
    {
        _context = context;
        _textures = textures;
        _format = format;
        _downPipeline = new VulkanPipeline(context, format, "bloom_down", sizeof(int),
            textures.Layout, VkFormat.Undefined, VkSampleCountFlags._1Bit);

        _upPipeline = new VulkanPipeline(context, format, "bloom_up", sizeof(int),
            textures.Layout, VkFormat.Undefined, VkSampleCountFlags._1Bit, additive: true);

        for (int i = 0; i < LevelCount; i++)
        {
            // Declared inside the loop, so each lambda below remembers its own.
            int smaller = i + 1;
            int source = i == 0 ? sceneSlot : _levels[i - 1].Slot;
            _levels[i] = new Level
            {
                Texture = new GraphTexture(TextureNames[i], Barriers.Color),
                DrawDown = commandBuffer => Draw(commandBuffer, _downPipeline, source),
                // The smaller level doesn't exist yet, so look up its slot when the pass runs.
                DrawUp = commandBuffer => Draw(commandBuffer, _upPipeline, _levels[smaller].Slot),
            };
            CreateImage(i, sceneExtent);
            _levels[i].Slot = _textures.Register(_levels[i].Texture.View, Sampling);
        }
    }

    /// <summary>Makes the images again for a new scene size. The GPU must be idle.</summary>
    public void Recreate(VkExtent2D sceneExtent)
    {
        DestroyImages();
        for (int i = 0; i < LevelCount; i++)
        {
            CreateImage(i, sceneExtent);
            _textures.Update(_levels[i].Texture.View, Sampling, _levels[i].Slot);   // the same slot, so the passes still work
        }
    }

    /// <summary>Adds the passes that shrink the scene, one for each level, and the ones that go back up.</summary>
    public void AddPasses(RenderGraph graph, GraphTexture scene)
    {
        // Down: each level reads the one before it, starting with the scene.
        var source = scene;
        for (int i = 0; i < LevelCount; i++)
        {
            graph.AddPass(DownNames[i], _levels[i].DrawDown)
                .Uses(source, TextureUse.ShaderRead)
                .DrawsColor(_levels[i].Texture, VkAttachmentLoadOp.DontCare);

            source = _levels[i].Texture;
        }

        // Up: each level gets the smaller one added to it. The smallest has nothing below it, so start one above that.
        for (int i = LevelCount - 2; i >= 0; i--)
        {
            graph.AddPass(UpNames[i], _levels[i].DrawUp)
                .Uses(_levels[i + 1].Texture, TextureUse.ShaderRead)
                .DrawsColor(_levels[i].Texture, VkAttachmentLoadOp.Load);   // keep what the way down left here
        }
    }

    /// <summary>Draws one texture over the whole of another. The pipeline decides how.</summary>
    private void Draw(CommandBuffer commandBuffer, VulkanPipeline pipeline, int sourceSlot)
    {
        commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline.Handle);
        commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, pipeline.Layout, 0, [_textures.Set], []);
        commandBuffer.PushConstants(pipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            sourceSlot);
        commandBuffer.Draw(3, 1, 0, 0);
    }

    private void CreateImage(int index, VkExtent2D sceneExtent)
    {
        var level = _levels[index];
        // >> 1 halves a number, >> 2 quarters it, and so on. At least 1, because an image can't be 0 pixels wide.
        var extent = new VkExtent2D(
            Math.Max(1, sceneExtent.Width >> (index + 1)),
            Math.Max(1, sceneExtent.Height >> (index + 1)));

        var result = _context.Allocator.CreateImage(
            new VkImageCreateInfo
            {
                ImageType = VkImageType._2D,
                Format = _format,
                Extent = new VkExtent3D(extent.Width, extent.Height, 1),
                MipLevels = 1,
                ArrayLayers = 1,
                Samples = VkSampleCountFlags._1Bit,
                Tiling = VkImageTiling.Optimal,
                // Drawn into by its own pass, then read by the next one.
                Usage = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.SampledBit,
                SharingMode = VkSharingMode.Exclusive,
                InitialLayout = VkImageLayout.Undefined,
            },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
                // VMA's advice for render targets: their own memory block, since they get recreated.
                Flags = VmaAllocationCreateFlags.DedicatedMemoryBit,
            },
            out var image,
            out level.Allocation,
            out _
        );
        if (result != VkResult.Success)
            throw new InvalidOperationException($"Creating the {level.Texture.Name} image failed: {result}");
        _context.Device.SetDebugName(image, $"{level.Texture.Name} image");

        var view = _context.Device.CreateImageView(
            new VkImageViewCreateInfo
            {
                Image = image,
                ViewType = VkImageViewType._2D,
                Format = _format,
                SubresourceRange = Barriers.Color,
            },
            null
        );
        _context.Device.SetDebugName(view, $"{level.Texture.Name} view");

        level.Texture.SetImage(image, view, extent);
    }

    private void DestroyImages()
    {
        foreach (var level in _levels)
        {
            _context.Device.DestroyImageView(level.Texture.View, null);
            _context.Allocator.DestroyImage(level.Texture.Image, level.Allocation);

            // Forget the destroyed handles, so if CreateImage then throws, Dispose doesn't destroy them a second time.
            level.Texture.SetImage(default, default, default);
            level.Allocation = default;
        }
    }

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        DestroyImages();
        _downPipeline.Dispose();
        _upPipeline.Dispose();
    }
}
