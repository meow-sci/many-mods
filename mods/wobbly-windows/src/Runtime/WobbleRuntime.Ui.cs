using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace WobblyWindows.Runtime;

internal unsafe sealed partial class WobbleRuntime
{
    /// <summary>The settings window's ImGui id: its ImGui name is "##" + this (what <c>wobble.window</c> finds).</summary>
    internal const string SettingsWindowId = "WobblyWindows.Settings";
    private const string Signature = "MSC-WOB";
    private static readonly string[] TabNames = ["WOBBLE", "WINDOWS", "DIAGNOSTICS"];
    private static readonly string[] PresetNames = ["SUBTLE", "CLASSIC", "PLAYFUL"];
    // Strength, responsiveness (Hz) and settling of each preset, in PresetNames order.
    private static readonly (float Strength, float Frequency, float Damping)[] Presets =
        [(0.55f, 4, 0.7f), (1, 3.2f, 0.48f), (1.5f, 2.7f, 0.36f)];

    private bool _settingsVisible, _identityOutput;
    private int _settingsTab;
    private string? _saveError;
    private DateTime _saveAt = DateTime.MaxValue;

    // The settings window's controls as last drawn (ImGui coordinates), for the harness's ui.pointer; and how many
    // frames the console shell was drawn since the window last opened.
    private readonly Dictionary<string, Vector4> _settingsItems = new(StringComparer.Ordinal);
    private long _settingsFrames;

    /// <summary>
    /// The entries of Mods &gt; Wobbly Windows, drawn by shared/ModsMenu inside StarMap's Mods menu (which also
    /// keeps an auto-hiding menu bar in use while the menu is open).
    /// </summary>
    public void DrawMenuEntries()
    {
        if (_disposed) return;
        bool mainBar = IsMainMenuBar(); // Camera windows' menu bars call this too; only the main bar is recorded.
        if (ImGui.MenuItem("Enabled"u8, default, _settings.Enabled))
        { _settings.Enabled = !_settings.Enabled; Changed(); }
        if (mainBar) _menuEnabledItem = ItemRect();
        if (ImGui.MenuItem("Settings"u8, default, _settingsVisible)) _settingsVisible = !_settingsVisible;
        if (mainBar) _menuSettingsItem = ItemRect();
    }

    public void DrawUi()
    {
        if (_disposed) return;
        if (DateTime.UtcNow >= _saveAt) SaveSettings();
        if (_settingsVisible) DrawSettings();
        else _settingsFrames = 0;
        ApplyAgentPlacement();
    }

    /// <summary>
    /// The settings window, in the game's console style (<see cref="ConsoleStyle"/> shell with the MSC-WOB signature,
    /// <see cref="ConsoleWidgets"/> inside), as the other meow sci mods draw theirs: a WOBBLE / WINDOWS / DIAGNOSTICS
    /// tab strip over a scrolling body, and save or fault messages in the footer.
    /// </summary>
    private void DrawSettings()
    {
        var viewport = ImGui.GetMainViewport();
        var workSize = viewport.WorkSize;
        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowPos(viewport.WorkPos + new float2(workSize.X * 0.5f, workSize.Y * 0.15f),
            ImGuiCond.FirstUseEver, new float2(0.5f, 0f));
        bool open = _settingsVisible;
        var initial = new float2(MathF.Min(28f * em, workSize.X), MathF.Min(21.5f * em, workSize.Y));
        // NoScrollbar: only the body scrolls (FooterWarning's footer-high Dummy would give the shell a scrollbar).
        if (!ConsoleStyle.BeginWindow(SettingsWindowId, "WOBBLY WINDOWS", Signature, ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (!open) _settingsVisible = false;
            return; // it has already ended the window
        }
        try
        {
            _settingsFrames++;
            _settingsItems.Clear(); // only what this frame draws (the open tab) is clickable
            // The shell's close X: the square at the right end of the title strip (ConsoleStyle draws it there).
            var layout = ConsoleStyle.CurrentLayout;
            float closeSize = ConsoleStyle.CloseButtonSizePx;
            float closeX = layout.TitlebarPos.X + layout.TitlebarSize.X - ConsoleStyle.TitlebarHorizontalPaddingPx - closeSize;
            float closeY = layout.TitlebarPos.Y + (layout.TitlebarSize.Y - closeSize) * 0.5f;
            _settingsItems["close"] = new Vector4(closeX, closeY, closeX + closeSize, closeY + closeSize);
            ConsoleStyle.BeginBody("wobbly-windows-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                int clicked = Strip("tab", "wobbly-windows-tabs", TabNames, _settingsTab);
                if (clicked >= 0) _settingsTab = clicked;
                Gap();
                switch (_settingsTab)
                {
                    case 1: DrawWindowsTab(); break;
                    case 2: DrawDiagnosticsTab(); break;
                    default: DrawWobbleTab(); break;
                }
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            if (_fault != null) ConsoleStyle.FooterWarning("Wobble stopped: see Diagnostics");
            else if (_saveError != null) ConsoleStyle.FooterWarning(_saveError);
            else if (_saveAt != DateTime.MaxValue) ConsoleStyle.FooterStatus("Saving...", pending: true);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) _settingsVisible = false;
    }

    private void DrawWobbleTab()
    {
        ConsoleWidgets.BeginRow("Wobble");
        bool enabled = _settings.Enabled;
        if (ConsoleWidgets.Checkbox("wobbly-windows-enabled", ref enabled, pending: false))
        { _settings.Enabled = enabled; Changed(); }
        Track("enabled");
        ConsoleWidgets.ItemTooltip("Turn the effect off for reduced motion (Mods > Wobbly Windows > Enabled does the same).");
        ConsoleWidgets.EndRow();
        Hint("Mouse hitboxes stay where the window really is. Let the wobble settle before aiming at a control.");

        Section("Feel");
        int picked = Strip("preset", "wobbly-windows-presets", PresetNames, ActivePreset());
        if (picked >= 0) Preset(Presets[picked].Strength, Presets[picked].Frequency, Presets[picked].Damping);
        ConsoleWidgets.ItemTooltip("Start from a preset, then fine-tune below.");
        Gap();

        Span<char> value = stackalloc char[16];
        float strength = _settings.Strength, frequency = _settings.Frequency, damping = _settings.Damping;
        ConsoleWidgets.BeginRow("Strength");
        bool changed = ConsoleWidgets.SliderFloat("wobbly-windows-strength", ref strength, 0, 2,
            Format(value, strength, "F2", ""), "6.0 Hz", pending: false);
        ConsoleWidgets.ItemTooltip("How far the window bends. 0 keeps it rigid.");
        ConsoleWidgets.EndRow();
        ConsoleWidgets.BeginRow("Responsiveness");
        changed |= ConsoleWidgets.SliderFloat("wobbly-windows-frequency", ref frequency, 2, 6,
            Format(value, frequency, "F1", " Hz"), "6.0 Hz", pending: false);
        ConsoleWidgets.ItemTooltip("How quickly the corners follow the mouse.");
        ConsoleWidgets.EndRow();
        ConsoleWidgets.BeginRow("Settling");
        changed |= ConsoleWidgets.SliderFloat("wobbly-windows-damping", ref damping, 0.25f, 1,
            Format(value, damping, "F2", ""), "6.0 Hz", pending: false);
        ConsoleWidgets.ItemTooltip("Higher values settle faster with less oscillation.");
        ConsoleWidgets.EndRow();
        if (changed) { _settings.Strength = strength; _settings.Frequency = frequency; _settings.Damping = damping; Changed(); }

        Gap();
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (ConsoleWidgets.Button("Reset Preferences", "wobbly-windows-reset", size))
        { _settings = new(); _identityOutput = false; Changed(); }
        Track("reset");
        ConsoleWidgets.ItemTooltip("Back to the Playful preset, every window included.");
    }

    private void DrawWindowsTab()
    {
        Hint("Turn a window OFF to keep it still. Docked windows, popups, custom-rendered panels and windows at the screen edge never wobble.");
        Section("Open Windows");
        Span<char> id = stackalloc char[40];
        bool any = false;
        foreach (WindowState state in _windows.Values)
        {
            bool excluded = _settings.ExcludedWindows.Contains(state.Id);
            if (!state.Eligible && !excluded) continue;
            any = true;
            ConsoleWidgets.BeginRow(state.Label);
            bool allowed = !excluded;
            "wobbly-windows-ex-".CopyTo(id);
            state.Id.TryFormat(id[18..], out int written);
            if (ConsoleWidgets.Checkbox(id[..(18 + written)], ref allowed, pending: false))
            {
                if (allowed) _settings.ExcludedWindows.Remove(state.Id); else _settings.ExcludedWindows.Add(state.Id);
                Changed();
            }
            ConsoleWidgets.EndRow();
        }
        if (!any) Hint("No window can wobble right now. Open one and it shows here.");
    }

    private void DrawDiagnosticsTab()
    {
        Span<char> value = stackalloc char[32];
        if (_fault != null)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.Danger);
            ImGui.TextWrapped(_fault);
            ImGui.PopStyleColor();
            Gap();
        }
        ConsoleWidgets.Readout("Reference game build", Compatibility.ReferenceGameBuild);
        ConsoleWidgets.Readout("Status", _frameStatus);
        ConsoleWidgets.Readout("Active windows", Format(value, _activeCount, "D", ""));
        ConsoleWidgets.Readout("Output vertices", Format(value, _outputVertices, "D", ""));
        ConsoleWidgets.Readout("CPU processing", Format(value, _processingMs, "F3", " ms"));
        Section("Checks");
        ConsoleWidgets.BeginRow("Identity Output");
        ConsoleWidgets.Checkbox("wobbly-windows-identity", ref _identityOutput, pending: false);
        Track("identity");
        ConsoleWidgets.ItemTooltip("Substitutes identical copies of supported draw lists to check integration without distortion. Not saved.");
        ConsoleWidgets.EndRow();
    }

    /// <summary>The preset the current feel matches, or -1 when it has been fine-tuned.</summary>
    private int ActivePreset()
    {
        for (int i = 0; i < Presets.Length; ++i)
            if (MathF.Abs(_settings.Strength - Presets[i].Strength) < 0.005f
                && MathF.Abs(_settings.Frequency - Presets[i].Frequency) < 0.005f
                && MathF.Abs(_settings.Damping - Presets[i].Damping) < 0.005f)
                return i;
        return -1;
    }

    /// <summary>A <see cref="ConsoleWidgets.Segmented"/> strip, recording each segment's rectangle as
    /// "<paramref name="key"/><i>index</i>" for the harness.</summary>
    private int Strip(string key, string id, string[] segments, int active)
    {
        float2 min = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth(), height = ConsoleStyle.FrameHeightPx, each = width / segments.Length;
        int clicked = ConsoleWidgets.Segmented(id, segments, active);
        for (int i = 0; i < segments.Length; ++i)
            _settingsItems[SegmentKeys(key)[i]] = new Vector4(min.X + each * i, min.Y, min.X + each * (i + 1), min.Y + height);
        return clicked;
    }

    private static readonly string[] TabKeys = ["tab0", "tab1", "tab2"], PresetKeys = ["preset0", "preset1", "preset2"];
    private static string[] SegmentKeys(string key) => key == "tab" ? TabKeys : PresetKeys;

    private void Track(string key) => _settingsItems[key] = ItemRect();

    private static ReadOnlySpan<char> Format<T>(Span<char> buffer, T number, string format, string unit)
        where T : ISpanFormattable
    {
        if (!number.TryFormat(buffer, out int written, format, null)) return "-";
        if (written + unit.Length > buffer.Length) return buffer[..written];
        unit.CopyTo(buffer[written..]);
        return buffer[..(written + unit.Length)];
    }

    private static void Hint(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    private static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));

    /// <summary>A region header with the console style's content padding above and below it.</summary>
    private static void Section(string title)
    {
        Gap();
        ConsoleWidgets.RegionHeader(title);
        Gap();
    }

    private void Preset(float strength, float frequency, float damping)
    { _settings.Strength = strength; _settings.Frequency = frequency; _settings.Damping = damping; Changed(); }
    private void Changed() { _settings.Normalize(); _saveAt = DateTime.UtcNow.AddMilliseconds(500); }
    public void SaveSettings()
    {
        _saveAt = DateTime.MaxValue;
        try { _settings.Save(_settingsPath); _saveError = null; }
        catch (Exception error) { _saveError = "Could not save settings: " + error.Message; Log(_saveError); }
    }
}
