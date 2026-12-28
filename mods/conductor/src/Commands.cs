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

    [AgentCommand("conductor.layout", Summary = "Save or restore normalized HUD placement for tests.",
        Params = ["x:number", "y:number", "scale:number"])]
    internal static string Layout(string parameters)
    {
        var handles = Mod.Hud?.Handles ?? throw new ArgumentException("Open Engines first");
        using var args = JsonDocument.Parse(parameters);
        var root = args.RootElement;
        var previous = handles.Layout;
        if (root.TryGetProperty("scale", out var scale))
            handles.Restore(new HudLayout(Math.Clamp(root.GetProperty("x").GetSingle(), 0, 1),
                Math.Clamp(root.GetProperty("y").GetSingle(), 0, 1), HudLayout.ClampScale(scale.GetSingle())));
        return JsonSerializer.Serialize(new { x = previous.X, y = previous.Y, scale = previous.Scale });
    }

    [AgentCommand("conductor.edit", Summary = "Toggle one engine, set its cap or reset it to linked.", Params = ["index:int","percent:int","reset:bool"])]
    internal static string Edit(string parameters)
    {
        var v = Mod.Craft ?? throw new ArgumentException("No craft");
        using var args = JsonDocument.Parse(parameters);
        int i = args.RootElement.GetProperty("index").GetInt32();
        var e = v.Parts.Modules.Get<EngineController>()[i];
        bool applied = args.RootElement.TryGetProperty("reset", out var reset) && reset.GetBoolean()
            ? EngineControls.Reset(v,e) : args.RootElement.TryGetProperty("percent", out var percent)
            ? EngineControls.SetLimit(v,e,percent.GetInt32()/100f) : EngineControls.Toggle(v,e);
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
                var target = hud?.Target(i) ?? default;
                float cap = EngineControls.GetCap(e);
                engines.Add(new { i, name = e.TemplateId, stage = e.Sequence, staged = EngineControls.Staged(v,e),
                    active = e.IsActive, linked = cap < 0, limit = EngineHud.Percent(cap < 0 ? 1 : cap),
                    minimum = e.MinimumThrottle, effective = EngineRules.Effective(EngineControls.Master(v),cap),
                    resetX = target.Left + (hud?.SliderWidth ?? 0) + (hud?.ResetOffset ?? 0), command = states?.GetState(e).CommandThrottle,
                    throttle = e.Rockets.Length > 0 ? rockets?.GetState(e.Rockets[0]).Throttle : null,
                    x = target.Label, y = target.Y, check = target.Check, left = target.Left,
                    half = target.Left + (hud?.SliderWidth ?? 0)*.5f });
            }
        }
        var handles = hud?.Handles;
        return JsonSerializer.Serialize(new { ready = Mod.Ready, wheel = Mod.Ring != null,
            master = v == null ? 0 : EngineControls.Master(v), manual = v?.GetManualThrottle(), min = v?.GetMinThrottle(),
            masterX = hud?.MasterTop.X, top = hud?.MasterTop.Y, bottom = hud?.MasterBottom.Y,
            master80 = hud?.MasterTop.Y*.8f + hud?.MasterBottom.Y*.2f,
            resetX = hud?.ResetAll.X, resetY = hud?.ResetAll.Y,
            scale = handles?.Scale, panelX = handles?.Corner.X, panelY = handles?.Corner.Y,
            panelWidth = handles?.Size.X, panelHeight = handles?.Size.Y,
            moveX = handles?.MoveGrip.X, moveY = handles?.MoveGrip.Y,
            resizeX = handles?.ResizeGrip.X, resizeY = handles?.ResizeGrip.Y,
            x = Mod.Ring?.Button.X, y = Mod.Ring?.Button.Y, open = hud != null,
            craft = v?.Id, control = v?.IsControllable, stage = v?.Parts.SequenceList.ActiveSequence,
            hovered = hud?.Hovered, locked = hud?.Locked, arrow = hud?.Arrow, width = hud?.SliderWidth,
            limited = EngineControls.LimitedCount, count = engines.Count, engines });
    }
}
