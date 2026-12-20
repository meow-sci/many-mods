using Brutal.ImGuiApi;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    private static readonly ImColor8 PopupGlass = new(8, 13, 19, 232);

    // Native ImGui controls inside the HUD use the same transparent fills and selection colours as Canvas.Button.
    private static void PushHudControlPalette()
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Dim);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, PopupGlass);
        ImGui.PushStyleColor(ImGuiCol.Border, Track);
        ImGui.PushStyleColor(ImGuiCol.Button, Idle);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Track);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Idle);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Track);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Gold);
        ImGui.PushStyleColor(ImGuiCol.Header, Active);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, Active);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Idle);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, Track);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, Muted);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, Muted);
        ImGui.PushStyleColor(ImGuiCol.Separator, Track);
        ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, Active);
        ImGui.PushStyleColor(ImGuiCol.NavCursor, Gold);
    }

    private static void PopHudControlPalette() => ImGui.PopStyleColor(21);
}
