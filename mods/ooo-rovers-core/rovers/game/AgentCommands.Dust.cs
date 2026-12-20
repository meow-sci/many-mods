using System.Text.Json;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.wheelDust", Summary = "Tune wheel dust and report native emitter, sampled contact and particle counters.",
        Params = ["enabled:bool", "amount:number", "size:number", "kick:number", "lifetime:number", "opacity:number", "haze:bool", "persist:bool", "reset:bool"])]
    internal static string WheelDustCommand(string parameters)
    {
        using var p = Parse(parameters);
        var current = RoverDust.Settings;
        bool enabled = p.RootElement.TryGetProperty("enabled", out JsonElement value) ? value.GetBoolean() : current.Enabled;
        bool haze = p.RootElement.TryGetProperty("haze", out value) ? value.GetBoolean() : current.Haze;
        RoverDust.Set(new DustSettings(enabled, (float)Number(p, "amount", current.Amount), (float)Number(p, "size", current.Size),
            (float)Number(p, "kick", current.Kick), (float)Number(p, "lifetime", current.Lifetime),
            (float)Number(p, "opacity", current.Opacity), haze), Flag(p, "persist"));
        if (Flag(p, "reset")) RoverDust.ResetCounters();
        return RoverDust.State().ToJsonString();
    }
}
