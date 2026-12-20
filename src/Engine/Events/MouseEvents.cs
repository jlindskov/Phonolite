using Brutal.Numerics;
using Phonolite.InputSystem;

namespace Phonolite.Events;

/// <summary>Base for every mouse event, so `case MouseEvent:` matches all mouse input (ImGui will use this).</summary>
public abstract class MouseEvent : Event;

/// <summary>Position in screen coordinates (the same units as IWindow.Size), not framebuffer pixels.</summary>
public sealed class MouseMovedEvent(float2 position) : MouseEvent
{
    public float2 Position { get; } = position;
    public override string ToString() => $"{base.ToString()}: {Position}";
}

public sealed class MouseScrolledEvent(float2 offset) : MouseEvent
{
    public float2 Offset { get; } = offset;
    public override string ToString() => $"{base.ToString()}: {Offset}";
}

public abstract class MouseButtonEvent(MouseButton button) : MouseEvent
{
    public MouseButton Button { get; } = button;
    public override string ToString() => $"{base.ToString()}: {Button}";
}

public sealed class MouseButtonPressedEvent(MouseButton button) : MouseButtonEvent(button);

public sealed class MouseButtonReleasedEvent(MouseButton button) : MouseButtonEvent(button);
