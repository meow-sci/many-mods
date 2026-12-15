using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A present harness calls these on the main thread with JSON text; without one they are never called.

/// <summary>What a test run can ask and tell pre-game itself (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    private static IClockHold? _testHold;

    [AgentCommand("pregame.state",
        Summary = "pre-game's startup: each system's state and problem (systems.<id>), the clock pace patch, the pace held "
            + "now and why, the chosen time compression and the measured pace (game seconds per real second, last half second; measured only from "
            + "the first call of a pregame command on, so it is null in the first reply).")]
    internal static string State()
    {
        ClockPacer.MeasurePace();
        var systems = new JsonObject();
        var problems = new JsonObject();
        if (Mod.Host is { } host)
            foreach (ISystem system in host.Systems)
            {
                systems[system.Id] = host.StateOf(system).ToString();
                problems[system.Id] = host.ProblemOf(system);
            }
        return new JsonObject
        {
            ["started"] = Mod.Host != null,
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
            ["clockPaceOffered"] = Mod.Contracts?.Find<IClockPace>() != null,
        }.ToJsonString();
    }

    /// <summary>Lets go of the harness's hold; called on unload so a test hold never outlives the mod.</summary>
    internal static void Reset()
    {
        _testHold?.Dispose();
        _testHold = null;
    }

    [AgentCommand("pregame.clock",
        Summary = "Holds the clock at a pace as a system would, or lets it go: tests that the chosen time compression stays "
            + "and only the pace drops.",
        Params = ["pace:number - game seconds per real second; leave out to let go"])]
    internal static string Clock(string parameters)
    {
        using var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var pace = Mod.Pace ?? throw new InvalidOperationException("pre-game did not start");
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
