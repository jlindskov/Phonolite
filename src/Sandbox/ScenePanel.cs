using System.Runtime.CompilerServices;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Phonolite.Audio;
using Phonolite.Entities;
using Phonolite.Rendering;

namespace Phonolite.Sandbox;

/// <summary>
/// Shows what's in a world, like Unity's Hierarchy and Inspector in one window. Click an entity or a component to
/// change or remove it.
///
/// Unity's Inspector finds the fields of a component by itself, with reflection. We don't use that, so a new type of
/// component needs a case in DrawValues before its values show up.
/// </summary>
public sealed class ScenePanel
{
    private Entity? _entity;         // what's selected
    private Component? _component;   // set when it's one component, null when it's the whole entity

    // ImGui writes the text you type into this. The entity's own name is a string, and those can't be changed in place.
    private readonly ImInputString _name = new(128);

    // The rotation as angles, while you drag them. See DrawRotation.
    private SpatialComponent? _anglesOf;
    private floatQuat _anglesRotation;
    private float3 _angles;

    public void Draw(World world)
    {
        // It was removed, here or by the game.
        if (_entity is not null && _entity.World != world)
            Select(null, null);
        if (_component is not null && _component.Entity != _entity)
            _component = null;

        ImGui.SetNextWindowPos(new float2(1130f, 16f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new float2(360f, 700f), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Scene"u8))
        {
            ImGui.Text($"{world.Entities.Length} entities");

            // The list scrolls by itself, so the values below it stay in place.
            if (ImGui.BeginChild("List"u8, new float2(0f, 320f), ImGuiChildFlags.Borders | ImGuiChildFlags.ResizeY))
                foreach (var entity in world.Entities)
                    if (entity.ParentEntity is not { IsActive: true })   // attached ones are drawn below their parent
                        DrawEntityNode(entity);
            ImGui.EndChild();

            // Own ids for each selected thing. Otherwise, clicking another entity while you're typing a name would give
            // that name to the new one, because to ImGui it's still the same text field.
            ImGui.PushID(RuntimeHelpers.GetHashCode((object?)_component ?? _entity));
            if (_component is not null)
                DrawComponent(_component);
            else if (_entity is not null)
                DrawEntity(world, _entity);
            else
                ImGui.TextDisabled("Click something in the list"u8);
            ImGui.PopID();
        }
        ImGui.End();
    }

    // ---- The list ----

    private void DrawEntityNode(Entity entity)
    {
        bool open = DrawNode(entity, entity.Name, _entity == entity && _component is null, entity.Components.IsEmpty);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            Select(entity, null);
        if (!open)
            return;

        if (entity.RootSpatial is { } root)
            DrawComponentNode(root);
        foreach (var component in entity.Components)
            if (component is not SpatialComponent)   // the spatial ones are all somewhere below the root
                DrawComponentNode(component);
        ImGui.TreePop();
    }

    private void DrawComponentNode(Component component)
    {
        ReadOnlySpan<SpatialComponent> children = component is SpatialComponent spatial ? spatial.Children : [];

        bool open = DrawNode(component, component.GetType().Name, _component == component, children.IsEmpty);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            Select(component.Entity, component);
        if (!open)
            return;

        foreach (var child in children)
        {
            if (child.Entity == component.Entity)
                DrawComponentNode(child);
            else if (child.Entity is not null)
                DrawEntityNode(child.Entity);   // another entity, attached here
        }
        ImGui.TreePop();
    }

    /// <summary>Returns true when it's open. Then call TreePop after drawing what's inside.</summary>
    private static bool DrawNode(object item, string text, bool selected, bool isLeaf)
    {
        // Only the arrow opens it, so you can select something without opening it.
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (selected)
            flags |= ImGuiTreeNodeFlags.Selected;
        if (isLeaf)
            flags |= ImGuiTreeNodeFlags.Leaf;

        // ImGui remembers what's open by a number, not by the object. This one belongs to the object as long as it
        // lives. The name could be used twice, and the place in the list changes.
        return ImGui.TreeNodeEx((nint)RuntimeHelpers.GetHashCode(item), flags, text);
    }

    private void Select(Entity? entity, Component? component)
    {
        if (entity != _entity)
        {
            // At most 40 characters: enough for a name, and it always fits in the buffer.
            string name = entity?.Name ?? "";
            _name.SetValue(name.AsSpan(0, Math.Min(name.Length, 40)));
        }
        _entity = entity;
        _component = component;
    }

    // ---- The selected thing ----

    private void DrawEntity(World world, Entity entity)
    {
        if (ImGui.InputText("Name"u8, _name))
            entity.Name = _name.ToString();

        if (entity.RootSpatial is { } root)
            DrawTransform(root);

        foreach (var component in entity.Components)
        {
            ImGui.SeparatorText(component.GetType().Name);
            DrawValues(component);
        }

        ImGui.Separator();
        if (ImGui.Button("Remove entity"u8))
            world.Remove(entity);   // it's gone at the next Update
    }

    private void DrawComponent(Component component)
    {
        ImGui.SeparatorText(component.GetType().Name);
        if (component is SpatialComponent spatial)
            DrawTransform(spatial);
        DrawValues(component);

        // Safe right away, because the world isn't updating while the panels are drawn.
        ImGui.Separator();
        if (ImGui.Button("Remove component"u8))
            component.Entity?.RemoveComponent(component);
    }

    private void DrawTransform(SpatialComponent spatial)
    {
        ImGui.SeparatorText(spatial.Parent is null ? "Transform"u8 : "Transform, from its parent"u8);

        // These are properties, and "ref" only works on variables: copy them out and back.
        var position = spatial.LocalPosition;
        if (ImGui.DragFloat3("Position"u8, ref position, 0.02f))
            spatial.LocalPosition = position;

        DrawRotation(spatial);

        var scale = spatial.LocalScale;
        if (ImGui.DragFloat3("Scale"u8, ref scale, 0.01f))
            spatial.LocalScale = scale;
    }

    // A rotation can be written as angles in several ways, so reading them back after every change would make the numbers
    // jump while you drag. Instead we keep your angles, until something else turns it.
    private void DrawRotation(SpatialComponent spatial)
    {
        if (_anglesOf != spatial || _anglesRotation != spatial.LocalRotation)
        {
            _angles = ToAngles(spatial.LocalRotation);
            _anglesOf = spatial;
            _anglesRotation = spatial.LocalRotation;
        }

        if (ImGui.DragFloat3("Rotation"u8, ref _angles, 0.5f, 0f, 0f, "%.1f"u8))
        {
            spatial.LocalRotation = FromAngles(_angles);
            _anglesRotation = spatial.LocalRotation;
        }
    }

    /// <summary>Degrees around X (pitch), Y (yaw) and Z (roll), as in Unity. Z turns first, then X, then Y.</summary>
    internal static floatQuat FromAngles(float3 degrees)
    {
        var radians = degrees * (MathF.PI / 180f);
        return floatQuat.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
    }

    internal static float3 ToAngles(floatQuat rotation)
    {
        var m = float4x4.CreateFromQuaternion(rotation);
        float pitch = MathF.Asin(Math.Clamp(-m.M32, -1f, 1f));
        float yaw, roll;
        if (MathF.Abs(m.M32) < 0.999999f)
        {
            yaw = MathF.Atan2(m.M31, m.M33);
            roll = MathF.Atan2(m.M12, m.M22);
        }
        else
        {
            // Straight up or down, yaw and roll do the same thing, so all of it goes into yaw.
            yaw = MathF.Atan2(-m.M13, m.M11);
            roll = 0f;
        }
        return new float3(pitch, yaw, roll) * (180f / MathF.PI);
    }

    // ---- The values of each type of component ----

    private static void DrawValues(Component component)
    {
        // AlwaysClamp: with Ctrl+click you can type any number, and some would break the camera.
        const ImGuiSliderFlags clamp = ImGuiSliderFlags.AlwaysClamp;

        ImGui.PushID(RuntimeHelpers.GetHashCode(component));   // two components can both have a "Speed"
        switch (component)
        {
            case MeshComponent mesh:
                ImGui.Text($"Mesh {mesh.Mesh.Id}, material {mesh.Material.Id}");
                break;

            case ModelComponent model:
                ImGui.Text($"{model.Model.Parts.Length} parts");
                break;

            case CameraComponent camera:
                ImGui.SliderAngle("Field of view"u8, ref camera.Lens.FieldOfView, 20f, 120f, default, clamp);
                ImGui.DragFloat("Near"u8, ref camera.Lens.Near, 0.01f, 0.01f, 10f, default, clamp);
                ImGui.DragFloat("Far"u8, ref camera.Lens.Far, 1f, 11f, 10000f, default, clamp);   // always beyond near
                ImGui.SliderFloat("Exposure"u8, ref camera.Lens.Exposure, -10f, 10f, "%+.1f stops"u8);
                ImGui.SliderFloat("Bloom"u8, ref camera.Lens.Bloom, 0f, 0.2f, "%.3f"u8);
                DrawTonemapper(ref camera.Lens.Tonemapper);
                break;

            case DirectionalLightComponent light:
                ImGui.ColorEdit3("Colour"u8, ref light.Color);
                ImGui.SliderFloat("Intensity"u8, ref light.Intensity, 0f, 100f, "%.2f"u8, ImGuiSliderFlags.Logarithmic);   // finer steps at the low end
                ImGui.ColorEdit3("Ambient"u8, ref light.Ambient);
                ImGui.SliderFloat("Shadow bias"u8, ref light.ShadowBias, 0f, 0.5f, "%.3f"u8);
                ImGui.SliderFloat("Shadow normal bias"u8, ref light.ShadowNormalBias, 0f, 0.5f, "%.3f"u8);
                ImGui.Checkbox("Soft shadows"u8, ref light.SoftShadows);
                break;

            case PointLightComponent light:
                ImGui.ColorEdit3("Colour"u8, ref light.Color);
                ImGui.SliderFloat("Intensity"u8, ref light.Intensity, 0f, 100f, "%.2f"u8, ImGuiSliderFlags.Logarithmic);
                ImGui.SliderFloat("Range"u8, ref light.Range, 0.1f, 50f, "%.1f"u8, clamp);   // no light from here on
                break;

            case SoundSourceComponent source:
                if (ImGui.Button("Play"u8))
                    source.Play();
                ImGui.SameLine();
                if (ImGui.Button("Stop"u8))
                    source.Stop();
                ImGui.SameLine();
                ImGui.Checkbox("Loop"u8, ref source.Loop);

                float db = SandboxLayer.VolumeToDb(source.Volume);
                if (ImGui.SliderFloat("Volume"u8, ref db, SandboxLayer.MinVolumeDb, 0f, "%.1f dB"u8, clamp))
                    source.Volume = SandboxLayer.DbToVolume(db);
                ImGui.SliderFloat("Min distance"u8, ref source.Settings.MinDistance, 0.1f, 20f, default, clamp);
                ImGui.SliderFloat("Max distance"u8, ref source.Settings.MaxDistance, 0.1f, 200f, default, clamp);
                ImGui.SliderFloat("Radius"u8, ref source.Settings.Radius, 0f, 20f, default, clamp);
                break;

            case SpinComponent spin:
                ImGui.SliderFloat("Speed"u8, ref spin.Speed, 0f, 50f);
                break;

            case MoveComponent move:
                ImGui.SliderFloat("Speed"u8, ref move.Speed, 0f, 20f);
                break;

            case FollowComponent follow:
                ImGui.Text($"Target: {follow.Target?.Entity?.Name ?? "none"}");
                ImGui.DragFloat3("Offset"u8, ref follow.Offset, 0.02f);
                ImGui.SliderFloat("Speed"u8, ref follow.Speed, 0f, 20f);
                break;
        }
        ImGui.PopID();
    }

    /// <summary>One button per curve. Also used by the Sandbox panel, for the fly camera.</summary>
    internal static void DrawTonemapper(ref Tonemapper tonemapper)
    {
        if (ImGui.RadioButton("Reinhard"u8, tonemapper == Tonemapper.Reinhard)) tonemapper = Tonemapper.Reinhard;
        ImGui.SameLine();
        if (ImGui.RadioButton("ACES"u8, tonemapper == Tonemapper.Aces)) tonemapper = Tonemapper.Aces;
        ImGui.SameLine();
        if (ImGui.RadioButton("AgX"u8, tonemapper == Tonemapper.AgX)) tonemapper = Tonemapper.AgX;
    }
}
