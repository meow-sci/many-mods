using System.Text.Json.Nodes;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PreGame.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.wheelEditor", Summary = "Read a wheel on the editor's craft, open its stock part window, or undo/redo through KSA.",
        Params = ["wheel:int - zero-based rig wheel index", "open:bool - open the wheel's real part controls",
            "undo:bool - undo the last edit", "redo:bool - redo the last edit"])]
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
        Part part = tree.Parts[preview.Layout.WheelParts[i]];
        var menu = new PartMenu { Part = part };
        if (Flag(p, "open"))
        {
            ConsoleTrace.Enabled = true;
            ConsoleTrace.ScrollTo = WheelPartMenu.ControlId(part, "torque");
            if (!editor.PartMenus.Contains(menu)) editor.PartMenus.Add(menu);
        }
        var control = WheelSettings.Of(part).ForMount(preview.Rig.Wheels[i]);
        var points = new JsonObject();
        foreach (string name in new[] { "drive", "freespin", "locked", "torque", "steering" })
            points[name] = TuningControlRect(WheelPartMenu.ControlId(part, name));
        return new JsonObject
        {
            ["mode"] = control.Mode.ToString(), ["torquePercent"] = control.TorquePercent, ["steering"] = control.Steering,
            ["open"] = editor.PartMenus.Contains(menu), ["unsaved"] = tree.HasUnsavedChanges, ["controls"] = points,
        }.ToJsonString();
    }
}
