using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KsaAgent.Protocol;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

/// <summary>
/// The vehicle editor, driven the way its menus do it: open it (new or on the controlled vessel), load and save
/// designs, pick and place parts, list and edit them, and leave the editor. <c>vehicle.spawn</c> launches
/// a saved design as the launch menu does. The game takes no screenshots while the editor is open.
/// </summary>
internal static partial class EditorCommands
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
        Params =
        [
            "vessel:bool - edit the controlled vessel instead of building a new craft (default false)",
            "location:string - initial launch location for a new craft, from the editor's list on the current body",
        ])]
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
            if (context.Has("location"))
            {
                throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "Only a new craft has a launch location.");
            }

            if (Program.ControlledVehicle is null)
            {
                throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "There is no controlled vessel to edit.");
            }

            Program.EditorFlag = true; // the game builds the editor on the controlled vessel next frame
        }
        else
        {
            string previous = VehicleEditor.StartingLocation;
            try
            {
                VehicleEditor.StartingLocation = context.Str("location") ?? previous;
                Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
            }
            finally
            {
                VehicleEditor.StartingLocation = previous;
            }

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

    [BridgeCommand(
        "editor.parts",
        "The parts of the editor's craft and of each loose part group: each tree's root and, for each part, the editor's own id (the one it keeps through undo and redo), template, parent id and whether it is the root.")]
    public static object Parts(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        EditorPartIds ids = PartIds(editor);
        var trees = new JsonArray { Describe(editor.EditingSpace.Parts, "craft") };
        for (int i = 0; i < editor.UnattachedPartTrees.Count; i++)
        {
            trees.Add(Describe(editor.UnattachedPartTrees[i], $"loose{i}"));
        }

        return new JsonObject { ["trees"] = trees };

        JsonObject Describe(PartTree? tree, string name)
        {
            var parts = new JsonArray();
            if (tree is { IsDisposed: false })
            {
                foreach (Part part in tree.Parts)
                {
                    parts.Add(new JsonObject
                    {
                        ["id"] = ids.IdOf(part),
                        ["template"] = part.Template.Id,
                        ["parent"] = part.TreeParent is { } parent ? ids.IdOf(parent) : null,
                        ["root"] = ReferenceEquals(tree.Root, part),
                        ["scale"] = part.Scale.X,
                        ["subParts"] = part.SubParts.Length,
                    });
                }
            }

            return new JsonObject
            {
                ["tree"] = name,
                ["root"] = tree is { IsDisposed: false, Root: { } root } ? ids.IdOf(root) : null,
                ["count"] = parts.Count,
                ["parts"] = parts,
            };
        }
    }

    [BridgeCommand(
        "editor.edit",
        "Edits the editor's craft as the player can, recorded for undo: delete a part and what hangs from it (the Bin), detach it into a loose part group (dragging it off), make it the root (the part menu's Reroot), or move, rotate or scale it as the TRANS, ROTATE and SCALE tools and the part menus do (the part and what hangs from it; with sub, one sub-part alone). The part is the editor id editor.parts lists.",
        Params =
        [
            "action!:string - delete, detach, reroot, move, rotate or scale",
            "part!:int - the part's editor id",
            "sub:int - move, rotate, scale: this sub-part of the part (index into its sub-parts) instead of the whole part",
            "x:number - move: metres along the craft's x (in the part's own frame for a sub-part)",
            "y:number - move: metres along y",
            "z:number - move: metres along z",
            "axis:string - rotate: x, y or z (default y)",
            "degrees:number - rotate: angle (default 90)",
            "factor:number - scale: multiplies the scale on every axis (default 1.5; the SCALE tool keeps a whole part between 0.5 and 2)",
        ])]
    public static IEnumerator<object?> Edit(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        string action = context.RequireStr("action");
        int id = context.Int("part", -1);
        Part part = FindPart(editor, id)
                    ?? throw new BridgeException(BridgeProtocol.Errors.InvalidParams, $"No part with editor id {id} (editor.parts lists them).");
        AccessTools.Method(typeof(VehicleEditor), "SyncHistoryBeforeEdit").Invoke(editor, null);
        switch (action)
        {
            case "delete":
                editor.DeletePart(part);
                break;
            case "detach":
                if (part.TreeParent is null)
                {
                    throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "A root part cannot be detached; delete it or reroot first.");
                }

                // What dragging a part off the craft does (VehicleEditor's grab): disconnect it with what hangs
                // from it into a tree of its own and keep that as a loose, see-through part group.
                AccessTools.Method(typeof(VehicleEditor), "DisconnectFromTree").Invoke(editor, [part]);
                PartTree loose = part.Tree ?? throw new BridgeException(BridgeProtocol.Errors.Failed, "The part did not come off.");
                editor.UnattachedPartTrees.Add(loose);
                foreach (Part piece in loose.Parts)
                {
                    piece.FakeTranslucent = true;
                }

                MarkHistory(editor, EditorHistoryAction.TransformPart);
                break;
            case "reroot":
                if (part.Tree?.Reroot(part) != true)
                {
                    throw new BridgeException(BridgeProtocol.Errors.Failed, "The game refused to reroot there.");
                }

                MarkHistory(editor, EditorHistoryAction.Reroot);
                break;
            case "move":
            case "rotate":
            case "scale":
                Transform(context, action, part);
                MarkHistory(editor, EditorHistoryAction.TransformPart);
                break;
            default:
                throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "action is delete, detach, reroot, move, rotate or scale.");
        }

        yield return null;
        yield return null;
        context.Result = Parts(context);
    }

    private static void Transform(CommandContext context, string action, Part part)
    {
        int sub = context.Int("sub", -1);
        Part target = part;
        if (sub >= 0)
        {
            ReadOnlySpan<Part> subParts = part.SubParts;
            if (sub >= subParts.Length)
            {
                throw new BridgeException(BridgeProtocol.Errors.InvalidParams, $"The part has {subParts.Length} sub-part(s).");
            }

            target = subParts[sub];
        }

        bool whole = !target.IsSubPart;
        double3 oldPosition = target.PositionParentAsmb;
        doubleQuat oldRotation = target.Asmb2ParentAsmb;
        switch (action)
        {
            case "move":
            {
                // As the TRANS tool: the part moves, and what hangs from it moves with it.
                var delta = new double3(context.Num("x", 0), context.Num("y", 0), context.Num("z", 0));
                target.PositionParentAsmb = oldPosition + delta;
                target.PositionParentAsmbSafe = target.PositionParentAsmb;
                if (whole)
                {
                    var children = new PartTreeChildrenIterator(target);
                    while (children.GetNextNode() is { } child)
                    {
                        child.PositionParentAsmb += delta;
                        child.PositionParentAsmbSafe = child.PositionParentAsmb;
                    }
                }

                break;
            }

            case "rotate":
            {
                // As the ROTATE tool, about the part's own origin; what hangs from it turns with it.
                double3 axis = (context.Str("axis") ?? "y") switch
                {
                    "x" => double3.UnitX,
                    "y" => double3.UnitY,
                    "z" => double3.UnitZ,
                    _ => throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "axis is x, y or z."),
                };
                doubleQuat turn = doubleQuat.CreateFromAxisAngle(axis, context.Num("degrees", 90) * Math.PI / 180.0);
                target.Asmb2ParentAsmb = doubleQuat.Multiply(turn, oldRotation).NormalizeOrIdentity();
                target.Asmb2ParentAsmbSafe = target.Asmb2ParentAsmb;
                if (whole)
                {
                    doubleQuat delta = (target.Asmb2ParentAsmb * doubleQuat.Inverse(oldRotation)).NormalizeOrIdentity();
                    var children = new PartTreeChildrenIterator(target);
                    while (children.GetNextNode() is { } child)
                    {
                        child.PositionParentAsmb = oldPosition + (child.PositionParentAsmb - oldPosition).Transform(delta);
                        child.Asmb2ParentAsmb = (delta * child.Asmb2ParentAsmb).NormalizeOrIdentity();
                        child.PositionParentAsmbSafe = child.PositionParentAsmb;
                        child.Asmb2ParentAsmbSafe = child.Asmb2ParentAsmb;
                    }
                }

                break;
            }

            default:
            {
                // As the SCALE tool: uniform, then the game re-seats what hangs from the part.
                double factor = context.Num("factor", 1.5);
                target.Scale = target.Scale * factor;
                target.RefreshScaleAndReposition();
                target.Tree?.RefreshStaticMass();
                break;
            }
        }

        target.FullPart.UpdateBounds();
    }

    // MarkHistoryStep's optional LString lives in an assembly the bridge does not reference.
    private static void MarkHistory(VehicleEditor editor, EditorHistoryAction action)
        => AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.MarkHistoryStep)).Invoke(editor, [action, null]);

    private static EditorPartIds PartIds(VehicleEditor editor)
        => AccessTools.FieldRefAccess<VehicleEditor, EditorPartIds>("_partIds")(editor);

    private static Part? FindPart(VehicleEditor editor, int id)
    {
        EditorPartIds ids = PartIds(editor);
        foreach (PartTree? tree in editor.UnattachedPartTrees.Prepend(editor.EditingSpace.Parts))
        {
            if (tree is not { IsDisposed: false })
            {
                continue;
            }

            foreach (Part part in tree.Parts)
            {
                if (ids.IdOf(part) == id)
                {
                    return part;
                }
            }
        }

        return null;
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
