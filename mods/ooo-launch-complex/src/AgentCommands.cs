using System;
using System.Text.Json.Nodes;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A present harness calls these on the main thread with JSON text; without one they are never called.

/// <summary>What a test run can ask and tell ooo-launch-complex itself (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("ooo-launch-complex.state",
        Summary = "ooo-launch-complex's startup: launch complex state/problem and the shared OutOfOptions service connection.")]
    internal static string State()
    {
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
            ["roverCoreConnected"] = Mod.OutOfOptionsConnected,
            ["clockPaceOffered"] = Mod.Contracts?.Find<IClockPace>() != null,
        }.ToJsonString();
    }
}
