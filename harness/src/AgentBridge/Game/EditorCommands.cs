using System.Text.Json.Nodes;
using AgentBridge.Core;
using KSA;
using KsaAgent.Protocol;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

/// <summary>
/// The vehicle editor, driven the way its menus do it: open it (new or on the controlled vessel), load and save
/// designs, leave it (launching or not). <c>vehicle.spawn</c> launches a saved design as the launch menu does. The
/// game takes no screenshots while the editor is open.
/// </summary>
internal static class EditorCommands
{
    private const int MaxWaitFrames = 120;

    [BridgeCommand("editor.state", "The vehicle editor: whether it is open, the vessel it edits, its craft (parts, loose part groups) and the saved vehicles the game knows.")]
    public static object State(CommandContext context)
    {
        LoadedSystem();
        VehicleEditor? editor = Program.Editor;
        var saves = new JsonArray();
        foreach (VehicleSave save in VehicleSaves.AsSpan())
        {
            saves.Add(save.Id);
        }

        return new JsonObject
        {
            ["open"] = Program.EditorFlag && editor != null,
            ["editorFlag"] = Program.EditorFlag,
            ["existingVehicle"] = editor?.ExistingVehicle?.Id,
            ["craftId"] = editor?.EditingSpace.Id,
            ["parts"] = editor?.EditingSpace.Parts?.Count ?? 0,
            ["looseGroups"] = editor?.UnattachedPartTrees.Count ?? 0,
            ["unsaved"] = editor?.EditingSpace.Parts?.HasUnsavedChanges,
            ["saveFolder"] = VehicleSaves.SaveFolderPath,
            ["saves"] = saves,
        };
    }

    [BridgeCommand(
        "editor.open",
        "Opens the vehicle editor as the game's menus do: on a new, empty craft (Build New Vehicle), or on the controlled vessel (editor toggle). Waits until it is up.",
        Params = ["vessel:bool - edit the controlled vessel instead of building a new craft (default false)"])]
    public static IEnumerator<object?> Open(CommandContext context)
    {
        Flight();
        bool onVessel = context.Flag("vessel", false);
        if (Program.Editor != null)
        {
            throw new BridgeException(BridgeProtocol.Errors.NotReady, "The vehicle editor is still closing.");
        }

        if (onVessel)
        {
            if (Program.ControlledVehicle is null)
            {
                throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "There is no controlled vessel to edit.");
            }

            Program.EditorFlag = true; // the game builds the editor on the controlled vessel next frame
        }
        else
        {
            Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
            Program.ControlledVehicle = null;
            Program.EditorFlag = true;
        }

        for (int frame = 0; Program.Editor == null; frame++)
        {
            if (frame > MaxWaitFrames)
            {
                throw new BridgeException(BridgeProtocol.Errors.Timeout, "The vehicle editor did not open.");
            }

            yield return null;
        }

        yield return null;
        context.Result = State(context);
    }

    [BridgeCommand(
        "editor.load",
        "Loads a saved vehicle into the open editor, as double-clicking it in the Vehicle Saves window does: it becomes the craft, or a loose part group when there is one already.",
        Params = ["name!:string - the saved vehicle's name"])]
    public static IEnumerator<object?> Load(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        VehicleSave save = FindSave(context.RequireStr("name"));
        PartTree tree = save.Load(Program.MainViewport)
                        ?? throw new BridgeException(BridgeProtocol.Errors.Failed, $"Saved vehicle '{save.Id}' could not be loaded.");
        editor.LoadVehicle(tree);
        yield return null;
        yield return null;
        context.Result = State(context);
    }

    [BridgeCommand(
        "editor.save",
        "Saves the editor's craft as a saved vehicle (replacing one of the same name), as the Vehicle Saves window's New does. Returns its folder.",
        Params = ["name!:string - the name to save under"])]
    public static object Save(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        PartTree tree = editor.EditingSpace.Parts
                        ?? throw new BridgeException(BridgeProtocol.Errors.NotReady, "The editor has no craft to save.");
        if (!SaveName.TryAccept(context.RequireStr("name"), out string name))
        {
            throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "That is not a name the game accepts for a saved vehicle.");
        }

        UncompressedVehicleSave save = UncompressedVehicleSave.FromRootPart(tree, name)
                                       ?? throw new BridgeException(BridgeProtocol.Errors.Failed, $"The game could not save '{name}'.");
        VehicleSaves.Refresh();
        return new JsonObject
        {
            ["name"] = save.Id,
            ["folder"] = save.Directory.FullName,
            ["parts"] = tree.Count,
        };
    }

    [BridgeCommand(
        "editor.exit",
        "Leaves the vehicle editor without the unsaved-changes prompt: with launch, the craft is launched at the editor's chosen site as its Launch button does; a vessel being edited takes its changes back to flight. Returns the controlled vessel afterwards.",
        Params = ["launch:bool - launch the craft (default false)"])]
    public static IEnumerator<object?> Exit(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        if (context.Flag("launch", false))
        {
            editor.LaunchNewVehicle = true;
        }

        Program.EditorFlag = false; // the game disposes the editor at the start of the next frame
        for (int frame = 0; Program.Editor != null; frame++)
        {
            if (frame > MaxWaitFrames)
            {
                throw new BridgeException(BridgeProtocol.Errors.Timeout, "The vehicle editor did not close.");
            }

            yield return null;
        }

        yield return null;
        context.Result = new JsonObject { ["controlledVehicle"] = Program.ControlledVehicle?.Id };
    }

    private static VehicleEditor OpenEditor()
    {
        LoadedSystem();
        if (!Program.EditorFlag || Program.Editor is not { } editor)
        {
            throw new BridgeException(BridgeProtocol.Errors.NotReady, "The vehicle editor is not open (editor.open).");
        }

        return editor;
    }

    private static VehicleSave FindSave(string name)
    {
        VehicleSaves.Refresh();
        foreach (VehicleSave save in VehicleSaves.AsSpan())
        {
            if (string.Equals(save.Id, name, StringComparison.OrdinalIgnoreCase))
            {
                return save;
            }
        }

        throw new BridgeException(BridgeProtocol.Errors.InvalidParams, $"No saved vehicle '{name}' (editor.state lists them).");
    }
}
