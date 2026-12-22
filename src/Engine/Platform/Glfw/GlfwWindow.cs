using System.Runtime.InteropServices;
using Brutal.GlfwApi;
using Brutal.ImGuiApi.Backends;
using Brutal.Numerics;
using Phonolite.Core;
using Phonolite.Events;
using Phonolite.InputSystem;
using GlfwApi = Brutal.GlfwApi.Glfw;
using NativeWindow = Brutal.GlfwApi.GlfwWindow;

namespace Phonolite.Platform.Glfw;

internal sealed class GlfwWindow : IWindow, IVulkanSurfaceSource, IImGuiPlatform
{
    // Forwarded to BRUTAL's window, which keeps these current through its own GLFW callbacks.
    public int2 Size => NativeWindow.Size;
    public int2 FrameBufferSize => NativeWindow.FramebufferSize;
    public bool IsMinimized => NativeWindow.IsIconified;
    public bool CloseRequested => NativeWindow.ShouldClose;

    public bool CursorLocked
    {
        get => _cursorLocked;
        set
        {
            if (_cursorLocked == value)
                return;   // callers may set this every frame
            _cursorLocked = value;

            // GLFW's "disabled" mode: hidden, held in place, and reporting endless virtual movement.
            NativeWindow.SetInputMode(GlfwInputMode.Cursor,
                (int)(value ? GlfwCursorMode.Disabled : GlfwCursorMode.Normal));

            // Unlocking moves the cursor back without a callback. Report where it is now, or the next real
            // movement would be measured from the old virtual position and make the camera jump.
            // Asks GLFW directly: NativeWindow.CursorPos is cached from the last callback, so it's out of date here.
            GlfwApi.PInvoke.GetCursorPos(NativeWindow, out double x, out double y);
            OnCursorPos(NativeWindow, new double2(x, y));
        }
    }

    // Internal: Sandbox never sees it. The Vulkan renderer and ImGui don't need it either: they go through
    // IVulkanSurfaceSource and IImGuiPlatform.
    internal NativeWindow NativeWindow { get; }

    public event Action<Event>? EventRaised;

    private bool _cursorLocked;
    private bool _disposed;

    public GlfwWindow(WindowSpecification specification)
    {
        if (!GlfwApi.Init())
        {
            var errorCode = GlfwApi.GetError(out var description);
            throw new InvalidOperationException($"GLFW init failed: {errorCode}, {description}");
        }

        GlfwApi.ErrorCallback += OnError;

        try
        {
            GlfwApi.WindowHint(GlfwWindowHint.ClientApi, GlfwApi.Constants.GLFW_NO_API);
            GlfwApi.WindowHint(GlfwWindowHint.Resizable,
                specification.Resizable ? GlfwApi.Constants.GLFW_TRUE : GlfwApi.Constants.GLFW_FALSE);

            NativeWindow = GlfwApi.CreateWindow(new NativeWindow.CreateInfo
            {
                Title = specification.Title,
                Size = new int2(specification.Width, specification.Height),
            });
        }
        catch
        {
            // Dispose never runs for an object whose constructor threw, so undo Init here.
            GlfwApi.ErrorCallback -= OnError;
            GlfwApi.Terminate();
            throw;
        }

        // Each GLFW callback is translated into a Phonolite event here. This is the backend boundary:
        // no Glfw* type gets past this class.
        NativeWindow.OnClose += OnClose;
        NativeWindow.OnIconify += OnIconify;
        NativeWindow.OnSize += OnResize;
        NativeWindow.OnFramebufferSize += OnFramebufferResize;
        NativeWindow.OnKey += OnKey;
        NativeWindow.OnChar += OnChar;
        NativeWindow.OnMouseButton += OnMouseButton;
        NativeWindow.OnCursorPos += OnCursorPos;
        NativeWindow.OnScroll += OnScroll;

        Log.Core.Info($"Window '{specification.Title}' opened ({Size.X}x{Size.Y}, framebuffer {FrameBufferSize.X}x{FrameBufferSize.Y})");
    }

    public void PollEvents()
    {
        // GLFW calls the handlers below from inside this call.
        GlfwApi.PollEvents();
    }

    public void WaitEvents()
    {
        // Blocks the thread until something happens (restore, close, input), then runs the handlers.
        GlfwApi.WaitEvents();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        NativeWindow.Dispose();
        GlfwApi.ErrorCallback -= OnError;
        GlfwApi.Terminate();
        Log.Core.Info("Window closed, GLFW terminated");
    }

    // ---- Vulkan surface (IVulkanSurfaceSource) ----

    public unsafe IReadOnlyCollection<string> RequiredVulkanInstanceExtensions
    {
        get
        {
            // GLFW returns an array of C strings it owns; copy them into managed strings.
            byte** names = GlfwApi.GetRequiredInstanceExtensions(out uint count);
            if (names == null)
                throw new InvalidOperationException("GLFW found no Vulkan support on this system (is a Vulkan driver installed?)");

            var extensions = new string[count];
            for (int i = 0; i < count; i++)
                extensions[i] = Marshal.PtrToStringUTF8((nint)names[i])!;
            return extensions;
        }
    }

    public ulong CreateVulkanSurface(nint vkInstance)
    {
        int result = GlfwApi.CreateWindowSurface(vkInstance, NativeWindow, out ulong surface);
        if (result != 0) // 0 is VK_SUCCESS; Platform deliberately doesn't reference Vulkan types
            throw new InvalidOperationException($"Failed to create a Vulkan surface for the window (VkResult {result})");
        return surface;
    }

    // ---- ImGui (IImGuiPlatform) ----

    // Adds its own GLFW callbacks next to ours, so ImGui gets input directly from GLFW.
    public IPlatformBackend CreateImGuiBackend() => new GlfwBackend(NativeWindow, GlfwBackend.ClientApi.Vulkan);

    private void Raise(Event e) => EventRaised?.Invoke(e);

    // ---- Window ----

    private void OnClose(NativeWindow _) => Raise(new WindowClosedEvent());

    private void OnIconify(NativeWindow _, GlfwIconifyEvent iconify)
    {
        Event? e = iconify switch
        {
            GlfwIconifyEvent.Iconified => new WindowMinimizedEvent(true),
            GlfwIconifyEvent.Restored => new WindowMinimizedEvent(false),
            _ => null,
        };

        if (e is not null)
            Raise(e);
    }

    private void OnResize(NativeWindow _, int2 size) => Raise(new WindowResizedEvent(size));

    private void OnFramebufferResize(NativeWindow _, int2 size) => Raise(new FramebufferResizedEvent(size));

    // ---- Keyboard ----

    private void OnKey(NativeWindow _, GlfwKey key, int scancode, GlfwKeyAction action, GlfwModifier mods)
    {
        var phonoliteKey = (Key)key; // Key uses GLFW's numbers, so a cast is the whole translation.

        Event? e = action switch
        {
            GlfwKeyAction.Press => new KeyPressedEvent(phonoliteKey, isRepeat: false),
            GlfwKeyAction.Repeat => new KeyPressedEvent(phonoliteKey, isRepeat: true),
            GlfwKeyAction.Release => new KeyReleasedEvent(phonoliteKey),
            _ => null, // GLFW's docs say future releases may add more key actions.
        };

        if (e is not null)
            Raise(e);
    }

    private void OnChar(NativeWindow _, uint codepoint) => Raise(new KeyTypedEvent(codepoint));

    // ---- Mouse ----

    private void OnMouseButton(NativeWindow _, GlfwMouseButton button, GlfwButtonAction action, GlfwModifier mods)
    {
        var phonoliteButton = (MouseButton)button;
        if (!Enum.IsDefined(phonoliteButton))
            return; // Buttons 6-8: GLFW has them, Phonolite doesn't name them yet.

        Event? e = action switch
        {
            GlfwButtonAction.Press => new MouseButtonPressedEvent(phonoliteButton),
            GlfwButtonAction.Release => new MouseButtonReleasedEvent(phonoliteButton),
            _ => null,
        };

        if (e is not null)
            Raise(e);
    }

    // GLFW reports the mouse in doubles; the rest of the engine (ImGui, cameras, shaders) works in floats,
    // so convert once here at the boundary.
    private void OnCursorPos(NativeWindow _, double2 pos) => Raise(new MouseMovedEvent(ToFloat2(pos)));

    private void OnScroll(NativeWindow _, double2 offset) => Raise(new MouseScrolledEvent(ToFloat2(offset)));

    private static float2 ToFloat2(double2 v) => new((float)v.X, (float)v.Y);

    private static void OnError(GlfwErrorCode error, string description)
    {
        Log.Core.Error($"GLFW {error}: {description}");
    }
}
