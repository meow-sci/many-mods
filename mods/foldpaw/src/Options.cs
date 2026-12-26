using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Options
{
    private sealed record Settings(int Duration = 250, int Transparency = 50,
        float HudX = 0.012f, float HudY = .48f, float HudScale = 1, bool Perpendicular = false);
    private static string FilePath => Path.Combine(KSA.Constants.DocumentsFolderPath, "foldpaw", "settings.json");
    private static bool _open, _dirty;
    private static string? _error;
    internal static int Duration = 250, Transparency = 50;
    internal static float HudX = .012f, HudY = .48f, HudScale = 1;
    internal static bool Perpendicular { get; private set; }
    internal static bool Open => _open;
    internal static float2 TimeSlider, AlphaSlider, Defaults;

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
            }
        }
        catch (Exception e) { Console.WriteLine($"[foldpaw] Cannot read settings: {e.Message}"); }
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
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Settings(
                Duration, Transparency, HudX, HudY, HudScale, Perpendicular)));
            _error = null;
        }
        catch (Exception e) { _error = e.Message; }
    }

    internal static void Draw()
    {
        if (!_open) return;
        float em = ImGui.GetFontSize();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(em));
        bool shown = ImGui.Begin("Foldpaw"u8, ref _open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoDocking);
        ImGui.PopStyleVar();
        try
        {
            if (!shown) return;
            ImGui.SeparatorText("Portals"u8);
            ImGui.Text("Opening and closing time"u8);
            ImGui.SetNextItemWidth(22 * em);
            _dirty |= ImGui.SliderInt("##duration"u8, ref Duration, 100, 1000, "%d ms"u8, ImGuiSliderFlags.AlwaysClamp);
            TimeSlider = Center() + new float2(11 * em - 5, 0);
            ImGui.Text("Radial menu transparency"u8);
            ImGui.SetNextItemWidth(22 * em);
            _dirty |= ImGui.SliderInt("##alpha"u8, ref Transparency, 0, 100, "%d%%"u8, ImGuiSliderFlags.AlwaysClamp);
            AlphaSlider = Center() - new float2(11 * em - 5, 0);
            ImGui.Spacing();
            ImGui.SeparatorText("EVA controls"u8);
            ImGui.Text("P    Equip or stow     O    Clear your gates"u8);
            ImGui.Text("Left-click to place. Drag to pivot."u8);
            ImGui.Text("Right-click for a solid or dashed rim."u8);
            ImGui.Text("V    Parallel / perpendicular to surface"u8);
            ImGui.Text("G    Open / close editor    Esc    Undo drag"u8);
            ImGui.Text("Move X / Y along the gate’s own axes."u8);
            ImGui.TextDisabled("Drag vertically. Angles snap every 90°."u8);
            ImGui.Spacing();
            if (ImGui.Button("Restore defaults"u8))
            {
                (Duration, Transparency) = (250, 50);
                var defaults = new Settings();
                (HudX, HudY, HudScale) = (defaults.HudX, defaults.HudY, defaults.HudScale);
                Perpendicular = false;
                _dirty = true;
            }
            Defaults = Center();
            if (_dirty && !ImGui.IsAnyItemActive()) Save();
            if (_error != null) ImGui.Text($"Could not save settings: {_error}");
        }
        finally { ImGui.End(); }

        static float2 Center() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - ImGui.GetMainViewport().Pos;
    }
}
