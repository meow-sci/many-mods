using System.Text.Json;
using KSA;

namespace MeowSci.SaveStateTest;

internal static class AgentCommands
{
    private static ChannelModule[] Modules()
    {
        var tree = Program.Editor is { } editor ? editor.EditingSpace.Parts : Program.ControlledVehicle?.Parts;
        return tree?.Parts.ToArray().SelectMany(p => p.Modules.Get<ChannelModule>().ToArray()).ToArray() ?? [];
    }

    [AgentCommand("sst.state", Summary = "Channels on the editor craft or controlled vehicle in part order.")]
    internal static object State() => new { editing = Program.Editor != null, channels = Modules().Select(m => m.Channel).ToArray() };

    [AgentCommand("sst.select", Summary = "Use the same channel edit as the dropdown.", Params = ["index:int", "channel:int!"])]
    internal static object Select(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var p = doc.RootElement;
        var module = Modules()[p.TryGetProperty("index", out var index) ? index.GetInt32() : 0];
        module.Select(p.GetProperty("channel").GetInt32());
        return State();
    }

    [AgentCommand("sst.open", Summary = "Open the first probe's stock editor details or flight popup.")]
    internal static object Open()
    {
        var part = Modules().First().Parent;
        if (Program.Editor is { } editor)
        {
            var menu = new PartMenu { Part = part };
            if (!editor.PartMenus.Contains(menu)) editor.PartMenus.Add(menu);
        }
        else part.PartClicked = true;
        return State();
    }
}
