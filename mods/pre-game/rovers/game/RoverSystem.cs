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

    internal IClockPace Clock => clock;

    /// <summary>The running system's registry, for the harness commands; null while stopped.</summary>
    internal static RoverRegistry? Registry { get; private set; }

    /// <summary>Why the part list is incomplete (each file that failed), empty when all is well.</summary>
    internal static IReadOnlyList<string> PartProblems { get; private set; } = [];

    /// <summary>Puts the drive HUD back in its default place (the Mods menu).</summary>
    public static void ResetHudPlace() => RoverHud.ResetPlace();

    /// <summary>Every rover's set speed to zero (the Mods menu).</summary>
    public static void StopAllRovers() => RoverControl.StopAll();

    public void Start()
    {
        Problem = null;
        var problems = new List<string>();
        string folder = Path.Combine(Path.GetDirectoryName(typeof(RoverSystem).Assembly.Location) ?? ".", "RoverParts");
        RoverPartList parts = RoverPartList.Load(folder, problems);
        PartProblems = problems;
        if (parts.Count == 0)
        {
            Problem = "Rover parts not found: " + string.Join("; ", problems);
            throw new InvalidOperationException(Problem);
        }
        PartCatalogue catalogue = LoadCatalogue(folder, problems);
        GameAccess.Resolve();
        var registry = new RoverRegistry(parts, catalogue);
        _harmony = new Harmony(HarmonyId);
        try
        {
            RoverPatches.Apply(_harmony, registry, clock, log);
        }
        catch (Exception ex)
        {
            _harmony = null;
            Problem = "Rovers could not hook into the game: " + ex.Message;
            throw;
        }
        SimulateHook.Reset();
        Registry = registry;
        foreach (string problem in problems) log("rovers: " + problem);
        if (GameAccess.Problem != null) log("rovers: " + GameAccess.Problem);
        State = SystemState.Running;
    }

    // The physics catalogue from the same files: every number the rig and the solver need.
    private static PartCatalogue LoadCatalogue(string folder, List<string> problems)
    {
        var streams = new List<(string, Stream)>();
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                streams.Add((Path.GetFileName(file), File.OpenRead(file)));
            return PartCatalogue.Load(streams, problems);
        }
        finally
        {
            foreach (var (_, stream) in streams) stream.Dispose();
        }
    }

    public void Stop()
    {
        if (_harmony != null)
        {
            RoverPatches.Remove(_harmony);
            _harmony = null;
        }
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
