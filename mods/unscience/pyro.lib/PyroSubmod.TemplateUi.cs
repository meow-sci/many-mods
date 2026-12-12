using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PyroLib;

/// <summary>
/// Shared exhaust-template editor: the same knobs as the game's hidden "Volumetric Exhausts" debug window
/// (View, Show Exhaust Debug). Edits apply to every plume AND every real engine using that template.
/// </summary>
public sealed partial class PyroSubmod
{
    private int _editorTemplateIndex;
    private readonly ConsoleFilterCombo _editorPicker = new("pyro-editor");

    private void RenderTemplateEditor()
    {
        ConsoleUi.Warning("Changes every plume and every real engine that uses the template, until the game restarts.");
        ConsoleUi.Gap();
        var templates = PlumeTemplates.GetTemplateIds();
        if (_editorTemplateIndex >= templates.Length) _editorTemplateIndex = 0;
        if (_editorPicker.Row("Template", templates, _editorTemplateIndex, out int picked)) _editorTemplateIndex = picked;
        if (templates.Length == 0) return;
        var template = PlumeTemplates.Get(templates[_editorTemplateIndex]);
        if (template == null)
        {
            ConsoleUi.Error("The game has no template by that name.");
            return;
        }

        var original = SavedPlumeTemplate.Capture(template);
        ImGui.PushID(template.Id);
        bool changed = false;
        if (ConsoleUi.Fold("Glow", "pyro-emission", defaultOpen: true)) changed |= RenderEmission(template.Emission);
        if (ConsoleUi.Fold("Mach diamonds", "pyro-diamonds")) changed |= RenderMachDiamonds(template.Emission.Flow.MachDiamonds);
        if (ConsoleUi.Fold("Smoke", "pyro-absorption")) changed |= RenderAbsorption(template.Absorption);
        if (ConsoleUi.Fold("Noise", "pyro-noise")) changed |= RenderNoise(template.Noise);
        if (ConsoleUi.Fold("Length", "pyro-length")) changed |= RenderLengthWeights(template.LengthWeights);
        if (ConsoleUi.Fold("Quality", "pyro-quality")) changed |= RenderQuality(template.Quality);
        ImGui.PopID();

        if (changed)
        {
            _originalTemplates.TryAdd(template.Id, original);
            TemplateRefresher.NotifyTemplateChanged(template, this);
        }
    }

    private static bool RenderEmission(Emission e)
    {
        bool changed = ConsoleUi.DragRow("Brightness", "pyro-brightness", ref e.Brightness.Value, 0f, 200f, 0.1f, 1);
        changed |= EditColor("Colour 1", "pyro-color-0", ref e.ColorGradient.Color0);
        changed |= EditColor("Colour 2", "pyro-color-1", ref e.ColorGradient.Color1);
        changed |= EditColor("Colour 3", "pyro-color-2", ref e.ColorGradient.Color2);
        changed |= EditColor("Colour 4", "pyro-color-3", ref e.ColorGradient.Color3);
        return changed;
    }

    private static bool RenderMachDiamonds(MachDiamonds md)
    {
        bool changed = ConsoleUi.DragRow("Lead in", "pyro-diamond-in", ref md.LeadIn.Value, 0f, 1f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Lead out", "pyro-diamond-out", ref md.LeadOut.Value, 0f, 1f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Middle radius", "pyro-diamond-radius", ref md.MiddleRadius.Value, 0f, 1f, 0.005f, 3);
        return changed;
    }

    private static bool RenderAbsorption(Absorption a)
    {
        bool changed = ConsoleUi.DragRow("Density", "pyro-abs-density", ref a.Density.Value, 0.0001f, 1000000f, 0.001f, 4);
        changed |= ConsoleUi.DragRow("Scattering", "pyro-abs-scatter", ref a.ScatteringBrightness.Value, 0f, 100f, 0.05f, 2);
        changed |= ConsoleUi.DragRow("Scatter direction", "pyro-abs-phase", ref a.ScatteringPhaseEccentricity.Value, -1f, 1f, 0.005f, 3,
            tip: "The phase function's eccentricity: 1 scatters forwards, -1 backwards.");
        changed |= ConsoleUi.DragRow("Refraction", "pyro-abs-refraction", ref a.RefractionIntensity.Value, 0f, 10f, 0.01f, 2);
        bool clean = a.FakeCleanBurnInAtmosphere.Value;
        if (ConsoleUi.CheckboxRow("Clean burn in air", "pyro-abs-clean", ref clean))
        {
            a.FakeCleanBurnInAtmosphere.Value = clean;
            changed = true;
        }
        return changed;
    }

    private static bool EditColor(string label, string id, ref ColorRgbReference reference)
    {
        float3 color = reference.Value.AsFloat3;
        if (!ConsoleUi.ColorRow(label, id, ref color)) return false;
        var replacement = new ColorRgbReference(color);
        replacement.OnDataLoad(new Mod());
        reference = replacement;
        return true;
    }

    private static bool RenderNoise(Noise n)
    {
        bool changed = ConsoleUi.DragRow("Density size", "pyro-noise-ds", ref n.DensityNoise.Size.Value, 0f, 100f, 0.1f, 2);
        changed |= ConsoleUi.DragRow("Density strength", "pyro-noise-di", ref n.DensityNoise.Intensity.Value, 0f, 2f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Shape size", "pyro-noise-ss", ref n.ShapeNoise.Size.Value, 0f, 100f, 0.1f, 2);
        changed |= ConsoleUi.DragRow("Shape strength", "pyro-noise-si", ref n.ShapeNoise.Intensity.Value, 0f, 2f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Radial size", "pyro-noise-rs", ref n.RadialShapeNoise.Size.Value, 0f, 100f, 0.01f, 2);
        changed |= ConsoleUi.DragRow("Radial strength", "pyro-noise-ri", ref n.RadialShapeNoise.Intensity.Value, 0f, 2f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Radial speed", "pyro-noise-rv", ref n.RadialShapeNoise.Speed.Value, 0f, 100f, 0.1f, 1);
        changed |= ConsoleUi.DragRow("Barrel shock", "pyro-noise-rb", ref n.RadialShapeNoise.BarrelShockIntensity.Value, 0f, 4f, 0.01f, 2);
        return changed;
    }

    private static bool RenderLengthWeights(LengthWeights w)
    {
        ConsoleUi.Hint("How much each one lengthens the plume.");
        bool changed = ConsoleUi.DragRow("Nozzle radius", "pyro-len-r", ref w.RadiusWeight.Value, 0.0001f, 100f, 0.005f, 3);
        changed |= ConsoleUi.DragRow("Nozzle pressure", "pyro-len-p", ref w.NozzlePressureWeight.Value, 0.0001f, 100f, 0.1f, 1);
        changed |= ConsoleUi.DragRow("Jet expansion", "pyro-len-j", ref w.JetExpansionWeight.Value, 0.0001f, 1000f, 0.5f, 1);
        changed |= ConsoleUi.DragRow("Exit Mach", "pyro-len-m", ref w.ExitMachNumberWeight.Value, 0.0001f, 100f, 0.01f, 2);
        return changed;
    }

    private static bool RenderQuality(Quality q)
    {
        bool changed = false;
        int samples = (int)q.SampleCount.Value;
        if (ConsoleUi.DragIntRow("Samples", "pyro-samples", ref samples, 1, 64, 0.1f)) { q.SampleCount.Value = samples; changed = true; }
        int shadowSamples = (int)q.SelfShadowSampleCount.Value;
        if (ConsoleUi.DragIntRow("Self-shadow samples", "pyro-shadow", ref shadowSamples, 0, 10, 0.05f)) { q.SelfShadowSampleCount.Value = shadowSamples; changed = true; }
        changed |= ConsoleUi.CheckboxRow("Vessel shadows", "pyro-vessel-shadow", ref q.VolumetricVesselShadows);
        return changed;
    }
}
