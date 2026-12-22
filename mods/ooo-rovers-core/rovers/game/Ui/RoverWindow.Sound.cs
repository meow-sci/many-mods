using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class RoverWindow
{
    private static void DrawSound()
    {
        SoundSettings options = RoverSound.Settings;
        bool enabled = options.Enabled, changed = false, save = false;
        float motors = options.Motors, impacts = options.Impacts, airless = options.Airless;
        ConsoleUi.Section("Rover sounds", first: true);
        if (RoverSound.FaultText != null) ImGui.TextWrapped("Rover sounds stopped after an error, which the log explains. Restart the game to try again."u8);
        if (ImGui.Checkbox("Enable rover sounds"u8, ref enabled)) changed = save = true;
        ImGui.SetItemTooltip("Motors, wheel hits, chassis crunches and scraping. The game's effects volume applies too."u8);
        ImGui.BeginDisabled(!enabled);
        changed |= EffectSlider("Motors"u8, "##rover-sound-motors"u8, ref motors, 0f, 1.5f, ref save);
        changed |= EffectSlider("Hits and scrapes"u8, "##rover-sound-impacts"u8, ref impacts, 0f, 1.5f, ref save);
        changed |= EffectSlider("Without air"u8, "##rover-sound-airless"u8, ref airless, 0f, 1f, ref save);
        ImGui.SetItemTooltip("How clearly you hear rovers on worlds without air. 0 is a faint rumble through the frame, 1 is as clear as on Earth."u8);
        ImGui.EndDisabled();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reset sound settings", ConsoleUi.FullWidth, id: "ooo-rovers-core-reset-sound"))
        { RoverSound.Set(new SoundSettings(Enabled: enabled), persist: true); return; }
        if (changed || save) RoverSound.Set(new SoundSettings(enabled, motors, impacts, airless), save);
    }
}
