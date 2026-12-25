using System.Diagnostics;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan IRenderContext. One instance, reused every frame: VulkanRenderer calls Begin with the frame's
/// command buffer before the layers render and End after. Borrows the pipeline, textures, mesh list and
/// materials; owns nothing.
/// </summary>
internal sealed class VulkanRenderContext(
    VulkanPipeline litPipeline, VulkanPipeline unlitPipeline, VulkanBindlessTextures textures, IReadOnlyList<VulkanMesh> meshes,
    MaterialTable materials) : IRenderContext
{
    private CommandBuffer _commandBuffer;
    private bool _recording;
    private bool _sceneStarted;   // BeginScene was called this frame
    private FrameData _frameData = null!;
    private float _aspect;
    private VulkanPipeline? _boundPipeline;   // null until this frame's first draw

    public void Begin(FrameData frameData, float aspectRatio)
    {
        Debug.Assert(!_recording, "Begin called twice");
        Debug.Assert(aspectRatio != 0, "Null Aspect ratio");
        _commandBuffer = frameData.CommandBuffer;
        _boundPipeline = null;   // a frame's command buffer starts with nothing bound
        _recording = true;
        _sceneStarted = false;
        _aspect = aspectRatio;
        _frameData = frameData;
        // Once per frame is enough: every draw reads from the same array. The pipelines' layouts are identical, so it
        // stays bound when a draw switches between them.
        _commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, litPipeline.Layout, 0, [textures.Set], []);
    }

    public void End()
    {
        Debug.Assert(_recording, "End without Begin");

        // Last, so materials created or changed anywhere in this frame are included. The GPU only starts reading once
        // the frame is submitted, right after this.
        _frameData.MaterialBuffer.Write(materials.GetData());
        _recording = false;
    }
    
    public void BeginScene(CameraView camera, DirectionalLight directionalLight, DebugView debugView = DebugView.None)
    {
        Debug.Assert(_recording, "BeginScene called outside OnRender");
        // The GPU reads the buffer after the whole frame is recorded, so a second call would also change earlier draws.
        Debug.Assert(!_sceneStarted, "BeginScene called twice in one frame");
        _sceneStarted = true;

        // BRUTAL's Normalize throws on (0, 0, 0), because it has no direction. Shine straight down instead.
        var direction = directionalLight.Direction;
        direction = direction.LengthSquared() > 1e-6f ? float3.Normalize(direction) : new float3(0f, -1f, 0f);

        _frameData.SceneBuffer.Write<SceneData>([new SceneData()
        {
            ViewProjection = camera.GetViewProjection(_aspect),
            CameraPosition =  camera.Position,
            LightDirection = direction,
            LightColor =  directionalLight.Color * directionalLight.Intensity,
            Ambient = directionalLight.Ambient,
            DebugView = debugView,
        }]);
    }
    
    public void DrawMesh(MeshHandle mesh, float4x4 model, MaterialHandle material = default)
    {
        Debug.Assert(_recording, "DrawMesh called outside OnRender");
        Debug.Assert(_sceneStarted, "DrawMesh called before BeginScene");
        Debug.Assert(mesh.IsValid, "DrawMesh with a default MeshHandle");
        Debug.Assert(materials.Contains(material), "DrawMesh with an unknown MaterialHandle");

        var m = meshes[mesh.Id - 1];   // Ids are 1-based, see MeshHandle

        // Most draws in a row use the same pipeline, so only bind it when it changes.
        var pipeline = materials.GetShader(material) == MaterialShader.Lit ? litPipeline : unlitPipeline;
        if (pipeline != _boundPipeline)
        {
            _commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline.Handle);
            _boundPipeline = pipeline;
        }

        _commandBuffer.PushConstants(pipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            new MeshPushConstants
            {
                Vertices = m.VertexBuffer.Address.Value,
                Scene = _frameData.SceneBuffer.Address.Value,
                Materials = _frameData.MaterialBuffer.Address.Value,
                Model = model,
                MaterialIndex = material.Id,
            });
        _commandBuffer.BindIndexBuffer(m.IndexBuffer.Handle, default, VkIndexType.UInt32);
        _commandBuffer.DrawIndexed(m.IndexCount, 1, 0, 0, 0);
    }
}
