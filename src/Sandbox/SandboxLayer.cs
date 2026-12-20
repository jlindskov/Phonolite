using Phonolite.Core;
using Phonolite.Events;
using Phonolite.Input;

namespace Phonolite.Sandbox;

/// <summary>The test "game": logs events and frame time, and closes on Escape.</summary>
public sealed class SandboxLayer : Layer
{
    private float _logTimer;

    public override void OnAttach() => Log.App.Info($"{Name} attached");
    public override void OnDetach() => Log.App.Info($"{Name} detached");

    public override void OnUpdate(float deltaTime)
    {
        // Log frame time once a second, not every frame.
        _logTimer += deltaTime;
        if (_logTimer >= 1f)
        {
            Log.App.Info($"dt = {deltaTime * 1000f:F2} ms");
            _logTimer = 0f;
        }
    }

    public override void OnEvent(Event e)
    {
        switch (e)
        {
            case KeyPressedEvent { Key: Key.Escape }:
                App.Close();
                e.Handled = true;
                break;

            case MouseMovedEvent:
                break; // too chatty to log

            default:
                Log.App.Trace(e.ToString());
                break;
        }
    }
}
