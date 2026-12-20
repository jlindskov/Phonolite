using Phonolite.InputSystem;

namespace Phonolite.Events;

public abstract class KeyEvent(Key key) : Event
{
    public Key Key { get; } = key;
    public override string ToString() => $"{base.ToString()}: {Key}";
}

public sealed class KeyPressedEvent(Key key, bool isRepeat) : KeyEvent(key)
{
    public bool IsRepeat { get; } = isRepeat;
    public override string ToString() => $"{base.ToString()}{(IsRepeat ? " (repeat)" : "")}";
}

public sealed class KeyReleasedEvent(Key key) : KeyEvent(key);

/// <summary>
/// A character was typed, after keyboard layout and modifiers are applied (Shift+a gives 'A').
/// Use this for text input (ImGui text fields), and KeyPressedEvent for controls and shortcuts.
/// Not a KeyEvent: one key press can produce no character, or a character can come from an IME.
/// </summary>
public sealed class KeyTypedEvent(uint codepoint) : Event
{
    /// <summary>Unicode code point.</summary>
    public uint Codepoint { get; } = codepoint;

    public override string ToString() => $"{base.ToString()}: '{char.ConvertFromUtf32((int)Codepoint)}'";
}
