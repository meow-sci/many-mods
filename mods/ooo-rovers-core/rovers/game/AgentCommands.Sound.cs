using System.Text.Json;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.sound", Summary = "Tune rover sounds and report running voices, motor notes, hits, channel counts and profiler rows.",
        Params = ["enabled:bool", "motors:number - 0 to 1.5", "impacts:number - 0 to 1.5", "airless:number - 0 to 1", "persist:bool", "reset:bool"])]
    internal static string SoundCommand(string parameters)
    {
        using var p = Parse(parameters);
        var current = RoverSound.Settings;
        bool enabled = p.RootElement.TryGetProperty("enabled", out JsonElement value) ? value.GetBoolean() : current.Enabled;
        var next = new SoundSettings(enabled, (float)Number(p, "motors", current.Motors), (float)Number(p, "impacts", current.Impacts),
            (float)Number(p, "airless", current.Airless));
        if (next != current || Flag(p, "persist")) RoverSound.Set(next, Flag(p, "persist"));
        if (Flag(p, "reset")) RoverSound.ResetCounters();
        return RoverSound.State().ToJsonString();
    }
}
