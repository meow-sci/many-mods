using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Only present on the saved root of a vehicle in universe.xml. Never a live part module.</summary>
[XmlType(Element)]
public sealed class RoverGameData : ModuleBase.SaveDataBase
{
    internal const string Element = "OutOfOptionsRoverState";
    internal const string CurrentSchema = "1";

    [XmlAttribute] public string Schema = CurrentSchema;
    public RoverControlsXml? Controls;
    public RoverFlightXml? Flight;
    [XmlAnyAttribute] public XmlAttribute[]? ExtraAttributes;
    [XmlAnyElement] public XmlElement[]? ExtraElements;
    public override void OnDataLoad(Mod mod) { }

    internal static RoverGameData Capture(RoverInstance rover) => new()
    {
        InstanceOf = Element,
        Controls = RoverControlsXml.From(rover.Controls),
        Flight = new RoverFlightXml
        {
            SetSpeed = XmlConvert.ToString(rover.Keys.SetSpeed),
            Distance = XmlConvert.ToString(rover.Distance),
            OnWheels = XmlConvert.ToString(rover.OnWheels),
            Pose = rover.Solver is { } solver && rover.PoseLayout is { } layout
                ? RoverPoseXml.Capture(solver, layout) : null,
        },
    };
}

/// <summary>Snapshot the live rover only at the game-save boundary. Vehicle exports, clones and
/// editor history use the same part serializer but must never inherit runtime state.</summary>
internal static class RoverSaves
{
    // Bind to the actual loaded vehicle, not a reusable name. Distant vehicles can remain without
    // a solver through several saves. Unsupported records pass through untouched for their lifetime.
    private static readonly ConditionalWeakTable<Vehicle, RoverGameData> Pending = new();
    private static Action<string>? _log;
    public static string Status { get; private set; } = "";
    public static int JointsRestored { get; private set; }

    public static void Apply(Harmony harmony, Action<string> log)
    {
        _log = log;
        harmony.Patch(AccessTools.Method(typeof(GameSave), nameof(GameSave.Populate), []),
            postfix: new HarmonyMethod(typeof(RoverSaves), nameof(Populated)));
        harmony.Patch(AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write), []),
            prefix: new HarmonyMethod(typeof(RoverSaves), nameof(Writing)),
            postfix: new HarmonyMethod(typeof(RoverSaves), nameof(Written)));
        harmony.Patch(AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded", []),
            prefix: new HarmonyMethod(typeof(RoverSaves), nameof(Loading)),
            postfix: new HarmonyMethod(typeof(RoverSaves), nameof(Loaded)));
    }

    public static void Remove(Harmony harmony)
    {
        harmony.Unpatch(AccessTools.Method(typeof(GameSave), nameof(GameSave.Populate)), HarmonyPatchType.Postfix, harmony.Id);
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write)), HarmonyPatchType.All, harmony.Id);
        harmony.Unpatch(AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded"), HarmonyPatchType.All, harmony.Id);
        Pending.Clear();
        _log = null;
    }

    private static void Populated(GameSave __instance)
    {
        if (RoverSystem.Registry is not { } registry || Universe.CurrentSystem is not { } system) return;
        int count = 0;
        foreach (var savedSystem in __instance.UniverseData.CelestialSystems)
        foreach (var data in savedSystem.Vehicles)
        {
            if (data.RootPartInstance is not { } root || !system.All.TryGet(data.Id, out Vehicle? vehicle) || vehicle == null) continue;
            try
            {
                if (!Pending.TryGetValue(vehicle, out var snapshot))
                {
                    if (registry.FindForSave(vehicle) is not { } rover) continue;
                    snapshot = RoverGameData.Capture(rover);
                }
                root.Components.Add(snapshot);
                count++;
            }
            catch (Exception ex) { _log?.Invoke($"rovers: cannot capture {data.Id}: {ex.Message}"); }
        }
        Status = $"captured {count} rovers in universe.xml";
    }

    private static void Writing(UncompressedSave __instance, out byte[]? __state) =>
        __state = TireTracks.PreserveNewerSidecar(__instance.Directory.FullName);

    private static void Written(UncompressedSave __instance, bool __result, byte[]? __state)
    {
        if (__result) TireTracks.SaveSidecar(__instance.Directory.FullName, __state);
    }

    private static void Loading()
    {
        TireTracks.ClearWorld();
        RoverDust.ClearWorld();
        RoverSound.ClearWorld();
        Pending.Clear();
        JointsRestored = 0;
    }

    private static void Loaded(UncompressedSave __instance)
    {
        TireTracks.LoadSidecar(__instance.Directory.FullName);
        if (Universe.CurrentSystem is not { } system) return;
        int count = 0;
        foreach (var savedSystem in __instance.UniverseData.CelestialSystems)
        foreach (var data in savedSystem.Vehicles)
        {
            if (data.RootPartInstance is not { } root) continue;
            foreach (var component in root.Components)
            {
                if (component is not RoverGameData snapshot) continue;
                if (system.All.TryGet(data.Id, out Vehicle? vehicle) && vehicle != null)
                {
                    Pending.AddOrUpdate(vehicle, snapshot);
                    count++;
                }
                break;
            }
        }
        Status = $"read {count} rovers from universe.xml";
    }

    // Main thread after rig construction and before the first drive command.
    public static void ApplyPending(RoverInstance rover)
    {
        if (!Pending.TryGetValue(rover.Vehicle, out var data) || data.Schema != RoverGameData.CurrentSchema) return;
        Pending.Remove(rover.Vehicle);
        var flight = data.Flight;
        if (data.Controls != null)
            rover.ApplyControls(data.Controls.Read(), RoverControlsXml.Number(flight?.SetSpeed));
        if (flight == null) return;
        rover.Distance = flight.ReadDistance();
        rover.OnWheels = RoverControlsXml.Flag(flight.OnWheels, rover.OnWheels);
        if (flight.Pose != null && rover.Solver is { } solver && rover.PoseLayout is { } layout)
        {
            if (flight.Pose.Restore(solver, layout)) JointsRestored++;
            else _log?.Invoke($"rovers: skipped incompatible saved suspension pose for {rover.Vehicle.Id}");
        }
    }
}
