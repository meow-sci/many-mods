using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.SkittlesLib;

/// <summary>
/// The theme editor: every colour and size of a <see cref="ThemeDefinition"/> in a console window, applied to ImGui as
/// it changes, beside a plain ImGui window that shows the result. It edits a copy and applies it between windows, where
/// no console style is pushed (see <see cref="SkittlesSubmod"/>).
/// </summary>
internal sealed class ThemeEditor
{
    private const string Id = "skittles-editor";

    private sealed record Size(string Property, float Min, float Max, float Speed, int Decimals, string Unit = " px");

    private static readonly (string Title, Size[] Sizes)[] Groups =
    {
        ("Windows", new Size[]
        {
            new("Alpha", 0.2f, 1f, 0.005f, 2, ""), new("DisabledAlpha", 0f, 1f, 0.005f, 2, ""),
            new("WindowPadding", 0f, 40f, 0.1f, 0), new("WindowRounding", 0f, 20f, 0.1f, 0), new("WindowBorderSize", 0f, 4f, 0.05f, 0),
            new("WindowBorderHoverPadding", 1f, 20f, 0.1f, 0), new("WindowMinSize", 1f, 400f, 1f, 0), new("WindowTitleAlign", 0f, 1f, 0.005f, 2, ""),
            new("ChildRounding", 0f, 20f, 0.1f, 0), new("ChildBorderSize", 0f, 4f, 0.05f, 0),
            new("PopupRounding", 0f, 20f, 0.1f, 0), new("PopupBorderSize", 0f, 4f, 0.05f, 0),
            new("ScrollbarSize", 1f, 40f, 0.1f, 0), new("ScrollbarRounding", 0f, 20f, 0.1f, 0),
        }),
        ("Controls", new Size[]
        {
            new("FramePadding", 0f, 30f, 0.1f, 0), new("FrameRounding", 0f, 20f, 0.1f, 0), new("FrameBorderSize", 0f, 4f, 0.05f, 0),
            new("ItemSpacing", 0f, 40f, 0.1f, 0), new("ItemInnerSpacing", 0f, 40f, 0.1f, 0), new("IndentSpacing", 0f, 60f, 0.1f, 0),
            new("GrabMinSize", 1f, 40f, 0.1f, 0), new("GrabRounding", 0f, 20f, 0.1f, 0), new("LogSliderDeadzone", 0f, 20f, 0.1f, 0),
            new("ButtonTextAlign", 0f, 1f, 0.005f, 2, ""), new("SelectableTextAlign", 0f, 1f, 0.005f, 2, ""),
            new("SeparatorTextBorderSize", 0f, 10f, 0.05f, 0), new("SeparatorTextAlign", 0f, 1f, 0.005f, 2, ""),
            new("SeparatorTextPadding", 0f, 60f, 0.1f, 0), new("ImageBorderSize", 0f, 4f, 0.05f, 0), new("TouchExtraPadding", 0f, 20f, 0.1f, 0),
        }),
        ("Tabs, tables and trees", new Size[]
        {
            new("TabRounding", 0f, 20f, 0.1f, 0), new("TabBorderSize", 0f, 4f, 0.05f, 0), new("TabBarBorderSize", 0f, 4f, 0.05f, 0),
            new("TabBarOverlineSize", 0f, 6f, 0.05f, 0), new("TabMinWidthBase", 0f, 400f, 1f, 0), new("TabMinWidthShrink", 0f, 400f, 1f, 0),
            new("TabCloseButtonMinWidthSelected", -1f, 400f, 1f, 0), new("TabCloseButtonMinWidthUnselected", -1f, 400f, 1f, 0),
            new("CellPadding", 0f, 40f, 0.1f, 0), new("ColumnsMinSpacing", 0f, 40f, 0.1f, 0), new("TableAngledHeadersAngle", -0.87f, 0.87f, 0.005f, 2, " rad"),
            new("TableAngledHeadersTextAlign", 0f, 1f, 0.005f, 2, ""), new("TreeLinesSize", 0f, 4f, 0.05f, 0), new("TreeLinesRounding", 0f, 20f, 0.1f, 0),
            new("DockingSeparatorSize", 0f, 12f, 0.05f, 0),
        }),
        ("Screen and drawing", new Size[]
        {
            new("DisplayWindowPadding", 0f, 60f, 0.1f, 0), new("DisplaySafeAreaPadding", 0f, 60f, 0.1f, 0), new("MouseCursorScale", 0.5f, 4f, 0.01f, 2, " x"),
            new("CurveTessellationTol", 0.1f, 10f, 0.02f, 2), new("CircleTessellationMaxError", 0.1f, 5f, 0.005f, 2),
            new("AntiAliasedLines", 0f, 0f, 0f, 0), new("AntiAliasedLinesUseTex", 0f, 0f, 0f, 0), new("AntiAliasedFill", 0f, 0f, 0f, 0),
        }),
    };

    private static readonly string[] TabNames = { "COLOURS", "SIZES" };
    private static readonly string[] ColorNames = Enumerable.Range(0, 60).Select(i => Words(((ImGuiCol)i).ToString())).ToArray();

    private readonly ThemeManager _themes;
    private readonly Action _askSaveAs;
    private readonly Action<string> _save;
    private readonly ImInputString _filter = new(64);
    private ThemeDefinition? _draft;
    private bool _visible;
    private bool _changed;
    private bool _preview = true;
    private int _tab;

    // What the preview's sample controls hold.
    private bool _sampleCheck = true;
    private float _sampleSlider = 0.4f;
    private int _sampleCombo;
    private static readonly string[] SampleItems = { "First", "Second", "Third" };

    public ThemeEditor(ThemeManager themes, Action askSaveAs, Action<string> save)
    {
        _themes = themes;
        _askSaveAs = askSaveAs;
        _save = save;
    }

    public bool Visible => _visible;

    public void Toggle()
    {
        _visible = !_visible;
        _draft = null;
    }

    /// <summary>Another theme was applied: edit that one.</summary>
    public void Reload() => _draft = null;

    /// <summary>Draws the editor and its preview. Call it where no window is open, so the theme it reads and writes is
    /// the bare one.</summary>
    public void Render()
    {
        if (!_visible) return;
        _draft ??= ThemeDefinition.CaptureFromImGui();
        Window();
        if (_changed)
        {
            _changed = false;
            _draft.ApplyToImGui();
        }
        if (_visible && _preview) Preview();
    }

    private void Window()
    {
        ConsoleUi.PlaceFirstUse(0.99f, 0.06f, new float2(1f, 0f));
        if (!ConsoleStyle.BeginWindow(Id, "THEME EDITOR", SubmodWindow.Signature, ref _visible, ConsoleUi.InitialSize(36f, 46f), SubmodWindow.Flags)) return;
        try
        {
            ConsoleStyle.BeginBody(Id + "-body");
            ConsoleStyle.PushWidgetStyle();
            try { Body(); }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            Footer();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
    }

    private void Body()
    {
        ConsoleUi.Tabs(Id + "-tabs", TabNames, ref _tab);
        ConsoleUi.Gap();
        ConsoleUi.CheckboxRow("Show a sample window", Id + "-preview", ref _preview);
        ConsoleUi.TextField(Id + "-filter", _filter, hint: "Filter...");
        ConsoleUi.Gap();
        string filter = _filter.ToString().Trim();
        if (_tab == 0) Colors(filter);
        else Sizes(filter);
    }

    private void Colors(string filter)
    {
        for (int i = 0; i < ColorNames.Length; i++)
        {
            if (!ColorNames[i].Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            float[] values = _draft!.Colors[i];
            var color = new float4(values[0], values[1], values[2], values[3]);
            if (!ConsoleUi.Color4Row(ColorNames[i], "skittles-color-" + i, ref color)) continue;
            (values[0], values[1], values[2], values[3]) = (color.X, color.Y, color.Z, color.W);
            _changed = true;
        }
    }

    private void Sizes(string filter)
    {
        bool first = true;
        foreach (var (title, sizes) in Groups)
        {
            if (!sizes.Any(s => Words(s.Property).Contains(filter, StringComparison.OrdinalIgnoreCase))) continue;
            ConsoleUi.Section(title, first);
            first = false;
            foreach (var size in sizes)
            {
                string label = Words(size.Property);
                if (label.Contains(filter, StringComparison.OrdinalIgnoreCase)) _changed |= SizeRow(label, size);
            }
        }
    }

    private bool SizeRow(string label, Size size)
    {
        PropertyInfo property = typeof(ThemeDefinition).GetProperty(size.Property)!;
        string id = "skittles-" + size.Property;
        switch (property.GetValue(_draft))
        {
            case bool on:
                if (!ConsoleUi.CheckboxRow(label, id, ref on)) return false;
                property.SetValue(_draft, on);
                return true;
            case float[] pair:
                ConsoleUi.BeginWideRow(label);
                float width = ConsoleUi.ButtonColumn(2);
                bool changed = ConsoleUi.DragCell(id + "-x", ref pair[0], size.Min, size.Max, size.Speed, size.Decimals, size.Unit, "X", width);
                ConsoleUi.SameLine();
                changed |= ConsoleUi.DragCell(id + "-y", ref pair[1], size.Min, size.Max, size.Speed, size.Decimals, size.Unit, "Y", width);
                ConsoleUi.EndWideRow();
                return changed;
            case float value:
                if (!ConsoleUi.DragRow(label, id, ref value, size.Min, size.Max, size.Speed, size.Decimals, size.Unit)) return false;
                property.SetValue(_draft, value);
                return true;
            default:
                return false;
        }
    }

    private void Footer()
    {
        ConsoleStyle.BeginFooter();
        string? custom = _themes.AvailableThemes.FirstOrDefault(t => t.Name == _themes.ActiveThemeName && !t.IsBuiltIn)?.Name;
        ConsoleStyle.FooterStatus(_themes.ActiveThemeName ?? "Game Default", pending: false);
        float save = ConsoleWidgets.ButtonWidth("SAVE"), saveAs = ConsoleWidgets.ButtonWidth("SAVE AS...");
        ConsoleStyle.FooterRightAlign(save + saveAs + ImGui.GetStyle().ItemSpacing.X);
        if (ConsoleUi.Button("SAVE AS...", saveAs, custom == null ? ConsoleButton.Primary : ConsoleButton.Normal, Id + "-save-as")) _askSaveAs();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("SAVE", save, custom == null ? ConsoleButton.Normal : ConsoleButton.Primary, Id + "-save", custom != null,
                custom == null ? "The built-in themes cannot be changed. Save it under a new name." : null)) _save(custom!);
        ConsoleStyle.EndFooter();
    }

    /// <summary>On purpose a plain ImGui window: it is drawn with the theme being edited.</summary>
    private void Preview()
    {
        ConsoleUi.PlaceFirstUse(0.6f, 0.4f, new float2(1f, 0f));
        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowSize(new float2(20f * em, 24f * em), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Theme sample###skittles_sample", ref _preview))
        {
            ImGui.Text("Text"u8);
            ImGui.SameLine();
            ImGui.TextDisabled("and muted text"u8);
            ImGui.SeparatorText("Controls"u8);
            ImGui.Button("Button"u8);
            ImGui.SameLine();
            ImGui.Checkbox("Checkbox"u8, ref _sampleCheck);
            ImGui.SliderFloat("Slider"u8, ref _sampleSlider, 0f, 1f);
            ImGui.Combo("Combo"u8, ref _sampleCombo, SampleItems, SampleItems.Length);
            ImGui.ProgressBar(_sampleSlider);
            if (ImGui.BeginTabBar("##skittles_tabs"u8))
            {
                if (ImGui.BeginTabItem("Tab"u8))
                {
                    if (ImGui.CollapsingHeader("Header"u8, ImGuiTreeNodeFlags.DefaultOpen)) ImGui.Selectable("Selected row"u8, true);
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("Other tab"u8))
                {
                    ImGui.TextWrapped("The second tab."u8);
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        ImGui.End();
    }

    /// <summary>"WindowBorderSize" as "Window border size".</summary>
    private static string Words(string name)
    {
        string spaced = Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", " ");
        return spaced[..1] + spaced[1..].ToLowerInvariant();
    }
}
