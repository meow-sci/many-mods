using System.Runtime.CompilerServices;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Every vehicle with wheels from the rover part list, on any body (docs/rovers/integration.md, "Threads and data").
/// <see cref="Refresh"/> runs on the main thread once a frame where the game applies solver results; it rescans a
/// vehicle only when its part tree changed, makes each rover's rig and solver from the part catalogue, and publishes an
/// immutable array that the physics step reads without a lock.
/// </summary>
internal sealed class RoverRegistry(RoverPartList parts, PartCatalogue catalogue)
{
    private static RoverInstance[] _published = [];

    private readonly Dictionary<Vehicle, Entry> _vehicles = new(ReferenceEqualityComparer.Instance);
    private readonly List<RoverInstance> _next = [];
    private readonly List<Vehicle> _gone = [];
    private int _frame;

    private sealed class Entry
    {
        public long Signature;
        public RoverInstance? Rover;
        public int Seen;
    }

    /// <summary>The rovers of the last refresh. Read by worker threads: never changed in place, only replaced.</summary>
    public static RoverInstance[] Published => Volatile.Read(ref _published);

    public ReadOnlySpan<RoverInstance> Rovers => Published;

    public RoverPartList Parts => parts;

    public PartCatalogue Catalogue => catalogue;

    /// <summary>Height grid spacing for new rovers and, through <see cref="SetSpacing"/>, for all.</summary>
    public float Spacing { get; private set; } = RoverInstance.DefaultSpacing;

    /// <summary>Times a part tree was read since start.</summary>
    public int Scans { get; private set; }

    /// <summary>Part trees that could not be read, and the last reason.</summary>
    public int ScanFaults { get; private set; }
    public string? LastScanFault { get; private set; }

    /// <summary>Snapshot lookup on the main thread between refreshes, once per native vehicle.</summary>
    internal RoverInstance? FindForSave(Vehicle vehicle) => _vehicles.GetValueOrDefault(vehicle)?.Rover;

    public RoverInstance? Find(Vehicle vehicle)
    {
        foreach (RoverInstance rover in Published)
            if (rover.Vehicle == vehicle)
                return rover;
        return null;
    }

    /// <summary>Main thread, no solver running.</summary>
    public void SetSpacing(float spacing)
    {
        Spacing = spacing;
        foreach (RoverInstance rover in Published) rover.SetSpacing(spacing);
    }

    private const int RehashFrames = 30;

    /// <summary>Main thread, no solver running: rescans changed vehicles and publishes the rovers.</summary>
    public void Refresh()
    {
        if (parts.Count == 0) return;
        CelestialSystem? system = Universe.CurrentSystem;
        _frame++;
        _next.Clear();
        if (system != null)
        {
            foreach (Vehicle vehicle in system.All.OfType<Vehicle>())
            {
                if (vehicle.IsDisposed) continue;
                if (!_vehicles.TryGetValue(vehicle, out Entry? entry))
                {
                    entry = new Entry { Signature = long.MinValue };
                    _vehicles[vehicle] = entry;
                }
                entry.Seen = _frame;
                // A vehicle outside every physics bubble cannot change its parts: hash it once, then only every
                // RehashFrames frames (review 13), spread over the frames by its own hash.
                bool inBubble = vehicle.TryGetClutterStatics(out _, out ConstraintSim? bubbleSim) && bubbleSim != null;
                if (!inBubble && entry.Signature != long.MinValue && (_frame + (RuntimeHelpers.GetHashCode(vehicle) & 0xffff)) % RehashFrames != 0)
                {
                    if (entry.Rover is { } far)
                    {
                        far.UpdateState = null;
                        _next.Add(far);
                    }
                    continue;
                }
                try
                {
                    long signature = PartScan.Signature(vehicle);
                    if (signature != entry.Signature)
                    {
                        Scans++;
                        RoverLayout? layout = PartScan.Scan(vehicle, parts);
                        if (layout == null) entry.Rover = null;
                        else if (entry.Rover == null) entry.Rover = new RoverInstance(vehicle, layout, signature, Spacing);
                        else entry.Rover.Apply(layout, signature);
                        // Only once read: a failed scan is tried again next frame.
                        entry.Signature = signature;
                    }
                }
                catch (Exception ex)
                {
                    // One vehicle's odd parts must not keep the others from being published.
                    ScanFaults++;
                    LastScanFault = $"{vehicle.Id}: {ex.GetType().Name}: {ex.Message}";
                }
                if (entry.Rover is not { } rover) continue;
                rover.UpdateState = UpdateStateOf(vehicle);
                try
                {
                    rover.Prepare(catalogue);
                }
                catch (Exception ex)
                {
                    ScanFaults++;
                    LastScanFault = $"{vehicle.Id}: rig: {ex.GetType().Name}: {ex.Message}";
                }
                _next.Add(rover);
            }
        }

        _gone.Clear();
        foreach (var (vehicle, entry) in _vehicles)
            if (entry.Seen != _frame)
                _gone.Add(vehicle);
        foreach (Vehicle vehicle in _gone) _vehicles.Remove(vehicle);

        RoverInstance[] current = Published;
        bool same = current.Length == _next.Count;
        for (int i = 0; same && i < current.Length; i++) same = current[i] == _next[i];
        if (!same) Volatile.Write(ref _published, [.. _next]);
    }

    /// <summary>Forgets every rover (on stop).</summary>
    public void Clear()
    {
        _vehicles.Clear();
        Volatile.Write(ref _published, []);
    }

    /// <summary>The worker state the game steps this vehicle with, found through the bubble's own table.</summary>
    private static VehicleUpdateState? UpdateStateOf(Vehicle vehicle)
    {
        if (!vehicle.TryGetClutterStatics(out _, out ConstraintSim? sim) || sim == null) return null;
        foreach (VehicleUpdateState state in sim.HandleToState.Values)
            if (state.ReadOnlyVehicle == vehicle)
                return state;
        return null;
    }
}
