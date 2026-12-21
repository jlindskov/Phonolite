using System.Runtime.InteropServices;
using Brutal;
using Brutal.Pointers;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// A VkBuffer plus its VMA memory. One class for both kinds: staging (CPU-writable, mapped) and device-local
/// (GPU-only, filled by a copy). Use the Create* factories rather than picking flags by hand.
/// </summary>
internal sealed class VulkanBuffer : IDisposable
{
    public VkBuffer Handle { get; }
    public ulong Size { get; }
    public VkDeviceAddress Address { get; }   // default if the buffer has no ShaderDeviceAddressBit

    private readonly VulkanContext _context;
    private readonly VmaAllocation _allocation;
    private readonly Ptr _mapped;             // null unless created with MappedBit
    private bool _disposed;

    /// <summary>CPU-writable buffer for uploads: Write() into it, then copy it to a device-local buffer.</summary>
    public static VulkanBuffer CreateStaging(VulkanContext context, ulong size) =>
        new(context, size,
            VkBufferUsageFlags.TransferSrcBit,
            VmaAllocationCreateFlags.HostAccessSequentialWriteBit | VmaAllocationCreateFlags.MappedBit,
            "Staging");

    /// <summary>Fast GPU-only memory, filled by a copy from a staging buffer. TransferDst is added for you.</summary>
    public static VulkanBuffer CreateDeviceLocal(VulkanContext context, ulong size, VkBufferUsageFlags usage, string debugName) =>
        new(context, size, usage | VkBufferUsageFlags.TransferDstBit, VmaAllocationCreateFlags.None, debugName);

    public VulkanBuffer(VulkanContext context, ulong size, VkBufferUsageFlags usage,
        VmaAllocationCreateFlags allocationFlags, string debugName)
    {
        if (size == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        _context = context;

        var result = context.Allocator.CreateBuffer(
            new VkBufferCreateInfo
            {
                Size = (ByteSize64)size,
                Usage = usage
            },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
                Flags = allocationFlags
            },
            out var buffer, out _allocation, out var info);

        Handle = buffer;
        Size = size;
        _mapped = info.PMappedData;

        if (result != VkResult.Success)
        {
            throw new InvalidOperationException($"Creating buffer '{debugName}' failed: {result}");
        }

        if ((usage & VkBufferUsageFlags.ShaderDeviceAddressBit) != 0)
            Address = context.Device.GetBufferDeviceAddress(Handle);

        context.Device.SetDebugName(Handle, debugName);
    }

    public void Write<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        if (_mapped == default) throw new InvalidOperationException("Buffer isn't mapped (no MappedBit).");
        var bytes = MemoryMarshal.AsBytes(data);                  // e.g. Vertex[] seen as raw bytes, no copy
        bytes.CopyTo(_mapped.AsSpan<byte>(checked((int)Size)));   // the target is the whole buffer, so CopyTo throws if data is bigger
    }

    public void Dispose()
    {
        if (_disposed) return;
        _context.Allocator.DestroyBuffer(Handle, _allocation);   // frees the buffer and its memory together
        _disposed = true;
    }
}
