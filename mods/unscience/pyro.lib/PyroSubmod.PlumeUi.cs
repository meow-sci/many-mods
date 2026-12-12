using System;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PyroLib;

/// <summary>Per-plume panels: on/off, cycle, template, throttle, offsets, nozzle physics and look overrides.</summary>
public sealed partial class PyroSubmod
{
    private readonly ConsoleFilterCombo _plumeTemplatePicker = new("pyro-plume-template");

    private void RenderPlumeSection(PlumeEntry plume, ref PlumeEntry? toRemove)
    {
        plume.TemplateId = PlumeTemplates.NormalizeId(plume.TemplateId);
        string state = plume.EffectiveEnabled ? "on" : "off";
        if (plume.Cycle.Running) state += ", repeating";
        if (!ConsoleUi.Fold($"Plume {plume.Id}", "pyro-plume", defaultOpen: true, $"{plume.Vehicle.Id} / {plume.Part.Id}, {state}")) return;

        bool enabled = plume.Enabled;
        if (ConsoleUi.CheckboxRow("On", "pyro-on", ref enabled)) SetEnabled(plume, enabled);
        ConsoleUi.PercentRow("Throttle", "pyro-throttle", ref plume.Throttle);
        var templates = PlumeTemplates.GetTemplateIds();
        if (_plumeTemplatePicker.Row("Template", templates, Array.IndexOf(templates, plume.TemplateId), out int template, plume.TemplateId))
            SetTemplate(plume, templates[template]);

        ConsoleUi.Gap();
        RenderOffsets("pyro-plume", ref plume.Position, ref plume.Rotation);

        ConsoleUi.Gap();
        RenderCycle(plume);

        ConsoleUi.Gap();
        if (ConsoleUi.Fold("Nozzle", "pyro-nozzle", first: true)) RenderNozzleFields(plume.Nozzle);
        ConsoleUi.Gap();
        if (ConsoleUi.Fold("Look", "pyro-look", first: true)) RenderLookFields(plume);
        ConsoleUi.Message(plume.LastError, true);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("SAVE AS PRESET...", width, id: "pyro-save")) AskSavePreset(plume);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REMOVE", width, ConsoleButton.Danger, "pyro-remove")) toRemove = plume;
    }

    private static void RenderCycle(PlumeEntry plume)
    {
        bool running = plume.Cycle.Running;
        if (ConsoleUi.CheckboxRow("Repeat on and off", "pyro-cycle", ref running,
                "Runs on game time, starting with on. Not saved in presets."))
        {
            if (running) { plume.Enabled = true; plume.Cycle.Restart(Universe.GetElapsedSeconds()); }
            else plume.Cycle.Stop();
        }
        bool changed = ConsoleUi.DragRow("On for", "pyro-cycle-on", ref plume.Cycle.OnSeconds, .05f, 3600f, .05f, 2, " s");
        changed |= ConsoleUi.DragRow("Off for", "pyro-cycle-off", ref plume.Cycle.OffSeconds, .05f, 3600f, .05f, 2, " s");
        if (changed && plume.Cycle.Running) plume.Cycle.Restart(Universe.GetElapsedSeconds());
        if (!plume.Cycle.Running) return;
        ConsoleUi.Readout(plume.Cycle.IsOn ? "Turns off in" : "Turns on in", ConsoleUi.Number(plume.Cycle.RemainingSeconds, 1, " s"));
        if (ConsoleUi.Button("RESTART CYCLE", ConsoleUi.ButtonColumn(2), id: "pyro-cycle-restart")) plume.Cycle.Restart(Universe.GetElapsedSeconds());
    }

    private static void RenderNozzleFields(NozzleSettings n)
    {
        ConsoleUi.DragRow("Exit radius", "pyro-exit", ref n.ExitRadius, 0.01f, 20f, 0.005f, 3, " m");
        ConsoleUi.DragRow("Throat radius", "pyro-throat", ref n.ThroatRadius, 0.001f, 20f, 0.002f, 3, " m");
        ConsoleUi.DragRow("Chamber pressure", "pyro-pressure", ref n.ChamberPressureBar, 0.1f, 500f, 0.5f, 1, " bar");
        ConsoleUi.DragRow("Chamber temperature", "pyro-temperature", ref n.ChamberTemperatureK, 100f, 6000f, 10f, 0, " K");
        ConsoleUi.DragRow("Heat capacity ratio", "pyro-gamma", ref n.Gamma, 1.05f, 1.67f, 0.005f, 3, tip: "Gamma of the exhaust gas.");
        ConsoleUi.DragRow("Gas constant", "pyro-gas", ref n.GasConstant, 50f, 4200f, 1f, 0, " J/kgK");
    }

    private static void RenderLookFields(PlumeEntry plume)
    {
        if (!PlumeEmitter.PerPlumeLookAvailable)
        {
            ConsoleUi.Hint("This game build does not allow a look per plume.");
            return;
        }
        ConsoleUi.DragRow("Density", "pyro-density", ref plume.AbsorptionDensityScale, 0f, 20f, 0.01f, 2, " x");
        ConsoleUi.DragRow("Refraction", "pyro-refraction", ref plume.RefractionIntensity, 0f, 10f, 0.01f, 2, " x");
        ConsoleUi.Hint("Colours, brightness and noise belong to the template.");
    }
}
