using System.Diagnostics;
using Brutal.VulkanApi;

namespace Phonolite.Rendering.Vulkan;

internal sealed class VulkanRenderContext(VulkanPipeline _pipeline) : IRenderContext
{
    private CommandBuffer _commandBuffer;
    private bool _recording = false;

    public void DrawTriangle()
    {
        Debug.Assert(_recording, "DrawTriangle called outside OnRender");
        _commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, _pipeline.Handle);
        _commandBuffer.Draw(3, 1, 0, 0);
    }

    public void Begin(CommandBuffer cmd)
    {
        _commandBuffer = cmd;
        _recording = true; 
    }

    public void End()
    {
        Debug.Assert(_recording, "End without Begin");

        _recording =  false;

    }
}