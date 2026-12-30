using System.Globalization;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Ui;

// Mod-local variants of the shared console rows for frequently changing telemetry.
// Keep the same wells, spacing and trace IDs without building managed display strings.
internal static partial class ConsoleUi
{
    internal static bool LegSlider(string label, string id, ref float value, float min, float max, int decimals = 2,
        string unit = "", string? tip = null)
    {
        Span<char> current = stackalloc char[32];
        Span<char> widest = stackalloc char[32];
        // These controls have nonnegative endpoints and a fixed number of decimal places.
        if (!value.TryFormat(current, out int n, Fixed[decimals], CultureInfo.InvariantCulture) ||
            !max.TryFormat(widest, out int m, Fixed[decimals], CultureInfo.InvariantCulture))
            return SliderRow(label, id, ref value, min, max, decimals, unit, tip);
        unit.AsSpan().CopyTo(current[n..]);
        unit.AsSpan().CopyTo(widest[m..]);
        ConsoleWidgets.BeginRow(label);
        bool changed = ConsoleWidgets.SliderFloat(id, ref value, min, max, current[..(n + unit.Length)],
            widest[..(m + unit.Length)], pending: false);
        Captured(id);
        RowTip(tip);
        EndSliderRow();
        return changed;
    }

    internal static void LegTravel(double fraction, ImString text)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = new float2(FullWidth, ConsoleStyle.FrameHeightPx);
        ConsoleWidgets.InputWell(min, size);
        var inset = new float2(ConsoleWidgets.SwatchInsetPx);
        float filled = (size.X - inset.X * 2f) * (float)Math.Clamp(double.IsFinite(fraction) ? fraction : 0, 0, 1);
        var draw = ImGui.GetWindowDrawList();
        if (filled >= 1f)
            draw.AddRectFilled(min + inset, min + new float2(inset.X + filled, size.Y - inset.Y), ConsoleStyle.ApplyAlpha(ConsoleStyle.FrameU32), ConsoleStyle.FrameRoundingPx);
        ConsoleStyle.PushValueFont();
        var measure = ImGui.CalcTextSize(text);
        draw.AddText(min + (size - measure) * 0.5f, ConsoleStyle.ApplyAlpha(ConsoleStyle.TextPrimaryU32), text);
        ConsoleStyle.PopFont();
        ImGui.Dummy(size);
    }

    private static bool _advanced;

    internal static bool StrutDetails()
    {
        Gap();
        Gap();
        var min = ImGui.GetCursorScreenPos();
        var size = new float2(FullWidth, ConsoleStyle.FrameHeightPx);
        if (ImGui.InvisibleButton("##fold-ml-advanced"u8, size)) _advanced = !_advanced;
        Captured("fold-ml-advanced");
        if (ImGui.IsItemHovered())
            ImGui.GetWindowDrawList().AddRectFilled(min, min + size, ConsoleStyle.ApplyAlpha(ConsoleStyle.RowHoverWashU32));
        var next = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(min);
        ConsoleWidgets.RegionHeader("    STRUT DETAILS");
        var draw = ImGui.GetWindowDrawList();
        float a = size.Y * .18f;
        var c = min + new float2(ConsoleWidgets.RowLabelInsetPx + a, size.Y * .5f);
        var dir = _advanced ? new float2(0, a) : new float2(a, 0);
        var side = new float2(dir.Y, -dir.X);
        draw.AddTriangleFilled(c - dir * .6f + side, c + dir * .8f, c - dir * .6f - side,
            ConsoleStyle.ApplyAlpha(ConsoleStyle.TextLabelU32));
        ImGui.SetCursorScreenPos(next);
        if (_advanced) Gap();
        return _advanced;
    }
}
