using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Stargato;

internal static class Options
{
    private sealed record Settings(int Duration = 250, int Transparency = 50,
        float HudX = 0.012f, float HudY = .48f, float HudScale = 1, bool Perpendicular = false, bool AlternateViews = false);
    private static string FilePath => Path.Combine(KSA.Constants.DocumentsFolderPath, "stargato", "settings.json");
    private static bool _open, _dirty;
    private static string? _error;
    internal static int Duration = 250, Transparency = 50;
    internal static float HudX = .012f, HudY = .48f, HudScale = 1;
    internal static bool Perpendicular { get; private set; }
    internal static bool AlternateViews;
    internal static bool Open => _open;
    internal static float2 EnableSwitch, TimeSlider, AlphaSlider, AlternateSwitch, Defaults;

    internal static void Toggle() => _open = !_open;

    internal static void Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is { } s)
            {
                Duration = Math.Clamp(s.Duration, 100, 1000);
                Transparency = Math.Clamp(s.Transparency, 0, 100);
                HudX = Math.Clamp(s.HudX, 0, 1);
                HudY = Math.Clamp(s.HudY, 0, 1);
                HudScale = Math.Clamp(s.HudScale, .6f, 1.8f);
                Perpendicular = s.Perpendicular;
                AlternateViews = s.AlternateViews;
            }
        }
        catch (Exception e) { Console.WriteLine($"[stargato] Cannot read settings: {e.Message}"); }
    }

    internal static void ToggleMode()
    {
        Perpendicular = !Perpendicular;
        Save();
    }

    internal static void Save()
    {
        _dirty = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllBytes(FilePath, JsonSerializer.SerializeToUtf8Bytes(new Settings(
                Duration, Transparency, HudX, HudY, HudScale, Perpendicular, AlternateViews)));
            _error = null;
        }
        catch (Exception e) { _error = e.Message; }
    }

    internal static void Draw()
    {
        if (!_open) return;
        using var zone = Performance.Measure(Performance.Cpu.Settings);
        var viewport = ImGui.GetMainViewport();
        float em = ImGui.GetFontSize();
        var room = viewport.WorkSize;
        ImGui.SetNextWindowPos(viewport.WorkPos + room * new float2(.6f, .5f),
            ImGuiCond.FirstUseEver, new float2(.5f));
        ImGui.SetNextWindowSizeConstraints(new float2(Math.Min(24 * em, room.X), Math.Min(12 * em, room.Y)), room);
        if (!ConsoleStyle.BeginWindow("stargato-settings", "STARGATO", "MSC-STG", ref _open,
                new float2(26 * em, 23.5f * em), ImGuiWindowFlags.NoScrollbar |
                ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoDocking)) return;
        try
        {
            bool available = Mod.Enabled || Mod.CanEquip;
            ConsoleStyle.BeginBody("stargato-body");
            ConsoleStyle.PushWidgetStyle();
            try { DrawBody(available); }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }

            ConsoleStyle.BeginFooter();
            try
            {
                if (_error != null) ConsoleStyle.FooterWarning("Could not save settings");
                else if (!available) ConsoleStyle.FooterStatus("Requires EVA in flight view", pending: false);
                ConsoleStyle.FooterRightAlign(ConsoleWidgets.ButtonWidth("Restore defaults"));
                if (ConsoleWidgets.Button("Restore defaults"))
                {
                    var defaults = new Settings();
                    (Duration, Transparency) = (defaults.Duration, defaults.Transparency);
                    (HudX, HudY, HudScale) = (defaults.HudX, defaults.HudY, defaults.HudScale);
                    Perpendicular = defaults.Perpendicular;
                    AlternateViews = defaults.AlternateViews;
                    _dirty = true;
                }
                Defaults = Center();
            }
            finally { ConsoleStyle.EndFooter(); }
            if (_dirty && !ImGui.IsAnyItemActive()) Save();
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    private static void DrawBody(bool available)
    {
        // Sample the actual hand binding. P, stowing and changing vehicles all
        // update this switch without storing an independent settings flag.
        bool enabled = Mod.Enabled;
        ConsoleStyle.PushDisabled(!available);
        try
        {
            ConsoleWidgets.BeginRow("Enabled  [P]");
            if (ConsoleWidgets.Checkbox("stargato-enabled", ref enabled, pending: false)) Mod.ToggleEquip();
            EnableSwitch = Center();
            ConsoleWidgets.EndRow();
        }
        finally { ConsoleStyle.PopDisabled(); }

        // KSA's console widgets consume UTF-16 spans immediately. Both bounded
        // values and their units fit in one scratch buffer, even during drags.
        Span<char> value = stackalloc char[16];
        Section("Portals");
        ConsoleWidgets.BeginRow("Open / close time");
        value.TryWrite($"{Duration} ms", out int length);
        _dirty |= ConsoleWidgets.SliderInt("duration", ref Duration, 100, 1000, value[..length], "1000 ms", pending: false);
        TimeSlider = Center();
        ConsoleWidgets.EndRow();
        ConsoleWidgets.BeginRow("Menu transparency");
        value.TryWrite($"{Transparency}%", out length);
        _dirty |= ConsoleWidgets.SliderInt("alpha", ref Transparency, 0, 100, value[..length], "100%", pending: false);
        AlphaSlider = Center();
        ConsoleWidgets.EndRow();

        ConsoleWidgets.BeginRow("Alternate views at rest");
        _dirty |= ConsoleWidgets.Checkbox("stargato-alternate", ref AlternateViews, pending: false);
        AlternateSwitch = Center();
        ImGui.SetItemTooltip("While the camera is still, refresh each portal view every other frame. Motion inside a portal may appear one frame late."u8);
        ConsoleWidgets.EndRow();

        Section("EVA controls");
        ConsoleWidgets.Readout("Place / pivot", "Left click / drag");
        ConsoleWidgets.Readout("Swap solid / dashed", "Right click");
        ConsoleWidgets.Readout("Parallel / perpendicular", "V");
        ConsoleWidgets.Readout("Open / close editor", "G");
        ConsoleWidgets.Readout("Cancel gizmo drag", "Esc");
        ConsoleWidgets.Readout("Clear your gates", "O");
        if (_error != null) ImGui.TextWrapped(_error);
    }

    private static void Section(string title)
    {
        ImGui.Dummy(new float2(0, ConsoleStyle.ContentPaddingPx));
        ConsoleWidgets.RegionHeader(title);
        ImGui.Spacing();
    }

    private static float2 Center() =>
        (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - ImGui.GetMainViewport().Pos;
}
