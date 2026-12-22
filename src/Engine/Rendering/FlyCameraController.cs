using Brutal.Numerics;
using Phonolite.InputSystem;

namespace Phonolite.Rendering;

/// <summary>
/// Flies a camera around like Unity's Scene view: hold the right mouse button to look, WASD to move, E/Q for
/// up/down, Shift to go faster. F turns flying on and off without holding anything, for trackpads.
/// Separate from Camera (Crest's EditorCamera did both jobs), so other things can drive a camera too.
/// </summary>
public sealed class FlyCameraController(Camera camera)
{
    // Just short of straight up/down (about 86 degrees), so the view can't tip over backwards.
    private const float MaxPitch = 1.5f;

    /// <summary>World units per second.</summary>
    public float Speed = 3f;

    /// <summary>Speed is multiplied by this while Shift is held.</summary>
    public float FastMultiplier = 3f;

    /// <summary>Radians turned per unit of mouse movement.</summary>
    public float Sensitivity = 0.0025f;

    private bool _toggledOn;

    /// <summary>True while flying. Check it before using WASD for something else.</summary>
    public bool IsActive => _toggledOn || Input.IsMouseButtonDown(MouseButton.Right);

    /// <summary>Call once per frame. Pass unscaled time, so flying still works while the game is paused.</summary>
    public void Update(float deltaTime)
    {
        if (Input.WasKeyPressed(Key.F))
            _toggledOn = !_toggledOn;

        if (!IsActive)
            return;

        Look();
        Move(deltaTime);
    }

    // No deltaTime: MouseDelta is already the distance moved this frame, not a speed.
    private void Look()
    {
        // Minus: positive yaw turns left and positive pitch looks up, but the mouse counts right and down as positive.
        camera.Yaw -= Input.MouseDelta.X * Sensitivity;
        camera.Pitch = Math.Clamp(camera.Pitch - Input.MouseDelta.Y * Sensitivity, -MaxPitch, MaxPitch);
    }

    private void Move(float deltaTime)
    {
        var direction = float3.Zero;
        if (Input.IsKeyDown(Key.W)) direction += camera.Forward;
        if (Input.IsKeyDown(Key.S)) direction -= camera.Forward;
        if (Input.IsKeyDown(Key.D)) direction += camera.Right;
        if (Input.IsKeyDown(Key.A)) direction -= camera.Right;
        if (Input.IsKeyDown(Key.E)) direction.Y += 1f;   // world up, not camera up
        if (Input.IsKeyDown(Key.Q)) direction.Y -= 1f;

        float speed = Input.IsKeyDown(Key.LeftShift) ? Speed * FastMultiplier : Speed;

        // Normalised, so holding W and D together isn't faster than W alone. OrZero: no keys means no direction.
        camera.Position += float3.NormalizeOrZero(direction) * speed * deltaTime;
    }
}
