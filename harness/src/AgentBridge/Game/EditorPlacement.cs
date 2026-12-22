using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KsaAgent.Protocol;

namespace AgentBridge.Game;

internal static partial class EditorCommands
{
    [BridgeCommand("editor.place",
        "Picks one catalogue part (or uses the held part). Places a root, or aims the editor cursor and drops only on the requested live snap. Returns the editor id, parent, snap and assembly pose.",
        Params =
        [
            "template:string - catalogue part id; omit for a part already picked up in the editor",
            "parent:int - editor id of the intended parent, required after the root",
            "face:string - aim at a surface from +x, -x, +y, -y, +z or -z",
            "x:number - surface target in craft coordinates, metres (default 0)",
            "y:number - surface target in craft coordinates, metres (default 0)",
            "z:number - surface target in craft coordinates, metres (default 0)",
            "azimuthOffset:number - turn the view by this many degrees to distinguish overlapping connectors (default 0)",
            "distance:number - how far out the orthographic view stands, metres (default 5); more brings the ends of a long craft on screen",
            "connector:string - instead of face, aim at this connector key on the parent",
            "mount:string - connector key on the held part for a stack snap",
        ])]
    public static IEnumerator<object?> Place(CommandContext context)
    {
        VehicleEditor editor = OpenEditor();
        bool root = editor.IsEmpty;
        Part? parent = null;
        Part.Connector? socket = null;
        string? mount = null;
        string? face = context.Str("face");
        var target = new double3(context.Num("x", 0), context.Num("y", 0), context.Num("z", 0));
        if (root)
        {
            if (context.Has("parent") || context.Has("connector") || context.Has("mount") || face != null)
            {
                throw InvalidPlacement("The first part has no parent or snap target.");
            }
        }
        else
        {
            parent = FindPart(editor, context.Int("parent", -1));
            if (parent == null || parent.Tree != editor.EditingSpace.Parts)
            {
                throw InvalidPlacement("Use a parent id on the current craft (editor.parts).");
            }

            if (face == null)
            {
                socket = Connector(parent, context.RequireStr("connector"));
                mount = context.RequireStr("mount");
                target = socket.PositionVehicleAsmb;
            }
            else if (context.Has("connector") || context.Has("mount"))
            {
                throw InvalidPlacement("Use either face or connector and mount.");
            }

            AimView(editor, face, socket, context.Num("distance", 5));
            editor.EditingSpace.OrbitView.Azimuth += context.Num("azimuthOffset", 0) * Math.PI / 180;
        }

        if (context.Str("template") is { } id)
        {
            Pick(editor, id);
        }

        if (root)
        {
            var first = editor.EditingSpace.Parts?.Root ?? throw InvalidPlacement("Specify a template for the first part.");
            yield return null;
            context.Result = Placement(editor, first, "Root");
            yield break;
        }

        if (editor.Highlighted is not { Grabbed: true, Tree: { } loose } held || !editor.UnattachedPartTrees.Contains(loose))
        {
            throw InvalidPlacement("The editor has no loose part in hand.");
        }

        double3 pointer = target;
        if (socket != null)
        {
            var plug = Connector(held, mount!);
            // Two quarter turns, as when presenting a motor's inner connector to the opposite side.
            var axis = double3.UnitX.Transform(socket.Asmb2VehicleAsmb);
            var facing = double3.UnitX.Transform(plug.Asmb2ParentAsmb).Transform(held.GrabbedUserRotation * held.Asmb2ParentAsmbSafe);
            if (double3.Dot(axis, facing) > 0.9)
            {
                // At an exact half-turn the game's swing/twist extraction is singular when the
                // turn is perpendicular to the plug. Present the connector just short of 180°;
                // the native snap then seats it at the socket's exact orientation.
                var flip = doubleQuat.CreateFromAxisAngle(Math.Abs(axis.X) > 0.9 ? double3.UnitY : double3.UnitX, Math.PI - 0.001);
                held.GrabbedUserRotation = flip * held.GrabbedUserRotation;
            }

            // The editor finds an edge by the cursor's distance to the edge line; a node by where the held one is.
            if ((socket.Flags & plug.Flags & Part.Connector.Flag.Edge) == 0)
            {
                pointer -= plug.PositionParentAsmb.Transform(held.GrabbedUserRotation * held.Asmb2ParentAsmbSafe);
            }
        }

        // Wait for the orbit camera's spring to settle. Orthographic view turns the projected point
        // into the same cursor ray at any grab depth. The editor still picks the nearest hit itself.
        var viewport = Program.MainViewport;
        var view = editor.EditingSpace.OrbitView;
        var orbit = viewport.OrbitController;
        int frames = 0;
        do
        {
            yield return null;
            if (++frames > MaxWaitFrames)
            {
                throw new BridgeException(BridgeProtocol.Errors.Timeout, "Editor camera did not settle.");
            }
        } while (Math.Abs(orbit.Azimuth - view.Azimuth) > 0.0001 || Math.Abs(orbit.Elevation - view.Elevation) > 0.0001 ||
                 Math.Abs(orbit.LastDistance - view.DistancePower) > 0.001);

        // If another connector lies in the editor's 50-pixel snap radius, try the rim of that
        // radius too. Never manufacture a preview or attach to a different connector.
        var camera = viewport.GetCamera();
        var screen = camera.EgoToScreenDouble(pointer.Transform(editor.EditingSpace.GetMatrixAsmb2Ego(camera)));
        if (socket != null && (socket.Flags & Part.Connector.Flag.Edge) != 0)
        {
            // VehicleEditor.ResolveEdge measures from edges in desktop coordinates to a cursor in window
            // coordinates, so in a windowed game an edge is hit this far from where it is drawn.
            var offset = viewport.Position;
            screen += new double2(offset.X, offset.Y);
        }

        string observed = "outside viewport";
        for (int attempt = 0; attempt < (socket == null ? 1 : 9); attempt++)
        {
            double angle = attempt * Math.PI / 4;
            var aim = attempt == 0 ? screen : screen + 46 * new double2(Math.Cos(angle), Math.Sin(angle));
            if (aim.X < 0 || aim.Y < 0 || aim.X >= viewport.Size.X || aim.Y >= viewport.Size.Y)
            {
                continue;
            }

            editor.OnCursorPos(Program.GetWindow(), aim);
            yield return null; // VehicleEditor.OnFrame runs UpdateGrabbedPose, ResolveSnapTarget and PreviewSnapTarget.
            if (MatchingPreview(editor, held, parent!, socket, mount, out observed) is not { } kind)
            {
                continue;
            }

            AccessTools.Method(typeof(VehicleEditor), "DropGrabbedPart").Invoke(editor, null);
            yield return null;
            if (held.Grabbed || held.Tree != editor.EditingSpace.Parts || held.TreeParent != parent)
            {
                throw new BridgeException(BridgeProtocol.Errors.Failed, $"Editor did not attach {held.Template.Id}.");
            }

            context.Result = Placement(editor, held, kind);
            yield break;
        }

        throw new BridgeException(BridgeProtocol.Errors.Failed,
            $"No matching snap for {held.Template.Id} to {parent!.Template.Id} ({face ?? socket!.Id}). Last preview: {observed}.");
    }

    private static BridgeException InvalidPlacement(string message) => new(BridgeProtocol.Errors.InvalidParams, message);

    private static void Pick(VehicleEditor editor, string id)
    {
        if (editor.Highlighted is { Grabbed: true })
        {
            throw InvalidPlacement("A part is already held. Omit template to place it.");
        }

        // The picker filters the variant head, then checks the chosen variant before calling SpawnPart.
        PartTemplate template = ModLibrary.Get<PartTemplate>(id) ?? throw InvalidPlacement($"Unknown part {id}.");
        PartTemplate head = template.VariantHead;
        if (head.IsSubPart || head.IsHiddenVariant || head.IsHidden || head.Test || template.LoadFailed)
        {
            throw InvalidPlacement($"{id} is not a selectable catalogue part.");
        }

        if (editor.IsEmpty && AccessTools.Method(typeof(VehicleEditor), "IsAllowedAsRootPart").Invoke(editor, [template]) is not true)
        {
            throw InvalidPlacement($"The editor disables {id} as a root.");
        }

        var viewport = Program.MainViewport;
        var matrix = editor.EditingSpace.GetMatrixAsmb2Ego(viewport.GetCamera());
        editor.SpawnPart(template, in matrix, viewport);
    }

    // SnapTarget is internal to the game. Only read it, so a missed aim cannot commit the wrong preview.
    private static string? MatchingPreview(VehicleEditor editor, Part held, Part parent, Part.Connector? socket,
        string? mount, out string observed)
    {
        object preview = AccessTools.Field(typeof(VehicleEditor), "_previewTarget").GetValue(editor)!;
        object? Read(string name) => AccessTools.Property(preview.GetType(), name).GetValue(preview);
        string kind = Read("Kind")!.ToString()!;
        var hit = Read("ParentPart") as Part;
        observed = $"{kind} on {hit?.Template.Id}";
        if (hit != parent || Read("Grabbed") != held)
        {
            return null;
        }

        if (socket == null)
        {
            return kind is "ToSurface" or "FaceSnap" ? kind : null;
        }

        if (kind != "Stack")
        {
            return null;
        }

        var at = parent.Connectors[(int)Read("ParentConnectorIndex")!];
        var by = held.Connectors[(int)Read("GrabbedConnectorIndex")!];
        observed += $" ({at.Id} by {by.Id})";
        return at == socket && by.Id == mount ? kind : null;
    }

    private static Part.Connector Connector(Part part, string key)
        => part.Connectors.FirstOrDefault(c => c.Id == key && c.Connection == null)
           ?? throw InvalidPlacement($"No free connector '{key}' on {part.Template.Id}.");

    private static void AimView(VehicleEditor editor, string? face, Part.Connector? socket, double distance)
    {
        // Match the editor's six camera gizmo views. Look across a stack joint to separate its nodes.
        face ??= Math.Abs(double3.UnitX.Transform(socket!.Asmb2VehicleAsmb).X) > 0.8 ? "+y" : "+x";
        var view = editor.EditingSpace.OrbitView;
        (view.Azimuth, view.Elevation) = face switch
        {
            "+x" => (0d, -Math.PI / 2),
            "-x" => (0d, Math.PI / 2),
            "+y" => (-Math.PI / 2, 0d),
            "-y" => (Math.PI / 2, 0d),
            "+z" => (0d, 0d),
            "-z" => (Math.PI, 0d),
            _ => throw InvalidPlacement("face must be +x, -x, +y, -y, +z or -z."),
        };
        view.DistancePower = distance;
        editor.OrthographicCamera = true;
    }

    private static JsonObject Placement(VehicleEditor editor, Part part, string kind)
    {
        var ids = PartIds(editor);
        var p = part.PositionVehicleAsmb;
        var q = part.Asmb2VehicleAsmb;
        return new JsonObject
        {
            ["id"] = ids.IdOf(part), ["template"] = part.Template.Id, ["kind"] = kind,
            ["parent"] = part.TreeParent is { } parent ? ids.IdOf(parent) : null,
            ["position"] = new JsonArray(p.X, p.Y, p.Z),
            ["rotation"] = new JsonArray(q.X, q.Y, q.Z, q.W),
            ["parts"] = editor.EditingSpace.Parts!.Count, ["looseGroups"] = editor.UnattachedPartTrees.Count,
        };
    }
}
