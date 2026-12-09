using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.Influenced.Core;

namespace MeowSci.Influenced.Ui;

/// <summary>The Settings tab: brand, auto apply, placing by hand, and the place-mode keys.</summary>
internal sealed partial class MainWindow
{
    private static readonly (string Keys, string Action)[] PlaceKeys =
    [
        ("A / D", "Rotate"),
        ("W", "Vertical flip"),
        ("S", "Horizontal flip"),
        ("Q / E", "Resize"),
    ];

    private void DrawSettingsTab()
    {
        var settings = _runtime.Settings;
        var changed = false;

        BrandRow("##influenced_settings_brand_row");

        ImGui.Spacing();
        ImGui.SeparatorText("Auto Apply");
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (ImGui.BeginTable("##influenced_auto_row", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableSetupColumn("##on", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("##lbl", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("##level", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var enabled = settings.AutoApplyEnabled;
            if (ImGui.Checkbox("##influenced_auto", ref enabled))
            {
                settings.AutoApplyEnabled = enabled;
                changed = true;
            }
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text("Amount");
            ImGui.TableNextColumn();
            if (!enabled) ImGui.BeginDisabled();
            var level = (int)settings.AutoApplyLevel;
            if (LevelCombo("##influenced_auto_amount", ref level))
            {
                settings.AutoApplyLevel = (BrandingLevel)level;
                changed = true;
            }
            if (!enabled) ImGui.EndDisabled();
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();

        ImGui.Spacing();
        ImGui.SeparatorText("Placing by Hand");
        var size = (float)settings.PlaceSizeMetres;
        var alpha = (float)settings.PreviewAlpha;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (ImGui.BeginTable("##influenced_place_grid", 4, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text("Size (m)");
            ImGui.TableNextColumn(); ImGui.SetNextItemWidth(-1f);
            if (ImGui.DragFloat("##influenced_size", ref size, 0.05f, 0.05f, 100f, "%.2f"))
            {
                settings.PlaceSizeMetres = size;
                changed = true;
            }
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text("Preview");
            ImGui.TableNextColumn(); ImGui.SetNextItemWidth(-1f);
            if (ImGui.DragFloat("##influenced_preview_alpha", ref alpha, 0.01f, 0.1f, 1f, "%.2f"))
            {
                settings.PreviewAlpha = alpha;
                changed = true;
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();

        ImGui.Spacing();
        var stay = settings.StayInPlaceMode;
        if (ImGui.Checkbox("Keep placing after click (Esc cancels)##influenced_stay", ref stay))
        {
            settings.StayInPlaceMode = stay;
            changed = true;
        }
        ImGui.Checkbox("Debug Mode##influenced_debug", ref _runtime.Layer.DebugBoxes);

        ImGui.Spacing();
        DrawPlaceKeys();
        if (changed)
            _runtime.SaveSettings();
    }

    private static void DrawPlaceKeys()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(8f, 2f));
        if (ImGui.BeginTable("##influenced_keys", 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX))
        {
            var keysWidth = ImGui.CalcTextSize("Q / E").X;
            ImGui.TableSetupColumn("##keys", ImGuiTableColumnFlags.WidthFixed, keysWidth);
            ImGui.TableSetupColumn("##action", ImGuiTableColumnFlags.WidthStretch);
            foreach (var (keys, action) in PlaceKeys)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + keysWidth - ImGui.CalcTextSize(keys).X);
                ImGui.Text(keys);
                ImGui.TableNextColumn();
                ImGui.Text(action);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }
}
