using Brutal.ImGuiApi;
using Brutal.Numerics;
using Phonolite.Core;
using Phonolite.Entities;
using Phonolite.Events;
using Phonolite.InputSystem;
using Phonolite.Rendering;

namespace Phonolite.Sandbox;

/// <summary>
/// A lot of spinning cubes, to see higher numbers in the profiler. Start it with "--cubes". Each cube is an entity of its
/// own, with a mesh, a SpinComponent and a SpinSystem, like the spinning cube in SandboxLayer.
/// </summary>
public sealed class CubesLayer : Layer
{
    private const int MaxCubes = 10000;
    private const int Columns = 25;      // cubes next to each other. 25 x 10 is one wall, and the next one is behind it
    private const int Rows = 10;
    private const float Spacing = 1.8f;

    private readonly World _world = new();
    private readonly RenderWorldSystem _renderSystem = new();
    private readonly List<Entity> _cubes = new();
    private MeshHandle _cube;
    private MaterialHandle _crate;
    private int _count = 1000;

    private readonly Camera _camera = new() { Position = new float3(0f, 9f, 24f) };
    private FlyCameraController _cameraController = null!;   // set in OnAttach
    private bool _showProfiler = true;
    private bool _showRenderGraph;

    public override void OnAttach()
    {
        _cameraController = new FlyCameraController(_camera);
        _cube = Primitives.CreateCube(App.Renderer);
        _crate = App.Renderer.CreateMaterial(new Material { BaseTexture = TextureLoader.Load(App.Renderer, "crate.png") });

        _world.AddSystem(_renderSystem);
        var sun = new Entity { Name = "Sun" };
        sun.AddComponent(new DirectionalLightComponent { LocalRotation = ScenePanel.FromAngles(new float3(-59.75f, 59f, 0f)) });
        _world.Add(sun);

        Log.App.Info($"{Name} attached. F or hold right mouse to fly the camera (WASD, E/Q, Shift), Esc quit");
    }

    public override void OnUpdate(float deltaTime)
    {
        _cameraController.Update(Time.UnscaledDeltaTime);
        if (App.Window.CursorLocked != _cameraController.IsActive)
            App.Window.CursorLocked = _cameraController.IsActive;

        // Follows the slider. The last cubes go first, so the others stay where they are.
        while (_cubes.Count < _count)
            AddCube(_cubes.Count);
        while (_cubes.Count > _count)
        {
            _world.Remove(_cubes[^1]);   // ^1 is the last one
            _cubes.RemoveAt(_cubes.Count - 1);
        }

        _world.Update(deltaTime);
    }

    private void AddCube(int index)
    {
        int column = index % Columns;
        int row = index / Columns % Rows;
        int wall = index / (Columns * Rows);

        var entity = new Entity { Name = "Cube" };
        entity.AddComponent(new MeshComponent
        {
            Mesh = _cube,
            Material = _crate,
            LocalPosition = new float3((column - (Columns - 1) / 2f) * Spacing, 0.5f + row * Spacing, -wall * Spacing),
        });
        // Different speeds and starting angles, so they don't all turn together.
        entity.AddComponent(new SpinComponent { Speed = 0.5f + index % 7 * 0.25f, Angle = index * 0.1f });
        entity.AddSystem<SpinSystem>();
        _world.Add(entity);
        _cubes.Add(entity);
    }

    public override void OnRender(IRenderContext context)
    {
        context.BeginScene(_camera.GetView(), _renderSystem.Light, _renderSystem.GetPointLights(), DebugView.None);
        _renderSystem.Render(context);
    }

    public override void OnImGuiRender()
    {
        ImGui.SetNextWindowPos(new float2(16f, 16f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new float2(380f, 0f), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Cubes"u8))
        {
            // AlwaysClamp: also when you type a number with Cmd+click.
            ImGui.SliderInt("Cubes"u8, ref _count, 0, MaxCubes, default, ImGuiSliderFlags.AlwaysClamp);
            ImGui.Checkbox("Show profiler"u8, ref _showProfiler);
            ImGui.Checkbox("Show render graph"u8, ref _showRenderGraph);
        }
        ImGui.End();

        if (_showProfiler)
            ProfilerPanel.Draw(ref _showProfiler);
        if (_showRenderGraph)
            RenderGraphPanel.Draw(App.Renderer.GraphReport, ref _showRenderGraph);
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
