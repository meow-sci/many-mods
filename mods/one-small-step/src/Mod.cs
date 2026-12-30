using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;
using MeowSci.OneSmallStepLib;
using MeowSci.SurfaceMarks;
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
        ConsoleUi.PlaceFirstUse(.5f, .5f, new float2(.5f, .5f));
        if (!ConsoleStyle.BeginWindow("one-small-step", "ONE SMALL STEP", "MSC-OSS", ref _open,
            ConsoleUi.InitialSize(28, 22), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) return;
        try
        {
            ConsoleStyle.BeginBody("one-small-step-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                ConsoleUi.Section("Trail history", first: true);
                if (Slider("In memory"u8, "##oss-memory"u8, ref _retain, Footprints.Max))
                    _save = Math.Min(_save, _retain);
                if (Slider("Per save"u8, "##oss-save"u8, ref _save, Footprints.Max))
                    _retain = Math.Max(_retain, _save);
                if (_retain == 0) ConsoleUi.Warning("Applying zero clears the trail and turns off footprints.");
                else if (_save == 0) ConsoleUi.Warning("Session only. Saving removes this slot's previous trail.");
                else ConsoleUi.Hint("Raising Per save also raises In memory if needed.");
                ConsoleUi.Section("Walking prints");
                Slider("Full tread"u8, "##oss-full"u8, ref _full, 100, true);
                ConsoleUi.Hint("Of the remaining steps, two in three show minor wear. Jump landings use a deeper tread.");
                ConsoleUi.Gap();
                float width = ConsoleUi.ButtonColumn(2);
                if (ConsoleUi.Button("Defaults", width, id: "oss-defaults"))
                {
                    _retain = _save = Footprints.Default;
                    _full = Footprints.DefaultFullPercent;
                }
                ConsoleUi.SameLine();
                if (ConsoleUi.Button("Apply", width, ConsoleButton.Primary, id: "oss-apply"))
                    Footprints.Configure(_retain, _save, _full, true);
            }
            finally { ConsoleStyle.PopWidgetStyle(); ConsoleStyle.EndBody(); }
            ConsoleStyle.BeginFooter();
            if (Footprints.Problem is { } error) ConsoleStyle.FooterWarning(error);
            else if (_retain != Footprints.Limit || _save != Footprints.SaveLimit || _full != Footprints.FullPercent)
                ConsoleStyle.FooterStatus("Changes pending", true);
            else
            {
                Span<char> status = stackalloc char[64];
                if (status.TryWrite($"{Footprints.Count:N0} / {Footprints.Limit:N0} prints retained", out int n))
                    ConsoleStyle.FooterStatus(status[..n], false);
            }
            ConsoleStyle.EndFooter();
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    private static bool Slider(ReadOnlySpan<byte> label, ReadOnlySpan<byte> id, ref int value, int max, bool percent = false)
    {
        float column = MathF.Max(ConsoleUi.FullWidth*.32f, ImGui.CalcTextSize("Full tread"u8).X + ImGui.GetStyle().ItemSpacing.X);
        bool inline = ConsoleUi.FullWidth - column >= ImGui.GetTextLineHeight()*6;
        if (inline) ImGui.AlignTextToFramePadding();
        ImGui.Text(label);
        if (inline) ImGui.SameLine(0, column - ImGui.CalcTextSize(label).X);
        ImGui.SetNextItemWidth(ConsoleUi.FullWidth);
        return ImGui.SliderInt(id, ref value, 0, max, percent ? "%d%%"u8 : "%d prints"u8, ImGuiSliderFlags.AlwaysClamp);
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
            state["faceDown"] = eva.LocomotionState.FaceDownAlignment;
            state["alignment"] = eva.LocomotionState.UprightAlignment;
            state["liftoffTime"] = eva.LocomotionState.LiftoffTime;
            state["jumpTime"] = eva.LocomotionState.JumpFiredTime;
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
        int save = args["save"]?.GetValue<int>() ?? Footprints.SaveLimit;
        int retain = args["retain"]?.GetValue<int>() ?? Math.Max(Footprints.Limit, save);
        Footprints.Configure(retain, save, args["fullPercent"]?.GetValue<int>() ?? Footprints.FullPercent, false);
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
        Params = ["back:int - steps before the newest", "oldest:bool - select first retained mark",
            "through:int - overhead view centred between back and this second offset", "fov:float - degrees", "landing:bool - frame the latest landing pair"])]
    internal static string Inspect(string parameters)
    {
        var args = JsonNode.Parse(parameters)!;
        if (Program.ControlledVehicle is not KittenEva { Parent: Celestial body } eva)
            throw new ArgumentException("No EVA kitten");
        bool pair = args["landing"]?.GetValue<bool>() ?? false;
        int back = args["oldest"]?.GetValue<bool>() == true ? Footprints.Count-1 : args["back"]?.GetValue<int>() ?? 0;
        double tilt = 1.2;
        while (pair && back < Footprints.Count &&
            (!MarkLayer.TryGetPose(back, body.Id, out _, out _, out _, out int id) || id != 11)) back++;
        if (!MarkLayer.TryGetPose(back,body.Id,out var point,out var normal,out var forward,out int tile))
            throw new ArgumentException("No such print on this kitten's body");
        if (pair)
        {
            if (!MarkLayer.TryGetPose(back+1,body.Id,out var left,out _,out _,out int idLeft) || idLeft != -11)
                throw new ArgumentException("Missing left boot");
            point = (point+left)*.5;
        }
        else if (args["through"] is JsonNode through)
        {
            if (!MarkLayer.TryGetPose(through.GetValue<int>(),body.Id,out var other,out _,out _,out _))
                throw new ArgumentException("Missing second mark");
            point = (point+other)*.5;
            tilt = 0;
        }
        var viewport = Program.MainViewport;
        viewport.SetCameraMode(CameraMode.Free);
        var camera = viewport.BaseCamera;
        doubleQuat q = body.GetCcf2Cce();
        double3 up = normal.Transform(q);
        double3 along = forward.Transform(q);
        camera.PositionCce = point.Transform(q) - eva.GetPositionCce() + up*2.5 - along*tilt;
        camera.LocalRotation = Camera.LookAtRotation(along*tilt-up*2.5,along);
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
