using Brutal.Numerics;
using Phonolite.Events;

namespace Phonolite.Platform;

public interface IWindow : IDisposable
{
    /// <summary>Window size in screen coordinates.</summary>
    int2 Size { get; }

    /// <summary>Size in pixels; differs from Size on high-DPI displays. This is what the swapchain uses.</summary>
    int2 FrameBufferSize { get; }

    bool IsMinimized { get; }
    bool CloseRequested { get; }

    /// <summary>
    /// Hides the cursor and holds it in place, so the mouse can keep moving forever (looking around with a camera).
    /// Input.MouseDelta works as usual while locked; Input.MousePosition doesn't mean anything on screen.
    /// Unlocking puts the cursor back where it was.
    /// </summary>
    bool CursorLocked { get; set; }

    /// <summary>Handles pending events and returns at once. Used every frame.</summary>
    void PollEvents();

    /// <summary>Sleeps until at least one event arrives, then handles it. Used while minimized.</summary>
    void WaitEvents();

    event Action<Event>? EventRaised;
}
