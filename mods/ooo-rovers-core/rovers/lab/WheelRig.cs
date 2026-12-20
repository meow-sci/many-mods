using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>
/// One wheel under a load on level soil, like a single-wheel test bench: the hub floats at the height where the soil
/// carries the load, moves forward at a set speed or freely, and the wheel turns at a set rate or freely.
/// Rover frame: +X up, +Y the axle (outboard), +Z forward.
/// </summary>
public sealed class WheelRig
{
    public static readonly Vector3 Up = Vector3.UnitX, Axle = Vector3.UnitY, Forward = Vector3.UnitZ;

    public readonly WheelSpec Wheel;
    public readonly SoilDef Soil;
    public readonly PressureTable Table;
    public readonly GroundPatch Ground = new();
    public readonly RutField? Ruts;
    public readonly float Gravity;

    /// <summary>Weight the wheel carries, N; on a slope its share across the slope is used.</summary>
    public float Load;
    /// <summary>Slope the rig stands on, rad: the load presses with cos and pulls back with sin.</summary>
    public float Slope;
    public Vector3 Hub;
    /// <summary>Hub speed along +Z, m/s.</summary>
    public float Speed;
    /// <summary>Rolling rate, rad/s: positive turns the tread to drive toward +Z.</summary>
    public float Spin;
    /// <summary>Hub moves by the soil's push instead of at a set speed.</summary>
    public bool FreeHub;
    /// <summary>Wheel turns by the soil's torque plus <see cref="DriveTorque"/> instead of at a set rate.</summary>
    public bool FreeSpin;
    public float DriveTorque;
    public ShearState State;
    public TreadResult Last;
    public float Time;

    public WheelRig(WheelSpec wheel, SoilDef soil, float gravity, float load, bool ruts = false)
    {
        Wheel = wheel;
        Soil = soil;
        Gravity = gravity;
        Load = load;
        Table = new PressureTable(wheel, soil);
        if (ruts) Ruts = new RutField();
        // 24 m of flat ground along Z, 12 m across.
        Ground.Reset(new Vector3(0, -6, -12), east: Forward, north: Axle, up: Up, spacing: 0.5f, columns: 49, rows: 25);
        Hub = new Vector3(wheel.Radius, 0, 0);
    }

    /// <summary>Mass the hub carries, kg.</summary>
    public float Mass => Load / Gravity;

    public Vector3 WheelOmega => -Spin * Axle;

    /// <summary>Kinetic energy of the hub's mass and the wheel's spin, J.</summary>
    public float Energy => 0.5f * Mass * Speed * Speed + 0.5f * Wheel.SpinInertia * Spin * Spin;

    /// <summary>Forces at the present state without advancing it.</summary>
    public TreadResult Probe()
    {
        var state = State;
        TreadContact.Evaluate(Wheel, Soil, Table, Ground, Ruts, Hub, Axle, Speed * Forward, WheelOmega, Gravity, 0,
            ref state, out var result);
        return result;
    }

    /// <summary>Puts the hub at the height where the soil carries the load across the slope.</summary>
    public TreadResult Settle()
    {
        float target = Load * MathF.Cos(Slope);
        float low = 0.3f * Wheel.Radius, high = Wheel.Radius + 0.002f;
        float x = Math.Clamp(Hub.X, low, high);
        TreadResult r = default;
        for (int i = 0; i < 80; i++)
        {
            Hub.X = x;
            r = Probe();
            float excess = Vector3.Dot(r.Force, Up) - target;
            if (MathF.Abs(excess) < 1e-5f * target) break;
            if (excess > 0) low = x; else high = x;
            if (high - low < 1e-8f) break;
            float stiffness = r.NormalStiffness * r.Normal.X * r.Normal.X;
            float next = stiffness > 0 ? x + excess / stiffness : 0.5f * (low + high);
            x = next > low && next < high ? next : 0.5f * (low + high);
        }
        return r;
    }

    public void Step(float dt)
    {
        Settle();
        TreadContact.Evaluate(Wheel, Soil, Table, Ground, Ruts, Hub, Axle, Speed * Forward, WheelOmega, Gravity, dt,
            ref State, out Last);
        if (FreeSpin)
        {
            float torque = Vector3.Dot(Last.TorqueAtHub, Axle) - DriveTorque;   // drive torque turns the tread forward
            Spin -= torque / Wheel.SpinInertia * dt;
        }
        if (FreeHub)
            Speed += (Vector3.Dot(Last.Force, Forward) - Load * MathF.Sin(Slope)) / Mass * dt;
        Hub += Speed * dt * Forward;
        Time += dt;
    }

    /// <summary>Spin rate for a slip i = 1 - v / (R w) at the present speed; at slip 1 it spins at the speed given.</summary>
    public float SpinForSlip(float slip, float speed) =>
        slip >= 1 ? speed / Wheel.Radius : speed / (Wheel.Radius * (1 - slip));

    /// <summary>Drives at a set speed and slip until steady; returns the mean of the last quarter.</summary>
    public SteadyRun RunSteady(float slip, float speed, float seconds, float dt = 0.002f)
    {
        FreeHub = false;
        FreeSpin = false;
        Speed = slip >= 1 ? 0 : speed;
        Spin = SpinForSlip(slip, speed);
        int steps = (int)(seconds / dt);
        int from = steps * 3 / 4;
        SteadyRun sum = default;
        int n = 0;
        for (int i = 0; i < steps; i++)
        {
            Step(dt);
            if (i < from) continue;
            n++;
            sum.Pull += Vector3.Dot(Last.Force, Forward);
            sum.Torque += Vector3.Dot(Last.TorqueAtHub, Axle);
            sum.Sinkage += Last.Sinkage;
            sum.ContactLength += Last.ContactLength;
            sum.MeanPressure += Last.MeanPressure;
        }
        sum.Pull /= n;
        sum.Torque /= n;
        sum.Sinkage /= n;
        sum.ContactLength /= n;
        sum.MeanPressure /= n;
        return sum;
    }
}

/// <summary>Averages of a steady run: pull along +Z (N), torque the soil puts against the drive (N m), and the patch.</summary>
public struct SteadyRun
{
    public float Pull, Torque, Sinkage, ContactLength, MeanPressure;
}
