using System;
using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.EternalFlameLib;

public sealed partial class EternalFlameSubmod : ISubmod
{
    public string Name => "Eternal Flame - Infinite Fuel";
    public string Tooltip => "Automatically refills fuel tanks on the selected vehicle at regular intervals.";

    public static EternalFlameSubmod? Instance { get; private set; }

    private FuelManager _fuelManager = null!;
    private readonly ConsoleFilterCombo _vessel = new("flame-vessel");
    private static readonly string[] RemoveButton = { "REMOVE" };
    private string? _selectedId;
    private int _refillIntervalMs = 100;

    public void Initialize()
    {
        Instance = this;
        _fuelManager = new FuelManager();
        _refillIntervalMs = _fuelManager.RefillIntervalMs;
        Console.WriteLine("eternal-flame: submod Initialize");
    }

    // Refills run at the vehicle-solver handoff, not per UI frame; see FuelManager.RefillBeforeVehicleSolvers.
    public void Update(double dt) { }

    public void UpdateBeforeVehicleSolvers() => _fuelManager.RefillBeforeVehicleSolvers();

    public void RenderContent()
    {
        ConsoleUi.Section("Keep a vessel full", first: true);
        if (_vessel.VehicleRow("Vessel", _selectedId, out var picked)) _selectedId = picked!.Id;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("ADD", ConsoleUi.FullWidth, ConsoleButton.Primary, "flame-add", _selectedId != null))
        {
            _fuelManager.AddVehicle(_selectedId!, _selectedId!);
            _selectedId = null;
        }

        var monitored = _fuelManager.MonitoredVehicles;
        ConsoleUi.Section("Refilled vessels");
        if (monitored.Count == 0)
        {
            ConsoleUi.Hint("None yet.");
            return;
        }
        if (ConsoleUi.DragIntRow("Refill every", "flame-interval", ref _refillIntervalMs, 0, 5000, 1, " ms"))
        {
            _fuelManager.RefillIntervalMs = _refillIntervalMs;
            Console.WriteLine($"eternal-flame: interval changed - intervalMs={_refillIntervalMs}");
        }

        string? toRemove = null;
        for (int i = 0; i < monitored.Count; i++)
        {
            var entry = monitored[i];
            ImGui.PushID(i);
            ConsoleUi.Gap();
            if (ConsoleUi.ActionRow(entry.DisplayName, "", "flame-vessel", RemoveButton, danger: true) == 0) toRemove = entry.VehicleId;
            bool fuel = entry.RefillFuel, electricity = entry.RefillElectricity;
            if (ConsoleUi.CheckboxRow("Fuel", "flame-fuel", ref fuel))
            {
                entry.RefillFuel = fuel;
                Console.WriteLine($"eternal-flame: fuel toggle - vehicle={entry.DisplayName}, enabled={entry.RefillFuel}");
            }
            if (ConsoleUi.CheckboxRow("Electricity", "flame-electricity", ref electricity))
            {
                entry.RefillElectricity = electricity;
                Console.WriteLine($"eternal-flame: electric toggle - vehicle={entry.DisplayName}, enabled={entry.RefillElectricity}");
            }
            ImGui.PopID();
        }
        if (toRemove != null) _fuelManager.RemoveVehicle(toRemove);
    }

    public void Dispose()
    {
        Console.WriteLine("eternal-flame: submod Dispose");
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }
}
