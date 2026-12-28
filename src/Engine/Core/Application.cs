using Phonolite.Audio;
using Phonolite.Events;
using Phonolite.InputSystem;
using Phonolite.Platform;
using Phonolite.Rendering;

namespace Phonolite.Core;

/// <summary>
/// Owns the window and the layer stack, and runs the main loop.
/// Not a singleton (unlike Crest's Application::Get()): layers reach it through Layer.App.
/// Sealed on purpose: games add behaviour by pushing layers, not by subclassing.
/// </summary>
public sealed class Application : IDisposable
{
    public IWindow Window { get; }
    public IRenderer Renderer { get; }
    
    public IAudioDevice AudioDevice { get; }

    private readonly ApplicationSpecification _specification;
    private readonly LayerStack _layerStack;
    private readonly ImGuiSystem _imGui;
    private bool _running = true;
    private bool _disposed;

    public Application(ApplicationSpecification specification)
    {
        _specification = specification;
        Input.Reset();
        Window = WindowFactory.Create(specification.WindowSpecification);

        try
        {
            Renderer = RendererFactory.Create(Window, specification.EnableFrameCapture);
        }
        catch
        {
            // Our Dispose never runs if the constructor throws, so close the window here.
            Window.Dispose();
            throw;
        }

        try
        {
            _imGui = new ImGuiSystem(Window, Renderer);
        }
        catch
        {
            Renderer.Dispose();
            Window.Dispose();
            throw;
        }

        try
        {
            AudioDevice = AudioFactory.Create();
        }
        catch
        {
            _imGui.Dispose();
            Renderer.Dispose();
            Window.Dispose();
            throw;
        }

        Window.EventRaised += OnEvent; // Crest: m_Window->SetEventCallback(BIND_EVENT_FN(Application::RaiseEvent))
        _layerStack = new LayerStack(this);
    }

    public void PushLayer(Layer layer) => _layerStack.PushLayer(layer);
    public void PushOverlay(Layer layer) => _layerStack.PushOverlay(layer);

    public void Run()
    {
        Log.Core.Info($"{_specification.Name} running");
        Time.Start();

        while (_running)
        {
            Profiler.BeginFrame();   // finishes last frame's measurements
            Time.Tick();         // new DeltaTime for this frame
            Input.BeginFrame();  // forget last frame's pressed/released flags and mouse deltas
            // Events → OnEvent → Input, then layers (from inside these calls).
            // While minimized nothing is presented, so vsync no longer paces the loop: sleep until an event
            // (like the restore) arrives instead of spinning at 100% CPU.
            using (Profiler.Scope("Events"))
            {
                if (Window.IsMinimized)
                    Window.WaitEvents();
                else
                    Window.PollEvents();
            }

            _imGui.BeginFrame();
            using (Profiler.Scope("Update"))
                _layerStack.UpdateAll(Time.DeltaTime);
            using (Profiler.Scope("Build UI"))
            {
                _layerStack.ImGuiRenderAll();
                _imGui.EndFrame();   // the UI is built here, and drawn in Renderer.EndFrame
            }

            // BeginFrame returns false when there's nothing to draw (minimized, or the swapchain was just rebuilt).
            if (Renderer.BeginFrame() is { } context)
            {
                using (Profiler.Scope("Collect draws"))   // only fills a list. Renderer.EndFrame records it, and the GPU does the drawing
                    _layerStack.RenderAll(context);
                Renderer.EndFrame();
            }
            
        }
    }

    /// <summary>Ends Run() after the current frame.</summary>
    public void Close()
    {
        Log.Core.Trace("Application closing");
        _running = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        // Reverse order of creation: layers use the renderer, the renderer uses the window's surface.
        _layerStack.DetachAll();
        AudioDevice.Dispose();
        Renderer.WaitIdle();     // the GPU may still be drawing the last frame's UI
        _imGui.Dispose();
        Renderer.Dispose();      // waits for the GPU to go idle first
        Window.EventRaised -= OnEvent;
        Window.Dispose();
    }

    private void OnEvent(Event e)
    {
        // The UI goes first and marks what it uses as Handled. Then Input, before any layer can do the same.
        _imGui.OnEvent(e);
        Input.OnEvent(e);

        // The application reacts first (like Crest's dispatcher in Application::RaiseEvent), without marking
        // the event handled, so layers still see it (e.g. to ask "save changes?" later).
        if (e is WindowClosedEvent)
            Close();

        if (!e.Handled)
            _layerStack.DispatchEvent(e);
    }
}
