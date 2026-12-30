using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using KSA;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

// Test instance only. Equivalent to the part menu and flight computer buttons.
internal static class FlightProbe
{
    [BridgeCommand("test.helm", "Select a control part, toggle engine banks or track a flight computer target.",
        Params = ["id:string", "helm:string", "VTOL:bool", "Nacelles:bool", "track:string", "fillCrew:bool"])]
    public static object Helm(CommandContext context)
    {
        Vehicle v = VehicleFor(context);
        var fc = v.FlightComputer;
        var state = Telemetry.Describe(v);
        var seats = v.Crew.ToArray();
        if (context.Flag("fillCrew", false))
            CrewAssignmentWindow.FillSeats([.. seats], v.Parts, v.Id, hasLaunched: true);
        var occupied = new HashSet<KeyHash>();
        int shortages = 0;
        foreach (var seat in seats)
        {
            if (seat.AssignedKittenHash == KeyHash.Zero) continue;
            occupied.Add(seat.AssignedKittenHash);
            shortages |= v.GetCrewOutMask(seat.AssignedKittenHash);
        }
        state["seats"] = seats.Length;
        state["crew"] = occupied.Count;
        state["shortages"] = shortages;
        state["commandPod"] = v.CommandPod.ToString();
        state["localAuthority"] = v.AuthorityWithoutSignal.ToString();
        state["frame"] = fc.ActiveControlFrame.ToString();
        foreach (var engine in v.Parts.Modules.Get<EngineController>())
        {
            string name = engine.TemplateId;
            if (context.Str("helm") == name)
                v.SetControlPart(engine.Parent);
            if (context.Has(name))
                engine.SetIsActive(v, context.Flag(name, false));
            state[name] = engine.IsActive;
            state[name + "N"] = N(engine.VacuumData.ThrustMax.Length());
            state[name + "KgS"] = N(engine.VacuumData.MassFlowRateMax);
        }
        if (context.Str("track") is { } track)
        {
            fc.RCSMode = FlightComputerRCSMode.Enabled;
            fc.RollMode = track == "Up" ? FlightComputerRollMode.Decoupled : FlightComputerRollMode.Up;
            fc.SetAttitudeProfile(FlightComputerAttitudeProfile.Strict);
            fc.TrackTarget(Enum.Parse<FlightComputerAttitudeTrackTarget>(track));
        }
        var up = double3.Normalize(v.GetPositionCci());
        var pro = double3.Normalize(v.GetVelocityCci());
        var ahead = double3.Normalize((pro - double3.Dot(pro, up) * up));
        var nose = double3.UnitX.Transform(v.GetHelm2Cci());
        double Angle(double3 d) => Math.Acos(Math.Clamp(double3.Dot(d, nose), -1, 1)) * 180 / Math.PI;
        state["up"] = N(Angle(up), 4);
        state["ahead"] = N(Angle(ahead), 4);
        state["pro"] = N(Angle(pro), 4);
        state["helm"] = V(double3.UnitX.Transform(v.Helm2Body), 5);
        state["center"] = V(v.CenterOfMassAsmb, 5);
        state["target"] = fc.AttitudeTrackTarget.ToString();
        state["roll"] = fc.RollMode.ToString();
        state["mode"] = fc.AttitudeMode.ToString();
        state["rcs"] = fc.RCSMode.ToString();
        state["authority"] = v.Authority.ToString();
        state["sequence"] = v.Parts.SequenceList.ActiveSequence;
        state["throttle"] = N(v.GetManualThrottle());
        if (context.Has("helm"))
        {
            var matrix = double4x4.Identity;
            foreach (int side in new[] { -1, 1 })
            {
                var ray = new Ray(new double3(200 * side, 90, 0), -side * double3.UnitX);
                double nearest = double.MaxValue;
                foreach (var part in v.Parts.Parts)
                {
                    if (part.RayCastEgo(in matrix, ray, out double distance, out _, out _, out _, out _, out _,
                                        out var hit, out _) && distance < nearest)
                    {
                        nearest = distance;
                        state[side == 1 ? "bridge" : "sensor"] = hit?.PartParent?.DisplayName;
                    }
                }
            }
        }
        return state;
    }
}
