namespace Phonolite.Rendering;

/// <summary>
/// A renderer that can draw ImGui. Internal, like IVulkanSurfaceSource: only ImGuiSystem uses it, and games never see it.
/// </summary>
internal interface IImGuiRenderer
{
    /// <summary>
    /// Sets up drawing for the current ImGui context. From then on, every EndFrame draws the UI on top of the frame.
    /// Dispose the result before the ImGui context and the renderer.
    /// </summary>
    IDisposable CreateImGuiBackend();
}
