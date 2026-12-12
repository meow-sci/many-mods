using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Ui;

/// <summary>The look of a <see cref="ConsoleUi.Button"/>: the four button kinds <see cref="ConsoleWidgets"/> draws.</summary>
internal enum ConsoleButton { Normal, Primary, Positive, Danger }

/// <summary>
/// Building blocks for a mod window in the game's console style (<see cref="ConsoleStyle"/> shell,
/// <see cref="ConsoleWidgets"/> inside), the look of the game's own Settings window and of every meow sci mod window:
/// labelled rows, region headers with generous gaps, muted hints, drag wells with an explicit speed, wide rows for text
/// and long pickers, and full-width or equal-column buttons. Call them between <c>ConsoleStyle.BeginBody</c> +
/// <c>PushWidgetStyle</c> and <c>PopWidgetStyle</c> + <c>EndBody</c>. Game thread only. See README.md.
/// </summary>
internal static partial class ConsoleUi
{
    /// <summary>Whether the control a row helper drew was released this frame (<c>ImGui.IsItemDeactivated</c> of that
    /// control, read before the row's own spacer replaced it as the last item): persist a dragged value on this.</summary>
    public static bool LastReleased { get; private set; }

    /// <summary>The last control a row helper drew, as a rectangle in screen pixels (for a harness's click points).</summary>
    public static (float2 Min, float2 Max) LastControl { get; private set; }

    // ------------------------------------------------------------------ window

    /// <summary>A first-use size of <paramref name="widthEm"/> x <paramref name="heightEm"/> font heights, kept inside the
    /// main viewport's work area.</summary>
    public static float2 InitialSize(float widthEm, float heightEm)
    {
        var work = ImGui.GetMainViewport().WorkSize;
        float em = ImGui.GetFontSize();
        return new float2(MathF.Min(widthEm * em, work.X), MathF.Min(heightEm * em, work.Y));
    }

    /// <summary>Puts the next window's top-left (by <paramref name="pivot"/>) at a fraction of the main viewport's work
    /// area, the first time it is drawn.</summary>
    public static void PlaceFirstUse(float fractionX, float fractionY, float2 pivot)
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new float2(viewport.WorkSize.X * fractionX, viewport.WorkSize.Y * fractionY),
            ImGuiCond.FirstUseEver, pivot);
    }

    /// <summary>The console shell's close X (the square at the right end of the title strip), in screen pixels. Valid
    /// between <c>ConsoleStyle.BeginWindow</c> and <c>EndWindow</c>.</summary>
    public static (float2 Min, float2 Max) CloseButton()
    {
        var layout = ConsoleStyle.CurrentLayout;
        float size = ConsoleStyle.CloseButtonSizePx;
        float x = layout.TitlebarPos.X + layout.TitlebarSize.X - ConsoleStyle.TitlebarHorizontalPaddingPx - size;
        float y = layout.TitlebarPos.Y + (layout.TitlebarSize.Y - size) * 0.5f;
        return (new float2(x, y), new float2(x + size, y + size));
    }

    // ------------------------------------------------------------------ spacing and text

    /// <summary>One padding-high blank line.</summary>
    public static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));

    /// <summary>A region header with two gap lines above it (none for the first of a body) and one below.</summary>
    public static void Section(string title, bool first = false)
    {
        if (!first)
        {
            Gap();
            Gap();
        }
        ConsoleWidgets.RegionHeader(title);
        Gap();
    }

    /// <summary>Muted wrapped text: a short note under a control or a section.</summary>
    public static void Hint(string text) => Colored(ConsoleStyle.TextMuted, text);

    /// <summary>Amber wrapped text: something to look at before acting.</summary>
    public static void Warning(string text) => Colored(ConsoleStyle.Pending, text);

    /// <summary>Red wrapped text: something failed.</summary>
    public static void Error(string text) => Colored(ConsoleStyle.Danger, text);

    /// <summary>Green wrapped text: something worked.</summary>
    public static void Success(string text) => Colored(ConsoleStyle.Positive, text);

    private static void Colored(float4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    /// <summary>Shows <paramref name="tip"/> while the current row is hovered and nothing is being dragged.</summary>
    public static void RowTip(string? tip)
    {
        if (tip != null && ConsoleWidgets.RowHovered && !ImGui.IsAnyItemActive()) ConsoleWidgets.WrappedTooltip(tip);
    }

    // ------------------------------------------------------------------ rows

    /// <summary>An ON/OFF toggle row.</summary>
    public static bool CheckboxRow(string label, string id, ref bool value, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        bool changed = ConsoleWidgets.Checkbox(id, ref value, pending: false);
        Captured(id);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    /// <summary>A read-only row: label on the left, muted value on the right. A value too long for the control column
    /// takes the wide one.</summary>
    public static void Readout(string label, string value, string? tip = null)
    {
        ConsoleStyle.PushValueFont();
        float textWidth = ImGui.CalcTextSize(value).X;
        ConsoleStyle.PopFont();
        if (textWidth > ConsoleStyle.FrameHeightPx * ControlColumnFrames)
        {
            BeginWideRow(label);
            ConsoleWidgets.ValueText(value);
            EndWideRow(tip);
            return;
        }
        ConsoleWidgets.BeginRow(label);
        ConsoleWidgets.ValueText(value);
        RowTip(tip);
        ConsoleWidgets.EndRow();
    }

    /// <summary>Width of the game's control column in frame heights (<c>ConsoleWidgets.BeginRowCore</c>).</summary>
    private const float ControlColumnFrames = 7.9166665f;

    /// <summary>Closes the row of a console slider, which leaves the cursor at its bottom edge without the item spacing
    /// that every other control adds, so the next row would sit closer.</summary>
    private static void EndSliderRow()
    {
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetStyle().ItemSpacing.Y);
        ConsoleWidgets.EndRow();
    }

    /// <summary>
    /// A console slider row over whole percent (0-100) of <paramref name="fraction"/> (0-1). True while it is being
    /// dragged; <see cref="LastReleased"/> says when the drag ended.
    /// </summary>
    public static bool PercentRow(string label, string id, ref float fraction, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        int percent = (int)MathF.Round(Math.Clamp(fraction, 0f, 1f) * 100f);
        bool changed = ConsoleWidgets.SliderInt(id, ref percent, 0, 100, percent + "%", "100%", pending: false);
        Captured(id);
        RowTip(tip);
        EndSliderRow();
        if (changed) fraction = Math.Clamp(percent, 0, 100) / 100f;
        return changed;
    }

    /// <summary>
    /// A drag value in a console well. <c>ConsoleWidgets.DragFloat</c> moves 1% of the range per pixel, far too coarse
    /// for a long range, so this draws the same well round a native drag with an explicit <paramref name="speed"/>.
    /// The well shows <paramref name="display"/> right-aligned; double-click or Ctrl+click types a value (shown with
    /// <paramref name="printf"/>). With <paramref name="clamp"/> false a typed value may leave the drag range (validate
    /// it yourself).
    /// </summary>
    public static bool DragFloatRow(string label, string id, ref float value, float min, float max, float speed,
        string printf, string display, string? tip = null, ImGuiSliderFlags flags = ImGuiSliderFlags.None,
        bool clamp = true)
    {
        if (clamp) flags |= ImGuiSliderFlags.AlwaysClamp;
        ConsoleWidgets.BeginRow(label);
        string hidden = "##" + id;
        BeginWell(hidden, ControlWidth(), out var boxMin, out var boxMax, out bool typing);
        bool changed = ImGui.DragFloat(hidden, ref value, speed, min, max, printf, flags);
        Captured(id);
        EndWell(typing, boxMin, boxMax, display);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        if (changed && clamp) value = Math.Clamp(value, min, max);
        return changed;
    }

    /// <summary>A whole-number drag in a console well; see <see cref="DragFloatRow"/>.</summary>
    public static bool DragIntRow(string label, string id, ref int value, int min, int max, float speed,
        string unit = "", string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        string hidden = "##" + id;
        BeginWell(hidden, ControlWidth(), out var boxMin, out var boxMax, out bool typing);
        bool changed = ImGui.DragInt(hidden, ref value, speed, min, max, "%d", ImGuiSliderFlags.AlwaysClamp);
        Captured(id);
        EndWell(typing, boxMin, boxMax, value + unit);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        if (changed) value = Math.Clamp(value, min, max);
        return changed;
    }

    /// <summary>A console combo row over fixed <paramref name="items"/>; true when another item was picked.</summary>
    public static bool ComboRow(string label, string id, IReadOnlyList<string> items, ref int index, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        int current = Math.Clamp(index, 0, Math.Max(0, items.Count - 1));
        bool changed = false;
        bool open = ConsoleWidgets.BeginComboControl(id, items.Count > 0 ? items[current] : "", pending: false);
        Captured(id);
        if (open)
        {
            for (int i = 0; i < items.Count; ++i)
            {
                if (ImGui.Selectable(items[i] + "##" + id + i, i == current) && i != current)
                {
                    index = i;
                    changed = true;
                }
            }
            ConsoleWidgets.EndComboControl();
        }
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    /// <summary>A colour swatch row; the picker opens on click.</summary>
    public static bool ColorRow(string label, string id, ref float3 color, string? tip = null)
    {
        ConsoleWidgets.BeginRow(label);
        bool changed = ConsoleWidgets.ColorEdit3(id, ref color, pending: false);
        Captured(id);
        RowTip(tip);
        ConsoleWidgets.EndRow();
        return changed;
    }

    // ------------------------------------------------------------------ wide rows (text, long pickers)

    private static float2 _wideMin;
    private static float _wideHeight;

    /// <summary>
    /// A row whose control takes everything right of the label (a third of the width), for text and pickers whose
    /// values are long. Draw one control after it (<see cref="TextField"/>, <see cref="BeginCombo"/>, any
    /// <c>ConsoleWidgets</c> control: with no ConsoleWidgets row open they fill the remaining width), then
    /// <see cref="EndWideRow"/>. Mirrors <c>ConsoleWidgets.BeginRow</c>: hover wash and label font.
    /// </summary>
    public static void BeginWideRow(string label)
    {
        _wideMin = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth();
        float height = ConsoleStyle.FrameHeightPx;
        _wideHeight = height;
        var draw = ImGui.GetWindowDrawList();
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows)
            && ImGui.IsMouseHoveringRect(_wideMin, _wideMin + new float2(width, height)))
            draw.AddRectFilled(_wideMin, _wideMin + new float2(width, height), ConsoleStyle.ApplyAlpha(ConsoleStyle.RowHoverWashU32));
        ConsoleStyle.PushLabelFont();
        float font = ImGui.GetFontSize();
        draw.AddText(_wideMin + new float2(ConsoleWidgets.RowLabelInsetPx, (height - font) * 0.5f),
            ConsoleStyle.ApplyAlpha(ConsoleStyle.TextLabelU32), label);
        ConsoleStyle.PopFont();
        ImGui.SetCursorScreenPos(new float2(_wideMin.X + width * 0.33f, _wideMin.Y));
    }

    /// <summary>Closes a <see cref="BeginWideRow"/>: the cursor moves under the row. <paramref name="tip"/> shows while
    /// the row is hovered and nothing is being dragged.</summary>
    public static void EndWideRow(string? tip = null)
    {
        // Some console widgets (Segmented) leave the cursor right at their bottom edge, without the item spacing.
        float spacing = ImGui.GetStyle().ItemSpacing.Y;
        float used = MathF.Max(_wideHeight + spacing, ImGui.GetCursorScreenPos().Y - _wideMin.Y);
        ImGui.SetCursorScreenPos(_wideMin);
        ImGui.Dummy(new float2(0f, MathF.Max(0f, used + MathF.Max(0f, ConsoleWidgets.MinRowGapPx - spacing) - spacing)));
        if (tip != null && !ImGui.IsAnyItemActive() && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows)
            && ImGui.IsMouseHoveringRect(_wideMin, _wideMin + new float2(ConsoleStyle.ContentAvailWidth(), _wideHeight)))
            ConsoleWidgets.WrappedTooltip(tip);
    }

    /// <summary>A one-line text box in a console well, as wide as the space left on the line. Returns what
    /// <c>ImGui.InputText</c> returns; <see cref="LastReleased"/> is true when the edit was committed this frame.
    /// <paramref name="hint"/> is the muted text of an empty box; <paramref name="width"/> overrides the width.</summary>
    public static bool TextField(string id, ImInputString buffer, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None,
        string hint = "", float width = 0f)
    {
        string hidden = "##" + id;
        BeginWell(hidden, width > 0f ? width : ConsoleStyle.ContentAvailWidth(), out _, out _, out _, hideText: false);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding,
            new float2(ConsoleWidgets.ComboTextPaddingPx, ConsoleStyle.ScaledFramePaddingPx.Y));
        ConsoleStyle.PushValueFont();
        bool result = hint.Length > 0
            ? ImGui.InputTextWithHint(hidden, hint, buffer, flags)
            : ImGui.InputText(hidden, buffer, flags);
        LastReleased = ImGui.IsItemDeactivatedAfterEdit();
        LastControl = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ConsoleTrace.Enabled) ConsoleTrace.Record(id, LastControl.Min, LastControl.Max);
        ConsoleStyle.PopFont();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(_wellColors);
        _wellColors = 0;
        buffer.EvaluateLength();
        return result;
    }

    /// <summary>A wide row with a <see cref="TextField"/>.</summary>
    public static bool TextRow(string label, string id, ImInputString buffer, string? tip = null,
        ImGuiInputTextFlags flags = ImGuiInputTextFlags.None, string hint = "")
    {
        BeginWideRow(label);
        bool result = TextField(id, buffer, flags, hint);
        bool released = LastReleased;
        if (tip != null) ConsoleWidgets.ItemTooltip(tip);
        EndWideRow();
        LastReleased = released;
        return result;
    }

    /// <summary>A console combo box as wide as the space left on the line; call <see cref="EndCombo"/> when it
    /// returns true.</summary>
    public static bool BeginCombo(string id, string preview)
    {
        bool open = ConsoleWidgets.BeginComboControl(id, preview, pending: false);
        Captured(id);
        return open;
    }

    public static void EndCombo() => ConsoleWidgets.EndComboControl();

    // ------------------------------------------------------------------ buttons

    /// <summary>The width of one of <paramref name="columns"/> equal buttons across the content width.</summary>
    public static float ButtonColumn(int columns)
    {
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        return MathF.Max(1f, (ConsoleStyle.ContentAvailWidth() - spacing * (columns - 1)) / columns);
    }

    /// <summary>The full content width, for a button on a line of its own.</summary>
    public static float FullWidth => MathF.Max(1f, ConsoleStyle.ContentAvailWidth());

    /// <summary>A console button <paramref name="width"/> wide (<see cref="ButtonColumn"/>, <see cref="FullWidth"/>, or
    /// <c>ConsoleWidgets.ButtonWidth(label)</c> to fit the label). <paramref name="id"/> keeps equal labels apart;
    /// with <paramref name="enabled"/> false it is dimmed and dead; <paramref name="tip"/> shows on hover either way.</summary>
    public static bool Button(string label, float width, ConsoleButton kind = ConsoleButton.Normal, string? id = null,
        bool enabled = true, string? tip = null)
    {
        if (!enabled) ImGui.BeginDisabled();
        var size = new float2(width, ConsoleWidgets.ButtonHeight);
        string key = id ?? label;
        string shown = Fit(label, width - ConsoleWidgets.ButtonHorizontalPaddingPx);
        bool pressed = kind switch
        {
            ConsoleButton.Primary => ConsoleWidgets.PrimaryButton(shown, key, size),
            ConsoleButton.Positive => ConsoleWidgets.PositiveButton(shown, key, size),
            ConsoleButton.Danger => ConsoleWidgets.DangerButton(shown, key, size),
            _ => ConsoleWidgets.Button(shown, key, size),
        };
        Captured(key);
        if (!enabled) ImGui.EndDisabled();
        if (tip == null && shown.Length != label.Length) tip = label;
        if (tip != null) ConsoleWidgets.ItemTooltip(tip);
        return pressed && enabled;
    }

    /// <summary><paramref name="text"/> in the label font, cut with an ellipsis when it is wider than
    /// <paramref name="width"/> pixels.</summary>
    public static string Fit(string text, float width)
    {
        ConsoleStyle.PushLabelFont();
        if (ImGui.CalcTextSize(text).X > width)
        {
            int low = 0, high = text.Length;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (ImGui.CalcTextSize(text[..middle] + "...").X <= width) low = middle;
                else high = middle - 1;
            }
            text = text[..low].TrimEnd() + "...";
        }
        ConsoleStyle.PopFont();
        return text;
    }

    /// <summary>Puts the next button on the same line, one item spacing to the right.</summary>
    public static void SameLine() => ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X);

    // ------------------------------------------------------------------ the well round native drags and text

    private static int _wellColors;

    private static float ControlWidth() =>
        ConsoleWidgets.RowControlWidth > 0 ? ConsoleWidgets.RowControlWidth : ConsoleStyle.ContentAvailWidth();

    /// <summary>Records the control just drawn (the last item) for <see cref="LastReleased"/>,
    /// <see cref="LastControl"/> and, when a harness asked, <see cref="ConsoleTrace"/>.</summary>
    private static void Captured(string id)
    {
        LastReleased = ImGui.IsItemDeactivated();
        LastControl = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ConsoleTrace.Enabled) ConsoleTrace.Record(id, LastControl.Min, LastControl.Max);
    }

    /// <summary>The well ConsoleWidgets draws round its hosted drags: inset fill, frame, top highlight; the native
    /// frame and (unless typing, or <paramref name="hideText"/> is false) its text are made transparent.</summary>
    private static void BeginWell(string hiddenId, float width, out float2 min, out float2 max, out bool typing,
        bool hideText = true)
    {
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
        if (hideText && !typing)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.Transparent);
            _wellColors++;
        }
        else if (!hideText)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextPrimary);
            _wellColors++;
        }
        ImGui.SetNextItemWidth(width);
    }

    private static void EndWell(bool typing, float2 min, float2 max, string display, string prefix = "")
    {
        ImGui.PopStyleColor(_wellColors);
        _wellColors = 0;
        if (typing) return;
        ConsoleStyle.PushValueFont();
        float font = ImGui.GetFontSize();
        float textWidth = ImGui.CalcTextSize(display).X;
        var position = new float2(max.X - ConsoleWidgets.ComboTextPaddingPx - textWidth, min.Y + (max.Y - min.Y - font) * 0.5f);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max, true);
        if (prefix.Length > 0)
            draw.AddText(new float2(min.X + ConsoleWidgets.ComboTextPaddingPx, position.Y), ConsoleStyle.ApplyAlpha(ConsoleStyle.TextMutedU32), prefix);
        draw.AddText(position, ConsoleStyle.ApplyAlpha(ImGui.GetStyle().Alpha >= 1f ? ConsoleStyle.TextPrimaryU32 : ConsoleStyle.TextMutedU32), display);
        draw.PopClipRect();
        ConsoleStyle.PopFont();
    }
}
