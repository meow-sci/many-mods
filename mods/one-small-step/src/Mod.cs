using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OneSmallStepLib;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.OneSmallStep;

[StarMapMod]
public sealed class Mod(IModMenuService menu)
{
    private IDisposable? _item;
    private static bool _open;
    private static int _retain, _save, _full;
    public bool ImmediateUnload => false;

    [StarMapAllModsLoaded]
    public void Load()
    {
        Footprints.Start();
        _item = menu.AddModMenuItem("One Small Step", () => Show(!_open));
    }

    private static void Show(bool open)
    {
        _open = open;
        _retain = Footprints.Limit;
        _save = Footprints.SaveLimit;
        _full = Footprints.FullPercent;
    }

    [StarMapAfterGui]
    public void Draw(double dt)
    {
        if (!_open) return;
        bool shown = ImGui.Begin("One Small Step"u8, ref _open, ImGuiWindowFlags.AlwaysAutoResize);
        try
        {
            if (!shown) return;
            ImGui.Text($"Bootprints retained   {Footprints.Count:N0} / {Footprints.Limit:N0}");
            ImGui.Separator();
            ImGui.SetNextItemWidth(260);
            if (ImGui.SliderInt("In memory"u8, ref _retain, 0, Footprints.Max))
                _save = Math.Min(_save, _retain);
            ImGui.SetNextItemWidth(260);
            ImGui.SliderInt("Per save"u8, ref _save, 0, _retain);
            ImGui.SetNextItemWidth(260);
            ImGui.SliderInt("Full or deep"u8, ref _full, 0, 100, "%d%%"u8);
            ImGui.TextDisabled("Other steps favor partial prints over light ones, 2 to 1."u8);
            if (_retain == 0) ImGui.TextDisabled("Applying zero clears the trail and disables footprints."u8);
            else if (_save == 0) ImGui.TextDisabled("Session only. Saving removes this save's old prints."u8);
            else ImGui.TextDisabled("The newest prints survive when a limit is reached."u8);
            if (ImGui.Button("Apply"u8)) Footprints.Configure(_retain,_save,_full,true);
            ImGui.SameLine();
            if (ImGui.Button("Defaults"u8))
            {
                _retain = _save = Footprints.Default;
                _full = Footprints.DefaultFullPercent;
            }
            if (Footprints.Problem is { } problem) ImGui.TextWrapped(problem);
        }
        finally { ImGui.End(); }
    }

    [StarMapUnload]
    public void Unload()
    {
        RestoreSpeed();
        try { _item?.Dispose(); }
        finally { Footprints.Stop(); }
    }

    [AgentCommand("steps.state", Summary = "Bootprint counters, limits, profiler and last save/load status.")]
    internal static string State(string parameters)
    {
        var state = Footprints.State();
        state["window"] = _open;
        if (Program.ControlledVehicle is KittenEva eva)
        {
            state["kitten"] = eva.Id;
            state["mode"] = eva.LocomotionState.Mode.ToString();
            state["speed"] = eva.LocomotionState.GroundSpeed;
            state["situation"] = eva.Situation.ToString();
        }
        return state.ToJsonString();
    }

    [AgentCommand("steps.settings", Summary = "Change session limits, clear the test trail or open the window.",
        Params = ["retain:int", "save:int", "fullPercent:int", "clear:bool", "window:bool"])]
    internal static string Settings(string parameters)
    {
        var args = JsonNode.Parse(parameters)!;
        Footprints.Configure(args["retain"]?.GetValue<int>() ?? Footprints.Limit,
            args["save"]?.GetValue<int>() ?? Footprints.SaveLimit, args["fullPercent"]?.GetValue<int>() ?? Footprints.FullPercent, false);
        if (args["clear"]?.GetValue<bool>() == true) Footprints.Clear();
        Show(args["window"]?.GetValue<bool>() ?? _open);
        return State(parameters);
    }

    // Test-only. KSA's keyboard walk has a single target speed. Change it only for the
    // slow-walk harness scenario, at the simulation point before the solver dispatch.
    private static float? _originalSpeed;
    private static void RestoreSpeed()
    {
        if (_originalSpeed is { } speed) KittenLocomotionTuning.Current.WalkSpeed = speed;
        _originalSpeed = null;
    }

    [AgentCommand("steps.testSpeed", Summary = "Temporarily slow the test kitten. Omit speed to restore stock tuning.",
        Params = ["speed:float - metres per second"])]
    internal static string TestSpeed(string parameters)
    {
        RestoreSpeed();
        if (JsonNode.Parse(parameters)?["speed"]?.GetValue<float>() is float speed && speed is > 0 and <= 2)
        {
            _originalSpeed = KittenLocomotionTuning.Current.WalkSpeed;
            KittenLocomotionTuning.Current.WalkSpeed = speed;
        }
        return new JsonObject { ["speed"] = KittenLocomotionTuning.Current.WalkSpeed }.ToJsonString();
    }

    [AgentCommand("steps.inspect", Summary = "Aim the free camera at a recent print for a texture check.",
        Params = ["back:int - steps before the newest", "fov:float - degrees"])]
    internal static string Inspect(string parameters)
    {
        var args = JsonNode.Parse(parameters)!;
        if (Program.ControlledVehicle is not KittenEva { Parent: Celestial body } eva ||
            !Footprints.TryGetPose(args["back"]?.GetValue<int>() ?? 0, body.Id,
                out var point, out var normal, out var forward, out int tile))
            throw new ArgumentException("No such print on this kitten's body");
        var viewport = Program.MainViewport;
        viewport.SetCameraMode(CameraMode.Free);
        var camera = viewport.BaseCamera;
        doubleQuat q = body.GetCcf2Cce();
        double3 up = normal.Transform(q);
        double3 along = forward.Transform(q);
        camera.PositionCce = point.Transform(q) - eva.GetPositionCce() + up*2.5 - along*1.2;
        camera.LocalRotation = Camera.LookAtRotation(along*1.2-up*2.5,along);
        viewport.FlyController.CacheOffset();
        camera.SetFieldOfView(Math.Clamp(args["fov"]?.GetValue<float>() ?? 6, 2, 80));
        return new JsonObject { ["tile"] = tile }.ToJsonString();
    }

    [AgentCommand("steps.eva", Summary = "Find a test EVA kitten or send one out of the stock Rocket.")]
    internal static string Eva(string parameters)
    {
        Vehicle? rocket = null;
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is KittenEva { IsDisposed: false } eva)
                return new JsonObject { ["id"] = eva.Id }.ToJsonString();
            if (item is Vehicle { Id: "Rocket" } vessel) rocket = vessel;
        }
        if (rocket != null)
            foreach (var zone in rocket.Parts.EnsureHabitatZones())
                foreach (var seat in zone.Seats)
                    if (seat.AssignedKittenHash != default)
                        return new JsonObject { ["eva"] = EVADoor.PerformEvaForSeat(rocket,seat).ToString() }.ToJsonString();
        throw new InvalidOperationException("No EVA kitten or crewed Rocket in the test world.");
    }
}
