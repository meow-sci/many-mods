using System.Text.Json;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static class TrenchSmokeAgentCommands
{
    [AgentCommand("complex.trenchSmoke", Summary = "The flame trench smoke state, firing sources, native segments and performance.",
        Params = ["enabled:boolean - optionally switch the site smoke on or off"])]
    internal static string Read(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        if (document.RootElement.TryGetProperty("enabled", out var enabled))
            ComplexOptions.TrenchSmoke = enabled.GetBoolean();
        return TrenchSmoke.State().ToJsonString();
    }
}
