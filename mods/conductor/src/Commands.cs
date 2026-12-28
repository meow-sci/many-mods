using System.Text.Json;
using Brutal.GlfwApi;
using KSA;
using MeowSci.ConductorLib;
using RenderCore.Input;

namespace MeowSci.Conductor;

internal static class Commands
{
    [AgentCommand("conductor.wheel", Summary = "Send both Alt+C edges through the game key handler.")]
    internal static string Wheel()
    {
        var window = Program.GetWindow();
        GameSettings.OnKeyAll(new GlfwKeyEvent(window, GlfwKeyAction.Press, GlfwKey.C, GlfwModifier.Alt));
        GameSettings.OnKeyAll(new GlfwKeyEvent(window, GlfwKeyAction.Release, GlfwKey.C, GlfwModifier.Alt));
        return State();
    }

    [AgentCommand("conductor.engines", Summary = "Open Engines.")]
    internal static string Engines() { Mod.Engines(); return State(); }

    [AgentCommand("conductor.close", Summary = "Close the menu and HUD.")]
    internal static string Close() { Mod.Ring = null; Mod.Hud = null; return State(); }

    [AgentCommand("conductor.edit", Summary = "Toggle one engine or set its percentage.", Params = ["index:int","percent:int"])]
    internal static string Edit(string parameters)
    {
        var v = Mod.Craft ?? throw new ArgumentException("No craft");
        using var args = JsonDocument.Parse(parameters);
        int i = args.RootElement.GetProperty("index").GetInt32();
        var e = v.Parts.Modules.Get<EngineController>()[i];
        bool applied = args.RootElement.TryGetProperty("percent", out var percent)
            ? EngineControls.SetLimit(v,e,percent.GetInt32()) : EngineControls.Toggle(v,e);
        return JsonSerializer.Serialize(new { applied });
    }

    [AgentCommand("conductor.state", Summary = "Report stage gates, actual engine commands, HUD targets and hover.")]
    internal static string State()
    {
        var v = Mod.Craft;
        var hud = Mod.Hud;
        List<object> engines = [];
        if (v != null)
        {
            EngineController.TryGetFrom(v.Parts.States, out var states);
            Rocket.TryGetFrom(v.Parts.States, out var rockets);
            foreach (var e in v.Parts.Modules.Get<EngineController>())
            {
                int i = engines.Count;
                bool drawn = hud != null && i < hud.Labels.Length;
                engines.Add(new { i, name = e.TemplateId, stage = e.Sequence, staged = EngineControls.Staged(v,e),
                    active = e.IsActive, limit = EngineControls.Percent(e), command = states?.GetState(e).CommandThrottle,
                    throttle = e.Rockets.Length > 0 ? rockets?.GetState(e.Rockets[0]).Throttle : null,
                    x = drawn ? hud!.Labels[i].X : 0, y = drawn ? hud!.Labels[i].Y : 0,
                    check = drawn ? hud!.Checks[i].X : 0, left = drawn ? hud!.Sliders[i].X : 0,
                    half = drawn ? hud!.Sliders[i].X + hud.SliderWidth*.5f : 0 });
            }
        }
        return JsonSerializer.Serialize(new { ready = Mod.Ready, wheel = Mod.Ring != null,
            x = Mod.Ring?.Button.X, y = Mod.Ring?.Button.Y, open = hud != null,
            craft = v?.Id, control = v?.IsControllable, stage = v?.Parts.SequenceList.ActiveSequence,
            hovered = hud?.Hovered, locked = hud?.Locked, arrow = hud?.Arrow, width = hud?.SliderWidth,
            count = engines.Count, engines });
    }
}
