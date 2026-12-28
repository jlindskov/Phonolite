using Brutal.ImGuiApi;
using Brutal.Numerics;
using Phonolite.Rendering;

namespace Phonolite.Sandbox;

/// <summary>Shows what the render graph did in the last frame: the passes, their textures and the barriers.</summary>
public static class RenderGraphPanel
{
    public static void Draw(RenderGraphReport report, ref bool isOpen)
    {
        ImGui.SetNextWindowPos(new float2(410f, 30f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new float2(640f, 330f), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Render graph"u8, ref isOpen))
        {
            DrawTotals(report);

            if (ImGui.BeginTable("Passes"u8, 5, ImGuiTableFlags.RowBg))
            {
                ImGui.TableSetupColumn("Pass"u8);
                ImGui.TableSetupColumn("Texture"u8);
                ImGui.TableSetupColumn("From"u8);
                ImGui.TableSetupColumn("To"u8);
                ImGui.TableSetupColumn("Barrier"u8);
                ImGui.TableHeadersRow();
                foreach (var pass in report.Passes)
                    DrawPass(pass);
                ImGui.EndTable();
            }
        }
        ImGui.End();
    }

    private static void DrawTotals(RenderGraphReport report)
    {
        int barriers = 0;
        int skipped = 0;
        foreach (var pass in report.Passes)
        {
            foreach (var texture in pass.Textures)
            {
                if (texture.HasBarrier)
                    barriers++;
                else
                    skipped++;
            }
        }
        ImGui.Text($"{barriers} barriers, {skipped} skipped");
    }

    private static void DrawPass(PassReport pass)
    {
        bool isFirst = true;
        foreach (var texture in pass.Textures)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (isFirst)
                ImGui.Text(pass.Name);
            isFirst = false;

            ImGui.TableNextColumn();
            ImGui.Text(texture.Name);
            ImGui.TableNextColumn();
            ImGui.Text(texture.From);
            ImGui.TableNextColumn();
            ImGui.Text(texture.To);
            ImGui.TableNextColumn();
            ImGui.Text(!texture.HasBarrier ? "Skipped" : texture.Discarded ? "Yes, discards" : "Yes");
        }
    }
}
