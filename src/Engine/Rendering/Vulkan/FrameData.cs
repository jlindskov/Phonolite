using System.Runtime.CompilerServices;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace Phonolite.Rendering.Vulkan;

internal sealed class FrameData : IDisposable
{

    /// <summary>This frame's SceneData. Mapped, so the CPU writes straight into it. One per frame in flight, because
    /// the GPU may still be reading the previous frame's.</summary>
    public VulkanBuffer SceneBuffer { get; }

    /// <summary>This frame's copy of the MaterialTable, with room for every material. Mapped, like SceneBuffer.</summary>
    public VulkanBuffer MaterialBuffer { get; }

    /// <summary>This frame's point lights, with room for PointLightData.MaxLights. Mapped, like SceneBuffer.</summary>
    public VulkanBuffer PointLightBuffer { get; }
    public VkCommandPool CommandPool { get; }
    public CommandBuffer CommandBuffer { get; }
    public VkFence InFlight { get; }
    public VkSemaphore ImageAvailable { get; }
    
    private readonly VulkanContext _context;
    private bool _disposed = false;

    public FrameData(VulkanContext context, int index)
    {
        _context = context;
        
        CommandPool = _context.Device.CreateCommandPool(new VkCommandPoolCreateInfo
        {
            QueueFamilyIndex = _context.GraphicsQueue.Family,
            Flags = VkCommandPoolCreateFlags.ResetCommandBufferBit,   // lets you Reset() the buffer each frame
        }, null);
        _context.Device.SetDebugName(CommandPool, $"Frame {index} command pool");

        CommandBuffer = _context.Device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo
        {
            CommandPool = CommandPool,
            Level = VkCommandBufferLevel.Primary,
        });
        
        _context.Device.SetDebugName(CommandBuffer.Handle, $"Frame {index} command buffer");

        ImageAvailable = _context.Device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
        _context.Device.SetDebugName(ImageAvailable, $"Frame {index} image available");
        
        InFlight = _context.Device.CreateFence(VkFenceCreateFlags.SignaledBit, null);
        _context.Device.SetDebugName(InFlight, $"Frame {index} in flight");

        SceneBuffer = new VulkanBuffer(_context, (ulong)Unsafe.SizeOf<SceneData>(),
            VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit,
            VmaAllocationCreateFlags.HostAccessSequentialWriteBit | VmaAllocationCreateFlags.MappedBit, 
            $"Frame {index} scene buffer");

        MaterialBuffer = new VulkanBuffer(_context, (ulong)(MaterialTable.MaxMaterials * Unsafe.SizeOf<MaterialData>()),
            VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit,
            VmaAllocationCreateFlags.HostAccessSequentialWriteBit | VmaAllocationCreateFlags.MappedBit,
            $"Frame {index} material buffer");

        PointLightBuffer = new VulkanBuffer(_context, (ulong)(PointLightData.MaxLights * Unsafe.SizeOf<PointLightData>()),
            VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit,
            VmaAllocationCreateFlags.HostAccessSequentialWriteBit | VmaAllocationCreateFlags.MappedBit,
            $"Frame {index} point light buffer");
    }
    
    
    public void Dispose()
    {
        if (!_disposed)
        {
            SceneBuffer.Dispose();
            MaterialBuffer.Dispose();
            PointLightBuffer.Dispose();
            _context.Device.DestroyFence(InFlight, null);
            _context.Device.DestroySemaphore(ImageAvailable, null);
            _context.Device.DestroyCommandPool(CommandPool, null);   // also frees the command buffers allocated from it
            _disposed = true; 
        }
    }
}