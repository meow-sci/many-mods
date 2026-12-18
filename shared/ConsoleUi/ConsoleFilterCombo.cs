using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Ui;

/// <summary>
/// A console combo box whose popup starts with a text filter: opening it puts the keyboard in the filter, typing
/// narrows the list (every typed word must occur in the item, in any order and case), Up/Down/PageUp/PageDown move the
/// highlight, Enter picks it, Escape closes, and the mouse works throughout. The filter stays in place while the list
/// under it scrolls; the popup is as wide as its longest item (within half the screen and the game's window), keeps its height while the list
/// shrinks, and only the rows on screen are drawn, so lists of thousands of asset ids are fine.
/// <code>
/// private readonly ConsoleFilterCombo _vehicle = new("my-mod-vehicle");
/// if (_vehicle.Row("Vehicle", vehicles, static v => v.Id, selected, out int picked)) selected = picked;
/// </code>
/// One per picker (or one shared by the rows of a list, inside <c>ImGui.PushID</c>: only one popup is open at a time).
/// Draw it where any console control goes. Game thread only.
/// </summary>
internal sealed class ConsoleFilterCombo
{
    /// <summary>The index <see cref="Row"/> gives for its extra first choice (the <c>none</c> text).</summary>
    public const int None = -1;

    private const int MaxRows = 10;
    private const int MinRows = 3;

    private readonly string _id;
    private readonly string _hint;
    private readonly ImInputString _filter = new(128);
    private readonly List<int> _matches = new();
    private string _applied = "";
    private int _highlight;
    private bool _scrollToHighlight;
    private float _width;

    public ConsoleFilterCombo(string id, string hint = "Filter...")
    {
        _id = id;
        _hint = hint;
    }

    /// <summary>
    /// A labelled row with the picker. True when an item was picked (also the current one again); <paramref name="picked"/>
    /// is its index, or <see cref="None"/> for the <paramref name="none"/> choice shown first when given.
    /// With no current item the closed box shows <paramref name="preview"/>, else the none text.
    /// </summary>
    public bool Row<T>(string label, IReadOnlyList<T> items, Func<T, string> text, int current, out int picked,
        string? preview = null, string? none = null, string? tip = null, Func<T, float4>? swatch = null)
    {
        ConsoleUi.BeginWideRow(label);
        bool result = Draw(items, text, current, out picked, preview, none, swatch);
        ConsoleUi.EndWideRow(tip);
        return result;
    }

    /// <summary>As the generic overload, over names.</summary>
    public bool Row(string label, IReadOnlyList<string> items, int current, out int picked,
        string? preview = null, string? none = null, string? tip = null) =>
        Row(label, items, static item => item, current, out picked, preview, none, tip);

    /// <summary>The picker alone, as wide as the space left on the line (see <see cref="Row"/>).
    /// When supplied, refreshItems updates the underlying list after opening the popup; use with an unselected picker.
    /// </summary>
    public bool Draw<T>(IReadOnlyList<T> items, Func<T, string> text, int current, out int picked,
        string? preview = null, string? none = null, Func<T, float4>? swatch = null, Action? refreshItems = null)
    {
        picked = current;
        bool has = current >= 0 && current < items.Count;
        string shown = has ? text(items[current]) : preview ?? none ?? "Select...";
        var min = ImGui.GetCursorScreenPos();
        float width = ConsoleWidgets.RowControlWidth > 0f ? ConsoleWidgets.RowControlWidth : ConsoleStyle.ContentAvailWidth();

        // BeginCombo takes the constraint (and drops it when closed). A dimmed combo never gets there: the constraint
        // would land on the next window instead.
        if (ImGui.GetStyle().Alpha >= 1f)
            ImGui.SetNextWindowSizeConstraints(new float2(width, 0f), new float2(float.MaxValue, float.MaxValue));
        bool open = ConsoleUi.BeginCombo(_id, shown);
        var trace = ConsoleTrace.BeginCombo(_id, min, min + new float2(width, ConsoleStyle.FrameHeightPx), shown, open);
        if (!open) return false;

        refreshItems?.Invoke();
        bool result = Popup(items, text, has ? current : None, ref picked, width, min + new float2(0f, ConsoleStyle.FrameHeightPx), none, swatch, trace);
        ConsoleUi.EndCombo();
        return result;
    }

    private bool Popup<T>(IReadOnlyList<T> items, Func<T, string> text, int current, ref int picked, float comboWidth, float2 comboCorner,
        string? none, Func<T, float4>? swatch, ConsoleComboTrace? trace)
    {
        bool appearing = ImGui.IsWindowAppearing();
        float row = ConsoleStyle.FrameHeightPx;
        float padding = ConsoleWidgets.ComboTextPaddingPx;
        var viewport = ImGui.GetMainViewport();
        var work = viewport.WorkSize;
        var inset = ImGui.GetCursorStartPos(); // the popup's own padding: the style has the window body's (none) again
        int total = items.Count + (none != null ? 1 : 0);
        if (appearing)
        {
            _filter.Clear();
            _applied = "";
            // Near the right edge a list wider than its box is made to end inside the game's window (see the height below).
            float room = viewport.Pos.X + viewport.Size.X - comboCorner.X - inset.X * 2f;
            _width = MeasureWidth(items, text, none, swatch != null ? row : 0f, comboWidth, MathF.Min(work.X * 0.5f, room));
        }

        // The filter, with the keyboard in it from the first frame.
        if (appearing) ImGui.SetKeyboardFocusHere();
        ConsoleUi.TextField(_id + "-filter", _filter, hint: _hint, width: _width);
        trace?.Filter(ConsoleUi.LastControl, ImGui.IsItemActive());

        string filter = _filter.ToString().Trim();
        Match(items, text, none, filter);
        if (appearing || filter != _applied)
        {
            // On opening, the current item; after typing, the best (first) match.
            _highlight = appearing ? Math.Max(0, _matches.IndexOf(current)) : 0;
            _scrollToHighlight = true;
            _applied = filter;
        }
        _highlight = Math.Clamp(_highlight, 0, Math.Max(0, _matches.Count - 1));

        bool result = false;
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows))
        {
            int step = (ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? 1 : 0)
                + (ImGui.IsKeyPressed(ImGuiKey.PageDown) ? MaxRows - 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.PageUp) ? MaxRows - 1 : 0);
            if (step != 0)
            {
                _highlight = Math.Clamp(_highlight + step, 0, Math.Max(0, _matches.Count - 1));
                _scrollToHighlight = true;
            }
            if (!appearing && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false))
                && _matches.Count > 0)
            {
                picked = _matches[_highlight];
                result = true;
            }
            if (result || ImGui.IsKeyPressed(ImGuiKey.Escape, false)) ImGui.CloseCurrentPopup();
        }

        // The list scrolls under the filter. Its height comes from the whole list, so typing does not move the popup.
        // Low in the game's window it is made shorter to end inside it: past the edge ImGui would move the popup to a
        // window of its own, over whatever is behind the game. Too low for a useful list, it is left to ImGui.
        int fit = Math.Max(MinRows, (int)(work.Y * 0.45f / row));
        int below = (int)((viewport.Pos.Y + viewport.Size.Y - comboCorner.Y - inset.Y * 2f
            - ImGui.GetStyle().ItemSpacing.Y * 2f - row) / row);
        if (below >= MinRows) fit = Math.Min(fit, below);
        float height = row * Math.Clamp(total, 1, Math.Min(MaxRows, fit));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(0f, 0f));
        ImGui.BeginChild("##" + _id + "-list", new float2(_width, height), ImGuiChildFlags.None, ImGuiWindowFlags.NoBackground);
        if (_scrollToHighlight)
        {
            _scrollToHighlight = false;
            float top = _highlight * row, scroll = ImGui.GetScrollY();
            if (appearing) ImGui.SetScrollY(top - (height - row) * 0.5f);
            else if (top < scroll) ImGui.SetScrollY(top);
            else if (top + row > scroll + height) ImGui.SetScrollY(top + row - height);
        }
        if (_matches.Count == 0)
        {
            ImGui.SetCursorPos(new float2(padding, (row - ImGui.GetFontSize()) * 0.5f));
            ImGui.TextColored(ConsoleStyle.TextMuted, items.Count == 0 ? "Nothing to pick from" : "No matches");
        }

        bool mouseMoved = ImGui.GetIO().MouseDelta != float2.Zero;
        ImGuiListClipper clipper = default;
        clipper.Begin(_matches.Count, row);
        while (clipper.Step())
        {
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                int index = _matches[i];
                string label = index < 0 ? none! : text(items[index]);
                if (Item(i, label, index == current, i == _highlight, row, padding,
                        swatch != null && index >= 0 ? swatch(items[index]) : null, out bool hovered))
                {
                    picked = index;
                    result = true;
                    ImGui.CloseCurrentPopup();
                }
                if (hovered && mouseMoved) _highlight = i;
                trace?.Row(label, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
        }
        clipper.End();
        trace?.List(ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        ImGui.EndChild();
        ImGui.PopStyleVar();

        trace?.Popup(ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize(), filter, total, _matches.Count,
            _matches.Count == 0 ? "" : _matches[_highlight] < 0 ? none! : text(items[_matches[_highlight]]));
        return result;
    }

    /// <summary>One row of the list: a wash when highlighted, the accent tick and colour for the current item, an
    /// optional colour swatch, and a tooltip with the whole text when the row cuts it.</summary>
    private bool Item(int position, string label, bool current, bool highlighted, float row, float padding,
        float4? swatch, out bool hovered)
    {
        ImGui.PushID(position);
        var min = ImGui.GetCursorScreenPos();
        float width = ImGui.GetContentRegionAvail().X;
        var max = min + new float2(width, row);
        bool clicked = ImGui.InvisibleButton("##item", new float2(MathF.Max(1f, width), row));
        hovered = ImGui.IsItemHovered();
        ImGui.PopID();

        var draw = ImGui.GetWindowDrawList();
        if (highlighted) draw.AddRectFilled(min, max, ConsoleStyle.FrameU32, ConsoleStyle.FrameRoundingPx);
        else if (hovered) draw.AddRectFilled(min, max, ConsoleStyle.RowHoverWashU32, ConsoleStyle.FrameRoundingPx);
        if (current) draw.AddRectFilled(min, new float2(min.X + ConsoleStyle.ModifiedTickThicknessPx, max.Y), ConsoleStyle.ActiveToolU32);
        float x = min.X + padding;
        if (swatch is { } color)
        {
            float inset = row * 0.2f;
            draw.AddRectFilled(new float2(x, min.Y + inset), new float2(x + row - inset * 2f, max.Y - inset),
                ImGui.ColorConvertFloat4ToU32(color), ConsoleStyle.FrameRoundingPx * 0.5f);
            x += row - inset * 2f + padding;
        }
        float font = ImGui.GetFontSize();
        draw.PushClipRect(min, max, true);
        draw.AddText(new float2(x, min.Y + (row - font) * 0.5f),
            current ? ConsoleStyle.ActiveToolU32 : ConsoleStyle.TextPrimaryU32, label);
        draw.PopClipRect();
        if (hovered && x + ImGui.CalcTextSize(label).X > max.X) ConsoleWidgets.WrappedTooltip(label);
        return clicked;
    }

    private void Match<T>(IReadOnlyList<T> items, Func<T, string> text, string? none, string filter)
    {
        _matches.Clear();
        string[] words = filter.Length == 0 ? Array.Empty<string>() : filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (none != null && Matches(none, words)) _matches.Add(None);
        for (int i = 0; i < items.Count; i++)
            if (words.Length == 0 || Matches(text(items[i]), words)) _matches.Add(i);
    }

    private static bool Matches(string label, string[] words)
    {
        foreach (string word in words)
            if (!label.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>The list's width: its longest item (found by character count, so thousands of items are measured once
    /// as one) with padding, swatch and scrollbar, at least the combo's and at most <paramref name="limit"/>.</summary>
    private static float MeasureWidth<T>(IReadOnlyList<T> items, Func<T, string> text, string? none, float swatch,
        float comboWidth, float limit)
    {
        string longest = none ?? "";
        for (int i = 0; i < items.Count; i++)
        {
            string label = text(items[i]);
            if (label.Length > longest.Length) longest = label;
        }
        float inner = comboWidth - ImGui.GetStyle().WindowPadding.X * 2f;
        float wanted = ImGui.CalcTextSize(longest).X * 1.05f + swatch + ConsoleWidgets.ComboTextPaddingPx * 2f + ImGui.GetStyle().ScrollbarSize;
        return MathF.Max(inner, MathF.Min(wanted, limit));
    }
}
