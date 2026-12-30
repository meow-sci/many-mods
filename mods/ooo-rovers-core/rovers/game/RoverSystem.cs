using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using MeowSci.OutOfOptions.Rovers.Physics;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The rovers system (docs/systems/rovers.md). Starts by reading the rover part list and putting its hooks into the
/// game: rovers are found in every vehicle's part tree, and in each physics step their wheels read the ground and the
/// obstacles around them and the solver moves them. The shared service, its clock holds and the rover hooks are undone by <see cref="Stop"/>.
/// </summary>
public sealed class RoverSystem(IClockPace clock, CameraLayout cameras, Action<string> log) : IOutOfOptionsService
{
    public const string HarmonyId = "MeowSci.OutOfOptions.Rovers";

    private Harmony? _harmony;

    public bool IsRunning { get; private set; }

    public string? Problem { get; private set; }

    private readonly DesignCatalog _designs = new();

    internal static RoverService? Service { get; private set; }

    public IRoverService Rovers => Service ?? throw new InvalidOperationException("OutOfOptions is not running.");

    public IRoverDesignService Designs => Service ?? throw new InvalidOperationException("OutOfOptions is not running.");

    public IClockPace Clock => clock;

    public CameraLayout Cameras => cameras;

    public IReadOnlyList<string> DesignRoots => _designs.Roots;

    public IDisposable RegisterDesignRoot(string directory) => _designs.Register(directory);

    /// <summary>The running system's registry, for the harness commands; null while stopped.</summary>
    internal static RoverRegistry? Registry { get; private set; }

    /// <summary>Why the part list is incomplete (each file that failed), empty when all is well.</summary>
    internal static IReadOnlyList<string> PartProblems { get; private set; } = [];

    /// <summary>Puts the rover's driving and telemetry HUDs back in their default places.</summary>
    public static void ResetHudPlace()
    {
        RoverHud.ResetPlace();
        RoverTelemetryHud.ResetPlace();
    }

    /// <summary>Shows or hides the rover window (the Mods menu).</summary>
    public static void ToggleWindow() => RoverWindow.Toggle();

    /// <summary>Every rover's set speed to zero.</summary>
    public static void StopAllRovers() => RoverControl.StopAll();

    public void Start()
    {
        Problem = null;
        RoverViews.Layout = cameras;
        RoverWindow.Catalog = _designs;
        PrebuiltAssets.Populate(_designs);
        var problems = new List<string>();
        List<(string Mod, byte[] Json)> json = RoverPartXml.ToJson(problems);
        RoverPartList parts = RoverPartList.Load(json, problems);
        PartProblems = problems;
        if (RoverPartXml.Problem is { } failure)
        {
            Problem = failure;
            throw new InvalidOperationException(Problem);
        }
        PartCatalogue catalogue = PartCatalogue.Load(json.Select(d => (d.Mod, (Stream)new MemoryStream(d.Json))), problems);
        GameAccess.Resolve();
        var registry = new RoverRegistry(parts, catalogue);
        _harmony = new Harmony(HarmonyId);
        try
        {
            RoverPatches.Apply(_harmony, registry, clock, log);
            RoverSaves.Apply(_harmony, log);
        }
        catch (Exception ex)
        {
            // Every patch already in goes out again, so nothing runs for a system reported as off.
            try { _harmony.UnpatchAll(HarmonyId); }
            catch (Exception undo) { log("rovers: patches could not all be taken out: " + undo.Message); }
            _harmony = null;
            Problem = "Rovers could not hook into the game: " + ex.Message;
            throw;
        }
        SimulateHook.Reset();
        RoverTuningWindow.LoadSettings(log);
        Registry = registry;
        Service = new RoverService(registry);
        foreach (string problem in problems) log("rovers: " + problem);
        if (GameAccess.Problem != null) log("rovers: " + GameAccess.Problem);
        IsRunning = true;
    }

    public void Stop()
    {
        RoverTuningWindow.Reset();
        RoverTelemetryHud.Reset();
        RoverHotkeys.Open = false;
        DebugViews.Stop();
        if (_harmony != null)
        {
            RoverPatches.Remove(_harmony);
            RoverSaves.Remove(_harmony);
            _harmony = null;
        }
        cameras.Avoid(CameraGroup.Rover, null);
        Service = null;
        Registry?.Clear();
        Registry = null;
        if (IsRunning)
        {
            IsRunning = false;
            log("rovers: stopped");
        }
    }
}
