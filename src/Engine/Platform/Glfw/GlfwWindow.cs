using Brutal.GlfwApi;
using Brutal.Numerics;
using Phonolite.Core;
using GlfwApi = Brutal.GlfwApi.Glfw;
using NativeWindow = Brutal.GlfwApi.GlfwWindow;

namespace Phonolite.Platform.Glfw;

internal sealed class GlfwWindow : IWindow
{
    // Forwarded to BRUTAL's window, which keeps these current through its own GLFW callbacks.
    public int2 Size => NativeWindow.Size;
    public int2 FrameBufferSize => NativeWindow.FramebufferSize;
    public bool IsMinimized => NativeWindow.IsIconified;
    public bool CloseRequested => NativeWindow.ShouldClose;

    // Internal so the Vulkan and ImGui backends (same assembly) can reach it; Sandbox never sees it.
    internal NativeWindow NativeWindow { get; }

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

        NativeWindow.OnIconify += OnIconify;

        Log.Core.Info($"Window '{specification.Title}' opened ({Size.X}x{Size.Y}, framebuffer {FrameBufferSize.X}x{FrameBufferSize.Y})");
    }

    public void PollEvents()
    {
        GlfwApi.PollEvents();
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

    private static void OnError(GlfwErrorCode error, string description)
    {
        Log.Core.Error($"GLFW {error}: {description}");
    }

    private static void OnIconify(NativeWindow window, GlfwIconifyEvent iconifyEvent)
    {
        switch (iconifyEvent)
        {
            case GlfwIconifyEvent.Iconified:
                Log.Core.Info("Window minimized");
                break;
            case GlfwIconifyEvent.Restored:
                Log.Core.Info("Window restored");
                break;
        }
    }
}
