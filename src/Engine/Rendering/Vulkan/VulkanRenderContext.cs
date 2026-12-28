using System.Diagnostics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The Vulkan IRenderContext. One instance, reused every frame: VulkanRenderer calls Begin before the layers render and
/// End after. In between, it only collects the draws in a list. RecordShadows and RecordScene then write them into the
/// command buffer, once per pass.
/// Borrows the pipelines, textures, mesh list and materials; owns nothing.
/// </summary>
internal sealed class VulkanRenderContext(
    VulkanPipeline litPipeline, VulkanPipeline unlitPipeline, VulkanPipeline shadowPipeline, VulkanBindlessTextures textures, IReadOnlyList<VulkanMesh> meshes,
    MaterialTable materials, int shadowMapSlot) : IRenderContext
{
    /// <summary>
    /// How far in front of the camera the middle of the shadow map is, in world units. You see little of what's behind the
    /// camera, so most of the map should be in front.
    /// </summary>
    private const float ShadowDistance = 10f;

    private bool _recording;
    private bool _sceneStarted;   // BeginScene was called this frame
    private FrameData _frameData = null!;
    private float _aspect;
    private readonly List<DrawCommand> _drawCommands = [];   // this frame's draws, in the order the layers asked for them

    /// <summary>What this frame's BeginScene asked for. The tonemap pass leaves debug views alone.</summary>
    public DebugView DebugView { get; private set; }

    /// <summary>From this frame's camera, in stops, for the tonemap pass.</summary>
    public float Exposure { get; private set; }
    public float Bloom { get; private set; }

    /// <summary>From this frame's camera too.</summary>
    public Tonemapper Tonemapper { get; private set; }

    public void Begin(FrameData frameData, float aspectRatio)
    {
        Debug.Assert(!_recording, "Begin called twice");
        Debug.Assert(aspectRatio != 0, "Null Aspect ratio");
        
        _drawCommands.Clear();
        _recording = true;
        _sceneStarted = false;
        DebugView = DebugView.None;
        Exposure = 0f;
        Bloom = 0f;
        Tonemapper = Tonemapper.Reinhard;
        _aspect = aspectRatio;
        _frameData = frameData;
    }

    public void End()
    {
        Debug.Assert(_recording, "End without Begin");

        // Last, so materials created or changed anywhere in this frame are included. The GPU only starts reading once
        // the frame is submitted, right after this.
        _frameData.MaterialBuffer.Write(materials.GetData());
        _recording = false;
    }
    
    public void BeginScene(CameraView camera, DirectionalLight directionalLight, ReadOnlySpan<PointLight> pointLights,
        DebugView debugView = DebugView.None)
    {
        Debug.Assert(_recording, "BeginScene called outside OnRender");
        // The GPU reads the buffer after the whole frame is recorded, so a second call would also change earlier draws.
        Debug.Assert(!_sceneStarted, "BeginScene called twice in one frame");
        _sceneStarted = true;
        DebugView = debugView;
        Exposure = camera.Lens.Exposure;
        Bloom = camera.Lens.Bloom;
        Tonemapper = camera.Lens.Tonemapper;

        // BRUTAL's Normalize throws on (0, 0, 0), because it has no direction. Shine straight down instead.
        var direction = directionalLight.Direction;
        direction = direction.LengthSquared() > 1e-6f ? float3.Normalize(direction) : new float3(0f, -1f, 0f);

        directionalLight.Direction = direction;   // the parameter is our own copy, so the layer's light doesn't change

        var shadowCentre = camera.Position + camera.Forward * ShadowDistance;

        _frameData.SceneBuffer.Write<SceneData>([new SceneData()
        {
            ViewProjection = camera.GetViewProjection(_aspect),
            CameraPosition =  camera.Position,
            LightDirection = direction,
            LightColor =  directionalLight.Color * directionalLight.Intensity,
            Ambient = directionalLight.Ambient,
            DebugView = debugView,
            LightViewProjection = directionalLight.GetViewProjection(shadowCentre, VulkanShadowMap.Size),
            ShadowMapIndex = shadowMapSlot,
            ShadowBias = directionalLight.ShadowBias,
            ShadowNormalBias = directionalLight.ShadowNormalBias,
            SoftShadows = directionalLight.SoftShadows ? 1 : 0,
            PointLightCount = WritePointLights(pointLights),
            PointLights = _frameData.PointLightBuffer.Address.Value,
        }]);
    }

    /// <summary>Copies the lights into this frame's buffer, in the form the shader reads. Returns how many there are.</summary>
    private int WritePointLights(ReadOnlySpan<PointLight> pointLights)
    {
        Debug.Assert(pointLights.Length <= PointLightData.MaxLights, "Point light limit reached");
        int count = Math.Min(pointLights.Length, PointLightData.MaxLights);

        // stackalloc: a small array on the stack, gone when the method returns. So there's no garbage.
        Span<PointLightData> data = stackalloc PointLightData[count];
        for (int i = 0; i < count; i++)
        {
            data[i] = new PointLightData
            {
                Position = pointLights[i].Position,
                Range = MathF.Max(pointLights[i].Range, 0.001f),   // the shader divides by it
                Color = pointLights[i].Color * pointLights[i].Intensity,
            };
        }
        _frameData.PointLightBuffer.Write<PointLightData>(data);
        return count;
    }

    /// <summary>
    /// Records the draws that cast a shadow. Call it after End, inside the shadow pass. Unlit things don't cast one: they
    /// are grids, debug lines and glowing signs.
    /// </summary>
    public void RecordShadows(CommandBuffer commandBuffer)
    {
        Debug.Assert(!_recording, "RecordShadows called before End");

        // One pipeline for everything, and no textures: only the shape matters.
        commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, shadowPipeline.Handle);

        foreach (ref readonly var draw in CollectionsMarshal.AsSpan(_drawCommands))
        {
            if (materials.GetShader(draw.Material) == MaterialShader.Lit)
                RecordDraw(commandBuffer, shadowPipeline, draw);
        }
    }

    /// <summary>Records this frame's draws. Call it after End, inside the scene pass.</summary>
    public void RecordScene(CommandBuffer commandBuffer)
    {
        Debug.Assert(!_recording, "RecordScene called before End");

        // Once per pass is enough: every draw reads from the same array. The pipelines' layouts are identical, so it
        // stays bound when a draw switches between them.
        commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, litPipeline.Layout, 0, [textures.Set], []);
        VulkanPipeline? boundPipeline = null;
        
        foreach (ref readonly var draw in CollectionsMarshal.AsSpan(_drawCommands))
        {
            // Most draws in a row use the same pipeline, so only bind it when it changes.
            var pipeline = materials.GetShader(draw.Material) == MaterialShader.Lit ? litPipeline : unlitPipeline;
            if (pipeline != boundPipeline)
            {
                commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline.Handle);
                boundPipeline = pipeline;
            }

            RecordDraw(commandBuffer, pipeline, draw);
        }
    }

    /// <summary>One draw, the same for every pass. The pipeline must be bound already.</summary>
    private void RecordDraw(CommandBuffer commandBuffer, VulkanPipeline pipeline, in DrawCommand draw)
    {
        var m = meshes[draw.Mesh.Id - 1];   // Ids are 1-based, see MeshHandle

        commandBuffer.PushConstants(pipeline.Layout,
            VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,   // must match the pipeline's range
            ByteSize.Zero,
            new MeshPushConstants
            {
                Vertices = m.VertexBuffer.Address.Value,
                Scene = _frameData.SceneBuffer.Address.Value,
                Materials = _frameData.MaterialBuffer.Address.Value,
                Model = draw.Model,
                MaterialIndex = draw.Material.Id,
            });
        commandBuffer.BindIndexBuffer(m.IndexBuffer.Handle, default, VkIndexType.UInt32);
        commandBuffer.DrawIndexed(m.IndexCount, 1, 0, 0, 0);
    }

    public void DrawMesh(MeshHandle mesh, float4x4 model, MaterialHandle material = default)
    {
        Debug.Assert(_recording, "DrawMesh called outside OnRender");
        Debug.Assert(_sceneStarted, "DrawMesh called before BeginScene");
        Debug.Assert(mesh.IsValid, "DrawMesh with a default MeshHandle");
        Debug.Assert(materials.Contains(material), "DrawMesh with an unknown MaterialHandle");

        _drawCommands.Add(new DrawCommand(mesh, model, material));
    }
}
