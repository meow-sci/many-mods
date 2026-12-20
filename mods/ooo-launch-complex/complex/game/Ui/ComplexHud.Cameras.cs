using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    internal static float2 CameraArrangeCentre, CameraResetLayoutCentre;

    private static void DrawCameraFooter(ImGuiViewportPtr viewport)
    {
        ImGui.Separator();
        int free = ViewportRegistry.AvailableSecondaryCount;
        ImGui.TextColored(Muted.AsFloat4(), free == 1 ? "1 camera slot free"u8 : $"{free} camera slots free");
        float statusY = ImGui.GetCursorPosY();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
        if (SiteViews.Error is { } error) ImGui.TextColored(Bad.AsFloat4(), error);
        else ImGui.TextColored(Muted.AsFloat4(), "Select again to close a view."u8);
        ImGui.PopTextWrapPos();
        ImGui.SetCursorPosY(statusY + 2 * ImGui.GetTextLineHeightWithSpacing());

        ImGui.BeginDisabled(SiteViews.Layout.Count == 0);
        try
        {
            if (ImGui.Button("Arrange cameras"u8, new float2(ImGui.GetContentRegionAvail().X, 0))) SiteViews.Arrange(false);
            CameraArrangeCentre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport.Pos;
            ImGui.SetItemTooltip("Arrange all open site and rover cameras, keeping their sizes."u8);
            if (ImGui.Button("Reset camera layout"u8, new float2(ImGui.GetContentRegionAvail().X, 0))) SiteViews.Arrange(true);
            CameraResetLayoutCentre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport.Pos;
            ImGui.SetItemTooltip("Restore the default sizes and positions of all open site and rover cameras."u8);
        }
        finally { ImGui.EndDisabled(); }
    }
}
