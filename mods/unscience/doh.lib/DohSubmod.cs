using System;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Logging;
using Brutal.Numerics;
using KSA;
using MeowSci.WarPaintLib;
using MeowSci.DohLib.Spawning;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.DohLib;

/// <summary>
/// ISubmod implementation for DOH (Dynamically Originating Hominids).
/// Provides kitten spawning controls and management UI.
/// Used by unscience supermod and standalone doh mod.
/// </summary>
public sealed partial class DohSubmod : ISubmod, MeowSci.KsaAbstractions.Persistence.ISaveParticipantSource
{
    public string Name => "DOH - Clone Kittens";
    public string Tooltip => "Spawn kittens and optionally apply a saved War Paint preset.";

    // Core systems
    private SpawnedKittenRegistry? _registry;
    private KittenSpawner? _spawner;
    /// <summary>The panel's spawner (harness <c>unscience.doh</c> spawns kittens through it).</summary>
    internal KittenSpawner? Spawner => _spawner;

    // UI state — vehicle selection. Held by object, never by list index: the game's vehicle list
    // swap-removes on deregister (and debris is filtered out), so indices shift under a selection.
    private Vehicle? _selectedVehicle;
    private readonly ConsoleFilterCombo _vehiclePicker = new("doh-vessel");

    // UI state — character selection
    private string[] _availableCharacters = Array.Empty<string>();
    private int _selectedCharacterIndex = -1;
    private readonly ConsoleFilterCombo _characterPicker = new("doh-character");

    // UI state — spawn parameters
    private float3 _offset = DefaultSpawnOffset;
    private int _spawnCount = 1;
    private long _nextRosterMaintenanceAt;
    private readonly ImInputString _spawnName = new(SpawnNameCapacity, SpawnRequest.DefaultNamePrefix);
    private bool _useCustomColor;
    private float4 _tintColor = new float4(1f, 1f, 1f, 1f);
    private bool _uniquePerKitten;

    // The legacy color fields above remain solely for lossless v1 save compatibility.
    private string? _paintPresetName;
    private PaintSettings? _spawnPaint;

    public void Initialize()
    {
        WarPaintService.Shared.Initialize();
        _registry = new SpawnedKittenRegistry();
        _spawner = new KittenSpawner(_registry);

        _availableCharacters = _spawner.GetAvailableCharacters();
        InitializePlacement();
        Console.WriteLine("doh: DohSubmod initialized");
    }

    public void Update(double dt)
    {
        // Kittens the game removes itself (boarding, destruction) must not keep GPU material slots.
        _spawner?.PruneDisposed();
        long now = Environment.TickCount64;
        if (now >= _nextRosterMaintenanceAt)
        {
            _spawner?.MaintainRoster();
            _nextRosterMaintenanceAt = now + 1000;
        }
    }

    public void RenderContent()
    {
        RenderSpawnControls();
        RenderKittenList();
    }

    public void Dispose()
    {
        CancelPlacement();
        PhysicsFrameHook.BeforePhysics -= PlacementFrame;
        _placementCancelled = null;
        // Vehicles belong to KSA. Unloading DOH must not destroy avatars still in its render list.
        _registry?.Clear();
        _spawner = null;
        _registry = null;
        _selectedVehicle = null;
        Console.WriteLine("doh: DohSubmod disposed");
    }

    // ---- Spawn Controls ----

    private void RenderSpawnControls()
    {
        ConsoleUi.Section("New kittens", first: true);
        // Drop a selection the game removed; never slide onto whatever took its list position.
        var vehicles = VehicleProvider.GetAllVehicles();
        if (_selectedVehicle != null && (_selectedVehicle.IsDisposed || !vehicles.Contains(_selectedVehicle)))
            _selectedVehicle = null;
        int vehicle = _selectedVehicle == null ? -1 : vehicles.IndexOf(_selectedVehicle);
        if (_vehiclePicker.Row("Near vessel", vehicles, static v => v.Id, vehicle, out int pickedVehicle, "Select a vessel..."))
            _selectedVehicle = vehicles[pickedVehicle];
        ConsoleUi.Drag3Row("Distance from it", "doh-offset", ref _offset, -1000f, 1000f, 1f, 1, " m");
        ConsoleUi.DragIntRow("Count", "doh-count", ref _spawnCount, 1, 20, 0.1f);

        ConsoleUi.Gap();
        if (_characterPicker.Row("Character", _availableCharacters, _selectedCharacterIndex, out int character, none: "Random"))
            _selectedCharacterIndex = character;
        ConsoleUi.TextRow(_spawnCount > 1 ? "Name prefix" : "Name", "doh-name", _spawnName,
            "A name in use gets the next free number, and several kittens are numbered.", hint: "automatic");
        RenderPaintPresetRow();

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("SPAWN NEAR VESSEL", width, ConsoleButton.Primary, "doh-spawn", _selectedVehicle != null && _spawner != null))
            DoSpawn();
        ConsoleUi.SameLine();
        bool canPlace = _spawner != null && PhysicsFrameHook.IsApplied && MeowSci.DohLib.Placement.PlacementInputPatches.IsApplied
            && Universe.CurrentSystem != null && !Program.EditorFlag && Program.MainViewport.Mode != CameraMode.Map;
        if (_placement.Armed)
        {
            if (ConsoleUi.Button("CANCEL", width, ConsoleButton.Danger, "doh-cancel", tip: "Esc or a right click does the same.")) CancelPlacement();
        }
        else if (ConsoleUi.Button("SPAWN WHERE I CLICK", width, id: "doh-place", enabled: canPlace,
                     tip: "One kitten on the ground or on a vessel part. Esc or a right click cancels."))
            ArmPlacement();
    }

    /// <summary>The selected vehicle if it still exists; otherwise clears it and reports why.</summary>
    private Vehicle? GetSpawnTarget()
    {
        if (_selectedVehicle == null || _selectedVehicle.IsDisposed)
        {
            _selectedVehicle = null;
            LogStatus("No vehicle selected (the previous selection no longer exists).", true);
            return null;
        }

        return _selectedVehicle;
    }

    private void ReportSpawnResult(SpawnResult result, Func<int, string> successMessage)
    {
        if (!result.Success)
            LogStatus(result.Error ?? "Spawn failed.", true);
        else if (result.Warning != null)
            LogStatus(successMessage(result.Count) + " " + result.Warning, true);
        else
            LogStatus(successMessage(result.Count), false);
    }

    private static void LogStatus(string message, bool isError)
    {
        if (isError) DefaultCategory.Log.Error($"doh: {message}");
        else DefaultCategory.Log.Info($"doh: {message}");
    }
}
