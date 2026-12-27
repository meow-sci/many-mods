using System.Diagnostics;
using Brutal.Numerics;
using KSA;

namespace Stargato;

// Local is either fixed to the planet (terrain/scenery) or to the hit
// vehicle's assembly. The latter survives fuel and payload shifts in the COM.
internal sealed class Mount(Celestial planet, Gate local, string? vehicleId = null)
{
    internal readonly Celestial Planet = planet;
    internal Gate Local = local;
    // Keep the placed pose in the same host frame as the editable pose.
    internal Gate Placed = local;
    internal float Scale => Local.Scale;
    internal float Reveal { get; private set; } = 1;
    private long _started;
    private float _from, _duration;
    private bool _closing;

    internal void Animate(bool closing)
    {
        _closing = closing;
        _from = closing ? Reveal : 0;
        Reveal = _from;
        _started = 0;
        _duration = Options.Duration;
    }

    internal bool Tick(long now)
    {
        if (_duration == 0) return false;
        // Start on the first actual frame, including the single centre line.
        if (_started == 0) _started = now;
        float t = Math.Clamp((float)Stopwatch.GetElapsedTime(_started, now).TotalMilliseconds / _duration, 0, 1);
        float remaining = (1 - t) * (1 - t);
        Reveal = _closing ? _from * remaining : 1 - remaining;
        if (t < 1) return false;
        _duration = 0;
        return _closing;
    }
    internal string? VehicleId { get; private set; } = vehicleId;

    internal void Refine(Mount hit)
    {
        VehicleId = hit.VehicleId;
        Placed = Local = hit.Local.Resize(Scale);
        // Refining the pressed pixel is not physical motion of a gate.
        Previous = Physics = null;
    }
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
    internal readonly record struct Hit(string Id, double3 Origin, doubleQuat Attitude, double3 Offset, double3 Normal)
    {
        internal bool Matches(double3 point) => Math.Abs(Offset.Length() - point.Length()) <= .12 + .003 * Offset.Length();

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
                double t;
                double3 normal;
                if (part.RayCastEgo(in matrix, ray, out double near, out double far,
                    out _, out var nearNormal, out _, out var farNormal, out var first, out var last))
                {
                    // Mesh normals are in subpart space. Collider normals already use vehicle axes.
                    t = near > 0 ? near : far;
                    var subpart = near > 0 ? first : last;
                    normal = (near > 0 ? nearNormal : farNormal).Transform((subpart ?? part).Asmb2VehicleAsmb);
                }
                else if (!part.RayCastEgoColliders(in matrix, ray, out t, out normal, out _)) continue;
                if (!(t > 0 && double.IsFinite(t))) continue;
                var offset = ray.Origin + ray.Direction * t;
                if (hit is { } previous && previous.Offset.LengthSquared() <= offset.LengthSquared()) continue;
                var attitude = doubleQuat.Concatenate(vehicle.Body2Cce, inverse);
                hit = new(vehicle.Id, (body.GetPositionCce(camera) + matrix.Translation).Transform(inverse),
                    attitude, offset.Transform(inverse), double3.NormalizeOrZero(normal.Transform(attitude)));
            }
        }
        return hit;
    }
}

internal readonly record struct Surface(Celestial Body, Gate Gate, Vehicle? Host, double3 Velocity, double3 Spin)
{
    internal double3 SpeedAt(double3 p) => Velocity + double3.Cross(Spin, p - Gate.Center);
}
