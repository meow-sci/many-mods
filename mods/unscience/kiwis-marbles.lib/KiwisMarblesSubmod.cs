using System;
using System.Collections.Generic;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.KiwisMarblesLib;

public sealed partial class KiwisMarblesSubmod : ISubmod
{
    public string Name => "Kiwi's Marbles - Destroyer of Worlds";
    public string Tooltip => "Weld planets and moons together. For science.";

    /// <summary>Set by <see cref="Initialize"/>; read by <see cref="KiwisMarblesPatches"/>'s solver prefix.</summary>
    public static KiwisMarblesSubmod? Instance { get; private set; }

    private readonly List<CelestialWeldEntry> _welds = new();

    /// <summary>Welds removed from the UI whose orbit restore must wait for the next solver-safe window.</summary>
    private readonly List<CelestialWeldEntry> _pendingRestores = new();
    private int _pendingSourceIndex;
    private int _pendingTargetIndex;
    private float3 _pendingOffset = new(0f, 0f, 0f);
    private int _pendingOffsetScaleIndex = 1; // 0=m, 1=km, 2=Mm, 3=Gm
    private string? _weldError;
    private readonly Dictionary<int, (float3 proxy, int scaleIndex)> _weldEditState = new();
    private readonly Dictionary<int, (float lon, float lat, float radialKm, bool surfaceMode)> _weldSurfaceState = new();
    private readonly ConsoleFilterCombo _sourcePicker = new("km-source");
    private readonly ConsoleFilterCombo _targetPicker = new("km-target");

    private static readonly string[] OffsetScaleLabels = { "m", "km", "Mm", "Gm" };
    private static readonly string[] PlacementNames = { "OFFSET", "SURFACE" };
    private static readonly double[] OffsetScaleFactors = { 1.0, 1_000.0, 1_000_000.0, 1_000_000_000.0 };

    public void Initialize()
    {
        Instance = this;
    }

    /// <summary>
    /// Render-loop tick. Intentionally empty: celestial mutation from here races the orbit-solver
    /// workers and gets overwritten by their staged results. All weld work happens in
    /// <see cref="UpdateBeforeVehicleSolvers"/>, driven by <see cref="KiwisMarblesPatches"/>.
    /// </summary>
    public void Update(double dt) { }

    /// <summary>
    /// Applies pending orbit restores and every active weld. Must be called from the
    /// <c>Universe.ExecuteNextVehicleSolvers</c> prefix (main thread, solvers drained, results applied,
    /// next sim step not yet queued) — see <see cref="CelestialWeldEngine"/> for the timing contract.
    /// </summary>
    public void UpdateBeforeVehicleSolvers()
    {
        if (_pendingRestores.Count > 0)
        {
            foreach (var entry in _pendingRestores)
                TryRestoreOrbit(entry);
            _pendingRestores.Clear();
        }

        if (_welds.Count == 0) return;

        List<CelestialWeldEntry>? toRemove = null;
        foreach (var weld in _welds)
        {
            if (!CelestialWeldEngine.UpdateWeld(weld))
                (toRemove ??= new List<CelestialWeldEntry>()).Add(weld);
        }

        if (toRemove == null) return;
        foreach (var weld in toRemove)
            RemoveWeld(weld);
    }

    private static void TryRestoreOrbit(CelestialWeldEntry entry)
    {
        try
        {
            CelestialWeldEngine.RestoreOrbit(entry);
            Console.WriteLine($"unscience/kiwis-marbles: Restored original orbit for {entry.Source.Id}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"unscience/kiwis-marbles: Failed to restore orbit for {entry.Source.Id}: {ex.Message}");
        }
    }

    public void RenderContent()
    {
        RenderCreateSection();

        ConsoleUi.Section($"Welds ({_welds.Count})");
        if (_welds.Count == 0) ConsoleUi.Hint("No welds yet.");
        CelestialWeldEntry? toRemove = null;
        for (int i = 0; i < _welds.Count; i++)
        {
            ImGui.PushID(_welds[i].Source.Id);
            RenderWeldSection(_welds[i], i, ref toRemove);
            ImGui.PopID();
        }
        if (toRemove != null) RemoveWeld(toRemove);
    }

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New weld", first: true);
        var celestials = CelestialProvider.GetAllCelestials();
        var orbiters = CelestialProvider.GetAllOrbiters();
        if (celestials.Count == 0 || orbiters.Count == 0)
        {
            ConsoleUi.Hint("There is nothing to weld in this system.");
            return;
        }
        _pendingSourceIndex = Math.Clamp(_pendingSourceIndex, 0, celestials.Count - 1);
        _pendingTargetIndex = Math.Clamp(_pendingTargetIndex, 0, orbiters.Count - 1);

        if (_sourcePicker.Row("Source", celestials, static c => c.Id, _pendingSourceIndex, out int picked, tip: "The planet or moon that moves."))
            _pendingSourceIndex = picked;
        if (_targetPicker.Row("Target", orbiters, static o => o.Id, _pendingTargetIndex, out picked, tip: "What it follows: a vessel, a planet, a moon or an orbiting star."))
            _pendingTargetIndex = picked;
        var source = celestials[_pendingSourceIndex];
        var target = orbiters[_pendingTargetIndex];
        bool same = (IOrbiter)source == target;

        ConsoleUi.Gap();
        ConsoleUi.Drag3Row("Offset", "km-offset", ref _pendingOffset, 0f, 0f, 1f, 2, tip: "From the target's centre, in the unit below.");
        ConsoleUi.ChoiceRow("Unit", "km-unit", OffsetScaleLabels, ref _pendingOffsetScaleIndex);
        double scale = OffsetScaleFactors[_pendingOffsetScaleIndex];

        // Resting on a body's surface (planets, moons and, since KSA 5638, orbiting stars).
        if (target is not Vehicle && !same)
        {
            double distance = target.MeanRadius + source.MeanRadius;
            float along = (float)(distance / scale);
            ConsoleUi.BeginWideRow("Touching along");
            float width = ConsoleUi.ButtonColumn(3);
            if (ConsoleUi.Button("+X", width, id: "km-surface-x")) _pendingOffset = new float3(along, 0f, 0f);
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("+Y", width, id: "km-surface-y")) _pendingOffset = new float3(0f, along, 0f);
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("+Z", width, id: "km-surface-z")) _pendingOffset = new float3(0f, 0f, along);
            ConsoleUi.EndWideRow($"Surfaces touch at {FormatKm(distance)}: {FormatKm(target.MeanRadius)} + {FormatKm(source.MeanRadius)}.");
        }

        ConsoleUi.Gap();
        if (ConsoleUi.Button("CREATE WELD", ConsoleUi.FullWidth, ConsoleButton.Primary, "km-create", !same))
            InitiateWeld(source, target, new double3(_pendingOffset.X * scale, _pendingOffset.Y * scale, _pendingOffset.Z * scale));
        if (same) ConsoleUi.Hint("Pick two different bodies.");
        else ConsoleUi.Message(_weldError, true);
    }

    private void RenderWeldSection(CelestialWeldEntry weld, int i, ref CelestialWeldEntry? toRemove)
    {
        if (!ConsoleUi.Fold(weld.Source.Id, "km-weld", defaultOpen: true, "to " + weld.Target.Id, first: i == 0)) return;

        if (!_weldEditState.TryGetValue(i, out var edit))
            edit = (InUnit(weld.Offset, OffsetScaleFactors[1]), 1);
        var (proxy, unit) = edit;
        bool onBody = weld.Target is not Vehicle;
        if (!_weldSurfaceState.TryGetValue(i, out var surface))
        {
            var (lon, lat) = OffsetToLonLat(weld.Offset);
            surface = (lon, lat, 0f, false);
        }

        ConsoleUi.Readout("Orbits", weld.Source.Parent?.Id ?? "unknown");
        bool wasOnSurface = surface.surfaceMode;
        if (onBody)
        {
            int placement = wasOnSurface ? 1 : 0;
            if (ConsoleUi.ChoiceRow("Place by", "km-placement", PlacementNames, ref placement,
                    "Surface holds it on the target's surface at a longitude and latitude."))
                surface.surfaceMode = placement == 1;
        }

        if (onBody && surface.surfaceMode)
        {
            double distance = weld.Target.MeanRadius + weld.Source.MeanRadius;
            if (!wasOnSurface)
            {
                (surface.lon, surface.lat) = OffsetToLonLat(weld.Offset);
                surface.radialKm = 0f;
            }
            bool changed = !wasOnSurface;
            changed |= ConsoleUi.DragRow("Longitude", "km-lon", ref surface.lon, -360f, 360f, 0.3f, 1, "°");
            changed |= ConsoleUi.DragRow("Latitude", "km-lat", ref surface.lat, -360f, 360f, 0.3f, 1, "°");
            changed |= ConsoleUi.DragRow("Altitude", "km-alt", ref surface.radialKm, 0f, 0f, 1f, 1, " km",
                $"0 means the surfaces touch, at {FormatKm(distance)}.");
            if (changed)
            {
                double actual = distance + surface.radialKm * 1_000.0;
                double lonRad = surface.lon * Math.PI / 180.0, latRad = surface.lat * Math.PI / 180.0;
                weld.Offset = new double3(
                    actual * Math.Cos(latRad) * Math.Cos(lonRad),
                    actual * Math.Cos(latRad) * Math.Sin(lonRad),
                    actual * Math.Sin(latRad));
                proxy = InUnit(weld.Offset, OffsetScaleFactors[unit]);
            }
        }
        else
        {
            if (ConsoleUi.ChoiceRow("Unit", "km-weld-unit", OffsetScaleLabels, ref unit))
                proxy = InUnit(weld.Offset, OffsetScaleFactors[unit]);
            if (ConsoleUi.Drag3Row("Offset", "km-weld-offset", ref proxy, 0f, 0f, 1f, 2))
            {
                double factor = OffsetScaleFactors[unit];
                weld.Offset = new double3(proxy.X * factor, proxy.Y * factor, proxy.Z * factor);
            }
        }
        _weldEditState[i] = (proxy, unit);
        if (onBody) _weldSurfaceState[i] = surface;

        ConsoleUi.Gap();
        if (ConsoleUi.Button("UNWELD", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "km-unweld",
                tip: "It returns to its own orbit.")) toRemove = weld;
    }

    private static float3 InUnit(double3 offset, double factor) =>
        new((float)(offset.X / factor), (float)(offset.Y / factor), (float)(offset.Z / factor));

    public void Dispose()
    {
        // Best-effort restore on unload: the solver prefix is being removed, so there is no later safe
        // window. Hosts call this from [StarMapUnload] on the main thread.
        foreach (var weld in _welds)
            if (weld.OriginalOrbit != null) TryRestoreOrbit(weld);
        foreach (var entry in _pendingRestores)
            TryRestoreOrbit(entry);
        _welds.Clear();
        _pendingRestores.Clear();

        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    private void InitiateWeld(Celestial source, IOrbiter target, double3 offset)
    {
        foreach (var weld in _welds)
        {
            if (weld.Source == source)
            {
                _weldError = $"{source.Id} is already welded as a source.";
                return;
            }
        }

        // The source moves under the target's parent, so it must not already be one of the target's ancestors
        // (the same rule scene restore enforces).
        for (IParentBody? ancestor = target.Parent; ancestor != null; ancestor = (ancestor as IOrbiter)?.Parent)
        {
            if (!ReferenceEquals(ancestor, source)) continue;
            _weldError = $"{target.Id} orbits {source.Id}; welding would make {source.Id} its own ancestor.";
            return;
        }

        _weldError = null;
        _welds.Add(new CelestialWeldEntry { Source = source, Target = target, Offset = offset, OriginalOrbit = source.Orbit });
        _pendingOffset = new float3(0f, 0f, 0f);
        SortWelds();
        Console.WriteLine($"unscience/kiwis-marbles: Welded {source.Id} to {target.Id}");
    }

    private void RemoveWeld(CelestialWeldEntry entry)
    {
        int idx = _welds.IndexOf(entry);
        _welds.Remove(entry);

        // Restore is deferred to the solver-safe window (UpdateBeforeVehicleSolvers); doing it here
        // (render loop) would race the in-flight CelestialUpdateTask for this body.
        if (entry.OriginalOrbit != null)
            _pendingRestores.Add(entry);

        _weldEditState.Remove(idx);
        var shifted = new Dictionary<int, (float3, int)>();
        foreach (var kv in _weldEditState)
        {
            int newKey = kv.Key > idx ? kv.Key - 1 : kv.Key;
            shifted[newKey] = kv.Value;
        }
        _weldEditState.Clear();
        foreach (var kv in shifted)
            _weldEditState[kv.Key] = kv.Value;

        _weldSurfaceState.Remove(idx);
        var shiftedSurf = new Dictionary<int, (float, float, float, bool)>();
        foreach (var kv in _weldSurfaceState)
        {
            int newKey = kv.Key > idx ? kv.Key - 1 : kv.Key;
            shiftedSurf[newKey] = kv.Value;
        }
        _weldSurfaceState.Clear();
        foreach (var kv in shiftedSurf)
            _weldSurfaceState[kv.Key] = kv.Value;

        Console.WriteLine($"unscience/kiwis-marbles: Unwelded {entry.Source.Id} from {entry.Target.Id}");
    }

    private void SortWelds()
    {
        var sorted = CelestialWeldEngine.TopologicalSort(_welds);
        _welds.Clear();
        foreach (var w in sorted)
            _welds.Add(w);
        _weldEditState.Clear();
        _weldSurfaceState.Clear();
    }

    private static (float lon, float lat) OffsetToLonLat(double3 offset)
    {
        double len = Math.Sqrt(offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z);
        if (len < 1e-10) return (0f, 0f);
        double lat = Math.Asin(Math.Clamp(offset.Z / len, -1.0, 1.0)) * (180.0 / Math.PI);
        double lon = Math.Atan2(offset.Y, offset.X) * (180.0 / Math.PI);
        return ((float)lon, (float)lat);
    }

    private static string FormatKm(double meters)
    {
        if (meters >= 1e9) return $"{meters / 1e9:G4} Gm";
        if (meters >= 1e6) return $"{meters / 1e6:G4} Mm";
        return $"{meters / 1e3:G4} km";
    }
}
