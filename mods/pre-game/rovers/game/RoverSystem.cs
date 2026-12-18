using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using MeowSci.PreGame.Rovers.Physics;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The rovers system (docs/systems/rovers.md). Starts by reading the rover part list and putting its hooks into the
/// game: rovers are found in every vehicle's part tree, and in each physics step their wheels read the ground and the
/// obstacles around them and the solver moves them. The rover service and its clock holds join in later steps, all
/// undone by <see cref="Stop"/>.
/// </summary>
public sealed class RoverSystem(IContractRegistry contracts, IClockPace clock, Action<string> log) : ISystem
{
    private const string HarmonyId = "MeowSci.PreGame.Rovers";

    private Harmony? _harmony;

    public string Id => "rovers";

    public string Title => "Rovers";

    public SystemState State { get; private set; } = SystemState.Stopped;

    public string? Problem { get; private set; }

    // Kept for the service to come; nothing is offered or held yet.
    internal IContractRegistry Contracts => contracts;

    /// <summary>The rover service offered to the contract registry while running.</summary>
    internal static RoverService? Service { get; private set; }

    internal IClockPace Clock => clock;

    /// <summary>The running system's registry, for the harness commands; null while stopped.</summary>
    internal static RoverRegistry? Registry { get; private set; }

    /// <summary>Why the part list is incomplete (each file that failed), empty when all is well.</summary>
    internal static IReadOnlyList<string> PartProblems { get; private set; } = [];

    /// <summary>Puts the drive HUD back in its default place (the Mods menu).</summary>
    public static void ResetHudPlace() => RoverHud.ResetPlace();

    /// <summary>Shows or hides the rover window (the Mods menu).</summary>
    public static void ToggleWindow() => RoverWindow.Toggle();

    public const string TuningWindowTitle = RoverTuningWindow.Title;
    public static void ToggleTuningWindow() => RoverTuningWindow.Visible = !RoverTuningWindow.Visible;
    public static void DrawTuningWindow() => RoverTuningWindow.Draw();

    /// <summary>Every rover's set speed to zero (the Mods menu).</summary>
    public static void StopAllRovers() => RoverControl.StopAll();

    public void Start()
    {
        Problem = null;
        RoverViews.Layout = contracts.Find<CameraLayout>() ?? new CameraLayout();
        var problems = new List<string>();
        List<(string Mod, byte[] Json)> json = RoverPartXml.ToJson(problems);
        RoverPartList parts = RoverPartList.Load(json, problems);
        PartProblems = problems;
        if (parts.Count == 0)
        {
            Problem = RoverPartXml.Problem ?? "Rover parts not found: " + string.Join("; ", problems);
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
        Registry = registry;
        Service = new RoverService(registry);
        contracts.Offer<IRoverService>(Service);
        contracts.Offer<IRoverDesignService>(Service);
        foreach (string problem in problems) log("rovers: " + problem);
        if (GameAccess.Problem != null) log("rovers: " + GameAccess.Problem);
        State = SystemState.Running;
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
        if (Service != null)
        {
            contracts.Withdraw<IRoverService>(Service);
            contracts.Withdraw<IRoverDesignService>(Service);
        }
        RoverViews.Layout.Avoid(CameraGroup.Rover, null);
        Service = null;
        Registry?.Clear();
        Registry = null;
        // A failed start will stay Unavailable so the player sees why; only a running system goes back to Stopped.
        if (State == SystemState.Running)
        {
            State = SystemState.Stopped;
            log("rovers: stopped");
        }
    }
}
