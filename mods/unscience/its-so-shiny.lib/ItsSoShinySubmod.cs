using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.ItsSoShinyLib;

public sealed partial class ItsSoShinySubmod : ISubmod
{
    public static ItsSoShinySubmod? Instance { get; private set; }

    public string Name => "Its So Shiny - Light Grids";
    public string Tooltip => "Dynamic pixel grids built from built-in LightPart parts.";

    private readonly HashSet<(string vehicleId, string gridName)> _pendingDestroy = new();
    private readonly Queue<(double delayBefore, Action action)> _deferredActions = new();
    private double _deferredTimer;

    private readonly ImInputString _newGridName = new(64);
    private readonly ConsoleFilterCombo _vehiclePicker = new("iss-vessel");
    private int _selectedVehicleIndex = -1;

    private string _createMessage = "";
    private bool _createMessageIsError;

    private int _configCols = 8;
    private int _configRows = 8;
    private float _configSpacing = 0.75f;
    private float _configOffsetX;
    private float _configOffsetY = 3f;
    private float _configOffsetZ = 2f;
    private float _configLightScale = 0.5f;
    private int _configLayoutIndex;
    private float _configIntensity = 1f;
    private float4 _configColor = new(1f, 1f, 1f, 1f);

    public void Initialize()
    {
        Instance = this;
    }

    public void Update(double dt)
    {
        if (_deferredActions.Count > 0)
        {
            _deferredTimer -= dt;
            if (_deferredTimer <= 0)
            {
                var (_, action) = _deferredActions.Dequeue();
                action();
                _deferredTimer = _deferredActions.Count > 0 ? _deferredActions.Peek().delayBefore : 0;
            }
        }

        ShinyGridManager.TickAll(dt);
    }

    public void RenderContent()
    {
        RenderCreateSection();

        var grids = ShinyGridManager.Grids;
        ConsoleUi.Section("Grids");
        bool renderMeshes = ShinyPatchState.RenderShinyParts;
        if (ConsoleUi.CheckboxRow("Always show lamps", "iss-meshes", ref renderMeshes, "Off shows a lamp only while its light is on."))
            ShinyPatchState.RenderShinyParts = renderMeshes;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("SCAN VESSELS FOR GRIDS", ConsoleUi.ButtonColumn(2), id: "iss-scan")) DoGlobalScan();
        if (grids.Count == 0)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint("No grids yet.");
        }
        foreach (var state in grids.Values.ToList())
        {
            ImGui.PushID($"{state.VehicleId}_{state.GridName}");
            RenderGridSection(state);
            ImGui.PopID();
        }
    }

    public void Dispose()
    {
        ShinyGridManager.Clear();
        _pendingDestroy.Clear();
        _deferredActions.Clear();
        Instance = null;
    }

    private static readonly string[] Layouts = { "FLAT", "CYLINDER" };

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New grid", first: true);
        if (_vehiclePicker.Row("Vessel", VehicleProvider.GetAllVehicles(), static v => v.Id, _selectedVehicleIndex, out int vehicle, "Select a vessel..."))
            _selectedVehicleIndex = vehicle;
        ConsoleUi.TextRow("Name", "iss-name", _newGridName, hint: "letters, digits and hyphens");
        ConsoleUi.DragIntRow("Columns", "iss-cols", ref _configCols, 1, 256, 0.2f);
        ConsoleUi.DragIntRow("Rows", "iss-rows", ref _configRows, 1, 256, 0.2f);
        ConsoleUi.ChoiceRow("Shape", "iss-layout", Layouts, ref _configLayoutIndex);

        ConsoleUi.Gap();
        ConsoleUi.DragRow("Lamp size", "iss-scale", ref _configLightScale, 0.01f, 10f, 0.01f, 2, " x");
        ConsoleUi.DragRow("Spacing", "iss-spacing", ref _configSpacing, 0.05f, 100f, 0.01f, 2, " m");
        ConsoleUi.Drag3Row("Offset", "iss-offset", ref _configOffsetX, ref _configOffsetY, ref _configOffsetZ, 0f, 0f, 0.1f, 1, " m");

        ConsoleUi.Gap();
        ConsoleUi.DragRow("Intensity", "iss-intensity", ref _configIntensity, 0f, 25f, 0.1f, 1);
        ConsoleUi.Color4Row("Colour", "iss-color", ref _configColor);

        ConsoleUi.Gap();
        if (ConsoleUi.Button($"CREATE ({_configCols * _configRows:N0} LIGHTS)", ConsoleUi.FullWidth, ConsoleButton.Primary, "iss-create"))
            DoBuildGrid();
        ConsoleUi.Message(_createMessage, _createMessageIsError);
    }

    private void RenderGridSection(ShinyGridState state)
    {
        var size = state.ShinyGrid.Grid;
        if (!ConsoleUi.Fold(state.GridName, "iss-grid", defaultOpen: true, note: $"{state.VehicleId}, {size.Cols} x {size.Rows}")) return;

        if (_pendingDestroy.Contains((state.VehicleId, state.GridName)))
        {
            ConsoleUi.Warning("Removing its parts...");
            ConsoleUi.Gap();
        }

        float intensity = state.Intensity;
        if (ConsoleUi.DragRow("Intensity", "iss-grid-intensity", ref intensity, 0f, 25f, 0.1f, 1))
            ShinyGridManager.SetAppearance(state.VehicleId, state.GridName, state.Color, intensity);
        var color = state.Color;
        if (ConsoleUi.ColorRow("Colour", "iss-grid-color", ref color))
            ShinyGridManager.SetAppearance(state.VehicleId, state.GridName, color, state.Intensity);
        ConsoleUi.Gap();

        float width = ConsoleUi.ButtonColumn(5);
        if (ConsoleUi.Button("OFF", width)) ShinyGridManager.TurnOff(state.VehicleId, state.GridName);
        PatternButton("ALL", ShinyPixelPatterns.AllOn);
        PatternButton("ROWS", ShinyPixelPatterns.AlternatingRows);
        PatternButton("COLUMNS", ShinyPixelPatterns.AlternatingCols);
        PatternButton("CHECKERS", ShinyPixelPatterns.Checkerboard);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("DESTROY", ConsoleUi.ButtonColumn(3), ConsoleButton.Danger)) ScheduleDestroy(state);

        void PatternButton(string label, Func<(int row, int col), bool> pattern)
        {
            ConsoleUi.SameLine();
            if (ConsoleUi.Button(label, width)) ShinyGridManager.ApplyPattern(state.VehicleId, state.GridName, pattern);
        }
    }

    private Vehicle? GetSelectedVehicle()
    {
        var vehicles = VehicleProvider.GetAllVehicles();
        return _selectedVehicleIndex >= 0 && _selectedVehicleIndex < vehicles.Count ? vehicles[_selectedVehicleIndex] : null;
    }

    private void DoBuildGrid()
    {
        var vehicle = GetSelectedVehicle();
        if (vehicle == null)
        {
            SetCreateMessage("Select a vehicle first", true);
            return;
        }

        var gridName = _newGridName.ToString().Trim();
        if (!ValidateGridName(gridName, vehicle.Id))
            return;

        try
        {
            var config = new ShinyGridConfig
            {
                Width = _configCols,
                Height = _configRows,
                Spacing = _configSpacing,
                OffsetX = _configOffsetX,
                OffsetY = _configOffsetY,
                OffsetZ = _configOffsetZ,
                PartScale = _configLightScale,
                Layout = _configLayoutIndex == 1 ? ShinyGridLayout.Cylinder : ShinyGridLayout.Flat,
            };
            var color = new float3(_configColor.X, _configColor.Y, _configColor.Z);
            var grid = ShinyGridBuilder.BuildGrid(vehicle, gridName, config);
            if (grid == null)
            {
                SetCreateMessage("Build failed; check console log", true);
                return;
            }

            ShinyGridManager.Register(vehicle, gridName, grid, color, _configIntensity);
            SetCreateMessage($"Built grid '{gridName}': {grid.Grid.Cols}x{grid.Grid.Rows} ({grid.OwnedParts.Count} parts)", false);
            _newGridName.Clear();
        }
        catch (Exception ex)
        {
            SetCreateMessage($"Build error: {ex.Message}", true);
            Console.WriteLine($"its-so-shiny: Build error: {ex}");
        }
    }

    private void DoGlobalScan()
    {
        try
        {
            var color = new float3(_configColor.X, _configColor.Y, _configColor.Z);
            var (discovered, names) = ShinyGridManager.ScanAllVehicles(color, _configIntensity);
            if (discovered == 0)
                SetCreateMessage("No shiny grids found on any vehicle", true);
            else
                SetCreateMessage($"Discovered {discovered} grid(s): {string.Join(", ", names)}", false);
        }
        catch (Exception ex)
        {
            SetCreateMessage($"Scan error: {ex.Message}", true);
            Console.WriteLine($"its-so-shiny: scan error: {ex}");
        }
    }

    private void ScheduleDestroy(ShinyGridState state)
    {
        var vehicleId = state.VehicleId;
        var gridName = state.GridName;
        var vehicle = state.Vehicle;
        var grid = state.ShinyGrid;
        _pendingDestroy.Add((vehicleId, gridName));

        ScheduleDeferred(0, () => ShinyGridManager.TurnOff(vehicleId, gridName));
        ScheduleDeferred(0.25, () =>
        {
            try
            {
                ShinyGridBuilder.DestroyGrid(vehicle, grid);
                ShinyGridManager.Unregister(vehicleId, gridName);
                _pendingDestroy.Remove((vehicleId, gridName));
                SetCreateMessage($"Grid '{gridName}' destroyed", false);
            }
            catch (Exception ex)
            {
                _pendingDestroy.Remove((vehicleId, gridName));
                SetCreateMessage($"Destroy failed: {ex.Message}", true);
                Console.WriteLine($"its-so-shiny: destroy error: {ex}");
            }
        });
    }

    private void ScheduleDeferred(double delaySeconds, Action action)
    {
        bool wasEmpty = _deferredActions.Count == 0;
        _deferredActions.Enqueue((delaySeconds, action));
        if (wasEmpty)
            _deferredTimer = delaySeconds;
    }

    private bool ValidateGridName(string gridName, string vehicleId)
    {
        if (string.IsNullOrWhiteSpace(gridName))
        {
            SetCreateMessage("Grid name is required", true);
            return false;
        }
        if (!ShinyPixelGrid.IsValidGridName(gridName))
        {
            SetCreateMessage("Grid name must contain only letters, digits, and hyphens (no underscores)", true);
            return false;
        }
        if (ShinyGridManager.Get(vehicleId, gridName) != null)
        {
            SetCreateMessage($"Grid '{gridName}' already exists for this vehicle", true);
            return false;
        }
        return true;
    }

    private void SetCreateMessage(string message, bool isError)
    {
        _createMessage = message;
        _createMessageIsError = isError;
        Console.WriteLine($"its-so-shiny: {message}");
    }
}