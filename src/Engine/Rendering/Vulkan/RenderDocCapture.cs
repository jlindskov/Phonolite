using Brutal.RenderDocApi;
using Phonolite.Core;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// Loads RenderDoc into the process, so a frame can be captured with its own F12 key and inspected in its UI.
/// The only file that knows about RenderDoc.
/// </summary>
internal static class RenderDocCapture
{
    /// <summary>
    /// Call before creating the Vulkan instance: RenderDoc needs to see the setup calls to replay a frame.
    /// Finds RenderDoc if the app was launched from it, or in its default install folder on Windows.
    /// </summary>
    public static void Initialize()
    {
        if (RenderDoc.Initialize())
            Log.Core.Info($"RenderDoc API {RenderDoc.Version} loaded, F12 captures a frame");
        else
            Log.Core.Warning("RenderDoc not found (is it installed?). Running without frame capture.");
    }
}
