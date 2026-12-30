using Brutal.ImGuiApi;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Editor-only. Flight changes belong to the vehicle, including while exporting its design.</summary>
internal static class CoreDefaultsMenu
{
    private static readonly string[] Modes = ["Car", "Sticky"];
    private static readonly string[] Steering = ["Steer", "Crab", "Spin"];
    private static readonly string[] Levels = ["Off", "1", "2", "3"];

    internal static void Draw(RoverCoreModule core)
    {
        ImGui.SeparatorText("Rover launch defaults"u8);
        if (core.ReadOnly)
        {
            ImGui.TextWrapped("These defaults need a newer version of the rover mod."u8);
            return;
        }
        var controls = core.Defaults;
        int mode = controls.Mode == DriveMode.Car ? 0 : 1, steer = (int)controls.Steering;
        int traction = controls.Assists.Traction, steering = controls.Assists.Steering;
        bool power = controls.Power, hold = controls.Assists.Hold;
        float speed = controls.SpeedLimit, height = controls.RideHeight;
        ImGui.PushID("ooo-rover-defaults"u8);
        try
        {
            ImGuiHelper.BeginColumns(2);
            try
            {
                Label("Power");
                ImGui.Checkbox("##power"u8, ref power);
                ImGui.NextColumn();
                Choice("Drive mode", Modes, ref mode);
                Choice("Steering", Steering, ref steer);
                Choice("TRAC", Levels, ref traction);
                Choice("STEER", Levels, ref steering);
                Label("Downhill hold");
                ImGui.Checkbox("##hold"u8, ref hold);
                ImGui.NextColumn();
                core.Edit(controls with
                {
                    Power = power, Mode = mode == 0 ? DriveMode.Car : DriveMode.Sticky,
                    Steering = (SteerKeys)steer, Assists = new AidSettings(traction, steering, hold),
                });
                Slider(core, true, ref speed);
                Slider(core, false, ref height);
            }
            finally { ImGuiHelper.EndColumns(); }
            if (ImGui.Button("Reset launch defaults"u8)) core.Edit(RoverControls.Default);
        }
        finally { ImGui.PopID(); }
    }

    private static void Label(string label)
    {
        ImGui.Text(label);
        ImGui.NextColumn();
    }

    private static void Choice(string label, string[] items, ref int index)
    {
        Label(label);
        ImGui.SetNextItemWidth(-1f);
        ImGui.Combo($"##{label}", ref index, items, items.Length);
        ImGui.NextColumn();
    }

    private static void Slider(RoverCoreModule core, bool limit, ref float value)
    {
        Label(limit ? "Speed limit" : "Ride height");
        ImGui.SetNextItemWidth(-1f);
        bool changed = limit
            ? ImGui.SliderFloat("##limit"u8, ref value, 0, 100, "%.2f m/s"u8, ImGuiSliderFlags.AlwaysClamp)
            : ImGui.SliderFloat("##height"u8, ref value, -1, 1, "%.2f"u8, ImGuiSliderFlags.AlwaysClamp);
        if (limit) ImGui.SetItemTooltip("Zero uses the motors' speed limit."u8);
        if (ImGui.IsItemActivated()) VehicleEditor.SyncHistoryBeforeEditFor(core.Parent.Tree);
        if (changed)
            core.Edit(limit ? core.Defaults with { SpeedLimit = value } : core.Defaults with { RideHeight = value }, dragging: true);
        if (ImGui.IsItemDeactivatedAfterEdit())
            VehicleEditor.MarkHistoryStepFor(core.Parent.Tree, EditorHistoryAction.PartSettings);
        ImGui.NextColumn();
    }
}
