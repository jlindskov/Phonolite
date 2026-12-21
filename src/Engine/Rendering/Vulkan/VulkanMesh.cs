namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanMesh(VulkanBuffer vertexBuffer, VulkanBuffer indexBuffer, int indexCount) : IDisposable
{
    public VulkanBuffer VertexBuffer { get; } = vertexBuffer;
    public VulkanBuffer IndexBuffer { get; } = indexBuffer;
    public int IndexCount { get; } = indexCount;

    public void Dispose()
    {
        VertexBuffer.Dispose();
        IndexBuffer.Dispose();
    }
}