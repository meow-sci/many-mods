using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.ZippoLib;

public sealed partial class ZippoSubmod
{
    private DiscoRecipe _disco = new();
    private bool _discoAllLights;
    private string? _discoError;
    private readonly Dictionary<Part, DiscoLight> _discoLights = new(ReferenceEqualityComparer.Instance);

    private static readonly string[] DiscoEasings = { "Linear", "Ease in", "Ease out", "Ease in and out" };
    private static readonly string[] DiscoTargets = { "THIS LIGHT", "WHOLE VESSEL" };
    private static readonly string[] DiscoColors = { "RAINBOW", "MY COLOURS" };

    private void RenderDisco(Vehicle? selectedVehicle, Part? selectedPart)
    {
        if (ConsoleUi.Fold("Disco", "zippo-disco", defaultOpen: true,
                note: _discoLights.Count == 0 ? "" : $"{_discoLights.Count} on"))
        {
            int target = _discoAllLights ? 1 : 0;
            if (ConsoleUi.ChoiceRow("Lights", "zippo-disco-target", DiscoTargets, ref target, "Their switches must be on.")) _discoAllLights = target == 1;
            DiscoRow("Out of step by", "phase-jitter", ref _disco.PhaseJitter, 0f, 3600f, " s",
                "Each light starts at a random moment up to this long. 0 keeps them in step.");

            ConsoleUi.Gap();
            ConsoleUi.CheckboxRow("Change colour", "zippo-disco-colour", ref _disco.Color);
            if (_disco.Color)
            {
                int colors = _disco.RandomColors ? 0 : 1;
                if (ConsoleUi.ChoiceRow("Colours", "zippo-disco-colours", DiscoColors, ref colors)) _disco.RandomColors = colors == 0;
                if (!_disco.RandomColors) RenderDiscoPalette();
                RenderDiscoTiming("colour", _disco.ColorTiming);
            }

            ConsoleUi.Gap();
            ConsoleUi.CheckboxRow("Move the light", "zippo-disco-move", ref _disco.Actuation, "For lights with a mechanism that moves them.");
            if (_disco.Actuation)
            {
                DiscoRow("From", "move-min", ref _disco.ActuationMin, 0f, 1f);
                DiscoRow("To", "move-max", ref _disco.ActuationMax, _disco.ActuationMin, 1f);
                RenderDiscoTiming("move", _disco.ActuationTiming);
            }

            ConsoleUi.Gap();
            ConsoleUi.CheckboxRow("Change the beam", "zippo-disco-beam", ref _disco.Spread, "Spotlights only. The angles are half the cone.");
            if (_disco.Spread)
            {
                DiscoRow("Bright part from", "inner-min", ref _disco.InnerMin, 0.1f, 89f, " deg");
                DiscoRow("Bright part to", "inner-max", ref _disco.InnerMax, 0.1f, 89f, " deg");
                DiscoRow("Whole beam from", "outer-min", ref _disco.OuterMin, _disco.InnerMin, 89f, " deg");
                DiscoRow("Whole beam to", "outer-max", ref _disco.OuterMax, _disco.InnerMax, 89f, " deg");
                RenderDiscoTiming("beam", _disco.SpreadTiming);
            }

            var targets = _discoAllLights && selectedVehicle != null
                ? LightController.GetLightParts(selectedVehicle)
                : selectedPart != null ? new List<Part> { selectedPart } : new List<Part>();
            ConsoleUi.Gap();
            if (ConsoleUi.Button("START DISCO", ConsoleUi.FullWidth, ConsoleButton.Primary, "zippo-disco-start",
                    targets.Count > 0 && (_disco.Color || _disco.Actuation || _disco.Spread)))
            {
                try
                {
                    _disco.Validate();
                    StartDisco(targets);
                    _discoError = null;
                }
                catch (Exception ex)
                {
                    _discoError = ex.Message;
                    Console.WriteLine("zippo: Disco: " + ex);
                }
            }
            ConsoleUi.Message(_discoError, true);
        }

        RenderActiveDiscoLights();
    }

    private void RenderDiscoPalette()
    {
        int remove = -1;
        for (int i = 0; i < _disco.Palette.Count; i++)
        {
            ImGui.PushID(i + 20000);
            ConsoleUi.BeginWideRow($"Colour {i + 1}");
            float button = ConsoleWidgets.ButtonHeight;
            var color = new float4(_disco.Palette[i].X, _disco.Palette[i].Y, _disco.Palette[i].Z, 1f);
            float width = ConsoleStyle.ContentAvailWidth() - button - ImGui.GetStyle().ItemSpacing.X;
            if (ConsoleUi.ColorCell("zippo-disco-palette", ref color, width, alpha: false))
                _disco.Palette[i] = new float3(color.X, color.Y, color.Z);
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("X", button, ConsoleButton.Danger, "zippo-disco-palette-remove", _disco.Palette.Count > 1)) remove = i;
            ConsoleUi.EndWideRow();
            ImGui.PopID();
        }
        if (remove >= 0) _disco.Palette.RemoveAt(remove);
        if (ConsoleUi.Button("ADD COLOUR", ConsoleUi.ButtonColumn(2), id: "zippo-disco-palette-add", enabled: _disco.Palette.Count < 32))
            _disco.Palette.Add(new float3(1f, 1f, 1f));
        ConsoleUi.Gap();
    }

    private static void RenderDiscoTiming(string channel, DiscoTiming timing)
    {
        DiscoRow("Change over", channel + "-transition", ref timing.Transition, 0.01f, 3600f, " s");
        DiscoRow("Then hold", channel + "-hold", ref timing.Hold, 0f, 3600f, " s");
        ConsoleUi.ComboRow("Easing", $"zippo-disco-{channel}-easing", DiscoEasings, ref timing.Easing);
    }

    private static void DiscoRow(string label, string id, ref float value, float min, float max, string unit = "", string? tip = null) =>
        ConsoleUi.DragRow(label, "zippo-disco-" + id, ref value, min, max, 0.05f, 2, unit, tip);

    private void RenderActiveDiscoLights()
    {
        foreach (var (part, live) in _discoLights.ToArray())
        {
            string status = !live.OwnsTemplates ? "changed by something else"
                : live.Paused ? "paused" : "on";
            ImGui.PushID((int)part.InstanceId);
            if (ConsoleUi.Fold($"Disco: {part.DisplayName ?? part.Id}", "zippo-disco-live", note: status))
            {
                ConsoleUi.Readout("Running for", $"{live.Elapsed:F1} s");
                ConsoleUi.CheckboxRow("Paused", "zippo-disco-pause", ref live.Paused);
                if (live.HasLightSwitch)
                {
                    bool enabled = live.IsEnabled;
                    if (ConsoleUi.CheckboxRow("Light switch", "zippo-disco-switch", ref enabled)) live.SetEnabled(enabled);
                }
                if (live.Recipe.Actuation && live.Actuators.Count == 0)
                    ConsoleUi.Hint("This light cannot move, or another disco light moves its mechanism.");
                ConsoleUi.Gap();
                float width = ConsoleUi.ButtonColumn(2);
                if (ConsoleUi.Button("COPY TO THE SETTINGS", width, id: "zippo-disco-copy")) _disco = live.Recipe.Clone();
                ConsoleUi.SameLine();
                if (ConsoleUi.Button("STOP AND RESTORE", width, ConsoleButton.Danger, "zippo-disco-stop")) StopDisco(part);
            }
            ImGui.PopID();
        }

        if (_discoLights.Count <= 1) return;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("STOP ALL DISCO LIGHTS", ConsoleUi.FullWidth, ConsoleButton.Danger, "zippo-disco-stop-all")) StopAllDisco();
    }

    private void StartDisco(IEnumerable<Part> targets)
    {
        var claimed = new HashSet<KeyframeAnimationModule>();
        foreach (var part in targets)
        {
            StopDisco(part);
            _animationManager.CancelAll(PartKey(part));

            var live = new DiscoLight(part, _disco);
            _discoLights[part] = live;
            if (_disco.Actuation)
            {
                // One animation module moves a complete assembly, so exactly one Disco light owns it.
                foreach (var module in part.FullPart.Modules.Get<KeyframeAnimationModule>())
                {
                    if (module.Shared.Duration <= 0f || !module.Shared.PartLookup.ContainsKey(part.Id)
                        || !claimed.Add(module))
                    {
                        continue;
                    }

                    foreach (var other in _discoLights.Values) other.ReleaseActuator(module);
                    live.AddActuator(module);
                }
            }
            live.Update(0d);
        }
    }

    private void StopDisco(Part part)
    {
        if (_discoLights.Remove(part, out var live)) live.Dispose();
    }

    private void StopAllDisco()
    {
        foreach (var part in _discoLights.Keys.ToArray()) StopDisco(part);
    }

    private void UpdateDisco(double dt)
    {
        if (_discoLights.Count == 0) return;

        var alive = new HashSet<Part>(
            VehicleProvider.GetAllVehicles(includeDebris: true).SelectMany(PartHelpers.GetAllParts),
            ReferenceEqualityComparer.Instance);
        foreach (var (part, live) in _discoLights.ToArray())
        {
            if (!alive.Contains(part))
            {
                StopDisco(part);
                continue;
            }
            live.Update(dt);
        }
    }
}
