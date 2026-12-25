using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Options
{
    private sealed record Settings(int Duration = 250, int Transparency = 50);
    private static string FilePath => Path.Combine(KSA.Constants.DocumentsFolderPath, "foldpaw", "settings.json");
    private static bool _open, _dirty;
    private static string? _error;
    internal static int Duration = 250, Transparency = 50;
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
            }
        }
        catch (Exception e) { Console.WriteLine($"[foldpaw] Cannot read settings: {e.Message}"); }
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
            ImGui.Text("Left-click to place. Drag up to stand it up."u8);
            ImGui.Text("Right-click for a solid or dashed rim."u8);
            ImGui.Text("G    Adjust a gate    Switch    Other end"u8);
            ImGui.Text("Move X / Y along the gate’s own axes."u8);
            ImGui.TextDisabled("Drag vertically. Angles snap every 90°."u8);
            ImGui.Spacing();
            if (ImGui.Button("Restore defaults"u8))
            {
                (Duration, Transparency) = (250, 50);
                _dirty = true;
            }
            Defaults = Center();
            if (_dirty && !ImGui.IsAnyItemActive())
            {
                _dirty = false;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    File.WriteAllText(FilePath, JsonSerializer.Serialize(new Settings(Duration, Transparency)));
                    _error = null;
                }
                catch (Exception e) { _error = e.Message; }
            }
            if (_error != null) ImGui.Text($"Could not save settings: {_error}");
        }
        finally { ImGui.End(); }

        static float2 Center() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - ImGui.GetMainViewport().Pos;
    }
}
