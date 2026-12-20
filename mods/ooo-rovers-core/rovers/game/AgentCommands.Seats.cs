using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Open seats from a test run (docs/game-tests.md, "Open seats"): what is recognised, and crew in and out.</summary>
internal static partial class AgentCommands
{
    [AgentCommand("rover.seats",
        Summary = "Open seats (parts with OutOfOptionsSeat): whether the patches are in and why not, the counters (flight, editor and probe "
            + "seat submits, probe-face skips, helmeted draws, editor crew releases), per asked part id whether it is loaded, has a "
            + "seat and is open, and per vessel (or the editor) its open seats with their kittens. kitten puts a roster kitten in an "
            + "open seat as the part's Crew controls do (Vehicle.SetSeatCrew); empty unassigns; auto picks the first free one. "
            + "all empties every open seat of every vessel.",
        Params = ["reset:bool - zero the counters first", "parts:array - part ids to check",
            "id:string - vessel (flight; default: the controlled vessel; ignored in the editor)", "seat:int - open seat number (default 0)",
            "kitten:string - roster name, auto, or empty to unassign", "all:bool - empty every open seat of every vessel"])]
    internal static string SeatsCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        JsonElement root = p.RootElement;
        if (Flag(p, "reset")) OpenSeats.ResetStats();
        string? result = null, assigned = null;
        int emptied = 0;
        if (Flag(p, "all") && Universe.CurrentSystem is { } system && Program.Editor == null)
        {
            foreach (Vehicle vehicle in system.All.OfType<Vehicle>())
            {
                if (vehicle.IsDisposed || vehicle is KittenEva) continue;
                foreach (IVASeat seat in OpenSeatsOf(vehicle.Parts))
                    if (seat.AssignedKittenHash != KeyHash.Zero)
                    {
                        Vehicle.SetSeatCrew(seat, KeyHash.Zero, vehicle.Id, vehicle.HasLaunched);
                        emptied++;
                    }
            }
        }
        else if (root.TryGetProperty("kitten", out JsonElement k) && k.GetString() is { } kitten)
        {
            KeyHash hash;
            if (kitten == "auto")
            {
                KittenRosterEntryData free = Universe.KittenRoster.Kittens.FirstOrDefault(e => !e.Kia && !e.Retired && !e.AssignedToVehicle)
                    ?? throw new ArgumentException("no free kitten on the roster");
                kitten = free.Name;
                hash = free.NameHash;
            }
            else
            {
                hash = kitten.Length == 0 ? KeyHash.Zero : KeyHash.Make(kitten);
                if (hash != KeyHash.Zero && Universe.KittenRoster.Find(hash) == null) throw new ArgumentException($"no kitten '{kitten}' on the roster");
            }
            int n = root.TryGetProperty("seat", out JsonElement s) ? s.GetInt32() : 0;
            if (Program.Editor is VehicleEditor editor)
            {
                IVASeat seat = PickSeat(EditorOpenSeats(editor), n, "the editor");
                result = Vehicle.SetSeatCrew(seat, hash, editor.ExistingVehicle?.Id ?? editor.EditingSpace.Id,
                    editor.ExistingVehicle?.HasLaunched ?? false).ToString();
            }
            else
            {
                Vehicle vehicle = FindVehicle(p);
                result = Vehicle.SetSeatCrew(PickSeat(OpenSeatsOf(vehicle.Parts), n, vehicle.Id), hash, vehicle.Id, vehicle.HasLaunched).ToString();
            }
            assigned = kitten.Length == 0 ? null : kitten;
        }

        var parts = new JsonObject();
        if (root.TryGetProperty("parts", out JsonElement ids) && ids.ValueKind == JsonValueKind.Array)
            foreach (JsonElement id in ids.EnumerateArray())
                if (id.GetString() is { } name) parts[name] = DescribeSeatPart(name);

        var vessels = new JsonArray();
        if (Program.Editor is VehicleEditor ed)
            vessels.Add(DescribeOpenSeats("editor", EditorOpenSeats(ed)));
        else if (Universe.CurrentSystem is { } sys)
            foreach (Vehicle vehicle in sys.All.OfType<Vehicle>())
            {
                if (vehicle.IsDisposed || vehicle is KittenEva || vehicle.Parts.IsDisposed) continue;
                List<IVASeat> seats = OpenSeatsOf(vehicle.Parts);
                if (seats.Count > 0) vessels.Add(DescribeOpenSeats(vehicle.Id, seats));
            }

        return new JsonObject
        {
            ["applied"] = OpenSeats.IsApplied, ["problem"] = OpenSeats.Problem,
            ["stats"] = new JsonObject
            {
                ["flightSeatSubmits"] = OpenSeats.FlightSeatSubmits, ["editorSeatSubmits"] = OpenSeats.EditorSeatSubmits,
                ["probeSeatSubmits"] = OpenSeats.ProbeSeatSubmits, ["probeFaceSkips"] = OpenSeats.ProbeFaceSkips,
                ["appearances"] = OpenSeats.Appearances, ["editorCrewReleased"] = OpenSeats.EditorCrewReleased,
            },
            ["parts"] = parts, ["vessels"] = vessels, ["kitten"] = assigned, ["result"] = result, ["emptied"] = emptied,
        }.ToJsonString();
    }

    [AgentCommand("rover.seatEva",
        Summary = "The kitten in an open seat goes out on EVA, as the crew portrait's EVA button does (EVADoor.PerformEvaForSeat); it "
            + "appears, controlled, on the next frame. Returns the game's request result.",
        Params = ["id:string - vessel (default: the controlled one)", "seat:int - open seat number (default 0)"])]
    internal static string SeatEva(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        IVASeat seat = PickSeat(OpenSeatsOf(vehicle.Parts), (int)Number(p, "seat", 0), vehicle.Id);
        return new JsonObject { ["vessel"] = vehicle.Id, ["request"] = EVADoor.PerformEvaForSeat(vehicle, seat).ToString() }.ToJsonString();
    }

    [AgentCommand("rover.seatBoard",
        Summary = "Boards the controlled EVA kitten through the door of an open seat, only if the game's own check says Ready "
            + "(KittenEva.CheckBoarding, BoardVehicle). approach first moves the kitten to that many metres outside the door, for the "
            + "jetpack flight back; the move shows on the next frame, so approach in one call and board in a later one.",
        Params = ["id:string! - vessel whose seat to take", "seat:int - open seat number (default 0)",
            "approach:number - only put the kitten this many metres outside the door (0 to 3)"])]
    internal static string SeatBoard(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        KittenEva kitten = Program.ControlledVehicle as KittenEva ?? throw new ArgumentException("the controlled vessel is no EVA kitten");
        Vehicle host = FindVehicle(p);
        IVASeat seat = PickSeat(OpenSeatsOf(host.Parts), (int)Number(p, "seat", 0), host.Id);
        host.Parts.EnsureDerived(DerivedData.EvaSeats);
        EVADoor? door = null;
        foreach (EVADoor candidate in host.Parts.EVADoors.Modules)
            if (ReferenceEquals(candidate.AlignedSeat, seat)) { door = candidate; break; }
        if (door == null) throw new ArgumentException("the seat has no door of its own");
        double metres = Number(p, "approach", -1);
        if (metres >= 0)
        {
            double3 at = door.Parent.PositionVehicleAsmb;
            double3 outward = (at - door.Parent.FullPart.PositionVehicleAsmb).NormalizeOrZero();
            double3 offset = (at + outward * Math.Min(metres, 3) - host.CenterOfMassAsmb).Transform(host.GetAsmb2Cci());
            StateVectors state = host.Orbit.StateVectors;
            kitten.Teleport(Orbit.CreateFromStateCci(host.Parent, state.StateTime, state.PositionCci + offset, state.VelocityCci, host.OrbitColor), null, null);
            return new JsonObject { ["kitten"] = kitten.Id, ["approached"] = metres }.ToJsonString();
        }
        BoardingCheck check = kitten.CheckBoarding(host, door);
        return new JsonObject
        {
            ["kitten"] = kitten.Id, ["check"] = check.ToString(),
            ["result"] = check == BoardingCheck.Ready ? kitten.BoardVehicle(host, door).ToString() : null,
        }.ToJsonString();
    }

    private static JsonObject DescribeSeatPart(string id)
    {
        PartTemplate template;
        // ModLibrary.TryGet has no case for part templates; Get throws for an id that is not loaded.
        try { template = ModLibrary.Get<PartTemplate>(id); }
        catch (Exception) { return new JsonObject { ["loaded"] = false }; }
        return new JsonObject
        {
            ["loaded"] = template != null,
            ["hasSeat"] = template?.Components.OfType<IVASeat.IVASeatTemplate>().Any() ?? false,
            ["open"] = template != null && OpenSeats.IsOpen(template),
        };
    }

    private static JsonObject DescribeOpenSeats(string vessel, List<IVASeat> seats) => new()
    {
        ["vessel"] = vessel,
        ["seats"] = new JsonArray(seats.Select((seat, n) => (JsonNode)new JsonObject
        {
            ["index"] = n,
            ["part"] = seat.Parent.FullPart.Template.Id,
            ["kitten"] = seat.AssignedKittenHash == KeyHash.Zero ? null
                : Universe.KittenRoster.Find(seat.AssignedKittenHash)?.Name ?? seat.AssignedKittenHash.ToString(),
            ["renderable"] = seat.Renderable != null,
            ["hideHead"] = seat.Renderable?.HideHead,
        }).ToArray()),
    };

    private static List<IVASeat> OpenSeatsOf(PartTree? tree)
    {
        var list = new List<IVASeat>();
        if (tree == null || tree.IsDisposed) return list;
        foreach (IVASeat seat in tree.Modules.Get<IVASeat>())
            if (OpenSeats.IsOpen(seat)) list.Add(seat);
        return list;
    }

    private static List<IVASeat> EditorOpenSeats(VehicleEditor editor)
    {
        List<IVASeat> list = OpenSeatsOf(editor.EditingSpace.Parts);
        foreach (PartTree tree in editor.UnattachedPartTrees) list.AddRange(OpenSeatsOf(tree));
        return list;
    }

    private static IVASeat PickSeat(List<IVASeat> seats, int n, string where) =>
        n >= 0 && n < seats.Count ? seats[n] : throw new ArgumentException($"{where} has {seats.Count} open seats, no seat {n}");
}
