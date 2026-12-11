using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Purr2D2.Runtime;

/// <summary>
/// Building blocks for Purr2D2's windows in the game's console style (<see cref="ConsoleStyle"/> and
/// <see cref="ConsoleWidgets"/>, the look of the game's Settings window): labelled rows, region headers with a
/// clear gap above and below them, muted hints and fixed-width buttons. The host checks in tests/resources compile
/// the windows that use these against their own stand-ins, so keep the signatures plain. Game thread only.
/// </summary>
internal sealed partial class SaberRuntime
{
    private enum UiButton { Normal, Primary, Positive, Danger }

    /// <summary>One padding-high blank line.</summary>
    private static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));

    /// <summary>A region header with two gap lines above it (none for the first) and one below.</summary>
    private static void Section(string title, bool first = false)
    {
        if (!first)
        {
            Gap();
            Gap();
        }
        ConsoleWidgets.RegionHeader(title);
        Gap();
    }

    private static void Hint(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    /// <summary>Shows <paramref name="tip"/> while the row is hovered and nothing is being dragged.</summary>
    private static void RowTip(string? tip)
    {
        if (tip != null && ConsoleWidgets.RowHovered && !ImGui.IsAnyItemActive()) ConsoleWidgets.WrappedTooltip(tip);
    }

    /// <summary>
    /// A drag value in a console well. ConsoleWidgets.DragFloat moves 1% of the range per pixel, far too coarse for a
    /// 0.25-50 m blade, so this draws the same well with an explicit <paramref name="speed"/>. The value shows right
    /// aligned as "<c>value unit</c>" with <paramref name="decimals"/> places; Ctrl+click types a value.
    /// </summary>
    private static bool DragFloatRow(string label, string id, ref float value, float min, float max, float speed,
        int decimals, string unit = "", string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        string hidden = "##" + id;
        BeginWell(hidden, out var boxMin, out var boxMax, out bool typing);
        bool changed = ImGui.DragFloat(hidden, ref value, speed, min, max, "%." + decimals + "f" + unit.Replace("%", "%%"),
            ImGuiSliderFlags.AlwaysClamp);
        EndWell(typing, boxMin, boxMax, value.ToString("F" + decimals) + unit);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        if (changed) value = Math.Clamp(value, min, max);
        return changed;
    }

    private static bool DragIntRow(string label, string id, ref int value, int min, int max, float speed = 1,
        string unit = "", string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        string hidden = "##" + id;
        BeginWell(hidden, out var boxMin, out var boxMax, out bool typing);
        bool changed = ImGui.DragInt(hidden, ref value, speed, min, max, "%d" + unit.Replace("%", "%%"),
            ImGuiSliderFlags.AlwaysClamp);
        EndWell(typing, boxMin, boxMax, value.ToString("N0") + unit);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        if (changed) value = Math.Clamp(value, min, max);
        return changed;
    }

    private static int _wellColors;

    /// <summary>The well ConsoleWidgets draws round its hosted drags: inset fill, frame, top highlight; the native
    /// frame and (unless typing) its text are made transparent.</summary>
    private static void BeginWell(string hiddenId, out float2 min, out float2 max, out bool typing)
    {
        float width = ConsoleWidgets.RowControlWidth > 0 ? ConsoleWidgets.RowControlWidth : ConsoleStyle.ContentAvailWidth();
        min = ImGui.GetCursorScreenPos();
        max = min + new float2(width, ConsoleStyle.FrameHeightPx);
        typing = ImGui.Internal.TempInputIsActive(ImGui.GetID(hiddenId));
        bool hovered = ImGui.GetStyle().Alpha >= 1f && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);
        var draw = ImGui.GetWindowDrawList();
        float rounding = ConsoleStyle.FrameRoundingPx, line = ConsoleStyle.WindowBorderThicknessPx;
        draw.AddRectFilled(min, max, ConsoleStyle.ApplyAlpha(ConsoleStyle.InsetU32), rounding);
        draw.AddRect(min, max, ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextMutedU32 : ConsoleStyle.FrameU32),
            rounding, ImDrawFlags.None, line);
        draw.AddLine(new float2(min.X + rounding, min.Y + ConsoleStyle.BezelInsetPx),
            new float2(max.X - rounding, min.Y + ConsoleStyle.BezelInsetPx), ConsoleStyle.ApplyAlpha(ConsoleStyle.TopHighlightU32), line);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.Border, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.BorderShadow, ConsoleStyle.Transparent);
        _wellColors = 5;
        if (!typing)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.Transparent);
            _wellColors++;
        }
        ImGui.SetNextItemWidth(width);
    }

    private static void EndWell(bool typing, float2 min, float2 max, string valueText)
    {
        ImGui.PopStyleColor(_wellColors);
        _wellColors = 0;
        if (typing) return;
        ConsoleStyle.PushValueFont();
        float font = ImGui.GetFontSize();
        float textWidth = ImGui.CalcTextSize(valueText).X;
        var position = new float2(max.X - ConsoleWidgets.ComboTextPaddingPx - textWidth, min.Y + (max.Y - min.Y - font) * 0.5f);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max, true);
        draw.AddText(position, ConsoleStyle.ApplyAlpha(ConsoleStyle.TextPrimaryU32), valueText);
        draw.PopClipRect();
        ConsoleStyle.PopFont();
    }

    private static bool CheckboxRow(string label, string id, ref bool value, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        bool changed = ConsoleWidgets.Checkbox(id, ref value, pending: false);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    /// <summary>A read-only row: label on the left, muted value on the right.</summary>
    private static void Readout(string label, string value, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        ConsoleWidgets.ValueText(value);
        RowTip(tip);
        ConsoleWidgets.EndRow();
    }

    /// <summary>The width of one of <paramref name="columns"/> equal buttons across the content width.</summary>
    private static float ButtonColumn(int columns)
    {
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        return MathF.Max(1f, (ConsoleStyle.ContentAvailWidth() - spacing * (columns - 1)) / columns);
    }

    private static bool ConsoleButton(string label, float width, UiButton kind = UiButton.Normal)
    {
        var size = new float2(width, ConsoleWidgets.ButtonHeight);
        return kind switch
        {
            UiButton.Primary => ConsoleWidgets.PrimaryButton(label, label, size),
            UiButton.Positive => ConsoleWidgets.PositiveButton(label, label, size),
            UiButton.Danger => ConsoleWidgets.DangerButton(label, label, size),
            _ => ConsoleWidgets.Button(label, label, size),
        };
    }

    private static void ButtonGap() => ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X);
}
