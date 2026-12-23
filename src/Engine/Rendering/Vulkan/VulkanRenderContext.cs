using System.Diagnostics;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan IRenderContext. One instance, reused every frame: VulkanRenderer calls Begin with the frame's
/// command buffer before the layers render and End after. Borrows the pipeline, textures and mesh list; owns nothing.
/// </summary>
internal sealed class VulkanRenderContext(
    VulkanPipeline pipeline, VulkanBindlessTextures textures, IReadOnlyList<VulkanMesh> meshes) : IRenderContext
{
    private CommandBuffer _commandBuffer;
    private bool _recording;
    
    private float _aspect;
    private float4x4 _viewProjection;

    public void DrawMesh(MeshHandle mesh, float4x4 model, TextureHandle texture = default)
    {
        Debug.Assert(_recording, "DrawMesh called outside OnRender");
        Debug.Assert(mesh.IsValid, "DrawMesh with a default MeshHandle");

        var m = meshes[mesh.Id - 1];   // Ids are 1-based, see MeshHandle

        var mvp = model * _viewProjection; 
        _commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline.Handle);
        _commandBuffer.PushConstants(pipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            new MeshPushConstants { Vertices = m.VertexBuffer.Address.Value, Mvp = mvp, TextureIndex = texture.Id});
        _commandBuffer.BindIndexBuffer(m.IndexBuffer.Handle, default, VkIndexType.UInt32);
        _commandBuffer.DrawIndexed(m.IndexCount, 1, 0, 0, 0);
    }

    public void Begin(CommandBuffer cmd, float aspectRatio)
    {
        Debug.Assert(!_recording, "Begin called twice");
        Debug.Assert(aspectRatio != 0, "Null Aspect ratio");
        _commandBuffer = cmd;
        _recording = true;
        _aspect = aspectRatio;

        // Once per frame is enough: every draw reads from the same array.
        _commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, pipeline.Layout, 0, [textures.Set], []);
    }

    public void End()
    {
        Debug.Assert(_recording, "End without Begin");
        _recording = false;
    }
    

    public void SetCamera(Camera camera)
    {
        _viewProjection = camera.GetViewProjection(_aspect);
    }
}
