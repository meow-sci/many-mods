using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The rovers' settings in <c>ooo-rovers-core.json</c> beside each game save (docs/rovers/integration.md, "Saving"): written after the
/// game writes its save, read when a save is applied, and given to each rover by vehicle id when it next shows up.
/// </summary>
internal static class RoverSaves
{
    private static Dictionary<string, RoverSaved> _pending = new(StringComparer.Ordinal);
    private static Action<string>? _log;

    /// <summary>The last read's outcome, for the window and the harness.</summary>
    public static string Status { get; private set; } = "";

    public static void Apply(Harmony harmony, Action<string> log)
    {
        _log = log;
        Patch(harmony, typeof(UncompressedSave), nameof(UncompressedSave.Write), prefix: nameof(Writing), postfix: nameof(Written));
        Patch(harmony, typeof(UncompressedSave), "ApplyLoaded", prefix: nameof(Loading), postfix: nameof(Loaded));
    }

    public static void Remove(Harmony harmony)
    {
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write)), AccessTools.Method(typeof(RoverSaves), nameof(Written)));
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write)), AccessTools.Method(typeof(RoverSaves), nameof(Writing)));
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded"), AccessTools.Method(typeof(RoverSaves), nameof(Loading)));
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded"), AccessTools.Method(typeof(RoverSaves), nameof(Loaded)));
    }

    private static void Patch(Harmony harmony, Type type, string name, string? prefix = null, string? postfix = null)
    {
        MethodInfo target = AccessTools.Method(type, name, []) ?? throw new MissingMethodException(type.FullName, name);
        harmony.Patch(target, prefix is null ? null : new HarmonyMethod(typeof(RoverSaves), prefix),
            postfix is null ? null : new HarmonyMethod(typeof(RoverSaves), postfix));
    }

    private readonly record struct NewerFiles(byte[]? Tracks, byte[]? Rovers);

    private static void Writing(UncompressedSave __instance, out NewerFiles __state)
    {
        string directory = __instance.Directory.FullName;
        byte[]? rovers = null;
        try { rovers = RoverSaveFile.PreserveNewer(directory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Invoke("rovers: newer-file check failed: " + ex.Message);
        }
        __state = new(TireTracks.PreserveNewerSidecar(directory), rovers);
    }

    private static void Written(UncompressedSave __instance, bool __result, NewerFiles __state)
    {
        if (!__result || RoverSystem.Registry is not { } registry) return;
        TireTracks.SaveSidecar(__instance.Directory.FullName, __state.Tracks);
        try
        {
            string path = Path.Combine(__instance.Directory.FullName, RoverSaveFile.FileName);
            if (__state.Rovers is { } newer)
            {
                File.WriteAllBytes(path, newer);
                Status = "ooo-rovers-core.json of a newer version kept, not overwritten";
                return;
            }
            var live = new List<RoverSaved>();
            foreach (RoverInstance r in registry.Rovers)
                if (!r.Vehicle.IsDisposed)
                    live.Add(new RoverSaved(r.Vehicle.Id, r.PowerOn, r.Keys.Limit, r.Keys.SetSpeed, r.Keys.RideHeight, r.Distance, r.OnWheels,
                        (int)r.SteerKeys, (int)r.Aids, r.SavedJoints(), r.DriveMode, r.Solver?.Drive.RideOffset.ToArray(),
                        r.Assists.Traction, r.Assists.Steering));
            List<RoverSaved> list = RoverSaveFile.Merge(live, _pending);
            File.WriteAllText(path, RoverSaveFile.Write(list));
            Status = $"saved {list.Count} rovers";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "ooo-rovers-core.json not written: " + ex.Message;
            _log?.Invoke("rovers: " + Status);
        }
    }

    private static void Loading(UncompressedSave __instance)
    {
        TireTracks.ClearWorld();
        RoverDust.ClearWorld();
        RoverSound.ClearWorld();
        _pending = new(StringComparer.Ordinal);
        string path = Path.Combine(__instance.Directory.FullName, RoverSaveFile.FileName);
        try
        {
            if (!File.Exists(path)) { Status = "no ooo-rovers-core.json"; return; }
            _pending = RoverSaveFile.Read(File.ReadAllText(path), out bool newer, out string? problem);
            Status = newer ? "ooo-rovers-core.json of a newer version: not used" : problem ?? $"read {_pending.Count} rovers";
            if (problem != null) _log?.Invoke("rovers: " + problem);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "ooo-rovers-core.json not read: " + ex.Message;
            _log?.Invoke("rovers: " + Status);
        }
    }

    private static void Loaded(UncompressedSave __instance) =>
        TireTracks.LoadSidecar(__instance.Directory.FullName);

    /// <summary>Rovers whose saved joints went back into their rig (for the harness).</summary>
    public static int JointsRestored { get; private set; }

    /// <summary>A rover just loaded takes its saved settings. Main thread.</summary>
    public static void ApplyPending(RoverInstance rover)
    {
        if (_pending.Count == 0 || !_pending.Remove(rover.Vehicle.Id, out RoverSaved? s)) return;
        rover.PowerOn = s.Power;
        rover.Keys.Limit = s.Limit > 0 ? s.Limit : 0;
        rover.DriveMode = s.DriveMode;
        rover.Keys.Restore(s.SetSpeed, s.RideHeight);
        rover.Distance = s.Distance;
        rover.SteerKeys = (SteerKeys)s.Steer;
        rover.Assists = s.Assists;
        if (s.RestoreJoints(rover.Solver)) JointsRestored++;
        // Files from before onWheels was saved: a rover resting on the ground (on rails with surface contact) stands on it.
        rover.OnWheels = s.OnWheels ?? (rover.Vehicle.Situation.IsOnRails() && rover.Vehicle.Situation.GetSurfaceContact() != 0);
    }
}
