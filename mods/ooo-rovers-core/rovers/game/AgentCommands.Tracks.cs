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
        var core = typeof(MeowSci.SurfaceMarks.ContactPolicy).Assembly;
        state["core"] = core.Location;
        state["privateCore"] = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(core)
            == System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(AgentCommands).Assembly);
        if (Flag(p, "inspectUi"))
        {
            ConsoleTrace.Enabled = true;
            state["settingsSlider"] = RoverWindow.Visible ? TuningControlRect(RoverWindow.TireTracksControlId) : null;
        }
        return state.ToJsonString();
    }

    [AgentCommand("rover.inspectTrack", Summary = "Frame a retained wheel strip on the controlled vehicle's body.",
        Params = ["back:int - index from newest on this body", "height:float - metres above strip",
            "behind:float - metres behind strip", "side:float - metres to the right", "fov:float - vertical degrees"])]
    internal static string InspectTrack(string parameters)
    {
        using var p = Parse(parameters);
        TireTracks.Inspect((int)Number(p, "back", 0), Number(p, "height", 1.1), Number(p, "behind", 1.6),
            Number(p, "side", 0.6), (float)Number(p, "fov", 14));
        return "{}";
    }
}
