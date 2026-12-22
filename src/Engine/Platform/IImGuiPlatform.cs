using Brutal.ImGuiApi.Backends;

namespace Phonolite.Platform;

/// <summary>A window that can feed ImGui its input, size and cursor. Internal: only ImGuiSystem uses it.</summary>
internal interface IImGuiPlatform
{
    /// <summary>Dispose the result before the ImGui context and the window.</summary>
    IPlatformBackend CreateImGuiBackend();
}
