using System.Text.Json.Nodes;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    [AgentCommand("rover.coreDefaults", Summary = "Read or edit launch defaults on an editor core.",
        Params = ["index:int - core index in tree order", "power:bool", "mode:string - Car or Sticky",
            "steering:string - Steer, Crab or Spin", "tractionLevel:int", "steeringLevel:int", "hold:bool",
            "limit:number", "rideHeight:number", "reset:bool"])]
    internal static string CoreDefaults(string parameters)
    {
        using var p = Parse(parameters);
        var args = p.RootElement;
        if (Program.Editor?.EditingSpace.Parts is not { } tree) throw new InvalidOperationException("Open the editor first.");
        int index = (int)Number(p, "index", 0);
        foreach (var part in tree.Parts)
        {
            if (RoverCoreModule.Find(part) is not { } core || index-- != 0) continue;
            var old = core.Defaults;
            core.Edit(Flag(p, "reset") ? RoverControls.Default : old with
            {
                Power = args.TryGetProperty("power", out var power) ? power.GetBoolean() : old.Power,
                Mode = args.TryGetProperty("mode", out var mode) ? Enum.Parse<DriveMode>(mode.GetString()!) : old.Mode,
                Steering = args.TryGetProperty("steering", out var steer) ? Enum.Parse<SteerKeys>(steer.GetString()!) : old.Steering,
                Assists = new AidSettings((int)Number(p, "tractionLevel", old.Assists.Traction),
                    (int)Number(p, "steeringLevel", old.Assists.Steering),
                    args.TryGetProperty("hold", out var hold) ? hold.GetBoolean() : old.Assists.Hold),
                SpeedLimit = (float)Math.Clamp(Number(p, "limit", old.SpeedLimit), 0, 100),
                RideHeight = (float)Math.Clamp(Number(p, "rideHeight", old.RideHeight), -1, 1),
            });
            var value = core.Defaults;
            return new JsonObject
            {
                ["power"] = value.Power, ["mode"] = value.Mode.ToString(), ["steering"] = value.Steering.ToString(),
                ["tractionLevel"] = value.Assists.Traction, ["steeringLevel"] = value.Assists.Steering,
                ["hold"] = value.Assists.Hold, ["limit"] = value.SpeedLimit, ["rideHeight"] = value.RideHeight,
                ["readOnly"] = core.ReadOnly,
            }.ToJsonString();
        }
        throw new ArgumentException("No matching rover core.");
    }
}
