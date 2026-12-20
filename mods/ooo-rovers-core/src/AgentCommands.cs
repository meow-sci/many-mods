using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using HarmonyLib;
using MeowSci.OutOfOptions.Rovers;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A present harness calls these on the main thread with JSON text; without one they are never called.

/// <summary>What a test run can ask and tell OutOfOptions itself (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    private static IClockHold? _testHold;

    [AgentCommand("ooo-rovers-core.state",
        Summary = "OutOfOptions's startup: each system's state and problem (systems.<id>), the clock pace patch, the pace held "
            + "now and why, the chosen time compression and the measured pace (game seconds per real second, last half second; measured only from "
            + "the first call of a ooo-rovers-core command on, so it is null in the first reply).")]
    internal static string State()
    {
        ClockPacer.MeasurePace();
        var systems = new JsonObject();
        var problems = new JsonObject();
        if (Mod.System is { } system)
        {
            systems["rovers"] = system.IsRunning ? "Running" : Mod.StartupError == null ? "Stopped" : "Unavailable";
            problems["rovers"] = system.Problem ?? Mod.StartupError;
        }
        return new JsonObject
        {
            ["started"] = Mod.System?.IsRunning == true,
            ["startupError"] = Mod.StartupError,
            ["systems"] = systems,
            ["problems"] = problems,
            ["clock"] = new JsonObject
            {
                ["pacer"] = ClockPacer.IsApplied,
                ["error"] = ClockPacer.Error,
                ["held"] = Mod.Pace?.Current,
                ["reason"] = Mod.Pace?.Reason,
                ["lastLimit"] = double.IsFinite(ClockPacer.LastLimit) ? Math.Round(ClockPacer.LastLimit, 4) : null,
                ["chosenSpeed"] = Universe.GetSimulationSpeed(),
                ["measuredPace"] = double.IsFinite(ClockPacer.MeasuredPace) ? Math.Round(ClockPacer.MeasuredPace, 2) : null,
            },
            ["clockPaceOffered"] = Mod.Pace != null,
            ["designRoots"] = JsonSerializer.SerializeToNode(Mod.System?.DesignRoots ?? []),
            ["contractAssemblyCopies"] = AppDomain.CurrentDomain.GetAssemblies().Count(a =>
                a.GetName().Name == typeof(IOutOfOptionsService).Assembly.GetName().Name),
            ["harmony"] = new JsonObject
            {
                ["rovers"] = new Harmony(RoverSystem.HarmonyId).GetPatchedMethods().Count(),
                ["clock"] = new Harmony(Mod.HarmonyId).GetPatchedMethods().Count(),
                ["partXml"] = new Harmony(RoverPartXml.HarmonyId).GetPatchedMethods().Count(),
                ["seats"] = new Harmony(OpenSeats.HarmonyId).GetPatchedMethods().Count(),
                ["duplicates"] = DuplicatePatches(),
                ["simulate"] = PatchOrder(typeof(ConstraintSim), nameof(ConstraintSim.Simulate)),
                ["applyVehicleSolvers"] = PatchOrder(typeof(Universe), nameof(Universe.ApplyVehicleSolvers)),
            },
        }.ToJsonString();
    }

    private static JsonObject PatchOrder(Type type, string method)
    {
        var patches = Harmony.GetPatchInfo(AccessTools.Method(type, method));
        return new JsonObject
        {
            ["prefixes"] = PatchList(patches?.Prefixes),
            ["postfixes"] = PatchList(patches?.Postfixes),
        };

        // The same-priority hooks use registration order unless an explicit dependency is specified.
        static JsonNode? PatchList(IEnumerable<Patch>? entries) => JsonSerializer.SerializeToNode(
            entries?.OrderByDescending(p => p.priority).ThenBy(p => p.index)
                .Select(p => new { p.owner, method = p.PatchMethod.Name, p.priority, p.index }));
    }

    private static int DuplicatePatches()
    {
        string[] owners = [Mod.HarmonyId, RoverSystem.HarmonyId, RoverPartXml.HarmonyId, OpenSeats.HarmonyId];
        int duplicates = 0;
        foreach (var target in Harmony.GetAllPatchedMethods())
        {
            var patches = Harmony.GetPatchInfo(target);
            if (patches == null) continue;
            foreach (var set in new[] { patches.Prefixes, patches.Postfixes, patches.Transpilers, patches.Finalizers })
                duplicates += set.Where(p => owners.Contains(p.owner))
                    .GroupBy(p => (p.owner, p.PatchMethod)).Sum(group => group.Count() - 1);
        }
        return duplicates;
    }

    /// <summary>Lets go of the harness's hold; called on unload so a test hold never outlives the mod.</summary>
    internal static void Reset()
    {
        _testHold?.Dispose();
        _testHold = null;
    }

    [AgentCommand("ooo-rovers-core.clock",
        Summary = "Holds the clock at a pace as a system would, or lets it go: tests that the chosen time compression stays "
            + "and only the pace drops.",
        Params = ["pace:number - game seconds per real second; leave out to let go"])]
    internal static string Clock(string parameters)
    {
        using var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var pace = Mod.Pace ?? throw new InvalidOperationException("OutOfOptions did not start");
        if (p.RootElement.TryGetProperty("pace", out JsonElement value) && value.ValueKind == JsonValueKind.Number)
        {
            _testHold ??= pace.Hold("harness");
            _testHold.MaximumPace = value.GetDouble();
        }
        else
        {
            Reset();
        }
        return State();
    }
}
