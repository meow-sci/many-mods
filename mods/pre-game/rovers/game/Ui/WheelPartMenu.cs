using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.PreGame.Rovers;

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
            var rig = RigBuilder.Build(registry.Catalogue, scan.Parts, 100, Matrix4x4.Identity,
                Vector3.Zero, 9.81f, [], out var map, scan.Core);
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
            if (rig == null || layout == null)
            {
                if (PreviewOf(tree, registry) is not { } preview) return;
                (rig, layout) = preview;
            }
            ReadOnlySpan<Part> parts = tree.Parts;
            for (int i = 0; i < rig.WheelCount; i++)
            {
                int w = layout.WheelParts[i], m = layout.MotorParts[i];
                if ((uint)w >= (uint)parts.Length || (part != parts[w] && ((uint)m >= (uint)parts.Length || part != parts[m]))) continue;
                if (rover?.Rig != null && parts[w].InstanceId != rover.Layout.Ids[w]) return;
                Draw(part, parts[w], rig.Wheels[i], i, vehicle?.IsControllable ?? true);
                break;
            }
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }

    private static void Draw(Part part, Part wheel, WheelMount mount, int index, bool enabled)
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
                if (mount.Motor is { } motor)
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
