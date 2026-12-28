using System.Runtime.InteropServices;

namespace Phonolite.Rendering.Vulkan;

/// <summary>What the tonemap pass needs. Must match PushConstants in shaders/tonemap.slang: 24 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TonemapPushConstants
{
    public int SceneTextureIndex;   // offset 0: the HDR image's slot in the bindless array
    public float Exposure;          // offset 4, in stops: 0 = unchanged, +1 = twice as bright, -1 = half
    public DebugView DebugView;     // offset 8: anything but None skips the exposure and the curve
    public Tonemapper Tonemapper;   // offset 12: which curve
    public int BloomTextureIndex;   // offset 16: the finished bloom's slot in the bindless array
    public float BloomStrength;     // offset 20: 0 = no bloom, 1 = only the bloom
}
