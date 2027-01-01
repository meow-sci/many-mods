using KSA;
using MeowSci.GameProfiler;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OutOfOptions.Lifeline;

public sealed partial class Mod
{
    private static KittenEva Find(string parameters)
    {
        var name = JsonNode.Parse(parameters)?["name"]?.GetValue<string>();
        foreach (var e in Universe.CurrentSystem!.All.OfType<KittenEva>())
            if (name == null || e.Id == name) return e;
        throw new InvalidOperationException("No matching EVA");
    }

    [AgentCommand("lifeline.eva", Summary = "Send an available kitten through the controlled cabin hatch.")]
    internal static string Eva()
    {
        var ship = Program.ControlledVehicle!;
        var crew = Universe.KittenRoster.Kittens.First(k => !k.Kia && !k.Retired && !k.AssignedToVehicle);
        ship.Parts.EnsureDerived(DerivedData.EvaSeats);
        foreach (var seat in ship.Parts.Modules.Get<IVASeat>())
        {
            if (seat.AssignedKittenHash != KeyHash.Zero) continue;
            Vehicle.SetSeatCrew(seat, crew.NameHash, ship.Id, ship.HasLaunched);
            return JsonSerializer.Serialize(new { name = crew.Name, result = EVADoor.PerformEvaForSeat(ship, seat).ToString() });
        }
        throw new InvalidOperationException("No empty seat");
    }

    [AgentCommand("lifeline.state", Summary = "Report eligible rails and current line lengths.", Params = ["name:string"])]
    internal static string State(string parameters)
    {
        var eva = Find(parameters);
        Lifelines.Nearby(eva, Search);
        var lines = Lifelines.Lines.Where(l => l.Source.Ship == eva).Select(l => new {
            length = l.Length, distance = l.Anchor.Delta(l.Source).Length(), latched = l.Latched, part = l.Anchor.Rail.Template.Id
        }).ToArray();
        return JsonSerializer.Serialize(new { anchors = Search.Count, count = lines.Length, lines,
            steps = Interlocked.Read(ref Tension.Steps), triangles = Draw.Triangles, picker = selected == eva });
    }

    [AgentCommand("lifeline.open", Summary = "Open EVA picker or right-click menu.", Params = ["name:string","popup:bool"])]
    internal static string PickerCommand(string parameters)
    {
        var eva = Find(parameters);
        if (JsonNode.Parse(parameters)?["popup"]?.GetValue<bool>() == true) eva.Parts.Parts[0].PartClicked = true;
        else Open(eva);
        return State(parameters);
    }

    [AgentCommand("lifeline.clip", Summary = "Throw a line to a zero-based nearby anchor.", Params = ["name:string","index:int","extra:float","add:bool"])]
    internal static string Clip(string parameters)
    {
        var p = JsonNode.Parse(parameters)!;
        var eva = Find(parameters);
        Lifelines.Nearby(eva, Search);
        bool second = p["add"]?.GetValue<bool>() == true;
        if (second) Lifelines.Dual = true;
        if (!Lifelines.Throw(new Source(eva), Search[p["index"]?.GetValue<int>() ?? 0], p["extra"]?.GetValue<float>() ?? 0, second))
            throw new InvalidOperationException("Invalid tether target");
        return State(parameters);
    }

    [AgentCommand("lifeline.release", Summary = "Unclip all lines on this EVA.", Params = ["name:string"])]
    internal static string Release(string parameters)
    {
        Lifelines.Release(Find(parameters));
        return State(parameters);
    }

    [AgentCommand("lifeline.bridge", Summary = "Manage a vessel line by vessel names and one-based rail numbers.",
        Params = ["from:string","to:string","start:int","end:int","extra:float","action:string"])]
    internal static string Bridge(string parameters)
    {
        var p = JsonNode.Parse(parameters)!;
        Vehicle Ship(string key)
        {
            foreach (var v in Universe.CurrentSystem!.All.OfType<Vehicle>())
                if (v.Id == p[key]!.GetValue<string>()) return v;
            throw new InvalidOperationException("Missing vessel");
        }
        Part Rail(Vehicle ship, string key)
        {
            int n = p[key]?.GetValue<int>() ?? 1;
            foreach (var part in ship.Parts.Parts)
                if (Anchor.IsRail(part) && --n == 0) return part;
            throw new InvalidOperationException("Missing rail");
        }
        var a = Ship("from");
        var b = Ship("to");
        var source = new Source(a, Rail(a,"start"));
        var dest = new Anchor(b,Rail(b,"end"));
        Lifelines.Nearby(source, Search);
        switch (p["action"]?.GetValue<string>())
        {
            case "open": Open(a); break;
            case "clip":
                Open(a);
                sourceRail = source.Rail;
                target = b;
                if (!Search.Contains(dest) || !Lifelines.Throw(source,dest,p["extra"]?.GetValue<float>() ?? 0))
                    throw new InvalidOperationException("Cannot connect this pair");
                break;
            case "release": Lifelines.Release(a,dest.Rail); break;
            case "compact": compact = true; break;
        }
        var line = Lifelines.Lines.Find(l => l.Source == source && l.Anchor == dest);
        return JsonSerializer.Serialize(new { anchors = Search.Count, linked = line != null, latched = line?.Latched,
            length = line?.Length, distance = dest.Delta(source).Length(), steps = Interlocked.Read(ref Tension.Steps),
            triangles = Draw.Triangles });
    }

    [AgentCommand("lifeline.profiler", Summary = "Line CPU rows and scene-wide GPU timings (ms).")]
    internal static string Report()
    {
        var report = Lifelines.Rows.Report(["Step","Search","Sweeps","Map"], []);
        report["gpuScope"] = "Shared KSA passes across the scene";
        report["gpu"]!["Spline"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.Spline).Average;
        report["gpu"]!["LightShadowSpline"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.LightShadowSpline).Average;
        report["gpu"]!["PBRMaterial"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.PBRMaterial).Average;
        report["triangles"] = Draw.Triangles;
        return report.ToJsonString();
    }
}
