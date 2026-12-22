using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Phonolite.Events;
using Phonolite.InputSystem;
using Phonolite.Platform;
using Phonolite.Rendering;

namespace Phonolite.Core;

/// <summary>
/// Owns the ImGui context and connects it to the window (input) and the renderer (drawing).
/// Not a layer, unlike Crest's ImGuiLayer: it wraps around all the layers (begin, layers build their UI, end), and
/// it has to see events before Input does.
/// </summary>
internal sealed class ImGuiSystem : IDisposable
{
    private readonly IWindow _window;
    private readonly ImGuiContextPtr _context;
    private readonly IPlatformBackend _platformBackend;
    private readonly IDisposable _rendererBackend;
    private bool _cursorWasLocked;
    private bool _disposed;

    public ImGuiSystem(IWindow window, IRenderer renderer)
    {
        if (window is not IImGuiPlatform platform || renderer is not IImGuiRenderer imGuiRenderer)
            throw new NotSupportedException($"ImGui doesn't support {window.GetType().Name} with {renderer.GetType().Name}");

        _window = window;
        _context = ImGui.CreateContext();
        ImGui.GetIO().IniFilename = null;   // don't write imgui.ini (saved window positions) into the working directory
        ImGui.StyleColorsDark();

        _platformBackend = platform.CreateImGuiBackend();
        _rendererBackend = imGuiRenderer.CreateImGuiBackend();
    }

    /// <summary>
    /// Marks presses and scrolling as Handled when the UI is using them, so a click on a panel or typing in a text
    /// field doesn't also control the game. Releases always go through, or a key could get stuck down.
    /// </summary>
    public void OnEvent(Event e)
    {
        var io = ImGui.GetIO();
        bool usedByUi = e switch
        {
            KeyPressedEvent or KeyTypedEvent => io.WantCaptureKeyboard,
            MouseButtonPressedEvent or MouseScrolledEvent => io.WantCaptureMouse,
            _ => false,
        };

        if (usedByUi)
            e.Handled = true;
    }

    /// <summary>Starts a UI frame. ImGui calls are allowed from here until EndFrame.</summary>
    public void BeginFrame()
    {
        var io = ImGui.GetIO();

        // While the cursor is locked (flying), its position is imaginary: keep it from hovering or clicking panels.
        bool locked = _window.CursorLocked;
        if (locked)
            io.ConfigFlags |= ImGuiConfigFlags.NoMouse;
        else
            io.ConfigFlags &= ~ImGuiConfigFlags.NoMouse;

        // Unlocking moves the cursor back without a GLFW callback, so tell ImGui where it is now.
        if (_cursorWasLocked && !locked)
            io.AddMousePosEvent(Input.MousePosition.X, Input.MousePosition.Y);
        _cursorWasLocked = locked;

        _platformBackend.NewFrame();
        ImGui.NewFrame();
        ImString.SharedStorage.Reset();   // reuses the memory behind last frame's $"..." texts
    }

    /// <summary>
    /// Ends the UI frame and builds the triangles to draw. Always call it after BeginFrame, even when nothing gets
    /// rendered this frame. The renderer picks the result up in its EndFrame.
    /// </summary>
    public void EndFrame() => ImGui.Render();

    /// <summary>The GPU must be idle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _rendererBackend.Dispose();
        _platformBackend.Dispose();
        ImGui.DestroyContext(_context);
    }
}
