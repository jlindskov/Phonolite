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
    private readonly VkSampler _sampler;   // shared by all textures for now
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

        // Linear: blend neighbouring pixels. Repeat: UVs above 1 tile the texture.
        _sampler = context.Device.CreateSampler(
            new VkSamplerCreateInfo
            {
                MagFilter = VkFilter.Linear,
                MinFilter = VkFilter.Linear,
                MipmapMode = VkSamplerMipmapMode.Linear,
                AddressModeU = VkSamplerAddressMode.Repeat,
                AddressModeV = VkSamplerAddressMode.Repeat,
                AddressModeW = VkSamplerAddressMode.Repeat,
                MaxLod = VK.LOD_CLAMP_NONE,
            },
            null
        );
        context.Device.SetDebugName(_sampler, "Texture sampler");
    }

    /// <summary>
    /// Puts a texture in the next free slot and returns the slot number, which the shader uses as the array index.
    /// The texture must be in ShaderReadOnlyOptimal (UploadTexture leaves it there) and outlive every draw using it.
    /// </summary>
    public unsafe int Register(VulkanTexture texture)
    {
        Debug.Assert(_nextSlot < MaxTextures, "Bindless texture limit reached");
        int slot = _nextSlot++;   // slots are never reused, as in Crest

        // What the shader needs to read the texture...
        var image = new VkDescriptorImageInfo
        {
            Sampler = _sampler,
            ImageView = texture.View,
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

        return slot;
    }

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _context.Device.DestroySampler(_sampler, null);
        _context.Device.DestroyDescriptorPool(_pool, null);   // also frees the set allocated from it
        _context.Device.DestroyDescriptorSetLayout(Layout, null);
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
