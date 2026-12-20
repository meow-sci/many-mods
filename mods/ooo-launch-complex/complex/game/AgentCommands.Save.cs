using System;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness command for saving and other mods' scene files (docs/game-tests.md, complex-save).</summary>
internal static class SaveAgentCommands
{
    [AgentCommand("complex.saved",
        Summary = "The launch complex's saved section: what the last save or load did (last), the section as it would be written now "
            + "(state), whether the save hooks are in, and what other mods' ComplexScenes files added or why they were skipped "
            + "(extensions, added, skipped). Use game.save and game.load for the round trip.",
        Params = [])]
    internal static string Saved(string parameters)
    {
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        var extensions = new JsonArray();
        int skipped = 0;
        foreach (string line in system.Extensions)
        {
            extensions.Add(line);
            if (line.Contains(" skipped: ", StringComparison.Ordinal)) skipped++;
        }
        return new JsonObject
        {
            ["installed"] = ComplexSaves.Installed,
            ["problem"] = system.SaveProblem,
            ["last"] = ComplexSaves.Last,
            ["state"] = JsonNode.Parse(ComplexSaves.Capture(system).WriteInto(null))?["launchComplex"]?.DeepClone(),
            ["extensions"] = extensions,
            ["added"] = system.Extensions.Count - skipped,
            ["skipped"] = skipped,
            ["interactables"] = system.Scene?.Interactables.Count,
            ["places"] = system.Scene?.Places.Count,
            ["pieces"] = system.Scene?.Pieces.Count,
        }.ToJsonString();
    }
}
