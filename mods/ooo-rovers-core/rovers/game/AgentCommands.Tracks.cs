using System.Text.Json;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.tireTracks", Summary = "Set the global tire mark budget and inspect track rendering counters.",
        Params = ["count:int - 0 disables, through 8192", "clear:bool - clear all strips", "reset:bool - reset diagnostic counters",
            "persist:bool - save the budget in OutOfOptions user settings", "suppress:bool - gate only the draw for matched profiling",
            "inspectUi:bool - inspect the actual Rover window slider"])]
    internal static string TireTracksCommand(string parameters)
    {
        using var p = Parse(parameters);
        int count = (int)Number(p, "count", TireTracks.Limit);
        TireTracks.SetLimit(count, Flag(p, "persist"));
        if (Flag(p, "clear")) TireTracks.ClearWorld();
        if (Flag(p, "reset")) TireTracks.ResetCounters();
        if (p.RootElement.TryGetProperty("suppress", out JsonElement suppress)) TireTracks.SuppressDraw(suppress.GetBoolean());
        var state = TireTracks.State();
        if (Flag(p, "inspectUi"))
        {
            ConsoleTrace.Enabled = true;
            state["settingsSlider"] = RoverWindow.Visible ? TuningControlRect(RoverWindow.TireTracksControlId) : null;
        }
        return state.ToJsonString();
    }
}
