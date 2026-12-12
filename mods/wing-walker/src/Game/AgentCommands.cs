using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.Numerics;
using KSA;
using KSA.Rendering;
using KSA.Rendering.Thumbnails;
using MeowSci.WingWalker.Ui;
using MeowSci.WingWalkerLib;

namespace MeowSci.WingWalker.Game;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>
/// What a test run can ask and tell Wing Walker (docs/game-tests.md). Every action goes through the game call the
/// player's own control makes: the Crew controls (Vehicle.SetSeatCrew), the crew portrait's EVA button
/// (EVADoor.PerformEvaForSeat), the board key (KittenEva.FindBoardTarget + BoardVehicle) and an editor mouse click
/// (VehicleEditor.OnMouseButton on the highlighted part). Seats are numbered per vessel (or across the editor's
/// part trees, craft first) in the order of the tree's IVASeat modules, counting only Wing Walker's mounts.
/// </summary>
internal static class AgentCommands
{
    [AgentCommand("wingwalker.state",
        Summary = "Wing Walker's state: patches applied and the last error, the part templates loaded (seated, standing, cooler) and per template its editor tags, sub-part count, icon turn (ThumbnailRotation) and the meshes the editor's part icon draws (the game's own ThumbnailCreator.AddPart), the editor categories and whether Wing Walker's is listed, the info window (visible, console signature, frames drawn), the stats counters (flight, probe and editor seat submits, probe-face skips, helmeted and standing draws, standing pose starts, editor crew releases), the vessel probe (active, followed and controlled vessel), every vessel with a Wing Walker mount and its seats (part, standing, kitten, renderable, probe flag last drawn and now, hidden head, model drop below the eye, door, meals and canisters now and full, the vessel's control authority), the editor's mounts when it is open, and every EVA kitten with its nearest board target.",
        Params = ["reset:bool - set the stats counters to zero first",
            "vehicle:string - only this vessel"])]
    internal static string State(string parameters)
    {
        var args = Parse(parameters);
        if (args["reset"]?.GetValue<bool>() == true) WingWalkerStats.Reset();
        return Describe(args["vehicle"]?.GetValue<string>()).ToJsonString();
    }

    private const string CoolerRedId = "Unscience_Cooler_Red";
    private const string CoolerSteelId = "Unscience_Cooler_StainlessSteel";

    [AgentCommand("wingwalker.cooler",
        Summary = "The Beverage Cooler as the game loaded it: each variant's Habitat MaxMeals from its template (12, since KSA 5991 packs meals denser), and for every cooler on a vessel its stores now, the full load the game computes (meals, CO2 canisters) and its lid (time and goal in seconds, deployment state, how many degrees each lid piece is turned). lid sets the lid's goal as the part's Actuate slider does.",
        Params = ["vehicle:string - only this vessel's coolers (default: every vessel)",
            "lid:float - first move every listed cooler's lid: 0 closed to 1 fully open"])]
    internal static string Cooler(string parameters)
    {
        var args = Parse(parameters);
        var templates = new JsonObject();
        foreach (string id in new[] { CoolerRedId, CoolerSteelId })
        {
            HabitatTemplate? habitat = Loaded(id)
                ? ModLibrary.Get<PartTemplate>(id).Components.OfType<HabitatTemplate>().FirstOrDefault() : null;
            templates[id] = habitat == null ? null : new JsonObject
            {
                ["maxMeals"] = habitat.MaxMeals,
                ["passesSurfaceAttachments"] = habitat.PassesSurfaceAttachments,
            };
        }
        double? lid = args["lid"]?.GetValue<double>();
        string? only = args["vehicle"]?.GetValue<string>();
        if (only != null) FindVehicle(args); // an unknown vessel is an error, not an empty list
        var live = new JsonArray();
        if (Universe.CurrentSystem is { } system && Program.Editor == null)
        {
            var all = system.All.AsSpan();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is not Vehicle { IsDisposed: false } vehicle || vehicle.Parts is not { IsDisposed: false } tree)
                    continue;
                if (only != null && vehicle.Id != only) continue;
                foreach (Habitat habitat in tree.Modules.Get<Habitat>())
                {
                    Part part = habitat.Parent.FullPart;
                    if (part.Template.Id is not (CoolerRedId or CoolerSteelId)) continue;
                    live.Add(DescribeCooler(vehicle, tree, part, habitat, lid));
                }
            }
        }
        return new JsonObject { ["templates"] = templates, ["live"] = live }.ToJsonString();
    }

    [AgentCommand("wingwalker.window",
        Summary = "Shows or hides the Wing Walker information window, as its Mods menu item does; showing it sets window.drawnFrames (frames the console-style shell was drawn) back to zero. Returns wingwalker.state.",
        Params = ["visible:bool - show (default true) or hide"])]
    internal static string Window(string parameters)
    {
        var args = Parse(parameters);
        var window = Mod.Window ?? throw new InvalidOperationException("Wing Walker did not start.");
        window.Visible = args["visible"]?.GetValue<bool>() ?? true;
        if (window.Visible) InfoWindow.ResetDrawnFrames();
        return Describe(null).ToJsonString();
    }

    [AgentCommand("wingwalker.assign",
        Summary = "Puts a roster kitten in a Wing Walker seat, or empties it, as the part's Crew controls do (Vehicle.SetSeatCrew); in the editor it works on the editor's mounts. auto picks the first roster kitten that is alive, not retired and in no vessel, so repeated runs never need a named kitten (removing a vessel with crew kills them). all empties every Wing Walker seat of every vessel, which a scenario does first. Returns the seat's kitten, the game's result and wingwalker.state.",
        Params = ["vehicle:string - vessel id (flight; default: the controlled vessel; ignored in the editor)",
            "seat:int - Wing Walker seat number on that vessel or in the editor (default 0)",
            "kitten:string - roster name, auto, or empty to unassign (default auto)",
            "all:bool - empty every Wing Walker seat of every vessel instead"])]
    internal static string Assign(string parameters)
    {
        var args = Parse(parameters);
        if (args["all"]?.GetValue<bool>() == true)
        {
            int emptied = 0;
            if (Universe.CurrentSystem is { } system && Program.Editor == null)
            {
                var all = system.All.AsSpan();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] is not Vehicle { IsDisposed: false } vehicle || vehicle is KittenEva) continue;
                    foreach (IVASeat seat in Seats(vehicle.Parts))
                    {
                        if (seat.AssignedKittenHash == KeyHash.Zero) continue;
                        Vehicle.SetSeatCrew(seat, KeyHash.Zero, vehicle.Id, vehicle.HasLaunched);
                        emptied++;
                    }
                }
            }
            var cleared = Describe(null);
            cleared["emptied"] = emptied;
            return cleared.ToJsonString();
        }
        string kitten = args["kitten"]?.GetValue<string>() ?? "auto";
        KeyHash hash;
        if (kitten == "auto")
        {
            KittenRosterEntryData free = Universe.KittenRoster.Kittens.FirstOrDefault(k =>
                    !k.Kia && !k.Retired && !k.AssignedToVehicle)
                ?? throw new ArgumentException("no free kitten on the roster");
            kitten = free.Name;
            hash = free.NameHash;
        }
        else
        {
            hash = kitten.Length == 0 ? KeyHash.Zero : KeyHash.Make(kitten);
            if (hash != KeyHash.Zero && Universe.KittenRoster.Find(hash) == null)
                throw new ArgumentException($"no kitten '{kitten}' on the roster");
        }
        CrewSeatResult result;
        if (Program.Editor is VehicleEditor editor)
        {
            IVASeat seat = Pick(EditorSeats(editor), args, "the editor");
            result = Vehicle.SetSeatCrew(seat, hash, editor.ExistingVehicle?.Id ?? editor.EditingSpace.Id,
                editor.ExistingVehicle?.HasLaunched ?? false);
        }
        else
        {
            Vehicle vehicle = FindVehicle(args);
            IVASeat seat = Pick(Seats(vehicle.Parts), args, vehicle.Id);
            result = Vehicle.SetSeatCrew(seat, hash, vehicle.Id, vehicle.HasLaunched);
        }
        var state = Describe(null);
        state["kitten"] = kitten.Length == 0 ? null : kitten;
        state["result"] = result.ToString();
        return state.ToJsonString();
    }

    [AgentCommand("wingwalker.eva",
        Summary = "Sends the kitten in a Wing Walker seat out on EVA, as the crew portrait's EVA button does (EVADoor.PerformEvaForSeat); the kitten appears, controlled and followed, on the next frame. Returns the game's request result (Queued, EmptySeat, NotOnRoster, NoDoor).",
        Params = ["vehicle:string - vessel id (default: the controlled vessel)", "seat:int - seat number (default 0)"])]
    internal static string Eva(string parameters)
    {
        var args = Parse(parameters);
        Vehicle vehicle = FindVehicle(args);
        IVASeat seat = Pick(Seats(vehicle.Parts), args, vehicle.Id);
        string kitten = KittenName(seat.AssignedKittenHash) ?? string.Empty;
        EvaRequest request = EVADoor.PerformEvaForSeat(vehicle, seat);
        return new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["kitten"] = kitten,
            ["request"] = request.ToString(),
        }.ToJsonString();
    }

    [AgentCommand("wingwalker.board",
        Summary = "Boards an EVA kitten. nearest (the default without vehicle) does what the board key does: the nearest door in range (KittenEva.FindBoardTarget) and BoardVehicle, which since KSA 6023 seats the kitten in that door's own seat. With vehicle and seat and no nearest it boards through the door aligned with that seat only if KittenEva.CheckBoarding says Ready, as the board prompt does. approach first moves the kitten to that many metres outside the chosen door, along the direction the game pushes a kitten out of it (test setup standing in for the jetpack flight back: the game spawns an EVA kitten further out than its 1 m boarding range; the move shows on the next frame, so approach with board false and board in a later call). Returns the check, the target, the game's result and wingwalker.state.",
        Params = ["kitten:string - EVA kitten id (default: the controlled vessel when it is a kitten)",
            "vehicle:string - vessel whose door to use", "seat:int - seat number whose door to use (default 0)",
            "approach:float - first put the kitten this many metres outside that door (0 to 3)",
            "nearest:bool - board the nearest door in range, as the board key does (default: true without vehicle)",
            "board:bool - false: only approach; the kitten's position and nearby vessels update on the next frame, so board in a later call (default true)"])]
    internal static string Board(string parameters)
    {
        var args = Parse(parameters);
        KittenEva kitten = (args["kitten"]?.GetValue<string>() is { } id
                ? Universe.CurrentSystem?.Get(id) as KittenEva
                : Program.ControlledVehicle as KittenEva)
            ?? throw new ArgumentException("no EVA kitten (pass kitten, or control one)");
        var reply = new JsonObject { ["kitten"] = kitten.Id };
        Vehicle? host = null;
        EVADoor? door = null;
        if (args["vehicle"] != null)
        {
            host = FindVehicle(args);
            IVASeat seat = Pick(Seats(host.Parts), args, host.Id);
            host.Parts.EnsureDerived(DerivedData.EvaSeats);
            foreach (EVADoor candidate in host.Parts.EVADoors.Modules)
                if (ReferenceEquals(candidate.AlignedSeat, seat)) { door = candidate; break; }
            if (door == null) throw new ArgumentException($"seat {SeatNumber(args)} of '{host.Id}' has no aligned door");
        }
        if (args["approach"]?.GetValue<double>() is double metres)
        {
            if (host == null || door == null) throw new ArgumentException("approach needs vehicle and seat");
            if (metres < 0 || metres > 3) throw new ArgumentException("approach is 0 to 3 m");
            Approach(kitten, host, door, metres);
            reply["approached"] = metres;
            if (args["board"]?.GetValue<bool>() == false)
            {
                reply["state"] = Describe(null);
                return reply.ToJsonString();
            }
        }
        bool nearest = args["nearest"]?.GetValue<bool>() ?? host == null;
        if (nearest)
        {
            BoardTarget target = kitten.FindBoardTarget();
            reply["check"] = target.Status.ToString();
            host = target.Host;
            door = target.Door;
        }
        else
        {
            BoardingCheck check = kitten.CheckBoarding(host!, door!);
            reply["check"] = check.ToString();
            if (check != BoardingCheck.Ready) door = null;
        }
        reply["target"] = host?.Id;
        reply["targetSeat"] = host != null && door?.AlignedSeat is { } aligned ? SeatIndex(host.Parts, aligned) : null;
        reply["result"] = host != null && door != null ? kitten.BoardVehicle(host, door).ToString() : null;
        reply["state"] = Describe(null);
        return reply.ToJsonString();
    }

    // Places the kitten as EVADoor's own free-float spawn does (same orbit construction), but metres out from the
    // door instead of the kitten's radius + 0.25 m, which is outside KittenEva's 1 m boarding range.
    private static void Approach(KittenEva kitten, Vehicle host, EVADoor door, double metres)
    {
        Part doorPart = door.Parent;
        double3 doorAsmb = doorPart.PositionVehicleAsmb;
        double3 outward = (doorAsmb - doorPart.FullPart.PositionVehicleAsmb).NormalizeOrZero();
        if (outward.LengthSquared() == 0.0) outward = (doorAsmb - host.CenterOfMassAsmb).NormalizeOrZero();
        if (outward.LengthSquared() == 0.0) outward = double3.UnitY;
        double3 offsetCci = (doorAsmb + outward * metres - host.CenterOfMassAsmb).Transform(host.GetAsmb2Cci());
        StateVectors state = host.Orbit.StateVectors;
        kitten.Teleport(Orbit.CreateFromStateCci(host.Parent, state.StateTime, state.PositionCci + offsetCci,
            state.VelocityCci, host.OrbitColor), null, null);
    }

    [AgentCommand("wingwalker.editor",
        Summary = "An editor mouse click on a Wing Walker mount, as the player makes it: the mount becomes the editor's highlighted part and VehicleEditor.OnMouseButton gets a left-button release. click picks the mount up or puts it down (or selects it when a gizmo tool is on); copy is the Alt-click that duplicates it into the hand. Returns the editor's mounts before and after, and wingwalker.state's stats.",
        Params = ["action:string! - click or copy", "seat:int - the mount's seat number in the editor (default 0)",
            "gizmo:bool - first turn the move tool on (a click selects) or every tool off (a click picks up or puts down)"])]
    internal static string Editor(string parameters)
    {
        var args = Parse(parameters);
        VehicleEditor editor = Program.Editor ?? throw new ArgumentException("the editor is not open (editor.open)");
        string action = args["action"]?.GetValue<string>() ?? throw new ArgumentException("action is required");
        GlfwModifier mods = action switch
        {
            "click" => 0,
            "copy" => GlfwModifier.Alt,
            _ => throw new ArgumentException($"no action '{action}' (click, copy)"),
        };
        IVASeat seat = Pick(EditorSeats(editor), args, "the editor");
        var before = EditorDescribe(editor);
        if (args["gizmo"]?.GetValue<bool>() is bool gizmo)
        {
            // The TRANS tool: with a tool on, a click selects; with every tool off, it picks up or puts down.
            editor.TranslateGizmoEnabled = gizmo;
            editor.RotationGizmoEnabled = false;
            editor.ScaleGizmoEnabled = false;
        }
        editor.Highlighted = seat.Parent.FullPart;
        bool handled = editor.OnMouseButton(Program.GetWindow(), GlfwMouseButton.Number1, GlfwButtonAction.Release, mods);
        return new JsonObject
        {
            ["action"] = action,
            ["handled"] = handled,
            ["before"] = before,
            ["after"] = EditorDescribe(editor),
            ["stats"] = Stats(),
        }.ToJsonString();
    }

    private static JsonObject Describe(string? only)
    {
        var vehicles = new JsonArray();
        var kittens = new JsonArray();
        if (Universe.CurrentSystem is { } system && Program.Editor == null)
        {
            var all = system.All.AsSpan();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is not Vehicle { IsDisposed: false } vehicle || vehicle.Parts is not { IsDisposed: false } tree)
                    continue;
                if (only != null && vehicle.Id != only) continue;
                if (vehicle is KittenEva kitten)
                {
                    BoardTarget target = kitten.FindBoardTarget();
                    kittens.Add(new JsonObject
                    {
                        ["id"] = kitten.Id,
                        ["controlled"] = ReferenceEquals(kitten, Program.ControlledVehicle),
                        ["boardTarget"] = target.Host?.Id,
                        ["boardSeat"] = target.Host != null && target.Door?.AlignedSeat is { } s
                            ? SeatIndex(target.Host.Parts, s) : null,
                    });
                    continue;
                }
                var seats = Seats(tree);
                if (seats.Count == 0) continue;
                vehicles.Add(new JsonObject
                {
                    ["id"] = vehicle.Id,
                    ["controlled"] = ReferenceEquals(vehicle, Program.ControlledVehicle),
                    ["followed"] = ReferenceEquals(vehicle, Program.GetMainCamera().Following),
                    ["authority"] = vehicle.Authority.ToString(),
                    ["receivesProbeNow"] = Program.ReceivesVesselReflectionProbe(Program.MainViewport, vehicle),
                    ["seats"] = new JsonArray(seats.Select((seat, n) => (JsonNode)DescribeSeat(seat, n, tree)).ToArray()),
                });
            }
        }
        var state = new JsonObject
        {
            ["applied"] = WingWalkerPatches.IsApplied,
            ["lastError"] = WingWalkerPatches.LastError,
            ["partsLoaded"] = new JsonObject
            {
                ["seated"] = Loaded(ExternalCrewParts.SeatedPartId),
                ["standing"] = Loaded(ExternalCrewParts.StandingPartId),
                ["cooler"] = Loaded(CoolerRedId) && Loaded(CoolerSteelId),
            },
            ["parts"] = new JsonObject
            {
                ["seated"] = DescribeTemplate(ExternalCrewParts.SeatedPartId),
                ["standing"] = DescribeTemplate(ExternalCrewParts.StandingPartId),
                ["cooler"] = DescribeTemplate(CoolerRedId),
                ["coolerSteel"] = DescribeTemplate(CoolerSteelId),
            },
            ["editorCategory"] = EditorCategory(),
            ["window"] = new JsonObject
            {
                ["visible"] = Mod.Window?.Visible ?? false,
                ["signature"] = InfoWindow.Signature,
                ["drawnFrames"] = InfoWindow.DrawnFrames,
            },
            ["stats"] = Stats(),
            ["probe"] = new JsonObject
            {
                ["active"] = Program.Instance?.IsVesselReflectionProbeActive ?? false,
                ["followed"] = (Program.GetMainCamera().Following as Vehicle)?.Id,
                ["controlled"] = Program.ControlledVehicle?.Id,
            },
            ["editorOpen"] = Program.Editor != null,
            ["vehicles"] = vehicles,
            ["riders"] = vehicles.Sum(v => v!["seats"]!.AsArray().Count(s => s!["kitten"] != null)),
            ["evaKittens"] = kittens,
        };
        if (Program.Editor is VehicleEditor editor) state["editor"] = EditorDescribe(editor);
        return state;
    }

    private static JsonObject DescribeSeat(IVASeat seat, int index, PartTree tree)
    {
        KittenRenderable? renderable = seat.Renderable;
        double3 modelPoint = seat.GetSeatedModelPointAsmb(float3.Zero, 0);
        var seatJson = new JsonObject
        {
            ["index"] = index,
            ["instanceId"] = seat.InstanceId,
            ["part"] = seat.Parent.FullPart.Template.Id,
            ["standing"] = ExternalCrewParts.IsStanding(seat),
            ["kitten"] = KittenName(seat.AssignedKittenHash),
            ["assigned"] = seat.AssignedKittenHash != KeyHash.Zero,
            ["renderable"] = renderable != null,
            ["receivesProbe"] = renderable?.ReceivesReflectionProbe,
            ["hideHead"] = renderable?.HideHead,
            // Distance from the seat's eye to the model origin: 0 seated, the standing eye height when standing.
            ["modelDrop"] = Math.Round((seat.PositionAsmb - modelPoint).Length(), 4),
            ["door"] = HasDoor(tree, seat),
        };
        foreach (Habitat habitat in tree.Modules.Get<Habitat>())
        {
            if (!ReferenceEquals(habitat.FullPart, seat.Parent.FullPart)) continue;
            habitat.ComputeFullLoad(out int fullMeals, out int fullCanisters);
            var moles = tree.Moles.States;
            seatJson["meals"] = habitat.CountMeals(moles);
            seatJson["canisters"] = habitat.CountCanisters(moles);
            seatJson["fullMeals"] = fullMeals;
            seatJson["fullCanisters"] = fullCanisters;
            seatJson["maxMeals"] = habitat.MaxMeals;
            break;
        }
        return seatJson;
    }

    private static JsonObject DescribeCooler(Vehicle vehicle, PartTree tree, Part part, Habitat habitat, double? lid)
    {
        habitat.ComputeFullLoad(out int fullMeals, out int fullCanisters);
        var moles = tree.Moles.States;
        var json = new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["part"] = part.Template.Id,
            ["meals"] = habitat.CountMeals(moles),
            ["canisters"] = habitat.CountCanisters(moles),
            ["maxMeals"] = habitat.MaxMeals,
            ["fullLoadMeals"] = fullMeals,
            ["fullLoadCanisters"] = fullCanisters,
        };
        foreach (KeyframeAnimationModule animation in tree.Modules.Get<KeyframeAnimationModule>())
        {
            if (!ReferenceEquals(animation.Parent.FullPart, part)) continue;
            // What the part menu's Actuate slider writes (KeyframeAnimationModule.ShowContextMenu).
            if (lid is { } open) animation.TimeGoal = (float)Math.Clamp(open, 0, 1) * (float)animation.Shared.Duration;
            tree.States.TryGetTypeList(out KeyframeAnimationModule.StateList states);
            var state = states.GetModuleAndState(animation).State;
            json["lid"] = new JsonObject
            {
                ["time"] = Math.Round(state.TimeCurrent, 4),
                ["goal"] = Math.Round(animation.TimeGoal, 4),
                ["state"] = state.DeploymentState.ToString(),
                // How far each lid sub-part is really turned; they move together only if the animation binds them all.
                ["degrees"] = new JsonObject(part.SubParts.ToArray()
                    .Where(piece => piece.Id.StartsWith("Lid", StringComparison.Ordinal))
                    .Select(piece => KeyValuePair.Create<string, JsonNode?>(piece.Id,
                        Math.Round(2 * Math.Acos(Math.Min(1, Math.Abs(piece.Asmb2ParentAsmb.W))) * 180 / Math.PI, 1)))),
            };
            break;
        }
        return json;
    }

    private static JsonObject EditorDescribe(VehicleEditor editor)
    {
        var seats = EditorSeats(editor);
        return new JsonObject
        {
            ["unattachedTrees"] = editor.UnattachedPartTrees.Count,
            ["highlighted"] = editor.Highlighted?.Template.Id,
            ["highlightedGrabbed"] = editor.Highlighted?.Grabbed ?? false,
            ["selected"] = editor.Selected?.Template.Id,
            ["seats"] = new JsonArray(seats.Select((seat, n) => (JsonNode)new JsonObject
            {
                ["index"] = n,
                ["part"] = seat.Parent.FullPart.Template.Id,
                ["inCraft"] = ReferenceEquals(seat.Parent.FullPart.Tree, editor.EditingSpace.Parts),
                ["kitten"] = KittenName(seat.AssignedKittenHash),
                ["assigned"] = seat.AssignedKittenHash != KeyHash.Zero,
                ["renderable"] = seat.Renderable != null,
            }).ToArray()),
        };
    }

    private static JsonObject Stats() => new()
    {
        ["flightSeatSubmits"] = WingWalkerStats.FlightSeatSubmits,
        ["probeSeatSubmits"] = WingWalkerStats.ProbeSeatSubmits,
        ["probeFaceSkips"] = WingWalkerStats.ProbeFaceSkips,
        ["editorSeatSubmits"] = WingWalkerStats.EditorSeatSubmits,
        ["externalAppearances"] = WingWalkerStats.ExternalAppearances,
        ["standingAppearances"] = WingWalkerStats.StandingAppearances,
        ["standingPoseStarts"] = WingWalkerStats.StandingPoseStarts,
        ["editorCrewReleased"] = WingWalkerStats.EditorCrewReleased,
    };

    private static List<IVASeat> Seats(PartTree? tree)
    {
        var list = new List<IVASeat>();
        if (tree == null || tree.IsDisposed) return list;
        foreach (IVASeat seat in tree.Modules.Get<IVASeat>())
            if (ExternalCrewParts.IsExternal(seat)) list.Add(seat);
        return list;
    }

    private static List<IVASeat> EditorSeats(VehicleEditor editor)
    {
        var list = Seats(editor.EditingSpace.Parts);
        foreach (PartTree tree in editor.UnattachedPartTrees) list.AddRange(Seats(tree));
        return list;
    }

    private static int? SeatIndex(PartTree tree, IVASeat seat)
    {
        int index = Seats(tree).IndexOf(seat);
        return index < 0 ? null : index;
    }

    private static bool HasDoor(PartTree tree, IVASeat seat)
    {
        tree.EnsureDerived(DerivedData.EvaSeats);
        foreach (EVADoor door in tree.EVADoors.Modules)
            if (ReferenceEquals(door.AlignedSeat, seat)) return true;
        return false;
    }

    private static int SeatNumber(JsonObject args) => args["seat"]?.GetValue<int>() ?? 0;

    private static IVASeat Pick(List<IVASeat> seats, JsonObject args, string where)
    {
        int n = SeatNumber(args);
        if (n < 0 || n >= seats.Count)
            throw new ArgumentException($"{where} has {seats.Count} Wing Walker seat(s); no seat {n}");
        return seats[n];
    }

    private static Vehicle FindVehicle(JsonObject args)
    {
        if (args["vehicle"]?.GetValue<string>() is { } id)
            return Universe.CurrentSystem?.Get(id) as Vehicle ?? throw new ArgumentException($"no vehicle '{id}'");
        return Program.ControlledVehicle ?? throw new ArgumentException("no controlled vehicle (pass vehicle)");
    }

    private static string? KittenName(KeyHash hash) =>
        hash == KeyHash.Zero ? null : Universe.KittenRoster.Find(hash)?.Name ?? $"(not on roster: {hash})";

    /// <summary>
    /// A part template's editor tags and what the editor's part icon draws for it: the game's own thumbnail
    /// builder (ThumbnailCreator.AddPart, one ThumbnailPart per sub-part, keeping one PartModel each) lists the
    /// meshes, and the icon's extra turn (ThumbnailRotation, XYZ radians as given in the XML).
    /// </summary>
    private static JsonObject? DescribeTemplate(string id)
    {
        PartTemplate template;
        try { template = ModLibrary.Get<PartTemplate>(id); }
        catch (Exception) { return null; }
        var tags = new JsonArray(template.EditorTags.Select(t => (JsonNode)JsonValue.Create(t.Tag)!).ToArray());
        var meshes = new JsonArray();
        var root = new ThumbnailPart();
        try
        {
            ThumbnailCreator.AddPart(root, template);
            foreach (ThumbnailPart child in root.Children ?? [])
            {
                if (child.Model?.Template.Mesh?.Ref is string mesh) meshes.Add(mesh);
                if (child.ModelDynamic?.Template.Mesh?.Ref is string dynamicMesh) meshes.Add(dynamicMesh);
            }
        }
        finally { root.Dispose(); }
        double3? turn = template._thumbnailRotationRaw?.ToDouble3();
        return new JsonObject
        {
            ["editorTags"] = tags,
            ["thumbnailMeshes"] = meshes,
            ["thumbnailRotation"] = turn is { } t ? new JsonArray(t.X, t.Y, t.Z) : null,
            ["subParts"] = template.SubPartInstances.Count,
        };
    }

    /// <summary>
    /// The categories down the editor's parts column, as it lists them (EditorTagDefinition.FillCategories), and
    /// whether Wing Walker's own is among them.
    /// </summary>
    private static JsonObject EditorCategory()
    {
        var categories = new List<EditorTag>();
        EditorTagDefinition.FillCategories(categories);
        return new JsonObject
        {
            ["name"] = WingWalkerSubmod.EditorCategory,
            ["listed"] = categories.Any(c => c.Tag == WingWalkerSubmod.EditorCategory),
            ["all"] = new JsonArray(categories.Select(c => (JsonNode)JsonValue.Create(c.Tag)!).ToArray()),
        };
    }

    private static bool Loaded(string id)
    {
        // ModLibrary.TryGet has no case for part templates; Get throws for an id that is not loaded.
        try { return ModLibrary.Get<PartTemplate>(id) != null; }
        catch (Exception) { return false; }
    }

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters)) return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"parameters are not JSON: {ex.Message}"); }
    }
}
