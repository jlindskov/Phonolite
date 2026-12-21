using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanPipeline : IDisposable
{
    public VkPipeline Handle { get; }
    public VkPipelineLayout Layout { get; }
    
    private readonly VulkanContext _context;
    private bool _disposed = false; 

    public unsafe VulkanPipeline(VulkanContext context, VkFormat colorFormat)
    {
        _context = context;
        byte[] vertCode = LoadSpirv("triangle.vert.spv");
        byte[] fragCode = LoadSpirv("triangle.frag.spv");
        
        VkShaderModule vert = ShaderModuleExtensions.FromSpirv(context.Device, vertCode, null);
        VkShaderModule frag = ShaderModuleExtensions.FromSpirv(context.Device, fragCode, null);
        
        using var stages = new ShaderStages(context.Device,
            [Presets.ShaderStage.Vertex(vert), Presets.ShaderStage.Fragment(frag)], null);
        
        var rendering = new VkPipelineRenderingCreateInfo
        {
            ColorAttachmentCount = 1,
            ColorAttachmentFormats = &colorFormat,
            DepthAttachmentFormat = VulkanSwapchain.DepthFormat,
        };
        
        var dynamicStates = stackalloc VkDynamicState[] { VkDynamicState.Viewport, VkDynamicState.Scissor };
        var dynamicState = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dynamicStates };
        var viewportState = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
        
        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        Layout = context.Device.CreatePipelineLayout([], [], null);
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
                MultisampleState = Presets.Multisample.None,
                ColorBlendState = Presets.BlendState.BlendNone,
                DepthStencilState = Presets.DepthStencil.DepthTestWrite,
                Layout = Layout,

            },
            null
        ); 
        
        context.Device.SetDebugName(Handle, "Triangle Pipeline"); 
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