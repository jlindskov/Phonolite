using Brutal.ImGuiApi;
using Brutal.Numerics;
using Phonolite.Core;

namespace Phonolite.Sandbox;

/// <summary>Shows what the Profiler measured: a graph of the last frames, and where the time goes.</summary>
public static class ProfilerPanel
{
    // The top of the graph. A frame at 30 fps just reaches it.
    private const float GraphMilliseconds = 33.3f;

    public static void Draw(ref bool isOpen)
    {
        ImGui.SetNextWindowPos(new float2(410f, 470f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new float2(380f, 315f), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Profiler"u8, ref isOpen))
        {
            double frame = Profiler.Cpu.Average;
            ImGui.Text($"{frame:F2} ms per frame ({(frame > 0.0 ? 1000.0 / frame : 0.0):F0} fps)");
            ImGui.PlotLines("##Frames"u8, Profiler.FrameTimes, Profiler.OldestFrameTime, default, 0f, GraphMilliseconds,
                new float2(ImGui.GetContentRegionAvail().X, 50f));

            if (ImGui.BeginTable("Times"u8, 2, ImGuiTableFlags.RowBg))
            {
                ImGui.TableSetupColumn("Name"u8, ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Time"u8, ImGuiTableColumnFlags.WidthFixed, 80f);
                DrawNode(Profiler.Cpu);
                DrawNode(Profiler.Gpu);
                ImGui.EndTable();
            }
        }
        ImGui.End();
    }

    private static void DrawNode(ProfilerNode node)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        var flags = ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.SpanAllColumns;
        if (node.Children.IsEmpty)
            flags |= ImGuiTreeNodeFlags.Leaf;
        bool open = ImGui.TreeNodeEx(node.Name, flags);   // the name is also its id: it's only used once per parent

        ImGui.TableNextColumn();
        ImGui.Text($"{node.Average:F2} ms");
        if (!open)
            return;

        foreach (var child in node.Children)
            DrawNode(child);
        ImGui.TreePop();
    }
}
