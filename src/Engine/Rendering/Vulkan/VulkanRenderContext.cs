using System.Diagnostics;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan IRenderContext. One instance, reused every frame: VulkanRenderer calls Begin with the frame's
/// command buffer before the layers render and End after. Borrows the pipeline and the mesh list; owns nothing.
/// </summary>
internal sealed class VulkanRenderContext(VulkanPipeline pipeline, IReadOnlyList<VulkanMesh> meshes) : IRenderContext
{
    private CommandBuffer _commandBuffer;
    private bool _recording;

    public void DrawMesh(MeshHandle mesh, float2 offset)
    {
        Debug.Assert(_recording, "DrawMesh called outside OnRender");
        Debug.Assert(mesh.IsValid, "DrawMesh with a default MeshHandle");

        var m = meshes[mesh.Id - 1];   // Ids are 1-based, see MeshHandle

        _commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline.Handle);
        _commandBuffer.PushConstants(pipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            new MeshPushConstants { Vertices = m.VertexBuffer.Address.Value, Offset = offset });
        _commandBuffer.BindIndexBuffer(m.IndexBuffer.Handle, default, VkIndexType.UInt32);
        _commandBuffer.DrawIndexed(m.IndexCount, 1, 0, 0, 0);
    }

    public void Begin(CommandBuffer cmd)
    {
        Debug.Assert(!_recording, "Begin called twice");
        _commandBuffer = cmd;
        _recording = true;
    }

    public void End()
    {
        Debug.Assert(_recording, "End without Begin");
        _recording = false;
    }
}
