using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2;

/// <summary>The balls and the pop-up.</summary>
internal static partial class AgentCommands
{
    [AgentCommand("home2.balls", Summary = "Puts one of each ball of home2-spawn.json in a row on the floor, 2 m in front of a kitten, at rest with the drum. "
        + "What is in the way moves the row further out. Returns their ids by kind.",
        Params = ["kitten:string - vehicle id; default the one under control, else the nearest to the camera", "drum:string - default the first drum"])]
    internal static string Balls(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle? kitten = Text(p.RootElement, "kitten") is { } id ? FindVehicle(id) : null;
        IReadOnlyList<Vehicle> made = InsideSpawner.SpawnBalls(FindDrum(Text(p.RootElement, "drum")), kitten);
        IReadOnlyList<SpawnItem> kinds = Mod.Spawns!.Balls;
        return new JsonObject
        {
            ["count"] = made.Count,
            // A dash in a name would be a minus to a scenario's ${...}.
            ["ids"] = new JsonObject(made.Select((v, i) => new KeyValuePair<string, JsonNode?>(kinds[i].Id.Replace("ball-", "").Replace('-', '_'), v.Id))),
            ["masses"] = new JsonObject(made.Select((v, i) => new KeyValuePair<string, JsonNode?>(kinds[i].Id.Replace("ball-", "").Replace('-', '_'), v.TotalMass))),
            ["inertiaPerKg"] = new JsonObject(made.Select((v, i) => new KeyValuePair<string, JsonNode?>(kinds[i].Id.Replace("ball-", "").Replace('-', '_'),
                v.GetPhysicsStates().Props.TotalMassPropsAsmb.Props.Inertia.XX / v.TotalMass))),
        }.ToJsonString();
    }

    [AgentCommand("home2.popUp", Summary = "Pushes things off the floor towards the axis so that they rise to a height, whatever their mass; parked ones are let go first. "
        + "Returns for each the push (m/s) and the predicted flight: height, seconds, landing offset with the spin and along the axis (m), landing speed. home2.flights has what they did.",
        Params = ["height:number! - m over where each is", "target:string - one, near (all within radius of a kitten, not the kitten) or all; default one when id is given, else near",
            "id:string - vehicle id for one", "kitten:string - for near; default the one under control, else the nearest to the camera", "radius:number - for near, m, default 15",
            "spinward:number - m/s along the floor with the spin, negative against it", "axial:number - m/s along the drum towards the open end", "drum:string - default the first drum"])]
    internal static string PopUp(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        string? id = Text(e, "id");
        PopUpTarget target = (Text(e, "target") ?? (id != null ? "one" : "near")) switch
        {
            "one" => PopUpTarget.One,
            "near" => PopUpTarget.NearKitten,
            "all" => PopUpTarget.All,
            var other => throw new ArgumentException($"target: '{other}' is not one, near or all"),
        };
        IReadOnlyList<PopUpRecord> sent = PopUps.Launch(FindDrum(Text(e, "drum")), target, Number(e, "height") ?? throw new ArgumentException("height is required"),
            Number(e, "spinward") ?? 0.0, Number(e, "axial") ?? 0.0, id != null ? FindVehicle(id) : null,
            Text(e, "kitten") is { } kitten ? FindVehicle(kitten) : null, Number(e, "radius") ?? 15.0);
        return new JsonObject
        {
            ["count"] = sent.Count,
            ["flights"] = new JsonArray(sent.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["push"] = r.Push, ["predicted"] = Predicted(r) }).ToArray()),
        }.ToJsonString();
    }

    [AgentCommand("home2.flights", Summary = "The flights since the last home2.popUp beside their predictions, with the largest differences between them and the largest spread "
        + "between the bodies. bounce is the speed off the floor over the speed into it.",
        Params = ["lines:bool - draw the paths in the drum (only with the interface shown): sets it"])]
    internal static string Flights(string parameters)
    {
        using var p = Parse(parameters);
        if (Flag(p.RootElement, "lines") is { } lines) PathLines.Enabled = lines;
        IReadOnlyList<PopUpRecord> all = PopUps.Records;
        List<PopUpRecord> landed = all.Where(r => r.LandedAfter != null).ToList();
        return new JsonObject
        {
            ["count"] = all.Count,
            ["flying"] = all.Count(r => r.Flying),
            ["landed"] = landed.Count,
            ["gone"] = all.Count(r => r.Gone),
            ["heightError"] = Most(r => Math.Abs(r.MaxHeight - r.Plan.Height)),
            ["secondsError"] = Most(r => Math.Abs(r.LandedAfter!.Value - r.Plan.Seconds)),
            ["offsetError"] = Most(r => Math.Abs(r.OffsetSpinwardM - r.Plan.OffsetSpinwardM)),
            ["axialError"] = Most(r => Math.Abs(r.OffsetAxialM - r.Plan.OffsetAxialM)),
            ["heightSpread"] = Spread(r => r.MaxHeight),
            ["offsetSpread"] = Spread(r => r.OffsetSpinwardM),
            ["maxBounce"] = Most(r => r.ReboundSpeed / r.LandingSpeed),
            ["lines"] = PathLines.Enabled,
            ["linesDrawn"] = PathLines.Count,
            ["ballsSlowed"] = BallRolling.Count,
            ["flights"] = new JsonArray(all.Select(r => (JsonNode)new JsonObject
            {
                ["id"] = r.Id, ["mass"] = r.Mass, ["flying"] = r.Flying, ["gone"] = r.Gone, ["predicted"] = Predicted(r),
                ["height"] = r.MaxHeight, ["seconds"] = r.LandedAfter, ["offset"] = r.OffsetSpinwardM, ["offsetAxial"] = r.OffsetAxialM,
                ["landingSpeed"] = r.LandingSpeed, ["bounce"] = r.LandedAfter != null ? r.ReboundSpeed / r.LandingSpeed : null,
            }).ToArray()),
        }.ToJsonString();

        double? Most(Func<PopUpRecord, double> of) => landed.Count == 0 ? null : landed.Max(of);
        double? Spread(Func<PopUpRecord, double> of) => landed.Count == 0 ? null : landed.Max(of) - landed.Min(of);
    }

    [AgentCommand("home2.rolling", Summary = "Reads the rolling friction coefficient of the balls on the drum's floor after setting it if given. 0 is the game's own physics.",
        Params = ["coefficient:number"])]
    internal static string RollingResistance(string parameters)
    {
        using var p = Parse(parameters);
        if (Number(p.RootElement, "coefficient") is { } coefficient) BallRolling.Coefficient = coefficient;
        return new JsonObject { ["coefficient"] = BallRolling.Coefficient, ["ballsSlowed"] = BallRolling.Count }.ToJsonString();
    }

    private static JsonObject Predicted(PopUpRecord r) => new()
    {
        ["height"] = r.Plan.Height,
        ["seconds"] = r.Plan.Seconds,
        ["offset"] = r.Plan.OffsetSpinwardM,
        ["offsetAxial"] = r.Plan.OffsetAxialM,
        ["landingSpeed"] = r.Plan.LandingSpeed,
        ["landingSlip"] = r.Plan.LandingSlip,
    };
}
