using Phonolite.Events;
using Phonolite.Rendering;

namespace Phonolite.Core;

/// <summary>
/// A big, separate part of the app (game, editor, debug overlay, ImGui). Override only what you need.
/// Updates run bottom-up through the stack; events run top-down until one is marked Handled.
/// </summary>
public abstract class Layer
{
    /// <summary>Set by the LayerStack just before OnAttach. Don't use it in the constructor.</summary>
    public Application App { get; internal set; } = null!;

    /// <summary>For logs and the debugger. Defaults to the class name, e.g. "SandboxLayer".</summary>
    public virtual string Name => GetType().Name;

    public virtual void OnAttach() { }
    public virtual void OnDetach() { }
    public virtual void OnUpdate(float deltaTime) { }
    public virtual void OnEvent(Event e) { }
    
    public virtual void OnRender(IRenderContext context) { }

    /// <summary>Build debug panels here with ImGui. Called every frame, after OnUpdate.</summary>
    public virtual void OnImGuiRender() { }

    public override string ToString() => Name;
}