using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2;

internal static partial class AgentCommands
{
    [AgentCommand("home2.spotlight", Summary = "Puts the searchlights of the drum's axis on things in it, or takes them off. Each gets the nearest free head on its side, "
        + "at most 8 at once; what has none waits. Without id: the controlled vehicle, or with on false all off. Returns what is lit and by which head.",
        Params = ["id:string - vehicle id, or several with commas between", "ids:array - vehicle ids", "on:bool - default true"])]
    internal static string Spotlight(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        bool on = Flag(e, "on") ?? true;
        List<string> ids = [.. (Text(e, "id") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        if (e.TryGetProperty("ids", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            ids.AddRange(list.EnumerateArray().Select(i => i.GetString() ?? throw new ArgumentException("ids: a vehicle id is a string")));
        DrumIndex.Refresh();
        foreach (Vehicle target in ids.Select(FindVehicle).ToArray()) Spotlights.Switch(target, on);
        if (ids.Count == 0 && !on) Spotlights.Clear();
        if (ids.Count == 0 && on) Spotlights.Switch(Program.ControlledVehicle ?? throw new InvalidOperationException("no vehicle is under control"), on);
        return DescribeSpotlights().ToJsonString();
    }

    [AgentCommand("home2.beamCost", Summary = "GPU time by the game's own profiler, averaged over the frames it keeps (about 300): the whole frame and the searchlights' beams in it, ms. "
        + "The first call switches the profiler on; wait some seconds between calls.",
        Params = ["on:bool - default true; false switches the profiler off"])]
    internal static string BeamCost(string parameters)
    {
        using var p = Parse(parameters);
        Profiler.Gpu.IsActive = Flag(p.RootElement, "on") ?? true;
        (double frame, double beams, int frames) = SpotlightBeams.GpuCost();
        return new JsonObject { ["frames"] = frames, ["frameMs"] = frame, ["beamsMs"] = beams }.ToJsonString();
    }

    /// <summary>What the drum's own lamps have in the design. Their data is one for all drums.</summary>
    private static readonly Dictionary<LightModule.TemplateData, float> LampIntensity = [];

    [AgentCommand("home2.lamps", Summary = "Dims the drums' own lamps, to see the searchlights by night. For pictures: nothing is saved, and it counts for every drum.",
        Params = ["share:number! - 0 (out) to 1 (as designed)", "drum:string - vehicle id; default the only or the nearest drum"])]
    internal static string Lamps(string parameters)
    {
        using var p = Parse(parameters);
        double share = Math.Clamp(Number(p.RootElement, "share") ?? throw new ArgumentException("share is required"), 0.0, 1.0);
        foreach (LightModule lamp in FindDrum(Text(p.RootElement, "drum")).Parts.Modules.Get<LightModule>())
        {
            if (!LampIntensity.TryGetValue(lamp.Template, out float full)) LampIntensity[lamp.Template] = full = lamp.Template.Intensity;
            lamp.Template.Intensity = new FloatReference((float)(share * full));
        }
        return new JsonObject { ["lamps"] = LampIntensity.Count, ["share"] = share }.ToJsonString();
    }

    private static JsonObject DescribeSpotlights() => new()
    {
        ["lit"] = Spotlights.Lit.Count,
        ["beams"] = SpotlightBeams.LastDrawn,
        ["error"] = SpotlightBeams.Error,
        ["heads"] = new JsonArray(Spotlights.Lit.Select(h => (JsonNode)new JsonObject
        {
            ["target"] = h.Target.Id,
            ["drum"] = h.Drum.Id,
            ["station"] = h.Head.Station,
            ["x"] = h.Head.Lamp.X,
            ["angleDeg"] = Math.Round(DrumFrame.ToCylindrical(h.Head.Lamp).Angle * 180.0 / Math.PI),
        }).ToArray()),
        ["waiting"] = new JsonArray(DrumIndex.Vehicles.SelectMany(Spotlights.WaitingIn).Select(v => (JsonNode)v.Id).ToArray()),
    };
}
