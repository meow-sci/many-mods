using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.DentWizardLib;

public sealed partial class DentWizardSubmod
{
    private readonly ConsoleFilterCombo _sourcePicker = new("dent-source");
    private readonly List<Vehicle> _sources = new();

    public void RenderContent()
    {
        bool busy = _armed || _pending != null;
        ConsoleUi.Section("Shot", first: true);
        ImGui.BeginDisabled(busy);
        DrawSourcePicker();
        ImGui.EndDisabled();
        // Not clamped: a typed speed may leave the drag's range.
        ConsoleUi.DragFloatRow("Speed", "dent-speed", ref _speed, 0.1f, 100f, 0.1f, "%.3f", ConsoleUi.Number(_speed, 2, " m/s"),
            "Relative to the target. Double-click to type any speed from 0.001 m/s up.", clamp: false);
        bool validSpeed = LaunchMath.IsValidSpeed(_speed);
        if (!validSpeed) ConsoleUi.Error("Enter a speed of at least 0.001 m/s.");

        bool available = _initialized && PhysicsFrameHook.IsApplied && !Program.EditorFlag && _source != null && validSpeed;
        // An active toggle must remain usable even if the speed becomes invalid or a shot is queued.
        ImGui.BeginDisabled(!_automatic && (!available || _pending != null));
        bool automatic = _automatic;
        if (ConsoleUi.CheckboxRow("Fire on every click", "dent-automatic", ref automatic, "Stays in aim mode and fires the same vessel again each time you click."))
            ToggleAutomaticMode();
        ImGui.EndDisabled();

        ConsoleUi.Gap();
        ConsoleUi.Hint("Click a vessel or the ground within 10 km. The vessel moves to the camera and flies at what you clicked.");
        ConsoleUi.Gap();
        if (busy)
        {
            if (ConsoleUi.Button("CANCEL", ConsoleUi.FullWidth, ConsoleButton.Danger, "dent-cancel", tip: "Esc or a right click does the same."))
                Cancel("Launch cancelled.");
        }
        else if (ConsoleUi.Button("AIM AND FIRE", ConsoleUi.FullWidth, ConsoleButton.Primary, "dent-aim", available)) Arm(automatic: false);
        if (!PhysicsFrameHook.IsApplied)
        {
            ConsoleUi.Gap();
            ConsoleUi.Error("Launching is unavailable: the physics hook did not load. See the game log.");
        }
        ConsoleUi.Message(_status, _error);
    }

    private void DrawSourcePicker()
    {
        _sources.Clear();
        foreach (var vehicle in VehicleProvider.GetAllVehicles(includeDebris: true))
            if (!vehicle.IsDisposed && !vehicle.IsEditedVehicle) _sources.Add(vehicle);
        int current = _source == null ? -1 : _sources.FindIndex(v => ReferenceEquals(v, _source));
        if (_sourcePicker.Row("Throw", _sources, SourceLabel, current, out int picked, "Select a vessel...")) _source = _sources[picked];
    }

    private static string SourceLabel(Vehicle vehicle)
    {
        float mass = vehicle.TotalMass;
        string massLabel = float.IsFinite(mass) && mass >= 0 ? $"{mass:#,##0.###} kg" : "mass unavailable";
        string kind = vehicle is KittenEva ? " (EVA)" : vehicle.IsDebris ? " (debris)" : "";
        return $"{vehicle.Id}{kind}, {massLabel}";
    }

    public void RenderFloatingWindows()
    {
        if (!_armed) return;
        if (Program.EditorFlag || _source == null || !PhysicsFrameHook.IsApplied)
        { Cancel("Launch cancelled — source or flight scene unavailable."); return; }
        if (ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        { Cancel("Launch cancelled."); return; }
        var pos = ImGui.GetMousePos() + new float2(18, 18);
        ImString hint = $"{(_automatic ? "automatic" : "fire")} {_source.Id} at {_speed:G6} m/s — click target (Esc cancels)";
        var draw = ImGui.GetForegroundDrawList();
        draw.AddText(pos + new float2(1, 1), ImColor8.Black, hint);
        draw.AddText(pos, ImColor8.White, hint);
        if (_pending != null || ImGui.GetIO().WantCaptureMouse || !Program.HoveredViewport.IsMain()
            || !ImGui.IsMouseClicked(ImGuiMouseButton.Left)) return;
        try
        {
            if (!LaunchMath.IsValidSpeed(_speed)) throw new InvalidOperationException("Enter a finite speed >= 0.001 m/s.");
            AcceptPick(DentWizardPicker.Pick(_source, _speed));
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
    }
}
