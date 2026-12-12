using System;
using System.Linq;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.KitchenSinkLib;

public sealed partial class KitchenSinkSubmod
{
    private static readonly string[] RemoveButton = { "REMOVE" };

    private readonly ConsoleFilterCombo _vehicleCombo = new("ks-gload-vessel");
    private Vehicle? _selectedVehicle;

    private void RenderGLoadProtection()
    {
        var active = GLoadProtection.Snapshot().OrderBy(vehicle => vehicle.Id, StringComparer.Ordinal).ToArray();
        ConsoleUi.Section($"G-load protection ({active.Length})");
        if (!GLoadProtectionPatches.IsApplied)
        {
            ConsoleUi.Warning("G-load protection does not work with this KSA build. The log says why.");
            return;
        }
        if (_selectedVehicle is { } selected && !VehicleProvider.GetAllVehicles().Contains(selected)) _selectedVehicle = null;
        if (_vehicleCombo.VehicleRow("Vessel", _selectedVehicle?.Id, out var picked,
                tip: "A protected vessel or kitten survives any G-load, also a kitten's hard landing. Crashes and pressure still destroy it."))
            _selectedVehicle = picked;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("PROTECT", ConsoleUi.ButtonColumn(2), ConsoleButton.Primary, "ks-gload-add",
                _selectedVehicle != null && !GLoadProtection.Contains(_selectedVehicle)) && _selectedVehicle != null)
            GLoadProtection.Add(_selectedVehicle);

        if (active.Length == 0) return;
        ConsoleUi.Gap();
        for (int i = 0; i < active.Length; i++)
        {
            ImGui.PushID(i);
            if (ConsoleUi.ActionRow(active[i].Id, "", "ks-gload", RemoveButton, danger: true) == 0) GLoadProtection.Remove(active[i]);
            ImGui.PopID();
        }
    }

    private void ResetGLoadPicker() => _selectedVehicle = null;
}
