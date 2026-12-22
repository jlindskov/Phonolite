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
    // World units per second.
    private const float Speed = 1f;

    private float2 _position;
    private float _logTimer;
    private MeshHandle _quad;
    
    private readonly Camera _camera = new() { Position = new float3(0f, 0f, 3f) };
    private FlyCameraController _cameraController = null!;   // set in OnAttach

    public override void OnAttach()
    {
        _cameraController = new FlyCameraController(_camera);

        // A quad, 0.5 wide, centred on the origin, a different colour in each corner. Positions are in the mesh's
        // own space, where Y points up, so vertex 0 is the bottom-left.
        ReadOnlySpan<Vertex> vertices =
        [
            new(new float3(-0.25f, -0.25f, 0f), new float3(1f, 0f, 0f)),   // bottom-left: red
            new(new float3(0.25f, -0.25f, 0f), new float3(0f, 1f, 0f)),    // bottom-right: green
            new(new float3(0.25f, 0.25f, 0f), new float3(0f, 0f, 1f)),     // top-right: blue
            new(new float3(-0.25f, 0.25f, 0f), new float3(1f, 1f, 0f)),    // top-left: yellow
        ];
        ReadOnlySpan<uint> indices = [0, 1, 2, 2, 3, 0];   // two triangles sharing the 0-2 diagonal
        _quad = App.Renderer.CreateMesh(vertices, indices);

        Log.App.Info($"{Name} attached. WASD move, F or hold right mouse to fly the camera (WASD, E/Q, Shift), Space jump, P pause, Esc quit");
    }
    public override void OnDetach() => Log.App.Info($"{Name} detached");

    public override void OnUpdate(float deltaTime)
    {
        // Unscaled, so you can still fly around while paused.
        _cameraController.Update(Time.UnscaledDeltaTime);
        if (App.Window.CursorLocked != _cameraController.IsActive)
        {
            App.Window.CursorLocked = _cameraController.IsActive;
            Log.App.Info(_cameraController.IsActive ? "Flying" : "Stopped flying");
        }

        // Held keys: movement. deltaTime is scaled, so this stops while paused.
        // While flying, WASD belongs to the camera.
        if (!_cameraController.IsActive)
        {
            var move = float2.Zero;
            if (Input.IsKeyDown(Key.W)) move.Y += 1;
            if (Input.IsKeyDown(Key.S)) move.Y -= 1;
            if (Input.IsKeyDown(Key.D)) move.X += 1;
            if (Input.IsKeyDown(Key.A)) move.X -= 1;
            _position += move * Speed * deltaTime;
        }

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
    
    // The model matrix places the quad in the world (Y up, so W moves it up); the camera decides how it's seen.
    public override void OnRender(IRenderContext context)
    {
        context.SetCamera(_camera);
        context.DrawMesh(_quad, float4x4.CreateTranslation(_position.X, _position.Y, 0f));

    }

    public override void OnEvent(Event e)
    {
        if (e is KeyPressedEvent { Key: Key.Escape })
        {
            App.Close();
            e.Handled = true;
        }
    }
}
