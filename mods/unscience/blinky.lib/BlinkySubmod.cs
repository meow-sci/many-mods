using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.BlinkyLib;

public sealed partial class BlinkySubmod : ISubmod
{
    public string Name => "Blinky - LCD Grids";
    public string Tooltip => "Dynamic LCD grid displays on vehicles using engines.";

    // Per-grid UI state, keyed by (vehicleId, gridName)
    // Tracks grids pending destroy so we can show status
    private readonly HashSet<(string vehicleId, string gridName)> _pendingDestroy = new();

    // Grid name input for creating new grids
    private readonly ImInputString _newGridName = new ImInputString(64);

    // Build/scan status message
    private string _createMessage = "";
    private bool _createMessageIsError;

    // Grid configuration (global — applies to next build on any vehicle)
    private int _configCols = 8;
    private int _configRows = 8;
    private float _configSpacing = 5.0f;
    private float _configOffsetX = 0f;
    private float _configOffsetY = 0f;
    private float _configOffsetZ = 0f;
    private float _configEngineScale = 0.010f;
    private string _enginePartId = "CorePropulsionA_Prefab_EngineA3";
    private int _configLayoutIndex = 0; // 0=Flat, 1=Cylinder
    private int _enginePresetIndex = 1;
    private readonly ConsoleFilterCombo _enginePicker = new("blinky-engine");

    // Vehicle selection for grid creation
    private readonly ConsoleFilterCombo _vehiclePicker = new("blinky-vessel");
    private int _selectedVehicleIndex = -1;

    // Deferred action runner
    private readonly Queue<(double delayBefore, Action action)> _deferredActions = new();
    private double _deferredTimer = 0;

    // Known engine part IDs for quick-select.
    // EngineA1 is deliberately absent: it was removed from the game's Content between
    // builds 5018 and 5117, and ModLibrary.Get throws for ids that no longer exist.
    private static readonly string[] EnginePresets = new[]
    {
        "CorePropulsionA_Prefab_EngineA2",
        "CorePropulsionA_Prefab_EngineA3",
        "CorePropulsionA_Prefab_EngineA4",
        "CorePropulsionA_Prefab_EngineA5",
        "CorePropulsionA_Prefab_EngineA6",
    };

    public void Initialize() { }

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

        BlinkyGridManager.TickAll(dt);
    }

    private void ScheduleDeferred(double delaySeconds, Action action)
    {
        bool wasEmpty = _deferredActions.Count == 0;
        _deferredActions.Enqueue((delaySeconds, action));
        if (wasEmpty)
            _deferredTimer = delaySeconds;
    }

    //  Panel

    private static readonly string[] Layouts = { "FLAT", "CYLINDER" };

    public void RenderContent()
    {
        RenderCreateSection();

        var grids = BlinkyGridManager.Grids;
        ConsoleUi.Section("Grids");
        RenderNonLcdEngineWarning();
        RenderIgnitionWarning();

        bool renderEngines = BlinkyPatchState.RenderPixelParts;
        if (ConsoleUi.CheckboxRow("Show engine meshes", "blinky-engine-meshes", ref renderEngines,
                "Off hides the pixels' engine parts, which is much faster. The grid still lights."))
            BlinkyPatchState.RenderPixelParts = renderEngines;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("SCAN VESSELS FOR GRIDS", ConsoleUi.ButtonColumn(2), id: "blinky-scan")) DoGlobalScan();

        if (grids.Count == 0)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint("No grids yet.");
        }
        foreach (var gs in grids.Values.ToList())
            RenderGridSection(gs);
    }

    private static bool HasGrid(Vehicle vehicle)
    {
        foreach (var gs in BlinkyGridManager.Grids.Values)
            if (gs.VehicleId == vehicle.Id) return true;
        return false;
    }

    private void RenderNonLcdEngineWarning()
    {
        var vehicle = VehicleProvider.GetControlledVehicle();
        if (vehicle == null || !HasGrid(vehicle) || !NonLcdEngineCache.AnyActive(vehicle)) return;

        ConsoleUi.Warning($"{vehicle.Id} has other engines active. They will push or turn it when the grid lights.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("DEACTIVATE THEM", ConsoleUi.ButtonColumn(2), ConsoleButton.Primary, "blinky-deactivate"))
            NonLcdEngineCache.DeactivateAll(vehicle);
        ConsoleUi.Gap();
    }

    /// <summary>
    /// Pixels are lit by activating real engines, so nothing shows unless the vehicle is
    /// ignited with a non-zero throttle. Surfaces that here rather than leaving the player
    /// staring at a dark grid.
    /// </summary>
    private void RenderIgnitionWarning()
    {
        var vehicle = VehicleProvider.GetControlledVehicle();
        if (vehicle == null || !HasGrid(vehicle)) return;

        bool ignited = vehicle.IsSet(VehicleEngine.MainIgnite, false);
        float throttle = vehicle.GetManualThrottle();
        bool autoBurn = vehicle.FlightComputer.BurnMode == FlightComputerBurnMode.Auto;
        if (ignited && throttle > 0f && !autoBurn) return;

        ConsoleUi.Warning(autoBurn ? "Pixels cannot light: burn mode is Auto."
            : !ignited ? "Pixels cannot light: the vessel is not ignited."
            : "Pixels cannot light: the throttle is at zero.");
        ConsoleUi.Gap();
        if (!ignited && !autoBurn)
        {
            if (ConsoleUi.Button("IGNITE", ConsoleUi.ButtonColumn(2), ConsoleButton.Primary, "blinky-ignite"))
                vehicle.SetEnum(VehicleEngine.MainIgnite);
            ConsoleUi.Gap();
        }
    }

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New grid", first: true);
        var vehicles = VehicleProvider.GetAllVehicles();
        if (_vehiclePicker.Row("Vessel", vehicles, static v => v.Id, _selectedVehicleIndex, out int vehicle, "Select a vessel..."))
            _selectedVehicleIndex = vehicle;
        ConsoleUi.TextRow("Name", "blinky-name", _newGridName, hint: "letters, digits and hyphens");
        ConsoleUi.DragIntRow("Columns", "blinky-cols", ref _configCols, 1, 256, 0.2f);
        ConsoleUi.DragIntRow("Rows", "blinky-rows", ref _configRows, 1, 256, 0.2f);
        ConsoleUi.ChoiceRow("Shape", "blinky-layout", Layouts, ref _configLayoutIndex);

        ConsoleUi.Gap();
        if (_enginePicker.Row("Pixel engine", EnginePresets, _enginePresetIndex, out int engine))
        {
            _enginePresetIndex = engine;
            _enginePartId = EnginePresets[engine];
        }
        ConsoleUi.DragRow("Pixel size", "blinky-scale", ref _configEngineScale, 0.001f, 1f, 0.001f, 3, " x");
        ConsoleUi.DragRow("Spacing", "blinky-spacing", ref _configSpacing, 0f, 100f, 0.01f, 2, " m");
        ConsoleUi.Drag3Row("Offset", "blinky-offset", ref _configOffsetX, ref _configOffsetY, ref _configOffsetZ, 0f, 0f, 0.1f, 1, " m");

        ConsoleUi.Gap();
        int totalParts = _configCols * _configRows * 2;
        if (ConsoleUi.Button($"CREATE ({totalParts:N0} PARTS)", ConsoleUi.FullWidth, ConsoleButton.Primary, "blinky-create",
                tip: "Each pixel is two engines that thrust against each other, so the grid does not push the vessel."))
            DoBuildGrid();
        ConsoleUi.Message(_createMessage, _createMessageIsError);
    }

    private void RenderGridSection(GridState gs)
    {
        var vehicleId = gs.VehicleId;
        var gridName = gs.GridName;
        var grid = gs.BlinkyGrid.Grid;
        ImGui.PushID($"{vehicleId}_{gridName}");
        if (ConsoleUi.Fold(gridName, "blinky-grid", defaultOpen: true, note: $"{vehicleId}, {grid.Cols} x {grid.Rows}"))
        {
            if (_pendingDestroy.Contains((vehicleId, gridName)))
            {
                ConsoleUi.Warning("Removing its parts...");
                ConsoleUi.Gap();
            }

            float width = ConsoleUi.ButtonColumn(5);
            if (ConsoleUi.Button("OFF", width)) BlinkyGridManager.TurnOff(vehicleId, gridName);
            PatternButton("ALL", PixelPatterns.AllOn);
            PatternButton("ROWS", PixelPatterns.AlternatingRows);
            PatternButton("COLUMNS", PixelPatterns.AlternatingCols);
            PatternButton("CHECKERS", PixelPatterns.Checkerboard);
            ConsoleUi.Gap();

            width = ConsoleUi.ButtonColumn(3);
            if (ConsoleUi.Button("REPAIR FEED", width, tip: "Connects the pixels to the vessel's propellant again. Try it on a scanned grid that stays dark."))
                RepairGridFeed(gs);
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("LOG DIAGNOSIS", width, tip: "Writes why its pixels light or stay dark to the game log.")) DiagnoseGrid(gs);
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("DESTROY", width, ConsoleButton.Danger)) ScheduleDestroy(gs);

            void PatternButton(string label, Func<(int row, int col), bool> pattern)
            {
                ConsoleUi.SameLine();
                if (ConsoleUi.Button(label, width)) BlinkyGridManager.ApplyPattern(vehicleId, gridName, pattern);
            }
        }
        ImGui.PopID();
    }

    /// <summary>Returns the vehicle selected in the vehicle combo, or null.</summary>
    private Vehicle? GetSelectedVehicle()
    {
        var vehicles = VehicleProvider.GetAllVehicles();
        if (_selectedVehicleIndex >= 0 && _selectedVehicleIndex < vehicles.Count)
            return vehicles[_selectedVehicleIndex];
        return null;
    }

    public void Dispose()
    {
        BlinkyGridManager.Clear();
        NonLcdEngineCache.Clear();
        _pendingDestroy.Clear();
    }

    //  Grid Build 

    private void DoBuildGrid()
    {
        var vehicle = GetSelectedVehicle();
        if (vehicle == null)
        {
            SetCreateMessage("Select a vehicle first", true);
            return;
        }

        var vehicleId = vehicle.Id;
        var gridName = _newGridName.ToString().Trim();

        if (!ValidateGridName(gridName, vehicleId))
            return;

        try
        {
            var config = new LcdGridConfig
            {
                Width = _configCols,
                Height = _configRows,
                Spacing = _configSpacing,
                OffsetX = _configOffsetX,
                OffsetY = _configOffsetY,
                OffsetZ = _configOffsetZ,
                PartScale = _configEngineScale,
                EnginePartId = _enginePartId,
                Layout = _configLayoutIndex == 1 ? GridLayout.Cylinder : GridLayout.Flat,
            };

            var grid = LcdGridBuilder.BuildGrid(vehicle, gridName, config);
            if (grid != null)
            {
                BlinkyGridManager.Register(vehicle, gridName, grid);
                SetCreateMessage($"Built grid '{gridName}': {grid.Grid.Cols}x{grid.Grid.Rows} ({grid.OwnedParts.Count} parts)", false);
                _newGridName.Clear();
            }
            else
            {
                SetCreateMessage("Build failed — check console log", true);
            }
        }
        catch (Exception ex)
        {
            SetCreateMessage($"Build error: {ex.Message}", true);
            Console.WriteLine($"blinky: Build error: {ex}");
        }
    }

    //  Global Scan 

    private void DoGlobalScan()
    {
        try
        {
            var (discovered, names) = BlinkyGridManager.ScanAllVehicles();
            if (discovered == 0)
                SetCreateMessage("No blinky grids found on any vehicle", true);
            else
                SetCreateMessage($"Discovered {discovered} grid(s): {string.Join(", ", names)}", false);
        }
        catch (Exception ex)
        {
            SetCreateMessage($"Scan error: {ex.Message}", true);
            Console.WriteLine($"blinky: Global scan error: {ex}");
        }
    }

    //  Destroy 

    private void ScheduleDestroy(GridState gs)
    {
        var capturedVehicleId = gs.VehicleId;
        var capturedGridName = gs.GridName;
        var capturedVehicle = gs.Vehicle;
        var capturedGrid = gs.BlinkyGrid;

        _pendingDestroy.Add((capturedVehicleId, capturedGridName));

        ScheduleDeferred(0, () =>
        {
            Console.WriteLine($"blinky: destroy step 1  shutting down grid '{capturedGridName}'");
            BlinkyGridManager.TurnOff(capturedVehicleId, capturedGridName);
        });
        ScheduleDeferred(2.0, () =>
        {
            try
            {
                Console.WriteLine($"blinky: destroy step 2 — removing parts for grid '{capturedGridName}'");
                LcdGridBuilder.DestroyGrid(capturedVehicle, capturedGrid);
                BlinkyGridManager.Unregister(capturedVehicleId, capturedGridName);
                _pendingDestroy.Remove((capturedVehicleId, capturedGridName));
                SetCreateMessage($"Grid '{capturedGridName}' destroyed", false);
            }
            catch (Exception ex)
            {
                _pendingDestroy.Remove((capturedVehicleId, capturedGridName));
                SetCreateMessage($"Destroy failed: {ex.Message}", true);
                Console.WriteLine($"blinky: Destroy error: {ex}");
            }
        });
    }

    //  Validation 

    private bool ValidateGridName(string gridName, string vehicleId)
    {
        if (string.IsNullOrWhiteSpace(gridName))
        {
            SetCreateMessage("Grid name is required", true);
            return false;
        }
        if (!PixelGrid.IsValidGridName(gridName))
        {
            SetCreateMessage("Grid name must contain only letters, digits, and hyphens (no underscores)", true);
            return false;
        }
        if (BlinkyGridManager.Get(vehicleId, gridName) != null)
        {
            SetCreateMessage($"Grid '{gridName}' already exists for this vehicle", true);
            return false;
        }
        return true;
    }

    //  Helpers 

    private void SetCreateMessage(string msg, bool isError)
    {
        _createMessage = msg;
        _createMessageIsError = isError;
        Console.WriteLine($"blinky: {msg}");
    }

    //  Fuel Feed Repair 

    private void RepairGridFeed(GridState gs)
    {
        try
        {
            int fed = LcdGridBuilder.RepairFuelFeeds(gs.Vehicle, gs.BlinkyGrid);
            int total = gs.BlinkyGrid.Grid.Count * 2;
            SetCreateMessage(fed > 0
                ? $"Grid '{gs.GridName}': {fed}/{total} pixel parts wired to propellant"
                : $"Grid '{gs.GridName}': could not wire any pixel part to propellant — check console log", fed == 0);
        }
        catch (Exception ex)
        {
            SetCreateMessage($"Repair failed: {ex.Message}", true);
            Console.WriteLine($"blinky: Repair error: {ex}");
        }
    }

    //  Ignition Diagnostics 

    /// <summary>
    /// Logs why a grid's pixel engines are or are not lighting. Output goes to
    /// Console.WriteLine, which surfaces in the game's log / debug console.
    ///
    /// A pixel lights only when all of these hold: the vehicle is ignited with a non-zero
    /// throttle, the EngineController is active, and the engine's tank-fed core (PlumbedCore) resolved a
    /// ResourceManager whose ConsumptionOrder reaches at least one tank. That last one is
    /// the usual failure — it needs a connection on a declared feed connector.
    /// </summary>
    private static void DiagnoseGrid(GridState gs)
    {
        Console.WriteLine($"blinky: ===== DIAGNOSE grid '{gs.GridName}' on '{gs.VehicleId}' =====");

        var vehicle = gs.Vehicle;
        var grid = gs.BlinkyGrid.Grid;

        // Vehicle-level engine inputs — no throttle or no ignition means no pixel lights
        Console.WriteLine($"blinky:   vehicle EngineOn (MainIgnite) = {vehicle.IsSet(VehicleEngine.MainIgnite, false)}");
        Console.WriteLine($"blinky:   vehicle.GetManualThrottle()   = {vehicle.GetManualThrottle():F4}");
        Console.WriteLine($"blinky:   vehicle.FlightComputer.BurnMode = {vehicle.FlightComputer.BurnMode} (Auto clears EngineOn every frame)");

        int pairCount = grid.Engines.Count;
        Console.WriteLine($"blinky:   pixel pairs (positions) in grid = {pairCount}");
        if (pairCount == 0)
        {
            Console.WriteLine("blinky:   WARNING: grid has no pixel pairs — grid scan may have failed");
            Console.WriteLine("blinky: ===== END DIAGNOSE =====");
            return;
        }

        // Grid-wide propellant tally — the single most useful number here
        int fedControllers = 0, totalControllers = 0;
        foreach (var controllers in grid.Engines.Values)
        {
            for (int i = 0; i < controllers.Length; i++)
            {
                totalControllers++;
                if (RocketFeedCheck.AnyRocketFed(controllers[i])) fedControllers++;
            }
        }
        Console.WriteLine($"blinky:   controllers reaching propellant = {fedControllers}/{totalControllers}");
        if (fedControllers == 0)
            Console.WriteLine("blinky:   >>> no pixel can light. Press 'Repair Feed' to wire the engines' declared feed connectors to a tank.");

        // Sample the first pixel engine controller in detail
        var firstEntry = System.Linq.Enumerable.First(grid.Engines);
        var (row, col) = firstEntry.Key;
        var sample = firstEntry.Value;
        Console.WriteLine($"blinky:   sampling pixel ({row},{col}): {sample.Length} controller(s)");

        for (int ci = 0; ci < sample.Length; ci++)
            DiagnoseController(sample[ci], ci);

        Console.WriteLine("blinky: ===== END DIAGNOSE =====");
    }

    /// <summary>
    /// Every core driven by this controller. KSA 5889 replaced <c>EngineController.Cores</c> with
    /// <c>Rockets</c>; each <see cref="Rocket"/> exposes its core(s) through <c>Rocket.Cores</c>.
    /// </summary>
    private static List<RocketCore> ControllerCores(EngineController controller)
    {
        var result = new List<RocketCore>();
        var rockets = controller.Rockets;
        if (rockets == null) return result;

        for (int i = 0; i < rockets.Length; i++)
        {
            if (rockets[i] == null) continue;
            var cores = rockets[i].Cores;
            for (int j = 0; j < cores.Length; j++)
                if (cores[j] != null) result.Add(cores[j]);
        }
        return result;
    }

    private static void DiagnoseController(EngineController ctrl, int index)
    {
        var part = ctrl.Parent.FullPart;

        Console.WriteLine($"blinky:   controller[{index}]:");
        Console.WriteLine($"blinky:     IsActive           = {ctrl.IsActive}");
        Console.WriteLine($"blinky:     Parent.FullPart.Id = {part.Id}");
        Console.WriteLine($"blinky:     Part.Stage         = {part.Stage}");
        Console.WriteLine($"blinky:     MinimumThrottle    = {ctrl.MinimumThrottle:F4}");

        var cores = ControllerCores(ctrl);
        if (cores.Count == 0)
        {
            Console.WriteLine("blinky:     Rockets have no cores");
        }
        else
        {
            for (int i = 0; i < cores.Count; i++)
            {
                // The ResourceManager lives on PlumbedCore (KSA 5487), the tank-fed base of
                // Combustor, ThermalCore and AntimatterRamCore; SolidMotor cores legitimately have none.
                if (cores[i] is not PlumbedCore plumbed)
                {
                    Console.WriteLine($"blinky:     core[{i}] '{cores[i].TemplateId}' is not tank-fed (no resource manager)");
                    continue;
                }

                var rm = plumbed.ResourceManager;
                if (rm == null)
                {
                    Console.WriteLine($"blinky:     core[{i}] '{plumbed.TemplateId}': ResourceManager is null");
                    continue;
                }

                var order = rm.ConsumptionOrder;
                int tanks = PropellantFeedDiagnostics.CountTanks(rm);
                Console.WriteLine($"blinky:     core[{i}] '{plumbed.TemplateId}': FlowRule={rm.FlowRule}, levels={order.LevelCount}, tanks={tanks}, feedConnectors={plumbed.FeedConnectors.Length}");

                var feeds = plumbed.FeedConnectors;
                for (int f = 0; f < feeds.Length; f++)
                {
                    var conn = feeds[f].Connection;
                    var other = conn?.OtherPart(part);
                    Console.WriteLine($"blinky:       feed connector '{feeds[f].Id}' -> {(other == null ? "NOT CONNECTED" : $"'{other.Id}' stage={other.Stage}")}");
                }
            }
        }

        Console.WriteLine($"blinky:     Part.Connections.Count = {part.Connections.Count}");
        foreach (var conn in part.Connections)
        {
            var other = conn.OtherPart(part);
            Console.WriteLine($"blinky:       conn -> '{other?.Id}' stage={other?.Stage}");
        }
    }
}
