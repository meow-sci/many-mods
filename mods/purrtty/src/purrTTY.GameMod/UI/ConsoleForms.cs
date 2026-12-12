using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;

namespace purrTTY.GameMod.UI;

/// <summary>
///     purrTTY's form pieces on top of the shared <see cref="ConsoleUi"/> rows: a filtered picker for long lists
///     (shells, themes, fonts, crafts, parts), as a console combo whose popup starts with a filter box.
/// </summary>
internal static class ConsoleForms
{
    /// <summary>
    ///     A console combo, as wide as the space left on the line, whose popup starts with a filter box: typing narrows
    ///     the list by case-insensitive substring of each label. True on the frame an item is chosen, with
    ///     <paramref name="selectedKey"/> set to its key.
    ///     <para>
    ///         The caller owns <paramref name="filter"/> (one per picker) so the typed text survives across frames.
    ///         BRUTAL's InputText only refreshes <see cref="ImInputString.Length"/> on a true return, so the filter's
    ///         length is evaluated every frame before it is read (ConsoleUi.TextField does this).
    ///     </para>
    /// </summary>
    public static bool FilterCombo(
        string id,
        string preview,
        ImInputString filter,
        IReadOnlyList<(string Key, string Label)> items,
        out string? selectedKey)
    {
        selectedKey = null;
        if (!ConsoleUi.BeginCombo(id, preview))
        {
            return false;
        }

        // Focus the filter box the frame the popup opens so the player can type at once.
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ConsoleUi.TextField(id + "-filter", filter);
        string needle = filter.ToString().Trim();
        ImGui.Dummy(new Brutal.Numerics.float2(0f, ConsoleStyle.ContentPaddingPx * 0.5f));

        bool chose = false;
        for (int i = 0; i < items.Count; i++)
        {
            (string key, string label) = items[i];
            if (needle.Length > 0 && label.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            // The row index keeps duplicate labels (parts sharing a template id) apart.
            if (ImGui.Selectable($"{label}##{id}_{i}", false))
            {
                selectedKey = key;
                chose = true;
            }
        }

        ConsoleUi.EndCombo();

        // A choice clears the filter, so the next open starts from the whole list.
        if (chose)
        {
            filter.Clear();
        }

        return chose;
    }

    /// <summary>A wide row (label, then the picker across the rest) with a <see cref="FilterCombo"/>.</summary>
    public static bool FilterComboRow(
        string label,
        string id,
        string preview,
        ImInputString filter,
        IReadOnlyList<(string Key, string Label)> items,
        out string? selectedKey,
        string? tip = null)
    {
        ConsoleUi.BeginWideRow(label);
        bool chose = FilterCombo(id, preview, filter, items, out selectedKey);
        var control = ConsoleUi.LastControl;
        if (tip != null)
        {
            ConsoleWidgets.ItemTooltip(tip);
        }

        ConsoleUi.EndWideRow();
        LastControl = control;
        return chose;
    }

    /// <summary>A wide row with a <see cref="ConsoleWidgets.Segmented"/> choice across the rest of the line.</summary>
    public static int SegmentedRow(string label, string id, string[] segments, int active)
    {
        ConsoleUi.BeginWideRow(label);
        var min = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth();
        int picked = ConsoleWidgets.Segmented(id, segments, active);
        LastControl = (min, min + new Brutal.Numerics.float2(width, ConsoleStyle.FrameHeightPx));
        ConsoleUi.EndWideRow();
        return picked < 0 ? active : picked;
    }

    /// <summary>The control a <see cref="FilterComboRow"/> or <see cref="SegmentedRow"/> drew, in screen pixels.</summary>
    public static (Brutal.Numerics.float2 Min, Brutal.Numerics.float2 Max) LastControl { get; private set; }
}
