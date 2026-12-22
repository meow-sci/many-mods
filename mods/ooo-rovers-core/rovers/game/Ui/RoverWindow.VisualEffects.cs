using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class RoverWindow
{
    private static void DrawVisualEffects()
    {
        var options = RoverDust.Settings;
        bool enabled = options.Enabled, haze = options.Haze;
        float amount = options.Amount, size = options.Size, kick = options.Kick, lifetime = options.Lifetime, opacity = options.Opacity;
        bool changed = false, save = false;
        if (ImGui.Checkbox("Enable wheel dust"u8, ref enabled)) { changed = save = true; }
        ImGui.SetItemTooltip("Dust from slipping wheels. Amount 0 is off."u8);
        if (!GameSettings.Current.Graphics.Particles) ConsoleUi.Warning("Game graphics particles are disabled.");
        ImGui.BeginDisabled(!enabled);
        if (ImGui.Checkbox("Fine dust"u8, ref haze)) { changed = save = true; }
        ImGui.SetItemTooltip("Airless grains follow ballistic paths. Fine dust hangs briefly in an atmosphere."u8);
        changed |= EffectSlider("Amount"u8, "##wheel-dust-amount"u8, ref amount, 0f, 2f, ref save);
        changed |= EffectSlider("Grain / wisp size"u8, "##wheel-dust-size"u8, ref size, .5f, 1.75f, ref save);
        changed |= EffectSlider("Ejection speed"u8, "##wheel-dust-speed"u8, ref kick, .5f, 2f, ref save);
        changed |= EffectSlider("Persistence"u8, "##wheel-dust-life"u8, ref lifetime, .5f, 1.5f, ref save);
        changed |= EffectSlider("Haze density"u8, "##wheel-dust-opacity"u8, ref opacity, .2f, 2f, ref save);
        ImGui.EndDisabled();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reset visual settings", ConsoleUi.FullWidth, id: "ooo-rovers-core-reset-dust"))
        { RoverDust.Set(new DustSettings(Enabled: enabled), persist: true); return; }
        if (changed || save) RoverDust.Set(new DustSettings(enabled, amount, size, kick, lifetime, opacity, haze), save);
    }

    private static bool EffectSlider(global::System.ReadOnlySpan<byte> label, global::System.ReadOnlySpan<byte> id,
        ref float value, float min, float max, ref bool save)
    {
        float width = ConsoleUi.FullWidth;
        float labelWidth = ImGui.CalcTextSize(label).X;
        float column = MathF.Max(width * .45f, ImGui.CalcTextSize("Grain / wisp size"u8).X + ImGui.GetStyle().ItemSpacing.X);
        bool twoColumns = width - column >= ImGui.GetTextLineHeight() * 5;
        if (twoColumns) ImGui.AlignTextToFramePadding();
        ImGui.Text(label);
        if (twoColumns) ImGui.SameLine(0, column - labelWidth);
        ImGui.SetNextItemWidth(ConsoleUi.FullWidth);
        bool changed = ImGui.SliderFloat(id, ref value, min, max, "%.2fx"u8);
        save |= ImGui.IsItemDeactivatedAfterEdit();
        return changed;
    }
}
