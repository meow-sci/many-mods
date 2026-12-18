using System;
using System.Text.Json.Nodes;
using MeowSci.Zoomies.Contracts;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A present harness calls these on the main thread with JSON text; without one they are never called.

/// <summary>What a test run can ask and tell pre-game itself (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("pregame.state",
        Summary = "pre-game's startup: launch complex state/problem and the shared Zoomies service connection.")]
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
            ["zoomiesConnected"] = Mod.ZoomiesConnected,
            ["clockPaceOffered"] = Mod.Contracts?.Find<IClockPace>() != null,
        }.ToJsonString();
    }
}
