using System;
using System.Collections.Generic;
using System.Globalization;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Game;

namespace MeowSci.Influenced.Ui;

/// <summary>Which tab of the window is showing.</summary>
internal enum WindowTab
{
    Brands,
    Vessel,
    Settings,
}

/// <summary>
/// The Influenced window: Brands (pick and manage brands, import logos, click a logo to place it), Vessel (brand
/// a vessel now, list and remove its logos) and Settings (auto apply, placing by hand). One brand selection is
/// shared by every tab and remembered as <see cref="InfluencedSettings.CurrentBrand"/>. Hidden while place mode
/// is on. Game thread only.
/// </summary>
internal sealed partial class MainWindow
{
    private static readonly string[] LevelNames = ["Tasteful", "Tacky", "Influencer"];

    private readonly InfluencedRuntime _runtime;
    private readonly ImInputString _brandFilter = new(64);
    private bool _visible;
    private WindowTab _tab = WindowTab.Brands;
    private WindowTab? _requestedTab;

    /// <summary>Screen y of the bottom of the window's content, for panes that fill the rest of the window.</summary>
    private float _contentBottomY;

    private string _status = "";
    private bool _statusIsError;

    public MainWindow(InfluencedRuntime runtime) => _runtime = runtime;

    public bool Visible
    {
        get => _visible;
        set
        {
            if (value && !_visible && _tab == WindowTab.Vessel)
                SelectControlledVessel(); // reopening on the Vessel tab activates it again
            _visible = value;
        }
    }

    /// <summary>The last result or error (shown in the window only when it is an error).</summary>
    public string Status => _status;

    public WindowTab Tab => _tab;

    /// <summary>
    /// Centre of each button-row button as last drawn, keyed by its label without spaces ("CreateNew", "Confirm"),
    /// in pixels from the game window's top-left corner (what the harness's <c>ui.pointer</c> takes), so a scenario
    /// can click them. ImGui itself counts from the desktop when multi-viewport is on, so the main viewport's
    /// position is taken off.
    /// </summary>
    public static Dictionary<string, float2> UiPoints { get; } = new();

    /// <summary>Where the window was last drawn (x, y, width, height in pixels; zero before the first draw).</summary>
    public float4 LastRect { get; private set; }

    public void Toggle() => Visible = !Visible;

    private float2? _moveTo;

    /// <summary>How far (pixels) the Brands tab's logo pane last reached below the window's body; 0 when it fits.</summary>
    public float LogoPaneOverflow { get; private set; }

    /// <summary>Moves the window's top-left corner to <paramref name="position"/> (pixels from the work area's) next frame.</summary>
    public void MoveTo(float2 position) => _moveTo = position;

    /// <summary>Switches to <paramref name="tab"/> on the next draw.</summary>
    public void RequestTab(WindowTab tab) => _requestedTab = tab;

    public void OnPlacementEnded(string status) => SetStatus(status, false);

    private void SetStatus(string status, bool isError)
    {
        _status = status;
        _statusIsError = isError;
    }

    /// <summary>The window's tag in its title strip, beside the title, as the game's own windows carry one.</summary>
    internal const string Signature = "MSC-INF";

    private static readonly string[] TabNames = ["BRANDS", "VESSEL", "SETTINGS"];

    /// <summary>The value column every slider reserves, so their tracks line up.</summary>
    private const string WidestValue = "00.00 m";

    /// <summary>
    /// Draws the window in the game's own console style (<see cref="ConsoleStyle"/> and <see cref="ConsoleWidgets"/>,
    /// the look of Settings, Transfer Planning and Resources): title strip, body, footer for the last message.
    /// The style's statics (layout, body) are shared with every console window, so the dialog is drawn only after
    /// this window has ended.
    /// </summary>
    public void Draw()
    {
        _browser?.Render(OnImported);
        // Place mode hides the window so the vessel is in full view; it comes back when placing ends.
        if (!_visible || _runtime.Placement.Active)
        {
            _dialog = Dialog.None;
            return;
        }

        // Sized in font heights (the game scales its interface). The console window keeps itself inside the game
        // window; it remembers its place for the session but, like the game's own windows, not across restarts.
        var viewport = ImGui.GetMainViewport();
        var workPos = viewport.WorkPos;
        var workSize = viewport.WorkSize;
        var em = ImGui.GetFontSize();
        var minimum = new float2(MathF.Min(24f * em, workSize.X), MathF.Min(26f * em, workSize.Y));
        ImGui.SetNextWindowSizeConstraints(minimum, workSize);
        if (_moveTo is { } moveTo)
            ImGui.SetNextWindowPos(workPos + moveTo, ImGuiCond.Always);
        else
            ImGui.SetNextWindowPos(workPos + workSize * 0.5f, ImGuiCond.FirstUseEver, new float2(0.5f, 0.5f));
        _moveTo = null;
        var open = _visible;
        var initial = new float2(MathF.Min(30f * em, workSize.X), MathF.Min(40f * em, workSize.Y * 0.85f));
        if (!ConsoleStyle.BeginWindow("influenced-main", "INFLUENCED", Signature, ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return; // it has already ended the window
        try
        {
            var layout = ConsoleStyle.CurrentLayout;
            LastRect = new float4(layout.WindowPos.X, layout.WindowPos.Y, layout.WindowSize.X, layout.WindowSize.Y);
            DrawBody();
            DrawFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open)
            _visible = false;
        DrawDialog(SelectedBrand());
    }

    private void DrawBody()
    {
        ConsoleStyle.BeginBody("influenced-body");
        ConsoleStyle.PushWidgetStyle();
        try
        {
            if (_requestedTab is { } requested)
                SwitchTab(requested);
            _requestedTab = null;
            var clicked = ConsoleWidgets.Segmented("influenced-tabs", TabNames, (int)_tab);
            if (clicked >= 0)
                SwitchTab((WindowTab)clicked);
            ConsoleWidgets.Rule();
            SectionGap();
            _contentBottomY = ImGui.GetCursorScreenPos().Y + ImGui.GetContentRegionAvail().Y;
            switch (_tab)
            {
                case WindowTab.Brands: DrawBrandsTab(); break;
                case WindowTab.Vessel: DrawVesselTab(); break;
                default: DrawSettingsTab(); break;
            }
        }
        finally
        {
            ConsoleStyle.PopWidgetStyle();
            ConsoleStyle.EndBody();
        }
    }

    /// <summary>The footer: an error with the warning mark, else the last result.</summary>
    private void DrawFooter()
    {
        ConsoleStyle.BeginFooter();
        var error = _statusIsError && _status.Length > 0 ? _status : _runtime.Layer.LastError;
        if (error.Length > 0)
            ConsoleStyle.FooterWarning(error);
        else if (_status.Length > 0)
            ConsoleStyle.FooterStatus(_status, pending: false);
        ConsoleStyle.EndFooter();
    }

    private void SwitchTab(WindowTab tab)
    {
        if (_tab == tab)
            return;
        _tab = tab;
        OnTabActivated(tab);
    }

    private void OnTabActivated(WindowTab tab)
    {
        if (tab == WindowTab.Vessel)
            SelectControlledVessel();
    }

    // ---- shared bits -----------------------------------------------------------------------------

    /// <summary>The selected brand: the remembered one, else the first brand there is (null when there are none).</summary>
    private Brand? SelectedBrand()
    {
        var store = _runtime.Brands;
        return store.Find(_runtime.Settings.CurrentBrand) ?? (store.Brands.Count > 0 ? store.Brands[0] : null);
    }

    /// <summary>Selects <paramref name="name"/> in every tab and remembers it.</summary>
    private void SelectBrand(string name)
    {
        if (string.Equals(_runtime.Settings.CurrentBrand, name, StringComparison.Ordinal))
            return;
        _runtime.Settings.CurrentBrand = name;
        _runtime.SaveSettings();
    }

    /// <summary>The "Brand" row every tab shows: one selection, shared and remembered.</summary>
    private void BrandRow(string id)
    {
        ConsoleWidgets.BeginRow("Brand");
        var brands = _runtime.Brands.Brands;
        var selected = SelectedBrand();
        if (ConsoleWidgets.BeginComboControl(id, selected?.Name ?? "Select a brand", pending: false))
        {
            if (ImGui.IsWindowAppearing())
            {
                ImGui.SetKeyboardFocusHere();
                _brandFilter.Clear();
            }
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputTextWithHint($"##{id}_filter", "filter..."u8, _brandFilter);
            var text = _brandFilter.ToString().Trim();
            for (var i = 0; i < brands.Count; i++)
            {
                var name = brands[i].Name;
                if (text.Length > 0 && !name.Contains(text, StringComparison.OrdinalIgnoreCase))
                    continue;
                var isSelected = ReferenceEquals(brands[i], selected);
                ImGui.PushID(i);
                if (ImGui.Selectable(name, isSelected))
                    SelectBrand(name);
                ImGui.PopID();
                if (isSelected) ImGui.SetItemDefaultFocus();
            }
            ConsoleWidgets.EndComboControl();
        }
        ConsoleWidgets.EndRow();
    }

    /// <summary>The kinds of button a row can hold, in the console style's colours.</summary>
    private enum ButtonKind
    {
        Plain,
        Primary,
        Danger,
    }

    /// <summary>
    /// One console button. <paramref name="key"/> names it in <see cref="UiPoints"/> (the harness clicks by it) and
    /// is its ImGui id; the label is shown in capitals, as the game's buttons are.
    /// </summary>
    private static bool Button(string key, string label, ButtonKind kind, float2 size)
    {
        var text = ButtonText(label).Text;
        var pressed = kind switch
        {
            ButtonKind.Primary => ConsoleWidgets.PrimaryButton(text, key, size),
            ButtonKind.Danger => ConsoleWidgets.DangerButton(text, key, size),
            _ => ConsoleWidgets.Button(text, key, size),
        };
        UiPoints[key] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        return pressed;
    }

    /// <summary>
    /// A row of equal-width buttons filling the line; returns the index clicked, or -1. Each label (without spaces
    /// or dots) is also its key in <see cref="UiPoints"/>.
    /// </summary>
    private static int ButtonRow(string id, ReadOnlySpan<string> labels, int dangerIndex = -1, bool enabled = true,
        int alwaysEnabledIndex = -1, int primaryIndex = -1)
    {
        var clicked = -1;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ConsoleStyle.ContentAvailWidth() - spacing * (labels.Length - 1)) / labels.Length;
        var size = new float2(MathF.Max(1f, width), ConsoleWidgets.ButtonHeight);
        ImGui.PushID(id);
        for (var i = 0; i < labels.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, spacing);
            var disabled = !enabled && i != alwaysEnabledIndex;
            if (disabled) ImGui.BeginDisabled();
            var kind = i == dangerIndex ? ButtonKind.Danger : i == primaryIndex ? ButtonKind.Primary : ButtonKind.Plain;
            var (key, text) = ButtonText(labels[i]);
            if (Button(key, text, kind, size))
                clicked = i;
            if (disabled) ImGui.EndDisabled();
        }
        ImGui.PopID();
        return clicked;
    }

    private static readonly Dictionary<string, (string Key, string Text)> ButtonTexts = new(StringComparer.Ordinal);

    /// <summary>
    /// A button label's <see cref="UiPoints"/> key (no spaces or dots) and its text in capitals, made once per label:
    /// the window is drawn every frame and allocates nothing while it shows (see docs/overview.md, "Allocations").
    /// </summary>
    private static (string Key, string Text) ButtonText(string label)
    {
        if (!ButtonTexts.TryGetValue(label, out var texts))
        {
            texts = (label.Replace(" ", "").Replace(".", ""), label.Trim().ToUpperInvariant());
            ButtonTexts[label] = texts;
        }
        return texts;
    }

    /// <summary>
    /// The breathing room between sections (under the tabs, above each region header, between a header's rows and
    /// a list): the console style's content padding, so it scales with the interface.
    /// </summary>
    private static void SectionGap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));

    /// <summary>
    /// A slider's value text ("1.20 m") written into <paramref name="buffer"/>; returns its length. TryFormat, not an
    /// interpolated <c>TryWrite</c>: with a format (<c>{x:0.00}</c>) the interpolation allocates 24 bytes a call.
    /// </summary>
    private static int ValueText(Span<char> buffer, double value, string format, string unit)
    {
        if (!value.TryFormat(buffer, out var length, format, CultureInfo.InvariantCulture)
            || length + unit.Length > buffer.Length)
            return 0;
        unit.CopyTo(buffer[length..]);
        return length + unit.Length;
    }

    /// <summary>A region header "Title (count)", formatted on the stack.</summary>
    private static void CountedHeader(string title, int count)
    {
        Span<char> text = stackalloc char[96];
        ConsoleWidgets.RegionHeader(text.TryWrite($"{title} ({count})", out var length) ? text[..length] : title);
    }

    /// <summary>A combo of the branding amounts in a console row's control column.</summary>
    private static bool LevelCombo(string id, ref int level)
    {
        var changed = false;
        if (!ConsoleWidgets.BeginComboControl(id, LevelNames[Math.Clamp(level, 0, LevelNames.Length - 1)], pending: false))
            return false;
        for (var i = 0; i < LevelNames.Length; i++)
        {
            if (ImGui.Selectable(LevelNames[i], i == level))
            {
                level = i;
                changed = true;
            }
            if (i == level) ImGui.SetItemDefaultFocus();
        }
        ConsoleWidgets.EndComboControl();
        return changed;
    }

    /// <summary>Height left in the window's body for a pane that fills it.</summary>
    private float RemainingHeight(float minimum)
        => Math.Max(minimum, _contentBottomY - ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y);
}
