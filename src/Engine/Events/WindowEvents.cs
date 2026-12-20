using Brutal.Numerics;

namespace Phonolite.Events;

/// <summary>The user asked to close the window (the X button, Alt+F4). The Application decides what happens.</summary>
public sealed class WindowClosedEvent : Event;

public sealed class WindowMinimizedEvent(bool minimized) : Event
{
    public bool Minimized { get; } = minimized;
    public override string ToString() => $"{base.ToString()}: {Minimized}";
}

/// <summary>New window size in screen coordinates.</summary>
public sealed class WindowResizedEvent(int2 size) : Event
{
    public int2 Size { get; } = size;
    public override string ToString() => $"{base.ToString()}: {Size}";
}

/// <summary>New framebuffer size in pixels. The swapchain listens for this one.</summary>
public sealed class FramebufferResizedEvent(int2 size) : Event
{
    public int2 Size { get; } = size;
    public override string ToString() => $"{base.ToString()}: {Size}";
}
