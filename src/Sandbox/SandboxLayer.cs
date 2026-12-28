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
    private float _logTimer;
    private MeshHandle _grid, _cube, _sphere, _cylinder, _plane;

    private readonly World _world = new();
    private readonly RenderWorldSystem _renderSystem = new();   // draws everything in the world, from OnRender
    private readonly SoundListenerComponent _listener = new();  // the ears, moved to the camera you look through
    private readonly ScenePanel _scenePanel = new();
    private readonly MoveComponent _playerMove = new();         // kept so the keyboard can steer it

    private MaterialHandle _unlitWhite, _crate, _pixelCrate, _sphereHandle, _cylinderHandle, _patchyMetal;

    // Test spheres: smoother to the left, more metallic towards the top.
    private const int GridColumns = 6, GridRows = 3;
    private readonly MaterialHandle[] _gridMaterials = new MaterialHandle[GridColumns * GridRows];

    // Kept, unlike the others, so the Materials panel can change them.
    private readonly Material _sphereMaterial = new() { BaseColor = new float4(0.8f, 0.1f, 0.1f, 1f) };
    private readonly Material _cylinderMaterial = new() { BaseColor = new float4(0.1f, 0.3f, 0.8f, 1f) };

    // Inside the red sphere. A glowing material only looks bright, so this is what lights the things around it.
    private readonly PointLightComponent _sphereLight = new();

    private bool _useSceneCamera;

    /// <summary>The world's camera while it's in use. Null means the fly camera, also when the world has no camera.</summary>
    private CameraComponent? SceneCamera => _useSceneCamera ? _renderSystem.Camera : null;

    // A little above the ground, looking slightly down.
    private readonly Camera _camera = new() { Position = new float3(0f, 1.5f, 5f), Pitch = -0.2f };
    private FlyCameraController _cameraController = null!;   // set in OnAttach
    private DebugView _debugView = DebugView.None;
    private bool _showImGuiDemo;
    private bool _showProfiler = true;
    private bool _showRenderGraph;
    private SoundHandle sound; 

    // The sound started from the Sound panel. Space plays its own copies on top.
    private VoiceHandle _panelVoice;
    private float _panelVolumeDb = -6f;
    private bool _panelLoop = true;

    public override void OnAttach()
    {
        _cameraController = new FlyCameraController(_camera);

        _grid = Primitives.CreateGrid(App.Renderer);
        _cube = Primitives.CreateCube(App.Renderer);
        _sphere = Primitives.CreateSphere(App.Renderer);
        _cylinder = Primitives.CreateCylinder(App.Renderer);
        _plane = Primitives.CreatePlane(App.Renderer);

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
        CreateScene();
        Log.App.Info($"{Name} attached. WASD move the blue cube, F or hold right mouse to fly the camera (WASD, E/Q, Shift), Space play sound, P pause, Esc quit");
    }

    /// <summary>Fills the world. Runs once: after this, the world updates and draws it all.</summary>
    private void CreateScene()
    {
        _world.AddSystem(_renderSystem);
        _world.AddSystem(new AudioWorldSystem(App.AudioDevice));
        AddEntity("Listener", _listener);

        // From the right, high up and a little behind you. Only its rotation matters, not its place.
        AddEntity("Sun", new DirectionalLightComponent { LocalRotation = ScenePanel.FromAngles(new float3(-59.75f, 59f, 0f)) });

        // A warm lamp in front of the crates. You can't see the lamp itself, only what it lights.
        AddEntity("Lamp", new PointLightComponent
        {
            LocalPosition = new float3(-1f, 1f, -3.6f),
            Color = new float3(1f, 0.5f, 0.15f),
            Intensity = 6f,
            Range = 6f,
        });

        // The ground is Y = 0 and the shapes are 1 unit tall, so 0.5 stands them on it.
        AddMesh("Ground", _grid, _unlitWhite, float3.Zero);
        // The grid is only thin unlit lines, so this is what shadows fall on. Just below the grid, so they don't flicker.
        var floorMaterial = App.Renderer.CreateMaterial(new Material { BaseColor = new float4(0.5f, 0.5f, 0.5f, 1f), Roughness = 0.9f });
        AddMesh("Floor", _plane, floorMaterial, new float3(0f, -0.01f, 0f)).LocalScale = new float3(20f, 1f, 20f);   // as big as the grid
        AddMesh("Red sphere", _sphere, _sphereHandle, new float3(-2f, 0.5f, -2f)).Entity!.AddComponent(_sphereLight);
        UpdateSphereLight();
        // Squashed, to test the normals: its top should be evenly lit, like a flat surface.
        AddMesh("Squashed sphere", _sphere, _sphereHandle, new float3(-2f, 1.5f, -2f)).LocalScale = new float3(1.5f, 0.375f, 1.5f);
        AddMesh("Cylinder", _cylinder, _cylinderHandle, new float3(0f, 0.5f, -2f));
        // White, but how shiny it is follows the planks of the crate.
        AddMesh("Patchy sphere", _sphere, _patchyMetal, new float3(0f, 1.6f, -2f));
        // No material on purpose: this is what a forgotten one looks like.
        AddMesh("Plane without material", _plane, default, new float3(4f, 0.01f, -2f));   // lifted so it doesn't flicker against the grid

        // The spinning cube. SpinComponent holds the data, and SpinSystem turns the root of the entity.
        var cube = AddMesh("Spinning cube", _cube, _crate, new float3(2f, 0.5f, -2f));
        cube.Entity!.AddComponent(new SpinComponent());
        cube.Entity.AddSystem<SpinSystem>();

        // A small cube in its own entity, attached to a corner of the spinning one. No code moves it: it only follows.
        var smallCube = AddMesh("Small cube", _cube, _crate, new float3(0.5f, 0.65f, 0.5f));
        smallCube.LocalScale = new float3(0.3f, 0.3f, 0.3f);
        smallCube.SetParent(cube);

        // The cube you steer with WASD. It has the cylinder's material, so its colour changes with it.
        var player = AddMesh("Player", _cube, _cylinderHandle, new float3(-2f, 0.25f, 1f));
        player.LocalScale = new float3(0.5f, 0.5f, 0.5f);
        player.Entity!.AddComponent(_playerMove);
        player.Entity.AddSystem<MoveSystem>();

        // It talks in a loop. The source is below the mesh, so it moves with the cube.
        var voice = new SoundSourceComponent { SoundHandle = sound, Loop = true, Volume = DbToVolume(-6f) };
        player.Entity.AddComponent(voice);
        voice.Play();

        // The scene's camera, which follows it. Not attached, so it can lag behind softly. It starts where it wants to be.
        var follow = new FollowComponent { Target = player, Offset = new float3(0f, 1.5f, 4f) };
        var camera = new CameraComponent
        {
            LocalPosition = player.LocalPosition + follow.Offset,
            LocalRotation = floatQuat.CreateFromAxisAngle(float3.UnitX, -0.3f),   // slightly down, towards the cube
        };
        var cameraEntity = AddEntity("Follow camera", camera);
        cameraEntity.AddComponent(follow);
        cameraEntity.AddSystem<FollowSystem>();

        // The leftmost one has hard pixels (Nearest); fly up close to see the difference.
        for (int i = 0; i < 5; i++)
            AddMesh($"Crate {i + 1}", _cube, i == 0 ? _pixelCrate : _crate, new float3(i * 2f - 4f, 0.5f, -5f));

        for (int row = 0; row < GridRows; row++)
            for (int column = 0; column < GridColumns; column++)
                AddMesh($"Gold sphere {row + 1}-{column + 1}", _sphere, _gridMaterials[row * GridColumns + column],
                    new float3((column - (GridColumns - 1) / 2f) * 1.2f, 2f + row * 1.2f, -7f));

        // From a file, with its own red material.
        AddModel("Red box", ModelLoader.Load(App.Renderer, "models/BoxInterleaved.glb"), new float3(-4f, 0.5f, -2f), 1f);

        // Tests the node tree: every arrow should point at a small block at the edge of its side. It's about 10 units wide.
        var arrows = AddModel("Arrows", ModelLoader.Load(App.Renderer, "models/OrientationTest.glb"), new float3(3f, 1f, 1f), 0.15f);
        arrows.Entity!.AddComponent(new SpinComponent { Speed = 0.3f });
        arrows.Entity.AddSystem<SpinSystem>();

        // Tests textures from inside the file. The cones lie down until their parent node's rotation stands them up.
        AddModel("Traffic cones", ModelLoader.Load(App.Renderer, "models/TrafficCone.glb"), new float3(-0.5f, 0.02f, 1.5f), 1.5f);

        // Tests glow textures: only the lit LEDs should glow, not the case or the LEDs that are off.
        var meter = AddModel("Level meter", ModelLoader.Load(App.Renderer, "models/LevelMeter.glb"), new float3(-1.8f, 0.02f, 2.2f), 1f);
        // One lamp for all the LEDs together, mostly green, like most of the lit ones. It's inside
        // the case, just behind the front: in front of it, the case itself would get a bright green spot.
        meter.Entity!.AddComponent(new PointLightComponent
        {
            LocalPosition = new float3(0f, 0.4f, 0.1f),
            Color = new float3(0.3f, 1f, 0.2f),
            Intensity = 1f,
            Range = 3f,
        });

        // Tests normal maps and tangents: real bumps next to flat squares that should look the same with a normal map.
        var bumps = ModelLoader.Load(App.Renderer, "models/NormalTangentMirrorTest.glb");
        AddModel("Bumps", bumps, new float3(1.2f, 0.75f, 1.5f), 0.6f);
        // The same kind of test above it, but this file has no tangents, so they're the ones we make ourselves.
        AddModel("Bumps, our tangents", ModelLoader.Load(App.Renderer, "models/NormalTangentTest.glb"), new float3(1.2f, 2.15f, 1.5f), 0.6f);
        // The first one again, mirrored by a scale of -1 on X: the real bumps are on the right now, and should still match.
        AddModel("Bumps, mirrored", bumps, new float3(3.1f, 2.15f, 1.5f), 0.6f).LocalScale = new float3(-0.6f, 0.6f, 0.6f);
    }

    /// <summary>
    /// Makes the light in the red sphere match its glow. A glowing ball gives as much light as a lamp with an intensity of
    /// pi * radius * radius * glow strength, so the glow and the light on the floor belong together.
    /// </summary>
    private void UpdateSphereLight()
    {
        const float radius = 0.5f;
        _sphereLight.Color = _sphereMaterial.EmissiveColor;
        _sphereLight.Intensity = MathF.PI * radius * radius * _sphereMaterial.EmissiveStrength;
    }

    /// <summary>Adds an entity with one mesh to the world. The entity is in the component's Entity property.</summary>
    private MeshComponent AddMesh(string name, MeshHandle mesh, MaterialHandle material, float3 position)
    {
        var component = new MeshComponent { Mesh = mesh, Material = material, LocalPosition = position };
        AddEntity(name, component);
        return component;
    }

    /// <summary>The same as AddMesh, for a loaded model.</summary>
    private ModelComponent AddModel(string name, Model model, float3 position, float scale)
    {
        var component = new ModelComponent
        {
            Model = model,
            LocalTransform = new Transform { Position = position, Scale = new float3(scale, scale, scale) },
        };
        AddEntity(name, component);
        return component;
    }

    /// <summary>Adds an entity to the world, with this component as its root.</summary>
    private Entity AddEntity(string name, SpatialComponent root)
    {
        var entity = new Entity { Name = name };
        entity.AddComponent(root);
        _world.Add(entity);
        return entity;
    }

    public override void OnDetach() => Log.App.Info($"{Name} detached");

    public override void OnUpdate(float deltaTime)
    {
        // Unscaled, so you can still fly around while paused. The scene's camera can't be flown.
        bool canFly = SceneCamera is null;
        if (canFly)
            _cameraController.Update(Time.UnscaledDeltaTime);
        bool isFlying = canFly && _cameraController.IsActive;
        if (App.Window.CursorLocked != isFlying)
        {
            App.Window.CursorLocked = isFlying;
            Log.App.Info(isFlying ? "Flying" : "Stopped flying");
        }

        // Held keys: only say where the blue cube should go. MoveSystem moves it, when the world updates.
        // While flying, WASD belongs to the camera.
        _playerMove.Direction = float3.Zero;
        if (!isFlying)
        {
            if (Input.IsKeyDown(Key.W)) _playerMove.Direction.Z -= 1f;   // -Z is away from you
            if (Input.IsKeyDown(Key.S)) _playerMove.Direction.Z += 1f;
            if (Input.IsKeyDown(Key.D)) _playerMove.Direction.X += 1f;
            if (Input.IsKeyDown(Key.A)) _playerMove.Direction.X -= 1f;
        }

        MoveListener();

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
            Log.App.Info($"pos {_playerMove.Entity?.RootSpatial?.WorldPosition}  |  dt {Time.UnscaledDeltaTime * 1000f:F2} ms  |  " +
                         $"game time {Time.TotalTime:F1}s  real time {Time.UnscaledTotalTime:F1}s  |  frame {Time.FrameCount}");
        }
    }
    
    // You hear from where you look. The scene's camera moves during the world's update, so there the listener is attached
    // to it. The fly camera isn't in the world, so there it's moved by hand.
    private void MoveListener()
    {
        if (_listener.Entity?.World is null)
            return;   // removed in the scene panel

        var sceneCamera = SceneCamera;
        if (_listener.Parent != sceneCamera)
        {
            _listener.SetParent(sceneCamera);
            _listener.LocalTransform = new Transform();
        }

        if (sceneCamera is null)
        {
            _listener.LocalPosition = _camera.Position;
            _listener.LocalRotation = floatQuat.CreateFromYawPitchRoll(_camera.Yaw, _camera.Pitch, 0f);
        }
    }

    public override void OnRender(IRenderContext context)
    {
        context.BeginScene(SceneCamera?.GetView() ?? _camera.GetView(), _renderSystem.Light, _renderSystem.GetPointLights(), _debugView);

        _renderSystem.Render(context);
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
            ImGui.Checkbox("Use the scene's camera"u8, ref _useSceneCamera);
            ImGui.DragFloat3("Position"u8, ref _camera.Position, 0.05f);
            ImGui.SliderAngle("Yaw"u8, ref _camera.Yaw, -180f, 180f);
            ImGui.SliderAngle("Pitch"u8, ref _camera.Pitch, -85f, 85f);
            ImGui.SliderAngle("Field of view"u8, ref _camera.Lens.FieldOfView, 20f, 120f);
            ImGui.SliderFloat("Exposure"u8, ref _camera.Lens.Exposure, -10f, 10f, "%+.1f stops"u8);
            ImGui.SliderFloat("Bloom"u8, ref _camera.Lens.Bloom, 0f, 0.2f, "%.3f"u8);
            ScenePanel.DrawTonemapper(ref _camera.Lens.Tonemapper);

            ImGui.SeparatorText("Flying (F or right mouse)"u8);
            ImGui.SliderFloat("Speed"u8, ref _cameraController.Speed, 0.5f, 20f);
            ImGui.SliderFloat("Shift multiplier"u8, ref _cameraController.FastMultiplier, 1f, 10f);
            ImGui.SliderFloat("Sensitivity"u8, ref _cameraController.Sensitivity, 0.0005f, 0.01f, "%.4f"u8);

            ImGui.SeparatorText("Debug view"u8);
            if (ImGui.RadioButton("Off"u8, _debugView == DebugView.None)) _debugView = DebugView.None;
            ImGui.SameLine();
            if (ImGui.RadioButton("Normals"u8, _debugView == DebugView.Normals)) _debugView = DebugView.Normals;
            ImGui.SameLine();
            if (ImGui.RadioButton("Tangents"u8, _debugView == DebugView.Tangents)) _debugView = DebugView.Tangents;
            ImGui.SameLine();
            if (ImGui.RadioButton("Shadow map"u8, _debugView == DebugView.ShadowMap)) _debugView = DebugView.ShadowMap;
            if (ImGui.RadioButton("Bloom##DebugView"u8, _debugView == DebugView.Bloom)) _debugView = DebugView.Bloom;

            ImGui.SeparatorText("Materials"u8);
            // | and not ||: || would skip drawing the later sliders while an earlier one is being changed.
            if (ImGui.ColorEdit4("Sphere"u8, ref _sphereMaterial.BaseColor)
                | ImGui.SliderFloat("Sphere roughness"u8, ref _sphereMaterial.Roughness, 0f, 1f)
                | ImGui.SliderFloat("Sphere metallic"u8, ref _sphereMaterial.Metallic, 0f, 1f)
                | ImGui.ColorEdit3("Sphere glow"u8, ref _sphereMaterial.EmissiveColor)
                | ImGui.SliderFloat("Sphere glow strength"u8, ref _sphereMaterial.EmissiveStrength, 0f, 50f, "%.1f"u8, ImGuiSliderFlags.Logarithmic))
            {
                App.Renderer.UpdateMaterial(_sphereHandle, _sphereMaterial);
                UpdateSphereLight();
            }
            if (ImGui.ColorEdit4("Cylinder"u8, ref _cylinderMaterial.BaseColor))
                App.Renderer.UpdateMaterial(_cylinderHandle, _cylinderMaterial);

            DrawSoundPanel();

            ImGui.SeparatorText("Time"u8);
            // TimeScale is a property, and "ref" only works on variables: copy it out and back.
            float timeScale = Time.TimeScale;
            if (ImGui.SliderFloat("Time scale"u8, ref timeScale, 0f, 3f))
                Time.TimeScale = timeScale;

            ImGui.SeparatorText("Testing"u8);
            ImGui.Checkbox("Show profiler"u8, ref _showProfiler);
            ImGui.Checkbox("Show render graph"u8, ref _showRenderGraph);
            ImGui.Checkbox("Show ImGui demo"u8, ref _showImGuiDemo);
        }
        ImGui.End();   // always, even when Begin returned false (collapsed)

        _scenePanel.Draw(_world);

        if (_showProfiler)
            ProfilerPanel.Draw(ref _showProfiler);
        if (_showRenderGraph)
            RenderGraphPanel.Draw(App.Renderer.GraphReport, ref _showRenderGraph);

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
    internal const float MinVolumeDb = -60f;
    internal static float DbToVolume(float db) => db <= MinVolumeDb ? 0f : MathF.Pow(10f, db / 20f);
    internal static float VolumeToDb(float volume) => volume <= 0f ? MinVolumeDb : MathF.Max(20f * MathF.Log10(volume), MinVolumeDb);

    public override void OnEvent(Event e)
    {
        if (e is KeyPressedEvent { Key: Key.Escape })
        {
            App.Close();
            e.Handled = true;
        }
    }
}
