using System.Text.Json;
using Brutal.GlfwApi;
using KSA;
using MeowSci.ConductorLib;
using RenderCore.Input;

namespace MeowSci.Conductor;

internal static class Commands
{
    [AgentCommand("conductor.wheel", Summary = "Send Shift+T or test the previous binding.", Params = ["previous:bool"])]
    internal static string Wheel(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        var key = args.RootElement.TryGetProperty("previous", out var previous) && previous.GetBoolean()
            ? GlfwKey.D : GlfwKey.T;
        var window = Program.GetWindow();
        GameSettings.OnKeyAll(new GlfwKeyEvent(window, GlfwKeyAction.Press, key, GlfwModifier.Shift));
        GameSettings.OnKeyAll(new GlfwKeyEvent(window, GlfwKeyAction.Release, key, GlfwModifier.Shift));
        return State();
    }

    [AgentCommand("conductor.toggleHud", Summary = "Send F2 through the game input handler.")]
    internal static string ToggleHud()
    {
        var window = Program.GetWindow();
        Program.Instance.OnKey(window, GlfwKey.F2, 0, GlfwKeyAction.Press, default);
        Program.Instance.OnKey(window, GlfwKey.F2, 0, GlfwKeyAction.Release, default);
        return State();
    }

    [AgentCommand("conductor.engines", Summary = "Open Engines.")]
    internal static string Engines() { Mod.Engines(); return State(); }

    [AgentCommand("conductor.lights", Summary = "Open the Lights panel.")]
    internal static string Lights() { Mod.Lights(); return LightState(); }

    [AgentCommand("conductor.switches", Summary = "Inspect wheel toggles and live animation endpoints.")]
    internal static string Switches()
    {
        var v = Mod.Craft;
        var ring = Mod.Ring;
        List<object> legs = [];
        List<float> otherGoals = [];
        if (v != null)
        {
            KeyframeAnimationModule.TryGetFrom(v.Parts.States, out var states);
            foreach (var a in v.Parts.Modules.Get<KeyframeAnimationModule>())
                if (LegControls.IsLeg(a))
                    legs.Add(new { goal = a.TimeGoal, current = states?.GetState(a).TimeCurrent });
                else otherGoals.Add(a.TimeGoal);
        }
        return JsonSerializer.Serialize(new { wheel = ring != null, engines = Mod.Hud != null, lights = Mod.Lamps != null,
            switchX = ring?.SwitchButton.X, switchY = ring?.SwitchButton.Y, legsX = ring?.LegsButton.X, legsY = ring?.LegsButton.Y,
            on = v == null ? null : LightControls.AnyOn(v), down = v == null ? null : LegControls.AllDeployed(v),
            legs, otherGoals });
    }

    [AgentCommand("conductor.lightState", Summary = "Inspect switch grouping, emitter settings and Lights pointer targets.")]
    internal static string LightState()
    {
        var hud = Mod.Lamps;
        var v = Mod.Craft;
        List<object> lights = [];
        if (v != null)
            foreach (var lamp in v.Parts.Modules.Get<LightModule>())
            {
                int group = hud?.GroupOf(lights.Count) ?? -1;
                var target = hud?.Target(group) ?? default;
                float width = hud?.SliderWidth ?? 0;
                Brutal.Numerics.float3 rgb = lamp.Template.ColorRgb;
                int cap = LightControls.GetCap(lamp);
                int effective = Brightness.Effective(cap,LightControls.Master(v));
                lights.Add(new { name = lamp.TemplateId, part = lamp.Parent.FullPart.DisplayName,
                    group, circuit = LightControls.Circuit(lamp)?.InstanceId, on = LightControls.On(lamp),
                    active = lamp.IsActive, intensity = lamp.Template.Intensity.Value, linked = cap == Brightness.Linked,
                    percent = cap == Brightness.Linked ? effective : cap, effective,
                    r = rgb.X, g = rgb.Y, b = rgb.Z, x = target.Label, y = target.Y, check = target.Check,
                    swatch = target.Left-(hud?.SwatchOffset ?? 0), left = target.Left,
                    half = target.Left+width*.5f, right = target.Left+width,
                    reset = target.Left+width+(hud?.ResetOffset ?? 0) });
            }
        var handles = hud?.Handles;
        return JsonSerializer.Serialize(new { open = hud != null, groups = hud?.Count, lights, master = v?.LightsOn,
            wheelX = Mod.Ring?.LightsButton.X, wheelY = Mod.Ring?.LightsButton.Y,
            scale = handles?.Scale, trim = handles?.Trim, width = hud?.SliderWidth,
            panelWidth = handles?.Size.X, panelHeight = handles?.Size.Y,
            resizeX = handles?.ResizeGrip.X, resizeY = handles?.ResizeGrip.Y,
            limit = v == null ? 0 : LightControls.Master(v), masterX = hud?.MasterTop.X, toggleY = hud?.ToggleY,
            top = hud?.MasterTop.Y, bottom = hud?.MasterBottom.Y,
            middle = (hud?.MasterTop.Y + hud?.MasterBottom.Y)*.5f,
            quarter = hud?.MasterTop.Y*.25f + hud?.MasterBottom.Y*.75f,
            upper = hud?.MasterTop.Y*.75f + hud?.MasterBottom.Y*.25f,
            hovered = hud?.Hovered, arrows = hud?.ArrowCount, resetX = hud?.ResetAll.X, resetY = hud?.ResetAll.Y,
            picker = hud?.Picking, pickerX = hud?.PickerTarget.X, pickerY = hud?.PickerTarget.Y });
    }

    [AgentCommand("conductor.close", Summary = "Close the menu and HUD.")]
    internal static string Close() { Mod.Ring = null; Mod.Hud = null; Mod.Lamps = null; return State(); }

    [AgentCommand("conductor.layout", Summary = "Save or restore normalized HUD placement for tests.",
        Params = ["x:number", "y:number", "scale:number", "trim:number", "lights:bool"])]
    internal static string Layout(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        var root = args.RootElement;
        var handles = (root.TryGetProperty("lights", out var lights) && lights.GetBoolean()
            ? Mod.Lamps?.Handles : Mod.Hud?.Handles) ?? throw new ArgumentException("Open the requested panel first");
        var previous = handles.Layout;
        if (root.TryGetProperty("scale", out var scale))
            handles.Restore(new HudLayout(Math.Clamp(root.GetProperty("x").GetSingle(), 0, 1),
                Math.Clamp(root.GetProperty("y").GetSingle(), 0, 1), HudLayout.ClampScale(scale.GetSingle()),
                root.TryGetProperty("trim", out var trim) ? Math.Clamp(trim.GetSingle(), 0, HudLayout.MaxTrim) : 0));
        return JsonSerializer.Serialize(new { x = previous.X, y = previous.Y, scale = previous.Scale, trim = previous.Trim });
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
        return JsonSerializer.Serialize(new { ready = Mod.Ready, ui = Program.DrawUI, wheel = Mod.Ring != null,
            master = v == null ? 0 : EngineControls.Master(v), manual = v?.GetManualThrottle(), min = v?.GetMinThrottle(),
            masterX = hud?.MasterTop.X, top = hud?.MasterTop.Y, bottom = hud?.MasterBottom.Y,
            master80 = hud?.MasterTop.Y*.8f + hud?.MasterBottom.Y*.2f,
            resetX = hud?.ResetAll.X, resetY = hud?.ResetAll.Y,
            scale = handles?.Scale, trim = handles?.Trim, panelX = handles?.Corner.X, panelY = handles?.Corner.Y,
            panelWidth = handles?.Size.X, panelHeight = handles?.Size.Y,
            moveX = handles?.MoveGrip.X, moveY = handles?.MoveGrip.Y,
            resizeX = handles?.ResizeGrip.X, resizeY = handles?.ResizeGrip.Y,
            x = Mod.Ring?.EnginesButton.X, y = Mod.Ring?.EnginesButton.Y, open = hud != null,
            craft = v?.Id, control = v?.IsControllable, stage = v?.Parts.SequenceList.ActiveSequence,
            hovered = hud?.Hovered, locked = hud?.Locked, arrow = hud?.Arrow, width = hud?.SliderWidth,
            limited = EngineControls.LimitedCount, count = engines.Count, engines });
    }
}
