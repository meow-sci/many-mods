using System.Runtime.CompilerServices;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Zoomies.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.Zoomies.Rovers;

/// <summary>One set of controls for a wheel and the motor the rig paired with it.</summary>
internal static class WheelPartMenu
{
    // The flight popup and the pinned details window both draw ShowContextMenu. The editor calls
    // DrawPartInfo directly, after drawing its own controls.
    internal static void AfterMenu(Part __instance, Vehicle? vehicle, bool __result)
    {
        if (!__result && vehicle != null) DrawSafe(__instance, vehicle);
    }

    internal static void BeforeInfo(Part __instance)
    {
        if (Program.Editor is { } editor && __instance.Tree is { } tree
            && (tree == editor.EditingSpace.Parts || editor.UnattachedPartTrees.Contains(tree)))
            DrawSafe(__instance, null);
    }

    // An editor tree has no solver. Use the same pairing and steering rules as flight, rebuilding
    // only when the player changes the tree, even when several part windows are open.
    private sealed class Preview
    {
        public long Signature = long.MinValue;
        public (RoverRig Rig, RigLayout Layout)? Built;
    }

    private static readonly ConditionalWeakTable<PartTree, Preview> Previews = new();

    internal static (RoverRig Rig, RigLayout Layout)? PreviewOf(PartTree tree, RoverRegistry registry)
    {
        Preview preview = Previews.GetOrCreateValue(tree);
        long signature = PartScan.Signature(tree);
        if (signature == preview.Signature) return preview.Built;
        if (PartScan.Scan(tree.Parts, registry.Parts) is { } scan)
        {
            var rig = PartScan.PreviewRig(tree, registry.Catalogue, scan, [], out var map);
            preview.Built = (rig, map);
        }
        else preview.Built = null;
        preview.Signature = signature;
        return preview.Built;
    }

    private static void DrawSafe(Part part, Vehicle? vehicle)
    {
        try
        {
            if (RoverSystem.Registry is not { } registry || part.Tree is not { } tree
                || registry.Parts.FamilyOf(part.Template.Id) is not (RoverPartList.Family.Wheel or RoverPartList.Family.Motor)) return;
            var rover = vehicle == null ? null : registry.Find(vehicle);
            RoverRig? rig = rover?.Rig;
            RigLayout? layout = rover?.RigLayout;
            if ((rig == null || layout == null) && PreviewOf(tree, registry) is { } preview)
                (rig, layout) = preview;
            ReadOnlySpan<Part> parts = tree.Parts;
            bool enabled = vehicle?.IsControllable ?? true;
            if (rig != null && layout != null)
                for (int i = 0; i < rig.WheelCount; i++)
                {
                    int w = layout.WheelParts[i], m = layout.MotorParts[i];
                    if ((uint)w >= (uint)parts.Length || (part != parts[w] && ((uint)m >= (uint)parts.Length || part != parts[m]))) continue;
                    if (rover?.Rig != null && (parts[w].InstanceId != rover.Layout.Ids[w]
                        || ((uint)m < (uint)parts.Length && rover.MotorPart(i) != parts[m]))) return;
                    Part? motor = (uint)m < (uint)parts.Length ? parts[m] : null;
                    var mount = rig.Wheels[i];
                    if (part == motor && mount.Motor is { } rated)
                        DrawMotor(part, motor, rated, mount.Wheel.Radius, enabled);
                    MotorSpec? effective = mount.Motor is { } r && motor != null ? MotorSettings.Of(motor)?.Effective(r) ?? r : mount.Motor;
                    Draw(part, parts[w], mount, effective, i, enabled);
                    if (part != motor && motor != null && mount.Motor is { } paired)
                        DrawMotor(part, motor, paired, mount.Wheel.Radius, enabled);
                    return;
                }
            // A motor can be placed (or detached) before it has a wheel. It still owns its overdrive and ramp settings.
            if (MotorSettings.Rated(part, registry.Catalogue) is { } standalone)
                DrawMotor(part, part, standalone, null, enabled);
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }

    private static void DrawMotor(Part shown, Part motor, MotorSpec rated, float? radius, bool enabled)
    {
        var original = MotorSettings.Of(motor) ?? new();
        var effective = original.Effective(rated);
        ImGui.PushID("pregame-motor"u8);
        ImGui.BeginDisabled(!enabled);
        try
        {
            ImGui.SeparatorText("Motor settings"u8);
            ImGui.PushTextWrapPos();
            ImGui.Text($"Rated {rated.StallTorque:0.#} N·m, {rated.NoLoadSpeed * MotorSpec.RpmPerRadSecond:0.#} RPM. Cruise is 85% of no-load RPM.");
            ImGui.PopTextWrapPos();
            ImGuiHelper.BeginColumns(2);
            try
            {
                float torque = effective.StallTorque;
                if (MotorSlider(shown, motor, "stall-torque", "Stall torque", ref torque, rated.StallTorque,
                        rated.StallTorque * MotorSpec.MaxTorqueMultiplier, "%.1f N·m"u8))
                    MotorSettings.Set(motor, stallTorque: torque);
                float rpm = effective.NoLoadSpeed * MotorSpec.RpmPerRadSecond;
                float ratedRpm = rated.NoLoadSpeed * MotorSpec.RpmPerRadSecond;
                if (MotorSlider(shown, motor, "no-load-rpm", "No-load speed", ref rpm, ratedRpm,
                        ratedRpm * MotorSpec.MaxSpeedMultiplier, "%.1f RPM"u8))
                    MotorSettings.Set(motor, noLoadSpeed: rpm / MotorSpec.RpmPerRadSecond);
                if (radius is { } r)
                {
                    float maximum = original.Top(effective, r);
                    float top = effective.CruiseSpeed * r;
                    if (MotorSlider(shown, motor, "maximum", "Cruise limit", ref maximum, MathF.Min(MotorSettings.LeastSpeed, top), top, "%.2f m/s"u8))
                        MotorSettings.Set(motor, maxTurn: maximum / r);
                }
                float rate = effective.SpeedChange;
                if (MotorSlider(shown, motor, "speed-change", "Speed change", ref rate, MotorSettings.LeastChange,
                        MotorSettings.MostChange, "%.2f m/s²"u8))
                    MotorSettings.Set(motor, speedChange: rate);
            }
            finally { ImGuiHelper.EndColumns(); }
            if (ImGui.Button("Reset motor to default"u8))
            {
                VehicleEditor.SyncHistoryBeforeEditFor(motor.Tree);
                MotorSettings.Reset(motor);
                MarkMotorEdit(motor);
            }
            Track(shown, "reset-motor");
        }
        finally { ImGui.EndDisabled(); ImGui.PopID(); }
    }

    private static bool MotorSlider(Part shown, Part motor, string key, string label, ref float value, float min, float max, ImString format)
    {
        ImGui.Text(label);
        ImGui.NextColumn();
        ImGui.SetNextItemWidth(-1f);
        bool changed = ImGui.SliderFloat($"##{key}", ref value, min, max, format, ImGuiSliderFlags.AlwaysClamp);
        Track(shown, key);
        if (ImGui.IsItemActivated()) VehicleEditor.SyncHistoryBeforeEditFor(motor.Tree);
        if (ImGui.IsItemDeactivatedAfterEdit()) MarkMotorEdit(motor);
        ImGui.NextColumn();
        if (changed && Program.Editor != null && motor.Tree is { } tree) tree.HasUnsavedChanges = true;
        return changed;
    }

    private static void MarkMotorEdit(Part motor)
    {
        VehicleEditor.MarkHistoryStepFor(motor.Tree, EditorHistoryAction.PartSettings);
        if (Program.Editor != null && motor.Tree is { } tree) tree.HasUnsavedChanges = true;
    }

    private static void Draw(Part part, Part wheel, WheelMount mount, MotorSpec? effective, int index, bool enabled)
    {
        var control = WheelSettings.Of(wheel).ForMount(mount);
        var before = control;
        ImGui.PushID("pregame-wheel"u8);
        ImGui.BeginDisabled(!enabled);
        try
        {
            ImGui.SeparatorText($"Wheel W{index + 1}");
            float gap = ImGui.GetStyle().ItemSpacing.X;
            float width = MathF.Max(ConsoleWidgets.ButtonWidth("Freespin"), MathF.Floor((ConsoleStyle.ContentAvailWidth() - 2 * gap) / 3));
            var size = new float2(width, ConsoleStyle.FrameHeightPx);
            ImGui.BeginDisabled(mount.Motor == null);
            if (ModeButton(part, "Drive", "drive", size, control.Mode == WheelMode.Drive)) control = control with { Mode = WheelMode.Drive };
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ModeButton(part, "Freespin", "freespin", size, control.Mode == WheelMode.Freespin)) control = control with { Mode = WheelMode.Freespin };
            ImGui.SameLine();
            if (ModeButton(part, "Locked", "locked", size, control.Mode == WheelMode.Locked)) control = control with { Mode = WheelMode.Locked };

            ImGuiHelper.BeginColumns(2);
            try
            {
                if (effective is { } motor)
                {
                    float percent = control.TorquePercent;
                    ImGui.Text("Torque limit"u8);
                    ImGui.NextColumn();
                    ImGui.SetNextItemWidth(-1f);
                    bool changed = ImGui.SliderFloat("##torque"u8, ref percent, 0, 100, "%.0f%%"u8, ImGuiSliderFlags.AlwaysClamp);
                    Track(part, "torque");
                    if (ImGui.IsItemActivated()) VehicleEditor.SyncHistoryBeforeEditFor(wheel.Tree);
                    if (ImGui.IsItemDeactivatedAfterEdit()) VehicleEditor.MarkHistoryStepFor(wheel.Tree, EditorHistoryAction.PartSettings);
                    if (changed) control = control with { TorquePercent = percent };
                    ImGui.NextColumn();
                    ImGuiHelper.Draw2ColumnTextWidget("Max torque"u8, $"{motor.StallTorque * percent / 100:0.##} N·m");
                }
                else ImGuiHelper.Draw2ColumnTextWidget("Torque limit"u8, "No motor"u8);

                if (Steering.Steers(mount))
                {
                    bool steering = control.Steering;
                    ImGui.Text("Steering"u8);
                    ImGui.NextColumn();
                    if (ImGui.Checkbox("##steering"u8, ref steering)) control = control with { Steering = steering };
                    Track(part, "steering");
                    ImGui.NextColumn();
                }
                else ImGuiHelper.Draw2ColumnTextWidget("Steering"u8, "Fixed"u8);
            }
            finally { ImGuiHelper.EndColumns(); }
        }
        finally
        {
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        if (control == before) return;
        if (control.Mode != before.Mode || control.Steering != before.Steering)
        {
            VehicleEditor.SyncHistoryBeforeEditFor(wheel.Tree);
            VehicleEditor.MarkHistoryStepFor(wheel.Tree, EditorHistoryAction.PartSettings);
        }
        WheelSettings.Edit(wheel, mount, control);
        if (Program.Editor != null && wheel.Tree is { } tree) tree.HasUnsavedChanges = true;
    }

    private static bool ModeButton(Part part, string label, string key, float2 size, bool active)
    {
        bool pressed = active ? ConsoleWidgets.PrimaryButton(label, size) : ConsoleWidgets.Button(label, size);
        Track(part, key);
        return pressed;
    }

    internal static string ControlId(Part part, string key) => $"pregame-wheel-{part.InstanceId}-{key}";

    private static void Track(Part part, string key)
    {
        if (ConsoleTrace.Enabled) ConsoleTrace.Record(ControlId(part, key), ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }
}
