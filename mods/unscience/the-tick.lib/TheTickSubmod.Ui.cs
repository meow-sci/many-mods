using System;
using System.Linq;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.TheTickLib;

public sealed partial class TheTickSubmod
{
    private static readonly string[] RemoveButton = { "REMOVE" };
    private readonly ConsoleFilterCombo _vehiclePicker = new("tick-vessel");
    private Vehicle? _selectedVehicle;

    private void RenderProtectionPanel()
    {
        ConsoleUi.Section("Make a vessel indestructible", first: true);
        var vehicles = VehicleProvider.GetAllVehicles();
        vehicles.RemoveAll(vehicle => vehicle.IsDisposed);
        if (_selectedVehicle != null && !vehicles.Any(vehicle => ReferenceEquals(vehicle, _selectedVehicle)))
            _selectedVehicle = null;
        int current = _selectedVehicle == null ? -1 : vehicles.IndexOf(_selectedVehicle);
        if (_vehiclePicker.Row("Vessel", vehicles, static v => v.Id, current, out int picked, "Select a vessel..."))
            _selectedVehicle = vehicles[picked];

        ConsoleUi.Gap();
        bool ready = TheTickPatches.IsApplied;
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("PROTECT", width, ConsoleButton.Primary, "tick-protect",
                ready && _selectedVehicle != null && !TickProtection.Contains(_selectedVehicle), "Collisions still push it around. Saved with the scene."))
            Protect(_selectedVehicle!);
        var controlled = VehicleProvider.GetControlledVehicle();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("PROTECT CONTROLLED VESSEL", width, id: "tick-protect-controlled",
                enabled: ready && controlled != null && !controlled.IsDisposed && !TickProtection.Contains(controlled)))
            Protect(controlled!);
        if (!ready)
        {
            ConsoleUi.Gap();
            ConsoleUi.Error("Unavailable: its patches did not load. See the game log.");
        }
        RenderActiveTable();
    }

    private static void Protect(Vehicle vehicle)
    {
        if (TickProtection.Add(vehicle))
            Console.WriteLine($"the-tick: '{vehicle.Id}' is now indestructible.");
    }

    private static void RenderActiveTable()
    {
        ConsoleUi.Section("Protected vessels");
        var active = TickProtection.Snapshot().OrderBy(vehicle => vehicle.Id, StringComparer.Ordinal).ToArray();
        if (active.Length == 0) ConsoleUi.Hint("None yet.");
        for (int i = 0; i < active.Length; i++)
        {
            ImGui.PushID(i);
            if (ConsoleUi.ActionRow(active[i].Id, $"{active[i].Parts.Count} parts", "tick-protected", RemoveButton, danger: true) == 0)
            {
                TickProtection.Remove(active[i]);
                Console.WriteLine($"the-tick: '{active[i].Id}' is destructible again.");
            }
            ImGui.PopID();
        }
    }

    private void ResetPicker() => _selectedVehicle = null;
}
