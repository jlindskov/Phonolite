using Brutal.Numerics;
using Phonolite.Core;
using Phonolite.Events;
using Phonolite.InputSystem;
using Phonolite.Rendering;

namespace Phonolite.Sandbox;

/// <summary>
/// The test "game". Shows the two ways to read input:
///   polling (Input.*) in OnUpdate for movement and "pressed this frame",
///   events in OnEvent for things that should be able to stop other layers (Escape).
/// </summary>
public sealed class SandboxLayer : Layer
{
    private const float Speed = 5f; // units per second

    private float2 _position;
    private float _logTimer;

    public override void OnAttach() => Log.App.Info($"{Name} attached. WASD move, Space jump, P pause, Esc quit");
    public override void OnDetach() => Log.App.Info($"{Name} detached");

    public override void OnUpdate(float deltaTime)
    {
        // Held keys: movement. deltaTime is scaled, so this stops while paused.
        var move = float2.Zero;
        if (Input.IsKeyDown(Key.W)) move.Y += 1;
        if (Input.IsKeyDown(Key.S)) move.Y -= 1;
        if (Input.IsKeyDown(Key.D)) move.X += 1;
        if (Input.IsKeyDown(Key.A)) move.X -= 1;
        _position += move * Speed * deltaTime;

        // Pressed this frame: fires once per press, however long the key is held.
        if (Input.WasKeyPressed(Key.Space))
            Log.App.Info("Jump!");

        if (Input.WasKeyPressed(Key.P))
        {
            Time.TimeScale = Time.TimeScale == 0f ? 1f : 0f;
            Log.App.Info(Time.TimeScale == 0f ? "Paused" : "Resumed");
        }

        if (Input.WasMouseButtonPressed(MouseButton.Left))
            Log.App.Info($"Click at {Input.MousePosition}");

        // Unscaled, so the status line keeps logging while paused.
        _logTimer += Time.UnscaledDeltaTime;
        if (_logTimer >= 1f)
        {
            _logTimer = 0f;
            Log.App.Info($"pos {_position}  |  dt {Time.UnscaledDeltaTime * 1000f:F2} ms  |  " +
                         $"game time {Time.TotalTime:F1}s  real time {Time.UnscaledTotalTime:F1}s  |  frame {Time.FrameCount}");
        }
    }
    
    public override void OnRender(IRenderContext context) => context.DrawTriangle();

    public override void OnEvent(Event e)
    {
        if (e is KeyPressedEvent { Key: Key.Escape })
        {
            App.Close();
            e.Handled = true;
        }
    }
}
