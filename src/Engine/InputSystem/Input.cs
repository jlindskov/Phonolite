using Brutal.Numerics;
using Phonolite.Events;

namespace Phonolite.InputSystem;

/// <summary>
/// Keyboard and mouse state, readable from anywhere (like Unity's Input).
/// Built from Phonolite events, not from GLFW, so it works with any window backend.
/// The state only changes during IWindow.PollEvents, so every layer sees the same answers all frame.
/// </summary>
public static class Input
{
    private const int KeyCount = (int)Key.Menu + 1;               // highest GLFW key code + 1
    private const int ButtonCount = (int)MouseButton.Button5 + 1;

    // Held state, plus "happened this frame" flags. Separate flags (instead of comparing with last frame's
    // state) mean a key that goes down AND up between two frames still counts as pressed and released.
    private static readonly bool[] s_keysDown = new bool[KeyCount];
    private static readonly bool[] s_keysPressed = new bool[KeyCount];
    private static readonly bool[] s_keysReleased = new bool[KeyCount];

    private static readonly bool[] s_buttonsDown = new bool[ButtonCount];
    private static readonly bool[] s_buttonsPressed = new bool[ButtonCount];
    private static readonly bool[] s_buttonsReleased = new bool[ButtonCount];

    private static bool s_hasMousePosition;

    // ---- Keyboard ----

    /// <summary>True while the key is held.</summary>
    public static bool IsKeyDown(Key key) => IsValid(key) && s_keysDown[(int)key];

    /// <summary>True only in the frame the key went down (key repeats don't count).</summary>
    public static bool WasKeyPressed(Key key) => IsValid(key) && s_keysPressed[(int)key];

    /// <summary>True only in the frame the key went up.</summary>
    public static bool WasKeyReleased(Key key) => IsValid(key) && s_keysReleased[(int)key];

    // ---- Mouse ----

    public static bool IsMouseButtonDown(MouseButton button) => IsValid(button) && s_buttonsDown[(int)button];
    public static bool WasMouseButtonPressed(MouseButton button) => IsValid(button) && s_buttonsPressed[(int)button];
    public static bool WasMouseButtonReleased(MouseButton button) => IsValid(button) && s_buttonsReleased[(int)button];

    /// <summary>Cursor position in screen coordinates (same units as IWindow.Size), origin top-left.</summary>
    public static float2 MousePosition { get; private set; }

    /// <summary>How far the cursor moved this frame.</summary>
    public static float2 MouseDelta { get; private set; }

    /// <summary>How far the wheel scrolled this frame (Y is the normal wheel).</summary>
    public static float2 ScrollDelta { get; private set; }

    // ---- Driven by Application ----

    /// <summary>Clears all state. Called when the Application is created.</summary>
    internal static void Reset()
    {
        Array.Clear(s_keysDown);
        Array.Clear(s_buttonsDown);
        BeginFrame();
        MousePosition = float2.Zero;
        s_hasMousePosition = false;
    }

    /// <summary>Called at the start of every frame, before PollEvents: forget last frame's one-frame data.</summary>
    internal static void BeginFrame()
    {
        Array.Clear(s_keysPressed);
        Array.Clear(s_keysReleased);
        Array.Clear(s_buttonsPressed);
        Array.Clear(s_buttonsReleased);
        MouseDelta = float2.Zero;
        ScrollDelta = float2.Zero;
    }

    /// <summary>
    /// Called by Application for every event, before the layers see it (so a layer's Handled doesn't hide input).
    /// Only the UI comes earlier: what it marked as Handled was meant for a panel or text field, not the game.
    /// </summary>
    internal static void OnEvent(Event e)
    {
        if (e.Handled)
            return;

        switch (e)
        {
            case KeyPressedEvent { IsRepeat: false } pressed when IsValid(pressed.Key):
                s_keysDown[(int)pressed.Key] = true;
                s_keysPressed[(int)pressed.Key] = true;
                break;

            case KeyReleasedEvent released when IsValid(released.Key):
                s_keysDown[(int)released.Key] = false;
                s_keysReleased[(int)released.Key] = true;
                break;

            case MouseButtonPressedEvent pressed when IsValid(pressed.Button):
                s_buttonsDown[(int)pressed.Button] = true;
                s_buttonsPressed[(int)pressed.Button] = true;
                break;

            case MouseButtonReleasedEvent released when IsValid(released.Button):
                s_buttonsDown[(int)released.Button] = false;
                s_buttonsReleased[(int)released.Button] = true;
                break;

            case MouseMovedEvent moved:
                // Skip the delta on the very first move, or it would jump from (0,0) to wherever the cursor is.
                if (s_hasMousePosition)
                    MouseDelta += moved.Position - MousePosition;
                MousePosition = moved.Position;
                s_hasMousePosition = true;
                break;

            case MouseScrolledEvent scrolled:
                ScrollDelta += scrolled.Offset;
                break;
        }
    }

    // Unsigned compare: also rejects negative values like Key.Unknown (-1) in one check.
    private static bool IsValid(Key key) => (uint)key < KeyCount;
    private static bool IsValid(MouseButton button) => (uint)button < ButtonCount;
}
