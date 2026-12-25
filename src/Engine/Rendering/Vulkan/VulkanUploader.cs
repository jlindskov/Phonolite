using System.Diagnostics;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Blocking one-off GPU work (Crest's ImmediateSubmit) and staging uploads built on it.
/// Owns one command pool, command buffer and fence, reused for every submit. Owned by VulkanRenderer.
/// </summary>
internal sealed class VulkanUploader : IDisposable
{
    private readonly VulkanContext _context;
    private readonly VkCommandPool _commandPool;
    private readonly CommandBuffer _commandBuffer;
    private readonly VkFence _fence;
    private bool _disposed;

    public VulkanUploader(VulkanContext context)
    {
        _context = context;

        _commandPool = _context.Device.CreateCommandPool(new VkCommandPoolCreateInfo
        {
            QueueFamilyIndex = _context.GraphicsQueue.Family,
            Flags = VkCommandPoolCreateFlags.ResetCommandBufferBit,   // lets Submit() Reset() the buffer each upload
        }, null);
        _context.Device.SetDebugName(_commandPool, "Upload command pool");

        _commandBuffer = _context.Device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo
        {
            CommandPool = _commandPool,
            Level = VkCommandBufferLevel.Primary,
        });
        _context.Device.SetDebugName(_commandBuffer.Handle, "Upload command buffer");

        // Unsignalled, unlike the frame fences: nothing waits on it before the first submit.
        _fence = _context.Device.CreateFence(VkFenceCreateFlags.None, null);
        _context.Device.SetDebugName(_fence, "Upload fence");
    }

    /// <summary>
    /// Records with <paramref name="recordBuffer"/>, submits, and blocks until the GPU has finished.
    /// Because it runs the callback immediately and waits, anything the callback uses can be freed as soon as
    /// this returns. Load-time only: the lambda allocates, and the wait stalls the frame.
    /// </summary>
    public unsafe void Submit(Action<CommandBuffer> recordBuffer)
    {
        _context.Device.ResetFences([_fence]);

        _commandBuffer.Reset();
        _commandBuffer.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        recordBuffer(_commandBuffer);
        _commandBuffer.End();

        // No semaphores: nothing to wait for and nothing to signal, only the fence.
        var commandBuffer = new VkCommandBufferSubmitInfo
        {
            CommandBuffer = _commandBuffer,   // implicit conversion: wrapper → raw VkCommandBuffer
        };
        var submit = new VkSubmitInfo2
        {
            CommandBufferInfoCount = 1,
            CommandBufferInfos = &commandBuffer,
        };
        _context.GraphicsQueue.Submit2([submit], _fence);

        _context.Device.WaitForFence(_fence, -1);
    }

    /// <summary>
    /// Copies <paramref name="data"/> into a new device-local buffer through a temporary staging buffer.
    /// TransferDst is added to <paramref name="usage"/> for you. The caller owns (and disposes) the result.
    /// </summary>
    public unsafe VulkanBuffer Upload<T>(ReadOnlySpan<T> data, VkBufferUsageFlags usage, string name) where T : unmanaged
    {
        ulong size = (ulong)data.Length * (ulong)sizeof(T);   // cast first, so huge sizes don't wrap as int
        var gpu = VulkanBuffer.CreateDeviceLocal(_context, size, usage, name);

        // Freed when this method returns. Only safe because Submit waits for the copy to finish.
        using var staging = VulkanBuffer.CreateStaging(_context, size);
        staging.Write(data);   // before the lambda: a span can't be captured by one

        // Capture the handles, not the buffers: the lambda then holds nothing disposable.
        var source = staging.Handle;
        var destination = gpu.Handle;
        Submit(cmd => cmd.CopyBuffer(source, destination, (ByteSize64)size));

        return gpu;
    }
    
    public VulkanTexture UploadTexture(ReadOnlySpan<byte> pixels, int width, int height, string name, TextureSpecification spec = default)
    {
        var size = width * height * 4;
        Debug.Assert(pixels.Length == size);
        var texture = new VulkanTexture(_context, width, height, name, spec);
        
        using var staging = VulkanBuffer.CreateStaging(_context, (ulong)size);
        staging.Write(pixels); 

        var source = staging.Handle;
        var image = texture.Image;
        var mipLevels = texture.MipLevels;

        Submit(cmd =>
        {
            // Every level is written to, so all of them start as a copy destination.
            Barriers.TransitionImage(cmd, image, Barriers.ColorMips(0, mipLevels),
                VkImageLayout.Undefined, VkImageLayout.TransferDstOptimal);

            // The pixels go into level 0, the full-size image.
            cmd.CopyBufferToImage(source, image, VkImageLayout.TransferDstOptimal,
            [
                new VkBufferImageCopy
                {
                    ImageSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, LayerCount = 1 },
                    ImageExtent = new VkExtent3D(width, height, 1),
                },
            ]);

            // Each level is a half-size copy of the one before it.
            int mipWidth = width;     // size of the previous level
            int mipHeight = height;

            for (int level = 1; level < mipLevels; level++)
            {
                int nextWidth = Math.Max(mipWidth / 2, 1);
                int nextHeight = Math.Max(mipHeight / 2, 1);

                // The previous level is filled; now it's read from.
                Barriers.TransitionImage(cmd, image, Barriers.ColorMips(level - 1, 1),
                    VkImageLayout.TransferDstOptimal, VkImageLayout.TransferSrcOptimal);

                // A blit is a copy that can resize. Offsets are two corners of a box: [0] stays (0, 0, 0).
                var blit = new VkImageBlit
                {
                    SrcSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, MipLevel = level - 1, LayerCount = 1 },
                    DstSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, MipLevel = level, LayerCount = 1 },
                };
                blit.SrcOffsets[1] = new VkOffset3D(mipWidth, mipHeight, 1);
                blit.DstOffsets[1] = new VkOffset3D(nextWidth, nextHeight, 1);

                cmd.BlitImage(image, VkImageLayout.TransferSrcOptimal, image, VkImageLayout.TransferDstOptimal,
                    [blit], VkFilter.Linear);

                // Nothing reads the previous level again until the shader does.
                Barriers.TransitionImage(cmd, image, Barriers.ColorMips(level - 1, 1),
                    VkImageLayout.TransferSrcOptimal, VkImageLayout.ShaderReadOnlyOptimal);

                mipWidth = nextWidth;
                mipHeight = nextHeight;
            }

            // The last level was never read from, so it's still a copy destination.
            Barriers.TransitionImage(cmd, image, Barriers.ColorMips(mipLevels - 1, 1),
                VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal);
        });

        return texture;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _context.Device.DestroyFence(_fence, null);
        _context.Device.DestroyCommandPool(_commandPool, null);   // also frees the command buffer allocated from it
        _disposed = true;
    }
}
