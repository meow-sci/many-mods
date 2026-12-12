using System;
using System.Collections.Generic;
using System.Globalization;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Ui;

/// <summary>The rows with more to them than one label and one control: numbers shown with a fixed count of decimals,
/// vectors, choices, colours with alpha, and sections that fold.</summary>
internal static partial class ConsoleUi
{
    private static readonly string[] Printf = { "%.0f", "%.1f", "%.2f", "%.3f", "%.4f", "%.5f", "%.6f" };
    private static readonly string[] Fixed = { "F0", "F1", "F2", "F3", "F4", "F5", "F6" };

    /// <summary><paramref name="value"/> with a fixed count of decimals (0-6) and a unit, the same in every locale.</summary>
    public static string Number(double value, int decimals, string unit = "") =>
        value.ToString(Fixed[decimals], CultureInfo.InvariantCulture) + unit;

    // ------------------------------------------------------------------ numbers

    /// <summary>
    /// A drag value in a console well (see <see cref="DragFloatRow"/>) shown with <paramref name="decimals"/> decimals
    /// and a unit. <paramref name="min"/> equal to <paramref name="max"/> means no limits.
    /// </summary>
    public static bool DragRow(string label, string id, ref float value, float min, float max, float speed,
        int decimals = 2, string unit = "", string? tip = null, ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        DragFloatRow(label, id, ref value, min, max, speed, Printf[decimals], Number(value, decimals, unit), tip, flags,
            clamp: max > min);

    /// <summary>As the float overload; the value is only rounded to a float while it is being changed.</summary>
    public static bool DragRow(string label, string id, ref double value, double min, double max, float speed,
        int decimals = 2, string unit = "", string? tip = null, ImGuiSliderFlags flags = ImGuiSliderFlags.None)
    {
        float shown = (float)value;
        if (!DragRow(label, id, ref shown, (float)min, (float)max, speed, decimals, unit, tip, flags)) return false;
        value = max > min ? Math.Clamp(shown, min, max) : shown;
        return true;
    }

    /// <summary>A console slider over a short range, with the value beside it.</summary>
    public static bool SliderRow(string label, string id, ref float value, float min, float max, int decimals = 2,
        string unit = "", string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        string low = Number(min, decimals, unit), high = Number(max, decimals, unit);
        bool changed = ConsoleWidgets.SliderFloat(id, ref value, min, max, Number(value, decimals, unit),
            low.Length > high.Length ? low : high, pending: false);
        Captured(id);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    private static readonly string[] Xyz = { "X", "Y", "Z" };

    /// <summary>
    /// Three drag wells side by side (X, Y, Z unless <paramref name="names"/> says otherwise) right of the label.
    /// <paramref name="min"/> equal to <paramref name="max"/> means no limits; with <paramref name="clamp"/> false they
    /// limit dragging only, and a typed value may lie outside.
    /// </summary>
    public static bool Drag3Row(string label, string id, ref float x, ref float y, ref float z, float min, float max,
        float speed, int decimals = 2, string unit = "", string? tip = null, string[]? names = null, bool clamp = true)
    {
        names ??= Xyz;
        BeginWideRow(label);
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float width = MathF.Max(1f, (ConsoleStyle.ContentAvailWidth() - spacing * 2f) / 3f);
        bool changed = DragCell(id + "-x", ref x, min, max, speed, decimals, unit, names[0], width, clamp);
        bool released = LastReleased;
        SameLine();
        changed |= DragCell(id + "-y", ref y, min, max, speed, decimals, unit, names[1], width, clamp);
        released |= LastReleased;
        SameLine();
        changed |= DragCell(id + "-z", ref z, min, max, speed, decimals, unit, names[2], width, clamp);
        released |= LastReleased;
        EndWideRow(tip);
        LastReleased = released;
        return changed;
    }

    public static bool Drag3Row(string label, string id, ref float3 value, float min, float max, float speed,
        int decimals = 2, string unit = "", string? tip = null, string[]? names = null, bool clamp = true) =>
        Drag3Row(label, id, ref value.X, ref value.Y, ref value.Z, min, max, speed, decimals, unit, tip, names, clamp);

    /// <summary>One drag well <paramref name="width"/> wide with a muted name at its left, for rows and tables that hold
    /// several. Stay on the line with <see cref="SameLine"/>.</summary>
    public static bool DragCell(string id, ref float value, float min, float max, float speed, int decimals,
        string unit, string name, float width, bool clamp = true)
    {
        string hidden = "##" + id;
        clamp &= max > min;
        BeginWell(hidden, width, out var boxMin, out var boxMax, out bool typing);
        bool changed = ImGui.DragFloat(hidden, ref value, speed, min, max, Printf[decimals],
            clamp ? ImGuiSliderFlags.AlwaysClamp : ImGuiSliderFlags.None);
        Captured(id);
        EndWell(typing, boxMin, boxMax, Number(value, decimals, unit), name);
        if (changed && clamp) value = Math.Clamp(value, min, max);
        return changed;
    }

    // ------------------------------------------------------------------ choices

    /// <summary>A few named choices as one segmented control right of the label; true when another was picked.</summary>
    public static bool ChoiceRow(string label, string id, string[] names, ref int index, string? tip = null)
    {
        BeginWideRow(label);
        bool changed = Tabs(id, names, ref index);
        EndWideRow(tip);
        return changed;
    }

    /// <summary>A segmented control across the width left on the line: the tabs of a window, or a choice of its own.
    /// True when another segment was picked.</summary>
    public static bool Tabs(string id, string[] names, ref int index)
    {
        var min = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth() / names.Length;
        int picked = ConsoleWidgets.Segmented(id, names, index);
        if (ConsoleTrace.Enabled)
            for (int i = 0; i < names.Length; i++)
                ConsoleTrace.Record(id + "-" + i, min + new float2(width * i, 0f), min + new float2(width * (i + 1), ConsoleStyle.FrameHeightPx));
        if (picked < 0 || picked == index) return false;
        index = picked;
        return true;
    }

    // ------------------------------------------------------------------ colours

    /// <summary>A colour swatch with alpha; the picker (with an alpha bar) opens on click.</summary>
    public static bool Color4Row(string label, string id, ref float4 color, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        bool changed = ColorCell(id, ref color, ControlWidth());
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    /// <summary>A colour swatch <paramref name="width"/> wide; its picker opens on click, with an alpha bar unless
    /// <paramref name="alpha"/> is false.</summary>
    public static bool ColorCell(string id, ref float4 color, float width, bool alpha = true)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = new float2(width, ConsoleStyle.FrameHeightPx);
        string popup = "##" + id + "-picker";
        bool clicked = ImGui.InvisibleButton("##" + id, size);
        Captured(id);
        ConsoleWidgets.InputWell(min, size);
        var inset = new float2(ConsoleWidgets.SwatchInsetPx);
        ImGui.GetWindowDrawList().AddRectFilled(min + inset, min + size - inset,
            ConsoleStyle.ApplyAlpha(ImGui.ColorConvertFloat4ToU32(color)), ConsoleStyle.FrameRoundingPx);
        if (clicked) ImGui.OpenPopup(popup);
        bool changed = false;
        if (ImGui.BeginPopup(popup))
        {
            changed = ImGui.ColorPicker4("##" + id + "-picker4", ref color, ImGuiColorEditFlags.Float | (alpha ? ImGuiColorEditFlags.AlphaBar : ImGuiColorEditFlags.NoAlpha));
            ImGui.EndPopup();
        }
        return changed;
    }

    // ------------------------------------------------------------------ lists

    /// <summary>
    /// One row of a list: a name, muted text after it, and buttons at the right end. Returns the index of the pressed
    /// button, or -1. <paramref name="danger"/> draws the last button as a dangerous one. Keep rows apart with
    /// <c>ImGui.PushID</c> or <paramref name="id"/>.
    /// </summary>
    public static int ActionRow(string name, string note, string id, string[] buttons, bool danger = false, string? tip = null)
    {
        BeginWideRow("");
        float spacing = ImGui.GetStyle().ItemSpacing.X, right = _wideMin.X + ConsoleStyle.ContentAvailWidth() + (ImGui.GetCursorScreenPos().X - _wideMin.X);
        float left = right;
        foreach (string button in buttons) left -= ConsoleWidgets.ButtonWidth(button) + spacing;

        ConsoleStyle.PushLabelFont();
        float font = ImGui.GetFontSize();
        var position = new float2(_wideMin.X + ConsoleWidgets.RowLabelInsetPx, _wideMin.Y + (_wideHeight - font) * 0.5f);
        string shown = Fit(name, left - position.X);
        var draw = ImGui.GetWindowDrawList();
        draw.AddText(position, ConsoleStyle.ApplyAlpha(ConsoleStyle.TextLabelU32), shown);
        float noteX = position.X + ImGui.CalcTextSize(shown).X + font;
        string shownNote = note.Length > 0 && noteX + font * 2f < left ? Fit(note, left - noteX) : "";
        if (shownNote.Length > 0) draw.AddText(new float2(noteX, position.Y), ConsoleStyle.ApplyAlpha(ConsoleStyle.TextMutedU32), shownNote);
        ConsoleStyle.PopFont();
        if (tip == null && (shown != name || shownNote != note)) tip = note.Length > 0 ? name + "\n" + note : name;

        int pressed = -1;
        float x = left + spacing;
        for (int i = 0; i < buttons.Length; i++)
        {
            float width = ConsoleWidgets.ButtonWidth(buttons[i]);
            ImGui.SetCursorScreenPos(new float2(x, _wideMin.Y + (_wideHeight - ConsoleWidgets.ButtonHeight) * 0.5f));
            if (Button(buttons[i], width, danger && i == buttons.Length - 1 ? ConsoleButton.Danger : ConsoleButton.Normal, id + "-" + i)) pressed = i;
            x += width + spacing;
        }
        ImGui.SetCursorScreenPos(_wideMin + new float2(0f, _wideHeight + ImGui.GetStyle().ItemSpacing.Y));
        EndWideRow(tip);
        return pressed;
    }

    // ------------------------------------------------------------------ messages, folds

    /// <summary>The outcome of the last action, red or green, with a gap above; nothing when there is none.</summary>
    public static void Message(string? text, bool isError)
    {
        if (string.IsNullOrEmpty(text)) return;
        Gap();
        if (isError) Error(text);
        else Success(text);
    }

    /// <summary>How far something is (0..1), as a bar across the content with a text in its middle.</summary>
    public static void Progress(double fraction, string text)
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

    private static readonly Dictionary<uint, bool> Folds = new();

    /// <summary>
    /// A region header that folds its section away on click: two gaps above (none for the first of a body), one below
    /// when open. Returns whether it is open; the state lasts for the session, by ImGui id. <paramref name="note"/> is
    /// muted text at the right end (a count, a name) so a closed section still says what is in it.
    /// </summary>
    public static bool Fold(string title, string id, bool defaultOpen = false, string note = "", bool first = false)
    {
        if (!first)
        {
            Gap();
            Gap();
        }
        uint key = ImGui.GetID("##fold-" + id);
        if (!Folds.TryGetValue(key, out bool open)) open = defaultOpen;

        var min = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth(), height = ConsoleStyle.FrameHeightPx;
        if (ImGui.InvisibleButton("##fold-" + id, new float2(MathF.Max(1f, width), height))) open = !open;
        Captured("fold-" + id);
        Folds[key] = open;
        bool hovered = ImGui.IsItemHovered();

        var draw = ImGui.GetWindowDrawList();
        if (hovered) draw.AddRectFilled(min, min + new float2(width, height), ConsoleStyle.ApplyAlpha(ConsoleStyle.RowHoverWashU32));
        uint ink = ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextPrimaryU32 : ConsoleStyle.TextLabelU32);
        ConsoleStyle.PushLabelFont();
        float font = ImGui.GetFontSize(), middle = min.Y + height * 0.5f, arrow = font * 0.28f;
        float left = min.X + ConsoleWidgets.RowLabelInsetPx;
        var center = new float2(left + arrow, middle);
        if (open)
            draw.AddTriangleFilled(center + new float2(-arrow, -arrow * 0.6f), center + new float2(arrow, -arrow * 0.6f), center + new float2(0f, arrow * 0.8f), ink);
        else
            draw.AddTriangleFilled(center + new float2(-arrow * 0.6f, -arrow), center + new float2(arrow * 0.8f, 0f), center + new float2(-arrow * 0.6f, arrow), ink);
        string upper = title.ToUpperInvariant();
        float textX = left + arrow * 2f + font * 0.5f, textY = middle - font * 0.5f;
        float noteWidth = note.Length > 0 ? ImGui.CalcTextSize(note).X : 0f;
        float noteX = min.X + width - noteWidth - (note.Length > 0 ? ConsoleWidgets.RowLabelInsetPx : 0f);
        draw.PushClipRect(min, new float2(note.Length > 0 ? MathF.Max(min.X, noteX - font * 0.5f) : min.X + width, min.Y + height), true);
        draw.AddText(new float2(textX, textY), ink, upper);
        float ruleX = textX + ImGui.CalcTextSize(upper).X + ConsoleWidgets.RegionHeaderRuleGapPx;
        float ruleEnd = note.Length > 0 ? noteX - ConsoleWidgets.RegionHeaderRuleGapPx : min.X + width;
        if (ruleEnd > ruleX)
            draw.AddLine(new float2(ruleX, middle), new float2(ruleEnd, middle), ConsoleStyle.ApplyAlpha(ConsoleStyle.HairlineU32), ConsoleStyle.WindowBorderThicknessPx);
        draw.PopClipRect();
        if (note.Length > 0) draw.AddText(new float2(noteX, textY), ConsoleStyle.ApplyAlpha(ConsoleStyle.TextMutedU32), note);
        ConsoleStyle.PopFont();

        if (open) Gap();
        return open;
    }
}
