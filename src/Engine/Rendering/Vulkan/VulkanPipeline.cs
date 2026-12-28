using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanPipeline : IDisposable
{
    public VkPipeline Handle { get; }
    public VkPipelineLayout Layout { get; }
    
    private readonly VulkanContext _context;
    private bool _disposed = false; 

    /// <param name="shaderName">Loads shaders/{name}.vert.spv and {name}.frag.spv (built from shaders/{name}.slang).</param>
    /// <param name="pushConstantSize">
    /// Size in bytes of the shader's push-constant struct, or 0 for none. Must match the C# struct that's pushed
    /// (pass sizeof(YourStruct)). Vulkan guarantees at least 128 bytes.
    /// </param>
    /// <param name="colorFormat">Undefined for a pass that only draws depth.</param>
    /// <param name="additive">
    /// Adds the shader's colour to what's already there, instead of replacing it. What's there must have alpha 1, because
    /// BRUTAL's preset multiplies it by its alpha first.
    /// </param>
    /// <param name="textureLayout">Descriptor set 0: the bindless texture array.</param>
    public unsafe VulkanPipeline(VulkanContext context, 
        VkFormat colorFormat, 
        string shaderName, 
        int pushConstantSize,
        VkDescriptorSetLayout textureLayout,
        VkFormat depthFormat, VkSampleCountFlags sampleCount,
        bool additive = false)
    {
        _context = context;
        byte[] vertCode = LoadSpirv($"{shaderName}.vert.spv");
        byte[] fragCode = LoadSpirv($"{shaderName}.frag.spv");
        
        VkShaderModule vert = ShaderModuleExtensions.FromSpirv(context.Device, vertCode, null);
        VkShaderModule frag = ShaderModuleExtensions.FromSpirv(context.Device, fragCode, null);
        
        using var stages = new ShaderStages(context.Device,
            [Presets.ShaderStage.Vertex(vert), Presets.ShaderStage.Fragment(frag)], null);
        
        bool hasColor = colorFormat != VkFormat.Undefined;
        var rendering = new VkPipelineRenderingCreateInfo
        {
            ColorAttachmentCount = hasColor ? 1 : 0,
            ColorAttachmentFormats = hasColor ? &colorFormat : null,
            DepthAttachmentFormat = depthFormat,
        };
        
        var dynamicStates = stackalloc VkDynamicState[] { VkDynamicState.Viewport, VkDynamicState.Scissor };
        var dynamicState = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dynamicStates };
        var viewportState = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
        
        // Reversed depth (see CameraLens.GetProjection): closer is larger. BRUTAL's presets assume the opposite.
        var depthStencil = new VkPipelineDepthStencilStateCreateInfo
        {
            DepthTestEnable = depthFormat != VkFormat.Undefined,
            DepthWriteEnable = depthFormat != VkFormat.Undefined,
            DepthCompareOp = VkCompareOp.GreaterOrEqual,
        };

        // Has to match the images it draws into.
        var multisample = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = sampleCount };

        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        // One push-constant range, visible to both stages, starting at offset 0. The draw's PushConstants call
        // must use the same stage flags.
        var pushConstants = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,
            Offset = (ByteSize32)0,
            Size = (ByteSize32)pushConstantSize,
        };
        Layout = pushConstantSize > 0
            ? context.Device.CreatePipelineLayout([textureLayout], [pushConstants], null)
            : context.Device.CreatePipelineLayout([textureLayout], [], null);
        context.Device.SetDebugName(Layout, $"{shaderName} Pipeline Layout");

        Handle = context.Device.CreateGraphicsPipeline(
            VkPipelineCache.NullHandle,
            new VkGraphicsPipelineCreateInfo
            {
                Next = &rendering,
                StageCount = stages.Count,
                Stages = stages,
                VertexInputState = &vertexInput,
                InputAssemblyState = Presets.InputAssembly.TriangleList,
                ViewportState =  &viewportState,
                DynamicState =  &dynamicState,
                RasterizationState = Presets.Rasterization.Fill.CullNone,
                MultisampleState = &multisample,
                // The preset is for one colour image, so without one there's no blend state either.
                ColorBlendState = !hasColor ? null
                    : additive ? Presets.BlendState.BlendAdditive
                    : Presets.BlendState.BlendNone,
                DepthStencilState = &depthStencil,
                Layout = Layout,

            },
            null
        ); 
        
        context.Device.SetDebugName(Handle, $"{shaderName} Pipeline");
    }
    
    
    public void Dispose()
    {
        if (_disposed) return;
        _context.Device.DestroyPipeline(Handle, null);
        _context.Device.DestroyPipelineLayout(Layout, null);
        _disposed = true;
    }
    
    public static byte[] LoadSpirv(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "shaders", name));
}