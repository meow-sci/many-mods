using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.TheDish.Core;
using MeowSci.TheDish.Ui;

namespace MeowSci.TheDish.Game;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask and tell The Dish (docs/game-tests.md lists what each scenario proves).</summary>
internal static class AgentCommands
{
    [AgentCommand("thedish.state",
        Summary = "The Dish's state: whether it started, its patches, the window (visible, the dish shown, control centres), the controls on the part itself (partMenu), the speed option, and per dish: vessel, index, mode, azimuth and zenith (deg), moving, target (None, Home, Relayed) with its name, angles and belowLimit, onTarget, flightStow, pointingError (deg between the drawn boresight and the target direction, through the game's own matrices), the sub-parts' drawn positions in the vessel frame, the link (status, hops, via, station, range used, relaying count) and the battery.",
        Params = ["vehicle:string - only this vessel's dishes"])]
    internal static string State(string parameters)
    {
        using var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        string? only = Text(p.RootElement, "vehicle");
        var controller = Mod.Controller;
        var dishes = new JsonArray();
        if (controller != null)
            foreach (Dish dish in controller.Dishes)
                if (only == null || dish.Vehicle.Id == only) dishes.Add(Describe(dish));
        var window = Mod.Window;
        return new JsonObject
        {
            ["started"] = controller != null,
            ["startupError"] = Mod.StartupError,
            ["partLoaded"] = PartLoaded(),
            ["frameHook"] = FrameHook.IsApplied,
            ["frameError"] = FrameHook.Error,
            ["saveHooks"] = SaveHooks.Applied,
            ["buoyancyHook"] = BuoyancyHook.IsApplied,
            ["partMenu"] = new JsonObject
            {
                ["hook"] = DishPartMenu.IsApplied,
                ["error"] = DishPartMenu.Error,
                ["drawnFrames"] = DishPartMenu.DrawnFrames,
                ["ui"] = Points(DishPartMenu.UiPoints),
                ["rowsHook"] = DishPartRows.IsApplied,
                ["rows"] = DishPartRows.Rows,
                ["rowOffset"] = Math.Round(DishPartRows.Offset, 2),
            },
            ["realParkesSpeed"] = controller?.RealParkesSpeed ?? false,
            ["window"] = new JsonObject
            {
                ["visible"] = window?.Visible ?? false,
                ["drawnFrames"] = window?.DrawnFrames ?? 0,
                ["vessel"] = window?.Selected?.Vehicle?.Id,
                ["ui"] = window == null ? null : Points(window.UiPoints),
            },
            ["count"] = dishes.Count,
            ["dishes"] = dishes,
        }.ToJsonString();
    }

    [AgentCommand("thedish.point", Summary = "Manual mode at these angles, like the window's sliders.",
        Params = ["azimuth:number - degrees", "zenith:number - degrees from the zenith, 0 to 60",
            "snap:bool - jump there instead of turning", "vehicle:string - vessel id (default: the flown one, else the first)",
            "index:int - which of its dishes (default 0)"])]
    internal static string Point(string parameters)
    {
        using var p = JsonDocument.Parse(parameters);
        Dish dish = Find(p.RootElement);
        double azimuth = Number(p.RootElement, "azimuth") ?? dish.Drive.Azimuth / DishPointing.DegreesToRadians;
        double zenith = Number(p.RootElement, "zenith") ?? dish.Drive.Zenith / DishPointing.DegreesToRadians;
        Mod.Controller!.PointAt(dish, new DishAngles(azimuth * DishPointing.DegreesToRadians,
            zenith * DishPointing.DegreesToRadians));
        if (Flag(p.RootElement, "snap") == true) dish.Drive.SnapTo(dish.Manual);
        return Describe(dish).ToJsonString();
    }

    [AgentCommand("thedish.mode", Summary = "Sets a dish's mode and the speed option, like the window.",
        Params = ["mode:string - Track, Stow or Manual", "real:bool - real Parkes speed, for every dish",
            "vehicle:string - vessel id (default: the flown one, else the first)", "index:int - which of its dishes (default 0)"])]
    internal static string Mode(string parameters)
    {
        using var p = JsonDocument.Parse(parameters);
        if (Flag(p.RootElement, "real") is { } real) Mod.Controller!.RealParkesSpeed = real;
        Dish dish = Find(p.RootElement);
        if (Text(p.RootElement, "mode") is { } mode)
            Mod.Controller!.SetMode(dish, Enum.Parse<DishMode>(mode, ignoreCase: true));
        return Describe(dish).ToJsonString();
    }

    [AgentCommand("thedish.window", Summary = "Shows or hides the window.", Params = ["visible:bool"])]
    internal static string Window(string parameters)
    {
        using var p = JsonDocument.Parse(parameters);
        Mod.Window?.Show(Flag(p.RootElement, "visible") ?? true);
        return State("{}");
    }

    [AgentCommand("thedish.profiler", Summary = "The mod's rows in the game's profiler (shared/GameProfiler): "
        + "cpu.update and cpu.window with allocBytesPerFrame. The game records only while its Profiler window is open.")]
    internal static string Profiler() => DishProfiler.Report().ToJsonString();

    private static JsonObject Points(System.Collections.Generic.Dictionary<string, float2> points)
        => new(points.Select(kv => new System.Collections.Generic.KeyValuePair<string, JsonNode?>(kv.Key,
            new JsonArray(Math.Round(kv.Value.X), Math.Round(kv.Value.Y)))));

    private static JsonObject Describe(Dish dish)
    {
        const double deg = DishPointing.DegreesToRadians;
        LinkReadout link = LinkReadout.Of(dish);
        double3 drawn = dish.DrawnBoresight();
        double? error = null;
        if (dish.Target != DishTarget.None)
        {
            var (x, y, z) = DishPointing.Direction(dish.TargetAngles);
            double3 wanted = new double3(x, y, z).Transform(dish.Part.Asmb2VehicleAsmb);
            error = Round(Math.Acos(Math.Clamp(double3.Dot(drawn, wanted), -1.0, 1.0)) / deg);
        }
        var subParts = new JsonObject();
        if (dish.Turret is { } turret) subParts["Turret"] = Vector(turret.PositionVehicleAsmb);
        foreach (Part? sub in dish.Elevated)
            if (sub != null) subParts[sub.Template.Id[Dish.SubPartPrefix.Length..]] = Vector(sub.PositionVehicleAsmb);
        return new JsonObject
        {
            ["vehicle"] = dish.Vehicle.Id,
            ["index"] = dish.Index,
            ["part"] = dish.Part.Template.Id,
            ["mode"] = dish.Mode.ToString(),
            ["azimuth"] = Round(dish.Drive.Azimuth / deg),
            ["zenith"] = Round(dish.Drive.Zenith / deg),
            ["posedAzimuth"] = Round(dish.Posed.Azimuth / deg),
            ["posedZenith"] = Round(dish.Posed.Zenith / deg),
            ["moving"] = dish.Drive.IsMoving,
            ["flightStow"] = dish.Stow.Active,
            ["target"] = dish.Target.ToString(),
            ["targetName"] = dish.TargetName,
            ["targetAzimuth"] = dish.Target == DishTarget.None ? null : Round(dish.TargetAngles.Azimuth / deg),
            ["targetZenith"] = dish.Target == DishTarget.None ? null : Round(dish.TargetAngles.Zenith / deg),
            ["belowLimit"] = dish.BelowLimit,
            ["onTarget"] = dish.OnTarget,
            ["pointingError"] = error,
            ["boresight"] = Vector(drawn),
            ["subParts"] = subParts,
            ["scale"] = Math.Round(Dish.SizeOf(dish.Part), 5),
            ["bounds"] = Vector(dish.Part.BoundingBoxPartAsmb.Max - dish.Part.BoundingBoxPartAsmb.Min),
            ["displacedVolume"] = Round(dish.Vehicle.GetPhysicsStatesMutable().Props.TotalVolume),
            ["link"] = new JsonObject
            {
                ["status"] = link.Signal.Status.ToString(),
                ["hops"] = link.Connected ? link.Signal.Hops : 0,
                ["via"] = link.FirstHop.ToVehicle?.Id,
                ["station"] = link.FirstHop.ToStation?.Key,
                ["occluder"] = link.Signal.Occluder?.Id,
                ["distance"] = link.Connected ? link.FirstHop.Distance : null,
                ["range"] = link.Connected ? link.FirstHop.Range : null,
                ["rangeUsed"] = link.Connected ? link.RangeUsed : null,
                ["relaying"] = link.Relaying,
                ["rangePower"] = link.RangePowerMeters,
                ["relayWatts"] = link.RelayWatts,
            },
            ["battery"] = new JsonObject
            {
                ["joules"] = Math.Round(link.ChargeJoules),
                ["capacity"] = Math.Round(link.CapacityJoules),
                ["fraction"] = Round(link.ChargeFraction),
            },
        };
    }

    private static Dish Find(JsonElement p)
    {
        var controller = Mod.Controller ?? throw new InvalidOperationException("the mod did not start");
        string? vehicle = Text(p, "vehicle");
        int index = (int)(Number(p, "index") ?? 0);
        var dishes = controller.Dishes.Where(d => (vehicle == null || d.Vehicle.Id == vehicle) && d.Index == index).ToList();
        return dishes.Find(d => ReferenceEquals(d.Vehicle, Program.ControlledVehicle)) ?? dishes.FirstOrDefault()
            ?? throw new ArgumentException($"no dish {index} on {vehicle ?? "any vessel"}");
    }

    private static bool PartLoaded()
    {
        // ModLibrary.TryGet has no case for part templates; Get throws for an id that is not loaded.
        try { return ModLibrary.Get<PartTemplate>(Dish.PartId) != null && ModLibrary.Get<PartTemplate>(Dish.SmallPartId) != null; }
        catch (Exception) { return false; }
    }

    private static JsonArray Vector(double3 v) => new(Round(v.X), Round(v.Y), Round(v.Z));

    private static double Round(double value) => double.IsFinite(value) ? Math.Round(value, 4) : 0.0;

    private static string? Text(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static bool? Flag(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : null;
}
