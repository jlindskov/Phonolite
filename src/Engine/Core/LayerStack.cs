using Phonolite.Events;
using Phonolite.Rendering;

namespace Phonolite.Core;

/// <summary>
/// Ordered list of layers: [layer, layer, ... | overlay, overlay]. Overlays always sit above layers.
/// Simple version: push only, applied immediately. Add a pending queue when a layer first needs to
/// change the stack mid-frame (e.g. a menu switching to gameplay).
/// </summary>
internal sealed class LayerStack(Application app)
{
    private readonly List<Layer> _layers = [];
    private int _insertIndex; // layers go below this, overlays from here up

    public void PushLayer(Layer layer) { _layers.Insert(_insertIndex++, layer); Attach(layer); }
    public void PushOverlay(Layer layer) { _layers.Add(layer); Attach(layer); }

    /// <summary>Bottom-up: the game updates before the overlays on top of it.</summary>
    public void UpdateAll(float deltaTime)
    {
        // foreach, not for: if a layer changes the stack mid-update, this throws instead of silently
        // skipping or repeating a layer. That's the signal to add the pending queue.
        foreach (var layer in _layers)
            layer.OnUpdate(deltaTime);
    }
    
    

    /// <summary>Top-down: overlays (UI) get first pick and can stop the event reaching the game.</summary>
    public void DispatchEvent(Event e)
    {
        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            _layers[i].OnEvent(e);
            if (e.Handled)
                break;
        }
    }
    
    
    public void RenderAll(IRenderContext ctx)
    {
        foreach (var layer in _layers)
            layer.OnRender(ctx);
    }

    public void ImGuiRenderAll()
    {
        foreach (var layer in _layers)
            layer.OnImGuiRender();
    }

    /// <summary>On shutdown: detach top-down, the reverse of how they were added.</summary>
    public void DetachAll()
    {
        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            _layers[i].OnDetach();
            Log.Core.Trace($"Detached {_layers[i]}");
        }
        _layers.Clear();
        _insertIndex = 0;
    }

    private void Attach(Layer layer)
    {
        layer.App = app;
        layer.OnAttach();
        Log.Core.Trace($"Attached {layer}");
    }
}
