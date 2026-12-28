using Brutal.VulkanApi;

namespace Phonolite.Rendering.Vulkan;

internal readonly record struct TextureUse(VkPipelineStageFlags2 Stage, VkAccessFlags2 Access, VkImageLayout Layout)
{
    /// <summary>A fragment shader reads it.</summary>
    public static readonly TextureUse ShaderRead = new(
        VkPipelineStageFlags2.FragmentShaderBit,
        VkAccessFlags2.ShaderSampledReadBit,
        VkImageLayout.ShaderReadOnlyOptimal);
    
    public static readonly TextureUse ColorWrite = new(
        VkPipelineStageFlags2.ColorAttachmentOutputBit,
        VkAccessFlags2.ColorAttachmentReadBit | VkAccessFlags2.ColorAttachmentWriteBit,
        VkImageLayout.ColorAttachmentOptimal);
    
    public static readonly TextureUse DepthWrite = new(
        VkPipelineStageFlags2.EarlyFragmentTestsBit | VkPipelineStageFlags2.LateFragmentTestsBit,
        VkAccessFlags2.DepthStencilAttachmentReadBit | VkAccessFlags2.DepthStencilAttachmentWriteBit,
        VkImageLayout.DepthAttachmentOptimal);
    
    /// <summary>Depth is tested against, but not written.</summary>
    public static readonly TextureUse DepthRead = new(
        VkPipelineStageFlags2.EarlyFragmentTestsBit | VkPipelineStageFlags2.LateFragmentTestsBit,
        VkAccessFlags2.DepthStencilAttachmentReadBit,
        VkImageLayout.DepthReadOnlyOptimal);
    
    public static readonly TextureUse Present = new(
        VkPipelineStageFlags2.ColorAttachmentOutputBit,
        VkAccessFlags2.None,
        VkImageLayout.PresentSrcKHR);

    /// <summary>The same use, but what's in the texture may be thrown away.</summary>
    public TextureUse Discard() => this with { Layout = VkImageLayout.Undefined };
}