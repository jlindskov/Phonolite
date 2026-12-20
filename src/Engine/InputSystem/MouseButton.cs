namespace Phonolite.InputSystem;

/// <summary>
/// Mouse buttons, independent of any windowing backend.
/// The numbers match GLFW's button codes (which start at 0), so the GLFW backend
/// translates with a plain cast: (MouseButton)glfwButton.
/// </summary>
public enum MouseButton
{
    Left = 0,
    Right = 1,
    Middle = 2,
    Button4 = 3,
    Button5 = 4,
}
