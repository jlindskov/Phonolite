using Brutal.ImGuiApi;
using Brutal.Numerics;
using Phonolite.Audio;
using Phonolite.Core;
using Phonolite.Entities;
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

    private float2 _position = new(0f, 0.5f);   // just above the ground
    private float _logTimer;
    private MeshHandle _grid, _cube, _sphere, _cylinder, _plane;
    private Model _boxModel = null!, _arrowModel = null!, _coneModel = null!, _bumpModel = null!, _bumpModelNoTangents = null!;   // set in OnAttach

    // The spinning cube: SpinComponent holds the data, and a SpinSystem on the entity turns its root (_cubeRoot).
    private readonly World _world = new();
    private readonly Entity _cubeEntity = new();
    private readonly SpatialComponent _cubeRoot = new() { LocalPosition = new float3(2f, 0.5f, -2f) };
    private readonly SpinComponent _cubeSpin = new();

    // A small cube in its own entity, attached to a corner of the spinning one. No code moves it: it only follows.
    private readonly Entity _smallCubeEntity = new();
    private readonly SpatialComponent _smallCubeRoot = new()
    {
        LocalTransform = new Transform { Position = new float3(0.5f, 0.65f, 0.5f), Scale = new float3(0.3f, 0.3f, 0.3f) },
    };

    private MaterialHandle _unlitWhite, _crate, _pixelCrate, _sphereHandle, _cylinderHandle, _patchyMetal;

    // Test spheres: smoother to the left, more metallic towards the top.
    private const int GridColumns = 6, GridRows = 3;
    private readonly MaterialHandle[] _gridMaterials = new MaterialHandle[GridColumns * GridRows];

    // Kept, unlike the others, so the Materials panel can change them.
    private readonly Material _sphereMaterial = new() { BaseColor = new float4(0.8f, 0.1f, 0.1f, 1f) };
    private readonly Material _cylinderMaterial = new() { BaseColor = new float4(0.1f, 0.3f, 0.8f, 1f) };

    private readonly DirectionalLight _sun = new();
    
    // A little above the ground, looking slightly down.
    private readonly Camera _camera = new() { Position = new float3(0f, 1.5f, 5f), Pitch = -0.2f };
    private FlyCameraController _cameraController = null!;   // set in OnAttach
    private DebugView _debugView = DebugView.None;
    private bool _showImGuiDemo;
    private SoundHandle sound; 

    // The sound started from the Sound panel. Space plays its own copies on top.
    private VoiceHandle _panelVoice;
    private float _panelVolumeDb = -6f;
    private bool _panelLoop = true;

    public override void OnAttach()
    {
        _cameraController = new FlyCameraController(_camera);

        _cubeEntity.AddComponent(_cubeRoot);
        _cubeEntity.AddComponent(_cubeSpin);
        _cubeEntity.AddSystem<SpinSystem>();
        _world.Add(_cubeEntity);

        _smallCubeEntity.AddComponent(_smallCubeRoot);
        _smallCubeRoot.SetParent(_cubeRoot);
        _world.Add(_smallCubeEntity);
        
        _grid = Primitives.CreateGrid(App.Renderer);
        _cube = Primitives.CreateCube(App.Renderer);
        _sphere = Primitives.CreateSphere(App.Renderer);
        _cylinder = Primitives.CreateCylinder(App.Renderer);
        _plane = Primitives.CreatePlane(App.Renderer);
        _boxModel = ModelLoader.Load(App.Renderer, "models/BoxInterleaved.glb");
        _arrowModel = ModelLoader.Load(App.Renderer, "models/OrientationTest.glb");
        _coneModel = ModelLoader.Load(App.Renderer, "models/TrafficCone.glb");
        _bumpModel = ModelLoader.Load(App.Renderer, "models/NormalTangentMirrorTest.glb");
        _bumpModelNoTangents = ModelLoader.Load(App.Renderer, "models/NormalTangentTest.glb");

        sound = SoundLoader.Load(App.AudioDevice, "voice.wav");
        var crate = TextureLoader.Load(App.Renderer, "crate.png");
        var pixelCrate = TextureLoader.Load(App.Renderer, "crate.png", new TextureSpecification { Filter = TextureFilter.Nearest });

        _unlitWhite = App.Renderer.CreateMaterial(new Material()
        {
            Shader = MaterialShader.Unlit
        });
        _crate = App.Renderer.CreateMaterial(new Material { BaseTexture = crate });
        _pixelCrate = App.Renderer.CreateMaterial(new Material { BaseTexture = pixelCrate });
        // The crate picture read as numbers instead of colours: its green is roughness, its blue is metallic.
        var crateAsNumbers = TextureLoader.Load(App.Renderer, "crate.png", new TextureSpecification { ColorSpace = TextureColorSpace.Linear });
        _patchyMetal = App.Renderer.CreateMaterial(new Material { RoughnessMetallicTexture = crateAsNumbers, Metallic = 1f, Roughness = 1f });
        _sphereHandle = App.Renderer.CreateMaterial(_sphereMaterial);
        _cylinderHandle = App.Renderer.CreateMaterial(_cylinderMaterial);
        for (int row = 0; row < GridRows; row++)
            for (int column = 0; column < GridColumns; column++)
                _gridMaterials[row * GridColumns + column] = App.Renderer.CreateMaterial(new Material
                {
                    BaseColor = new float4(1f, 0.77f, 0.34f, 1f),   // gold
                    Roughness = (float)column / (GridColumns - 1),
                    Metallic = (float)row / (GridRows - 1),
                });
        Log.App.Info($"{Name} attached. WASD move, F or hold right mouse to fly the camera (WASD, E/Q, Shift), Space play sound, P pause, Esc quit");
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

        // Runs the systems of every entity, then the world systems. Stops while paused, because deltaTime is 0.
        _world.Update(deltaTime);

        // Pressed this frame: fires once per press, however long the key is held.
        if (Input.WasKeyPressed(Key.Space))
        {
            Log.App.Info($"Play sound");
            App.AudioDevice.Play(sound); 
        }
           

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
        context.BeginScene(_camera, _sun, _debugView);

        // The ground is Y = 0 and the shapes are 1 unit tall, so 0.5 stands them on it.
        context.DrawMesh(_grid, float4x4.Identity, _unlitWhite);
        context.DrawMesh(_sphere, float4x4.CreateTranslation(-2f, 0.5f, -2f), _sphereHandle);
        // Squashed, to test the normals: its top should be evenly lit, like a flat surface.
        context.DrawMesh(_sphere, float4x4.CreateScale(1.5f, 0.375f, 1.5f) * float4x4.CreateTranslation(-2f, 1.5f, -2f), _sphereHandle);
        context.DrawMesh(_cylinder, float4x4.CreateTranslation(0f, 0.5f, -2f), _cylinderHandle);
        // White, but how shiny it is follows the planks of the crate.
        context.DrawMesh(_sphere, float4x4.CreateTranslation(0f, 1.6f, -2f), _patchyMetal);

        // From a file, with its own red material.
        context.DrawModel(_boxModel, float4x4.CreateTranslation(-4f, 0.5f, -2f));
        // Tests the node tree: every arrow should point at a small block at the edge of its side. It's about 10 units wide.
        context.DrawModel(_arrowModel, float4x4.CreateScale(0.15f)
                                       * float4x4.CreateRotationY((float)Time.TotalTime * 0.3f)
                                       * float4x4.CreateTranslation(3f, 1f, 1f));
        // Tests textures from inside the file. The cones lie down until their parent node's rotation stands them up.
        context.DrawModel(_coneModel, float4x4.CreateScale(1.5f) * float4x4.CreateTranslation(-0.5f, 0.02f, 1.5f));

        // Tests normal maps and tangents: real bumps next to flat squares that should look the same with a normal map.
        context.DrawModel(_bumpModel, float4x4.CreateScale(0.6f) * float4x4.CreateTranslation(1.2f, 0.75f, 1.5f));
        // The same kind of test above it, but this file has no tangents, so they're the ones we make ourselves.
        context.DrawModel(_bumpModelNoTangents, float4x4.CreateScale(0.6f) * float4x4.CreateTranslation(1.2f, 2.15f, 1.5f));

        // The first one again, mirrored by a scale of -1 on X: the real bumps are on the right now, and should still match.
        context.DrawModel(_bumpModel, float4x4.CreateScale(new float3(-0.6f, 0.6f, 0.6f)) * float4x4.CreateTranslation(3.1f, 2.15f, 1.5f));

        // No material on purpose: this is what a forgotten one looks like.
        context.DrawMesh(_plane, float4x4.CreateTranslation(4f, 0.01f, -2f));   // lifted so it doesn't flicker against the grid

        // One mesh, drawn many times: only the matrix differs. The first one spins (and stops while paused).
        context.DrawMesh(_cube, _cubeRoot.WorldMatrix, _crate);
        context.DrawMesh(_cube, _smallCubeRoot.WorldMatrix, _crate);
        // The leftmost one has hard pixels (Nearest); fly up close to see the difference.
        for (int i = 0; i < 5; i++)
            context.DrawMesh(_cube, float4x4.CreateTranslation(i * 2f - 4f, 0.5f, -5f), i == 0 ? _pixelCrate : _crate);

        for (int row = 0; row < GridRows; row++)
            for (int column = 0; column < GridColumns; column++)
                context.DrawMesh(_sphere,
                    float4x4.CreateTranslation((column - (GridColumns - 1) / 2f) * 1.2f, 2f + row * 1.2f, -7f),
                    _gridMaterials[row * GridColumns + column]);
    }

    // Runs every frame: there are no panel objects to keep, you just describe what the panel looks like right now.
    // "ref" lets a slider change the variable directly. "..."u8 is text stored as UTF-8, which ImGui reads without converting.
    public override void OnImGuiRender()
    {
        ImGui.SetNextWindowPos(new float2(16f, 16f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new float2(380f, 0f), ImGuiCond.FirstUseEver);   // 0 = as tall as it needs

        if (ImGui.Begin("Sandbox"u8))
        {
            float fps = ImGui.GetIO().Framerate;   // averaged, so it's readable
            ImGui.Text($"{fps:F0} fps ({1000f / fps:F2} ms)");
            ImGui.Text($"{App.Renderer.DeviceName}");

            ImGui.SeparatorText("Camera"u8);
            ImGui.DragFloat3("Position"u8, ref _camera.Position, 0.05f);
            ImGui.SliderAngle("Yaw"u8, ref _camera.Yaw, -180f, 180f);
            ImGui.SliderAngle("Pitch"u8, ref _camera.Pitch, -85f, 85f);
            ImGui.SliderAngle("Field of view"u8, ref _camera.FieldOfView, 20f, 120f);

            ImGui.SeparatorText("Flying (F or right mouse)"u8);
            ImGui.SliderFloat("Speed"u8, ref _cameraController.Speed, 0.5f, 20f);
            ImGui.SliderFloat("Shift multiplier"u8, ref _cameraController.FastMultiplier, 1f, 10f);
            ImGui.SliderFloat("Sensitivity"u8, ref _cameraController.Sensitivity, 0.0005f, 0.01f, "%.4f"u8);

            ImGui.SeparatorText("Light"u8);
            ImGui.SliderFloat3("Direction"u8, ref _sun.Direction, -1f, 1f);
            ImGui.ColorEdit3("Colour"u8, ref _sun.Color);
            ImGui.SliderFloat("Intensity"u8, ref _sun.Intensity, 0f, 10f);
            ImGui.ColorEdit3("Ambient"u8, ref _sun.Ambient);

            ImGui.SeparatorText("Debug view"u8);
            if (ImGui.RadioButton("Off"u8, _debugView == DebugView.None)) _debugView = DebugView.None;
            ImGui.SameLine();
            if (ImGui.RadioButton("Normals"u8, _debugView == DebugView.Normals)) _debugView = DebugView.Normals;
            ImGui.SameLine();
            if (ImGui.RadioButton("Tangents"u8, _debugView == DebugView.Tangents)) _debugView = DebugView.Tangents;

            ImGui.SeparatorText("Materials"u8);
            // | and not ||: || would skip drawing the later sliders while an earlier one is being changed.
            if (ImGui.ColorEdit4("Sphere"u8, ref _sphereMaterial.BaseColor)
                | ImGui.SliderFloat("Sphere roughness"u8, ref _sphereMaterial.Roughness, 0f, 1f)
                | ImGui.SliderFloat("Sphere metallic"u8, ref _sphereMaterial.Metallic, 0f, 1f))
                App.Renderer.UpdateMaterial(_sphereHandle, _sphereMaterial);
            if (ImGui.ColorEdit4("Cylinder"u8, ref _cylinderMaterial.BaseColor))
                App.Renderer.UpdateMaterial(_cylinderHandle, _cylinderMaterial);

            DrawSoundPanel();

            ImGui.SeparatorText("Time"u8);
            // TimeScale is a property, and "ref" only works on variables: copy it out and back.
            float timeScale = Time.TimeScale;
            if (ImGui.SliderFloat("Time scale"u8, ref timeScale, 0f, 3f))
                Time.TimeScale = timeScale;

            ImGui.SeparatorText("Testing"u8);
            ImGui.SliderFloat("Cube Spin"u8, ref _cubeSpin.Speed, 0f, 50f);

            ImGui.Checkbox("Show ImGui demo"u8, ref _showImGuiDemo);
        }
        ImGui.End();   // always, even when Begin returned false (collapsed)

        if (_showImGuiDemo)
            ImGui.ShowDemoWindow(ref _showImGuiDemo);
    }

    private void DrawSoundPanel()
    {
        ImGui.SeparatorText("Sound"u8);
        var audio = App.AudioDevice;

        if (ImGui.Button("Play"u8))
        {
            // One-shots layer. A loop is replaced, or the old one would keep going with no handle left to stop it.
            if (_panelLoop)
                audio.Stop(_panelVoice);
            _panelVoice = audio.Play(sound, DbToVolume(_panelVolumeDb), _panelLoop);
        }
        ImGui.SameLine();
        if (ImGui.Button("Stop"u8))
            audio.Stop(_panelVoice);
        ImGui.SameLine();
        ImGui.Text(audio.IsPlaying(_panelVoice) ? "Playing"u8 : "Stopped"u8);
        ImGui.Text($"Voices: {audio.VoicesInUse} / {audio.VoiceCount}");

        if (ImGui.SliderFloat("Volume"u8, ref _panelVolumeDb, MinVolumeDb, 0f, "%.1f dB"u8))
            audio.SetVolume(_panelVoice, DbToVolume(_panelVolumeDb));
        if (ImGui.Checkbox("Loop"u8, ref _panelLoop))
            audio.SetLooping(_panelVoice, _panelLoop);
    }

    // The engine's volume is linear. The bottom of the slider is fully silent, like a fader.
    private const float MinVolumeDb = -60f;
    private static float DbToVolume(float db) => db <= MinVolumeDb ? 0f : MathF.Pow(10f, db / 20f);

    public override void OnEvent(Event e)
    {
        if (e is KeyPressedEvent { Key: Key.Escape })
        {
            App.Close();
            e.Handled = true;
        }
    }
}
