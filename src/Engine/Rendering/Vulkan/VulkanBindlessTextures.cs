using System.Diagnostics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// One big array of textures that every shader can read (Crest's DescriptorAllocatorVulkan). It's bound once per
/// frame, and each draw picks a texture by its slot number. Doesn't own the textures, only the array.
/// </summary>
internal sealed class VulkanBindlessTextures : IDisposable
{
    public const int MaxTextures = 1024;

    /// <summary>The array's shape. The pipeline is created with it, so it knows what will be bound.</summary>
    public VkDescriptorSetLayout Layout { get; }

    /// <summary>The array itself.</summary>
    public VkDescriptorSet Set { get; }

    private readonly VulkanContext _context;
    private readonly VkDescriptorPool _pool;
    private readonly Dictionary<TextureSpecification, VkSampler> _samplers = [];   // one per combination in use
    private int _nextSlot;
    private bool _disposed;

    public VulkanBindlessTextures(VulkanContext context)
    {
        _context = context;

        Layout = CreateLayout(context);
        context.Device.SetDebugName(Layout, "Bindless texture layout");

        _pool = CreatePool(context);
        context.Device.SetDebugName(_pool, "Bindless texture pool");

        Set = AllocateSet(context, _pool, Layout);
        context.Device.SetDebugName(Set, "Bindless textures");
    }

    /// <summary>The same as the other Register, for a texture that was loaded or made from pixels.</summary>
    public int Register(VulkanTexture texture, TextureSpecification spec = default) => Register(texture.View, spec);

    /// <summary>
    /// Puts an image in the next free slot and returns the slot number, which the shader uses as the array index.
    /// The image must be in ShaderReadOnlyOptimal (UploadTexture leaves it there) and outlive every draw using it.
    /// </summary>
    public int Register(VkImageView view, TextureSpecification spec = default)
    {
        Debug.Assert(_nextSlot < MaxTextures, "Bindless texture limit reached");
        int slot = _nextSlot++;   // slots are never reused, as in Crest

        Update(view, spec, slot);
        return slot;
    }

    /// <summary>
    /// Points a slot from Register at another image, e.g. one that was made again at a new size. No frame in progress
    /// may be reading the slot, so wait for the GPU first.
    /// </summary>
    public unsafe void Update(VkImageView view, TextureSpecification spec, int slot)
    {
        Debug.Assert(slot >= 0 && slot < _nextSlot, "Update with a slot that was never registered");

        // What the shader needs to read the texture...
        var image = new VkDescriptorImageInfo
        {
            Sampler = GetSampler(spec),
            ImageView = view,
            ImageLayout = VkImageLayout.ShaderReadOnlyOptimal,
        };
        // ...and where to put it: one descriptor, at this slot of the array in binding 0.
        var write = new VkWriteDescriptorSet
        {
            DstSet = Set,
            DstBinding = 0,
            DstArrayElement = slot,
            DescriptorCount = 1,
            DescriptorType = VkDescriptorType.CombinedImageSampler,
            ImageInfo = &image,
        };
        _context.Device.UpdateDescriptorSets([write], []);
    }

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        foreach (var sampler in _samplers.Values)
            _context.Device.DestroySampler(sampler, null);
        _context.Device.DestroyDescriptorPool(_pool, null);   // also frees the set allocated from it
        _context.Device.DestroyDescriptorSetLayout(Layout, null);
    }

    /// <summary>
    /// The sampler for these settings, created the first time they're used. A sampler holds no pixels, only the rules
    /// for reading them, so textures with the same settings share one.
    /// </summary>
    private VkSampler GetSampler(TextureSpecification spec)
    {
        if (_samplers.TryGetValue(spec, out var existing))
            return existing;

        var filter = spec.Filter == TextureFilter.Nearest ? VkFilter.Nearest : VkFilter.Linear;
        var wrap = spec.WrapMode switch
        {
            TextureWrapMode.Repeat => VkSamplerAddressMode.Repeat,
            TextureWrapMode.Clamp => VkSamplerAddressMode.ClampToEdge,
            TextureWrapMode.Mirror => VkSamplerAddressMode.MirroredRepeat,
            _ => throw new ArgumentOutOfRangeException(nameof(spec), spec.WrapMode, "Unknown wrap mode"),
        };

        var sampler = _context.Device.CreateSampler(
            new VkSamplerCreateInfo
            {
                MagFilter = filter,
                MinFilter = filter,
                MipmapMode = VkSamplerMipmapMode.Linear,
                AddressModeU = wrap,
                AddressModeV = wrap,
                AddressModeW = wrap,
                MaxLod = VK.LOD_CLAMP_NONE,
                // Takes extra samples along the direction a surface is stretched, so it stays sharp at steep angles.
                // Not for Nearest: the extra samples would blend the hard pixels.
                AnisotropyEnable = spec.Filter == TextureFilter.Linear && _context.MaxAnisotropy > 1f,
                MaxAnisotropy = _context.MaxAnisotropy,
            },
            null
        );
        _context.Device.SetDebugName(sampler, $"Texture sampler ({spec.Filter}, {spec.WrapMode})");

        _samplers.Add(spec, sampler);
        return sampler;
    }

    private static unsafe VkDescriptorSetLayout CreateLayout(VulkanContext context)
    {
        // "Binding 0 is an array of textures, read by the fragment shader."
        var binding = new VkDescriptorSetLayoutBinding
        {
            Binding = 0,
            DescriptorType = VkDescriptorType.CombinedImageSampler,   // image + sampler together: Slang's Sampler2D
            DescriptorCount = MaxTextures,
            StageFlags = VkShaderStageFlags.FragmentBit,
        };

        // PartiallyBound: slots may be empty, as long as no shader reads them.
        // UpdateAfterBind: slots may be filled while the set is already in use by a frame.
        var bindingFlags = VkDescriptorBindingFlags.PartiallyBoundBit | VkDescriptorBindingFlags.UpdateAfterBindBit;
        var flagsInfo = new VkDescriptorSetLayoutBindingFlagsCreateInfo
        {
            BindingCount = 1,
            BindingFlags = &bindingFlags,
        };

        return context.Device.CreateDescriptorSetLayout(
            new VkDescriptorSetLayoutCreateInfo
            {
                Next = &flagsInfo,
                Flags = VkDescriptorSetLayoutCreateFlags.UpdateAfterBindPoolBit,
                BindingCount = 1,
                Bindings = &binding,
            },
            null
        );
    }

    /// <summary>The memory sets are allocated from: enough for one set holding the whole array.</summary>
    private static unsafe VkDescriptorPool CreatePool(VulkanContext context)
    {
        var size = new VkDescriptorPoolSize
        {
            Type = VkDescriptorType.CombinedImageSampler,
            DescriptorCount = MaxTextures,
        };

        return context.Device.CreateDescriptorPool(
            new VkDescriptorPoolCreateInfo
            {
                Flags = VkDescriptorPoolCreateFlags.UpdateAfterBindBit,   // must match the layout's flag
                MaxSets = 1,
                PoolSizeCount = 1,
                PoolSizes = &size,
            },
            null
        );
    }

    private static unsafe VkDescriptorSet AllocateSet(
        VulkanContext context, VkDescriptorPool pool, VkDescriptorSetLayout layout)
    {
        Span<VkDescriptorSet> sets = stackalloc VkDescriptorSet[1];
        context.Device.AllocateDescriptorSets(
            new VkDescriptorSetAllocateInfo
            {
                DescriptorPool = pool,
                DescriptorSetCount = 1,
                SetLayouts = &layout,
            },
            sets
        );
        return sets[0];
    }
}
