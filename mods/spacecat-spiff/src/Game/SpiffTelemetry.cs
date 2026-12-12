using System;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// What a Spacecat Spiff kitten is doing, for the window and the harness: mass and balance, thrust, tilt, rates.
/// Vehicle-assembly coordinates of an EVA kitten: feet at the origin, -Z towards the head (SpiffLayout).
/// </summary>
internal readonly record struct SpiffTelemetry(
    double MassKg,
    double3 CenterOfMass,
    double3 Inertia,
    double3 CenterOfThrust,
    int Engines,
    int ActiveEngines,
    double EngineScale,
    double LiveThrustN,
    double MaxThrustN,
    double Gravity,
    bool Atmosphere,
    double FuelFraction,
    double PropellantKg,
    double Throttle,
    double MinThrottle,
    double3 BodyRatesDeg,
    double TiltDeg,
    double MaxGimbalDeg,
    double RadarAltitude)
{
    public double Weight => MassKg * Gravity;
    public double TwrAtMax => Weight > 0 ? MaxThrustN / Weight : 0;
    public double TwrAtMin => TwrAtMax * MinThrottle;
    /// <summary>Throttle that hovers (TWR 1), or above 1 when it cannot.</summary>
    public double HoverThrottle => TwrAtMax > 0 ? 1 / TwrAtMax : double.PositiveInfinity;
    /// <summary>How far the centre of mass sits above the thrust line, metres (positive is stable-looking: the
    /// engines push from below the mass).</summary>
    public double ComAboveThrust => CenterOfThrust.Z - CenterOfMass.Z;

    public static SpiffTelemetry Of(KittenEva kitten)
    {
        var tree = kitten.Parts;
        double3 com = kitten.CenterOfMassAsmb;
        var inertia = kitten.TotalMassPropsBody.Inertia;

        double3 thrustSum = double3.Zero;
        float3 liveThrust = float3.Zero;
        int engines = 0, active = 0;
        double scale = 0;
        foreach (var engine in tree.Modules.Get<EngineController>())
        {
            if (engine.Parent?.FullPart.Template.Id != SpiffLayout.EnginePartId) continue;
            engines++;
            if (engine.IsActive) active++;
            scale += engine.Parent.FullPart.Scale.X;
        }
        int nozzles = 0;
        if (tree.RocketNozzles != null)
        {
            var enumerator = tree.RocketNozzles.ModulesAndStates.GetEnumerator();
            while (enumerator.MoveNext())
            {
                // Only the foot rockets: the kitten's own MMU thrusters are rocket nozzles too. The nozzle's rest
                // location through its part's current transform, since its state is only refreshed while it fires.
                var nozzle = enumerator.Current.Module;
                if (nozzle.Parent?.FullPart.Template.Id != SpiffLayout.EnginePartId) continue;
                thrustSum += double3.Unpack(in nozzle.LocationAsmb).Transform(nozzle.Parent.MatrixAsmb2VehicleAsmb);
                nozzles++;
                ref readonly var state = ref enumerator.Current.State;
                liveThrust += state.Performance.TotalThrust * state.ThrustDirectionVehicleAsmb;
            }
        }
        double3 cot = nozzles > 0 ? thrustSum / nozzles : double3.Zero;
        double engineScale = engines > 0 ? scale / engines : 0;

        IParentBody body = kitten.Parent;
        double gravity = body.Mu / (body.MeanRadius * body.MeanRadius);
        bool atmosphere = body.GetPhysicalAtmosphere() != null;
        double perEngine = atmosphere ? SpiffLayout.EngineThrustSeaLevel : SpiffLayout.EngineThrustVacuum;
        double maxThrust = engines * perEngine * engineScale * engineScale;

        double tilt = double.NaN;
        if (kitten.GetEnu2Cce() is { } enu2Cce)
        {
            double3 head = new double3(0, 0, -1).Transform(kitten.Body2Cce);
            double3 up = new double3(0, 0, 1).Transform(enu2Cce);
            tilt = Math.Acos(Math.Clamp(double3.Dot(head, up), -1, 1)) * 180 / Math.PI;
        }

        double maxGimbal = 0;
        if (tree.Gimbals != null)
        {
            var gimbals = tree.Gimbals.ModulesAndStates.GetEnumerator();
            while (gimbals.MoveNext())
            {
                var state = gimbals.Current.State;
                maxGimbal = Math.Max(maxGimbal, Math.Max(Math.Abs(state.AngleY), Math.Abs(state.AngleZ)) * 180 / Math.PI);
            }
        }

        double3 rates = kitten.BodyRates * (180 / Math.PI);
        double altitude;
        try { altitude = kitten.GetRadarAltitude(); }
        catch (Exception) { altitude = double.NaN; }

        return new SpiffTelemetry(kitten.TotalMass, com, new double3(inertia.XX, inertia.YY, inertia.ZZ), cot,
            engines, active, engineScale, liveThrust.Length(), maxThrust, gravity, atmosphere,
            tree.TotalFillFraction, kitten.PropellantMass, kitten.GetManualThrottle(),
            Math.Max(kitten.GetMinThrottle(), (float)SpiffLayout.MinimumThrottle), rates, tilt, maxGimbal, altitude);
    }

    public JsonObject ToJson() => new()
    {
        ["massKg"] = Round(MassKg),
        ["centerOfMass"] = Vector(CenterOfMass),
        ["inertia"] = Vector(Inertia),
        ["centerOfThrust"] = Vector(CenterOfThrust),
        ["comAboveThrust"] = Round(ComAboveThrust),
        ["engines"] = Engines,
        ["activeEngines"] = ActiveEngines,
        ["engineScale"] = Round(EngineScale),
        ["liveThrustN"] = Round(LiveThrustN),
        ["maxThrustN"] = Round(MaxThrustN),
        ["gravity"] = Round(Gravity),
        ["atmosphere"] = Atmosphere,
        ["twrAtMax"] = Round(TwrAtMax),
        ["twrAtMin"] = Round(TwrAtMin),
        ["hoverThrottle"] = Round(HoverThrottle),
        ["fuelFraction"] = Round(FuelFraction),
        ["propellantKg"] = Round(PropellantKg),
        ["throttle"] = Round(Throttle),
        ["minThrottle"] = Round(MinThrottle),
        ["bodyRatesDeg"] = Vector(BodyRatesDeg),
        ["maxRateDeg"] = Round(Math.Max(Math.Abs(BodyRatesDeg.X), Math.Max(Math.Abs(BodyRatesDeg.Y), Math.Abs(BodyRatesDeg.Z)))),
        ["tiltDeg"] = Round(TiltDeg),
        ["maxGimbalDeg"] = Round(MaxGimbalDeg),
        ["radarAltitude"] = Round(RadarAltitude),
    };

    private static JsonNode? Round(double value) => double.IsFinite(value) ? Math.Round(value, 4) : null;
    private static JsonArray Vector(double3 v) => new(Round(v.X), Round(v.Y), Round(v.Z));
}
