using System.Numerics;

namespace MeowSci.MagicLegs.Physics;

// SI at editor scale 1. Similar legs scale travel with length and load with section area.
public sealed record Settings
{
    internal float CompressionFactor { get; init; } = 1;
    internal float ReboundFactor { get; init; } = 1;
    public float CrashMPa { get; init; } = 65;
    public float TravelM { get; init; } = 0.55f;
    public float GasForceN { get; init; } = 26000;
    public float SweptFraction { get; init; } = 0.80f;
    public float GasExponent { get; init; } = 1.3f;
    public float CompressionNsPerM { get; init; } = 12000;
    public float ReboundNsPerM { get; init; } = 32000;
    public float OrificeNs2PerM2 { get; init; } = 4300;
    public float ReliefN { get; init; } = 95000;
    public float Friction { get; init; } = 0.85f;
    public float LoadAreaM2 { get; init; } = 0.004f;

    public bool Valid => CrashMPa is >= 10 and <= 150 && TravelM is >= 0.05f and <= 0.85f && GasForceN is > 0 and <= 1e6f
        && SweptFraction is >= 0.1f and <= 0.9f && GasExponent is >= 1 and <= 1.67f
        && CompressionNsPerM is >= 0 and <= 1e6f && ReboundNsPerM is >= 0 and <= 1e6f
        && OrificeNs2PerM2 is >= 0 and <= 1e6f && ReliefN is > 0 and <= 1e6f
        && Friction is >= 0 and <= 1.5f && LoadAreaM2 is >= 0.0001f and <= 0.03f;

    // Positive rate shortens the strut. The return valve cannot pull a pad into the ground.
    public float Force(float stroke, float rate, float scale)
    {
        float fraction = Math.Clamp(stroke / (scale * TravelM), 0, 1);
        float gas = GasForceN * (MathF.Pow(1 - SweptFraction * fraction, -GasExponent) - 1);
        float oil = (rate >= 0 ? CompressionNsPerM : ReboundNsPerM) * rate
                    + OrificeNs2PerM2 * rate * MathF.Abs(rate);
        return scale * scale * MathF.Max(0, gas + Math.Clamp(oil, -ReliefN, ReliefN) * (rate >= 0 ? CompressionFactor : ReboundFactor));
    }
}

public struct Body
{
    public Vector3 Linear, Angular;
    public float InverseMass;
    public Matrix4x4 WorldInverseInertia;

    public readonly Vector3 Velocity(Vector3 r) => Linear + Vector3.Cross(Angular, r);

    private readonly Vector3 Spin(Vector3 r, Vector3 impulse) =>
        Vector3.TransformNormal(Vector3.Cross(r, impulse), WorldInverseInertia);

    public readonly float Response(Vector3 r, Vector3 direction) =>
        InverseMass * direction.LengthSquared() + Vector3.Dot(Vector3.Cross(r, direction), Spin(r, direction));

    public void Push(Vector3 r, Vector3 impulse)
    {
        Linear += impulse * InverseMass;
        Angular += Spin(r, impulse);
    }
}

// A massless sliding piston, in contact with one local supporting plane. The native rigid
// collider takes the residual impact at the travel limit. All offsets are relative to the live COM.
public struct Contact
{
    public Vector3 Arm, Normal, Axis;
    public float Stroke, Scale;
    public Vector3 Impulse;
    public Settings? PerLeg;
    public readonly float Pressure(Settings s, float dt) => Impulse.Length() / (dt * Scale * Scale * s.LoadAreaM2);

    // Backward Euler. Solve J = dt F(x + dt v, v) with v = freeRate - compliance * J.
    // The force is monotone, even at the relief valve. Bracketing avoids stiff explicit kicks
    // on a light vehicle. A positive gap delays the damper until actual touchdown.
    private readonly float Axial(Settings s, float dt, float freeRate, float compliance)
    {
        if (Stroke + freeRate * dt <= 0) return 0;
        float interval = Stroke < 0 ? dt + Stroke / freeRate : dt;
        float start = MathF.Max(0, Stroke);
        float high = interval * s.Force(start + interval * freeRate, freeRate, Scale);
        float low = 0;
        for (int i = 0; i < 14 && high - low > 0.001f; ++i)
        {
            float j = (low + high) * 0.5f;
            float rate = freeRate - compliance * j;
            if (j > interval * s.Force(start + interval * rate, rate, Scale)) high = j;
            else low = j;
        }
        return (low + high) * 0.5f;
    }

    public void Iterate(ref Body body, Settings s, float dt)
    {
        s = PerLeg ?? s;
        // The pad slides up Axis. Its normal velocity must vanish, so the piston
        // compression rate is -dot(bodyPointVelocity, Normal) / dot(Axis, Normal).
        float projection = Vector3.Dot(Axis, Normal);
        if (!(projection > 0.35f)) return;
        Vector3 lever = Normal / projection;
        float response = body.Response(Arm, lever);
        float previous = Vector3.Dot(Impulse, Axis);
        float freeRate = previous * response - Vector3.Dot(body.Velocity(Arm), lever);
        float axial = Axial(s, dt, freeRate, response);
        if (axial <= 0)
        {
            body.Push(Arm, -Impulse);
            Impulse = default;
            return;
        }
        Vector3 change = (axial - previous) * lever;
        body.Push(Arm, change);
        Impulse += change;

        // Slip includes the lateral motion of the sliding piston on an inclined leg.
        // Change friction without changing the axial impulse. Project onto the Coulomb cone.
        Vector3 v = body.Velocity(Arm);
        Vector3 slip = v - Axis * Vector3.Dot(v, lever);
        Vector3 tangent = Impulse - Normal * Vector3.Dot(Impulse, Normal);
        if (slip.LengthSquared() > 1e-12f)
        {
            Vector3 t = Vector3.Normalize(slip);
            Vector3 d = t - lever * Vector3.Dot(t, Axis);
            tangent -= slip / MathF.Max(body.Response(Arm, d), 1e-12f);
        }
        float length = tangent.Length();
        if (length > 0)
        {
            float cone = length * projection + s.Friction * Vector3.Dot(tangent, Axis);
            if (cone > s.Friction * axial) tangent *= s.Friction * axial / cone;
        }
        Vector3 next = tangent + lever * (axial - Vector3.Dot(tangent, Axis));
        body.Push(Arm, next - Impulse);
        Impulse = next;
    }

    public static void Solve(ref Body body, Span<Contact> feet, Settings settings, float dt)
    {
        for (int pass = 0; pass < 10; ++pass)
            for (int i = 0; i < feet.Length; ++i)
                feet[(pass & 1) == 0 ? i : feet.Length - 1 - i].Iterate(ref body, settings, dt);
    }
}

// Factors relative to the live global settings, keyed by the actual part in the game.
internal readonly record struct Trim(float Spring, float Damping, float Compression = -1, float Rebound = -1)
{
    internal const float Linked = -1;
    internal static Trim Follow => new(Linked, Linked);
    internal static Trim Nominal => new(1, 1);

    // An explicit limit survives a later change to the vessel master. Only its
    // effective value is capped, so lowering and raising the master is reversible.
    private static float Limit(float setting, float cap) => setting == Linked ? cap : Math.Min(setting, cap);

    // Each direction follows the lower of the vessel valve setting and this leg's
    // damping. Passing (2, 2) as the parent resolves the master row itself.
    internal Trim Limits(Trim master)
    {
        float damping = Limit(Damping, master.Damping);
        return new(master.Spring, master.Damping,
            Limit(master.Compression, damping), Limit(master.Rebound, damping));
    }

    internal Trim Resolve(Trim master)
    {
        var caps = Limits(master);
        return new(Limit(Spring, caps.Spring), Limit(Damping, caps.Damping),
            Limit(Compression, caps.Compression), Limit(Rebound, caps.Rebound));
    }

    internal Trim Set(bool spring, float value, Trim ceiling)
    {
        float cap = spring ? ceiling.Spring : ceiling.Damping;
        float bounded = Math.Clamp(value, spring ? .1f : 0, cap);
        return spring ? this with { Spring = bounded } : this with { Damping = bounded };
    }

    internal Settings Apply(Settings s) => Spring == 1 && Compression == 1 && Rebound == 1 ? s : s with
    {
        GasForceN = s.GasForceN * Spring,
        CompressionFactor = Compression,
        ReboundFactor = Rebound
    };
}

internal readonly record struct Lean(float Right, float Forward, float Angle)
{
    // Looking down the vessel's +X axis, screen right is -Z and screen up is +Y.
    // The tilt vector points downhill. Its magnitude is the true angle to local vertical.
    internal static Lean FromUp(Vector3 up)
    {
        float radius = MathF.Sqrt(up.Y * up.Y + up.Z * up.Z);
        float angle = MathF.Atan2(radius, up.X) * (180 / MathF.PI);
        return radius > 1e-7f ? new(angle * up.Z / radius, -angle * up.Y / radius, angle) : new(0, 0, angle);
    }
}
