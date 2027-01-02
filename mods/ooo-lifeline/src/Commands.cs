using KSA;
using Brutal.Numerics;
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
        var lines = Lifelines.Lines.Where(l => l.Uses(eva)).Select(l => new {
            length = l.Length, distance = l.Delta.Length(), slide = l.Slide, desired = l.Target, contacts = l.Cable.ContactCount, sleeveRms = l.Cable.RmsSpeed(), path = l.Cable.Route.Distance, blocked = l.Cable.Route.Blocked, latched = l.Latched, part = l.Anchor.Rail?.Template.Id ?? l.Source.Rail?.Template.Id
        }).ToArray();
        return JsonSerializer.Serialize(new { anchors = Search.Count, count = lines.Length, lines,
            carries = Interlocked.Read(ref Tension.Carries), coasts = Interlocked.Read(ref Tension.Coasts), steps = Interlocked.Read(ref Tension.Steps), triangles = Draw.Triangles, picker = selected == eva });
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
        bool second = p["add"]?.GetValue<bool>() != false;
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
        Params = ["from:string","to:string","start:int","end:int","extra:float","action:string","world:bool"])]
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
                if ((Anchor.IsRail(part) || Anchor.IsSpool(part)) && --n == 0) return part;
            throw new InvalidOperationException("Missing rail");
        }
        var a = Ship("from");
        var b = Ship("to");
        var source = new Source(a, Rail(a,"start"));
        var dest = new Anchor(b,b is KittenEva ? null : Rail(b,"end"));
        Lifelines.Nearby(source, Search);
        switch (p["action"]?.GetValue<string>())
        {
            case "open": Open(a); break;
            case "aim": Open(a); sourceRail = source.Rail; target = b; Mode(p["world"]?.GetValue<bool>() == true); break;
            case "clip":
                Open(a);
                sourceRail = source.Rail;
                target = b;
                if (!Search.Contains(dest) || !Lifelines.Throw(source,dest,p["extra"]?.GetValue<float>() ?? 0))
                    throw new InvalidOperationException("Cannot connect this pair");
                break;
            case "release":
                for (int i = Lifelines.Lines.Count-1; i >= 0; i--)
                    if (Lifelines.Lines[i].Source == source && Lifelines.Lines[i].Anchor == dest) Lifelines.Unclip(i);
                break;
            case "compact": compact = true; break;
        }
        var line = Lifelines.Lines.Find(l => l.Source == source && l.Anchor == dest);
        return JsonSerializer.Serialize(new { bubble = a.BubbleVehicleCount, available = Search.Contains(dest), waiting = line?.Waiting, used = Lifelines.Used(source), anchors = Search.Count, linked = line != null, latched = line?.Latched,
            length = line?.Length, desired = line?.Target, slide = line?.Slide, sourceSlide = line?.FromSlide, distance = dest.Delta(source).Length(), carries = Interlocked.Read(ref Tension.Carries), coasts = Interlocked.Read(ref Tension.Coasts), steps = Interlocked.Read(ref Tension.Steps),
            triangles = Draw.Triangles });
    }

    [AgentCommand("lifeline.hud", Summary = "Inspect live HUD controls or open Quick Connect on an EVA.", Params = ["name:string","quick:bool","tuning:bool"])]
    internal static string HudState(string parameters)
    {
        var request = JsonNode.Parse(parameters);
        if (request?["tuning"]?.GetValue<bool>() == true)
        {
            if (!visible) Open(Program.ControlledVehicle);
            Mode(false,true);
        }
        else if (request?["quick"]?.GetValue<bool>() == true)
        {
            Open(Find(parameters));
            Mode(true);
        }
        static object XY(float2 p) => new { x = (int)p.X, y = (int)p.Y };
        return JsonSerializer.Serialize(new { visible, quick, compact, settings, scrolling, contentHeight, panelHeight = panelSize.Y, layout.Scale, layout.Shortcut,
            initialReach = Lifelines.InitialReach, reach = XY(reachCenter), resetTuning = XY(resetTuningCenter),
            button = XY(buttonCenter), mapButton = XY(mapCenter), grip = XY(gripCenter), resize = XY(resizeCenter),
            slider = XY(sliderCenter), unclip = XY(unclipCenter), markerCount, obscured,
            markers = Enumerable.Range(0,markerCount).Select(i => new { number = Numbers[i], at = XY(Centers[i]-screenOrigin) }) });
    }

    [AgentCommand("lifeline.reel", Summary = "Request a paid length on one EVA line.", Params = ["name:string","index:int","meters:float"])]
    internal static string Reel(string parameters)
    {
        var p = JsonNode.Parse(parameters)!;
        var eva = Find(parameters);
        int index = p["index"]?.GetValue<int>() ?? 0;
        var line = Lifelines.Lines.Where(l=>l.Uses(eva)).ElementAt(index);
        line.Target = Math.Clamp(p["meters"]!.GetValue<float>(),.5f,line.MaxPaid);
        return State(parameters);
    }

    [AgentCommand("lifeline.profiler", Summary = "Line CPU rows and scene-wide GPU timings (ms).")]
    internal static string Report()
    {
        var report = Lifelines.Rows.Report(["Step","Search","Sweeps","Map","Contacts","Sight"], []);
        report["gpuScope"] = "Shared KSA passes across the scene";
        report["gpu"]!["Spline"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.Spline).Average;
        report["gpu"]!["LightShadowSpline"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.LightShadowSpline).Average;
        report["gpu"]!["PBRMaterial"] = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.PBRMaterial).Average;
        report["triangles"] = Draw.Triangles;
        return report.ToJsonString();
    }
}
