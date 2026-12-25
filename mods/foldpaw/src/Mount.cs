using Brutal.Numerics;
using KSA;

namespace Foldpaw;

// Local is either fixed to the planet (terrain/scenery) or to the hit
// vehicle's assembly. The latter survives fuel and payload shifts in the COM.
internal sealed class Mount(Celestial planet, Gate local, string? vehicleId = null)
{
    internal readonly Celestial Planet = planet;
    internal readonly Gate Local = local;
    internal readonly string? VehicleId = vehicleId;
    internal Surface? Previous, Physics;

    internal void Advance()
    {
        Previous = Physics;
        Physics = Resolve();
    }

    internal Surface? Resolve()
    {
        if (VehicleId == null) return new(Planet, Local, null, default, default);
        if (Universe.CurrentSystem is not { } system) return null;
        foreach (var obj in system.All.AsSpan())
        {
            if (obj is not Vehicle { IsDisposed: false, Parent: Celestial body } host || host.Id != VehicleId) continue;
            var state = host.GetPhysicsStates();
            state.GetStatesCcf(out var center, out var velocity, out var attitude);
            var gate = Local.Transform(center - host.CenterOfMassAsmb.Transform(attitude), attitude);
            var spin = state.GetBodyRates().Transform(attitude) - body.GetBodyRates();
            return new(body, gate, host, velocity + double3.Cross(spin, gate.Center - center), spin);
        }
        // A missing or unloaded host must never turn into a planet-fixed ghost.
        return null;
    }

    // Capture at the same time as the depth buffer. By the time the GPU
    // returns a clicked pixel a fast target can have moved hundreds of metres.
    internal readonly record struct Hit(string Id, double3 Origin, doubleQuat Attitude, double Range)
    {
        internal Mount Attach(Celestial body, Gate gate)
        {
            var inverse = Attitude.Inverse();
            return new(body, gate.Transform((-Origin).Transform(inverse), inverse), Id);
        }
    }

    internal static Hit? Trace(Camera camera, Celestial body, float2 uv)
    {
        if (Universe.CurrentSystem is not { } system) return null;
        var ray = camera.ScreenToEgoRay(uv * camera.ScreenSize);
        ray.Direction = double3.NormalizeOrZero(ray.Direction);
        var inverse = body.GetCce2Ccf();
        Hit? hit = null;
        foreach (var item in system.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || vehicle == Mod.Owner ||
                vehicle.Parent != body || vehicle.Parts == null) continue;
            var matrix = vehicle.GetMatrixAsmb2Ego(camera);
            foreach (var part in vehicle.Parts.Parts)
            {
                if (!part.RayCastEgo(in matrix, ray, out double near, out double far,
                    out _, out _, out _, out _, out _, out _) &&
                    !part.RayCastEgoColliders(in matrix, ray, out near, out _, out _)) continue;
                double t = near > 0 ? near : far;
                if (!(t > 0 && double.IsFinite(t))) continue;
                double range = (ray.Origin + ray.Direction * t).Length();
                if (hit is { } last && last.Range <= range) continue;
                hit = new(vehicle.Id, (body.GetPositionCce(camera) + matrix.Translation).Transform(inverse),
                    doubleQuat.Concatenate(vehicle.Body2Cce, inverse), range);
            }
        }
        return hit;
    }
}

internal readonly record struct Surface(Celestial Body, Gate Gate, Vehicle? Host, double3 Velocity, double3 Spin)
{
    internal double3 SpeedAt(double3 p) => Velocity + double3.Cross(Spin, p - Gate.Center);
}
