using System.Text.Json.Nodes;
using KSA;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.wheelEditor", Summary = "Read a wheel on the editor's craft, open its stock part window, or undo/redo through KSA.",
        Params = ["wheel:int - zero-based rig wheel index", "open:bool - open the wheel's real part controls", "motor:bool - select its actual motor instead",
            "undo:bool - undo the last edit", "redo:bool - redo the last edit", "copyCheck:bool - clone and reset a temporary copy of the motor"])]
    internal static string WheelEditorCommand(string parameters)
    {
        using var p = Parse(parameters);
        var editor = Program.Editor ?? throw new InvalidOperationException("Open the vehicle editor first.");
        if (Flag(p, "undo") && !editor.Undo()) throw new InvalidOperationException("Cannot undo the last edit.");
        if (Flag(p, "redo") && !editor.Redo()) throw new InvalidOperationException("Cannot redo the last edit.");
        if (editor.EditingSpace.Parts is not { } tree || RoverSystem.Registry is not { } registry
            || WheelPartMenu.PreviewOf(tree, registry) is not { } preview)
            throw new InvalidOperationException("The edited craft has no rover wheels.");
        int i = (int)Number(p, "wheel", 0);
        if ((uint)i >= (uint)preview.Rig.WheelCount) throw new ArgumentOutOfRangeException("wheel");
        Part wheel = tree.Parts[preview.Layout.WheelParts[i]];
        int motorIndex = preview.Layout.MotorParts[i];
        Part? motor = (uint)motorIndex < (uint)tree.Parts.Length ? tree.Parts[motorIndex] : null;
        Part part = Flag(p, "motor") ? motor ?? throw new InvalidOperationException("No motor on the selected wheel.") : wheel;
        var menu = new PartMenu { Part = part };
        if (Flag(p, "open"))
        {
            ConsoleTrace.Enabled = true;
            ConsoleTrace.ScrollTo = WheelPartMenu.ControlId(part, Flag(p, "motor") ? "stall-torque" : "torque");
            if (!editor.PartMenus.Contains(menu)) editor.PartMenus.Add(menu);
        }
        var control = WheelSettings.Of(wheel).ForMount(preview.Rig.Wheels[i]);
        JsonObject? copied = null;
        if (Flag(p, "copyCheck") && motor != null && preview.Rig.Wheels[i].Motor is { } originalSpec)
        {
            PartTree clone = PartCloner.CloneSubtreeAsTree(motor);
            try
            {
                Part copy = clone.Root;
                float radius = preview.Rig.Wheels[i].Wheel.Radius;
                copied = MotorDetails(copy, originalSpec, radius);
                MotorSettings.Reset(copy);
                copied["reset"] = MotorDetails(copy, originalSpec, radius);
            }
            finally { clone.Dispose(); }
        }
        var points = new JsonObject();
        foreach (string name in new[] { "drive", "freespin", "locked", "torque", "steering", "stall-torque", "no-load-rpm", "maximum", "speed-change", "reset-motor" })
            points[name] = TuningControlRect(WheelPartMenu.ControlId(part, name));
        return new JsonObject
        {
            ["wheelScale"] = PartScan.ScaleOf(wheel), ["radius"] = preview.Rig.Wheels[i].Wheel.Radius,
            ["width"] = preview.Rig.Wheels[i].Wheel.Width, ["wheelMass"] = preview.Rig.Wheels[i].Wheel.Mass,
            ["motorScale"] = motor == null ? null : PartScan.ScaleOf(motor),
            ["motorMass"] = preview.Rig.Wheels[i].MotorMass,
            ["mode"] = control.Mode.ToString(), ["torquePercent"] = control.TorquePercent, ["steering"] = control.Steering,
            ["motor"] = motor != null && preview.Rig.Wheels[i].Motor is { } rated ? MotorDetails(motor, rated, preview.Rig.Wheels[i].Wheel.Radius) : null,
            ["copy"] = copied, ["open"] = editor.PartMenus.Contains(menu), ["unsaved"] = tree.HasUnsavedChanges, ["controls"] = points,
        }.ToJsonString();
    }
}
