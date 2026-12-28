namespace Phonolite.Rendering;

/// <summary>
/// The engine's view of the GPU. No Vulkan types appear here or anywhere else outside Rendering/Vulkan,
/// which fixes Crest's leak (GPUBufferVulkan in Model, raw GPU addresses in GPUContext): game code gets
/// handles (MeshHandle, TextureHandle) and an IRenderContext to draw with, never buffers or command buffers.
/// </summary>
public interface IRenderer : IDisposable
{
    /// <summary>The GPU in use, e.g. "NVIDIA GeForce RTX 4070".</summary>
    string DeviceName { get; }

    /// <summary>
    /// The passes of the last frame, their textures and the barriers between them. For debugging: the same object is
    /// written again every frame, so read it and don't keep it.
    /// </summary>
    RenderGraphReport GraphReport { get; }

    /// <summary>Blocks until the GPU has finished all submitted work (shutdown, swapchain rebuilds).</summary>
    void WaitIdle();

    /// <summary>
    /// Starts a frame and returns the context layers draw with, or null when there's nothing to draw this frame
    /// (minimized, or the swapchain is being rebuilt). Call EndFrame only if this returned a context.
    /// </summary>
    IRenderContext? BeginFrame();

    /// <summary>Submits the frame's commands and presents the image.</summary>
    void EndFrame();

    /// <summary>
    /// Uploads a mesh to the GPU and returns its handle. Blocks until the upload has finished, so call it at load
    /// time (e.g. OnAttach), not every frame. The renderer owns the mesh until shutdown. Indices form a triangle list.
    /// </summary>
    MeshHandle CreateMesh(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices);

    /// <summary>
    /// Uploads a texture to the GPU and returns its handle. Blocks like CreateMesh, so call it at load time. The
    /// renderer owns the texture until shutdown.
    /// </summary>
    /// <param name="pixels">RGBA, one byte each, row by row from the top-left.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="name">Shown in validation messages and RenderDoc.</param>
    /// <param name="spec">Filter, wrap mode and colour space. Leave it out for a normal colour texture.</param>
    TextureHandle CreateTexture(ReadOnlySpan<byte> pixels, int width, int height, string name, TextureSpecification spec = default);

    /// <summary>Copies the material into the renderer and returns its handle. The renderer owns it until shutdown.</summary>
    MaterialHandle CreateMaterial(Material material);

    /// <summary>Copies the material's current values again. Cheap enough to call every frame. Draws from this frame and
    /// later use the new values.</summary>
    void UpdateMaterial(MaterialHandle handle, Material material);
}
