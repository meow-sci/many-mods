using System;
using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.IFeelSeenLib;

public sealed partial class IFeelSeenSubmod : ISubmod
{
    public string Name => "I Feel Seen - Always Visible Vehicles";
    public string Tooltip => "Makes vehicles visible from infinite distance.";

    private VehicleTracker _tracker = null!;
    private int _pendingVehicleIndex;
    private readonly ConsoleFilterCombo _vessel = new("seen-vessel");

    /// <summary>Exposed so Harmony patches can reference it for vehicle render distance overrides.</summary>
    public VehicleTracker Tracker => _tracker;

    public void Initialize()
    {
        _tracker = new VehicleTracker();
    }

    public void Update(double dt) { }

    private static readonly string[] RemoveButton = { "REMOVE" };

    public void RenderContent()
    {
        ConsoleUi.Section("See a vessel from anywhere", first: true);
        var vehicles = VehicleProvider.GetAllVehicles();
        _pendingVehicleIndex = Math.Clamp(_pendingVehicleIndex, 0, Math.Max(0, vehicles.Count - 1));
        if (_vessel.Row("Vessel", vehicles, static v => v.Id, _pendingVehicleIndex, out int picked, "No vessels")) _pendingVehicleIndex = picked;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("ADD", ConsoleUi.FullWidth, ConsoleButton.Primary, "seen-add", vehicles.Count > 0))
            _tracker.AddVehicle(vehicles[_pendingVehicleIndex]);

        ConsoleUi.Section("I can see");
        var tracked = _tracker.Tracked;
        if (tracked.Count == 0) ConsoleUi.Hint("Nothing special yet.");
        TrackedVehicle? toRemove = null;
        for (int i = 0; i < tracked.Count; i++)
        {
            var entry = tracked[i];
            ImGui.PushID(i);
            if (i > 0) ConsoleUi.Gap();
            if (ConsoleUi.ActionRow(entry.Vehicle.Id, "", "seen-vessel", RemoveButton, danger: true) == 0) toRemove = entry;
            bool seeMe = entry.SeeMe;
            if (ConsoleUi.CheckboxRow("Always visible", "seen-on", ref seeMe)) entry.SeeMe = seeMe;
            ImGui.PopID();
        }
        if (toRemove != null) _tracker.RemoveVehicle(toRemove.Vehicle);
    }

    public void Dispose()
    {
        _tracker.Clear();
    }
}
