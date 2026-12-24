using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Why a rover's step was left to the game's own contact (docs/rovers/integration.md, "Failure").</summary>
internal enum StepFallback : byte { None, SolverFailed, Threw, SwitchedOff, NativeHandoff }

/// <summary>
/// What one physics step of a rover gave, for the main thread (docs/rovers/integration.md, "Threads and data"): the
/// worker fills one of two and publishes it. Arrays are made with the rig; nothing is allocated per step.
/// </summary>
internal sealed class RoverSnapshot(int wheels, int coords = 0)
{
    /// <summary>Step count of the rover when this was written.</summary>
    public long Step;

    /// <summary>The solver ran in this step and its velocity went to the body.</summary>
    public bool Solved;

    public StepFallback Fallback;

    /// <summary>On a floor in orbit (<see cref="RoverInstance.Aloft"/>): every speed here is against that floor.</summary>
    public bool Aloft;

    /// <summary>What pulled the rover down in this step, m/s2.</summary>
    public float ApparentGravity;

    public int Substeps, WheelsTouching;
    public DriveAids ActiveAids;

    /// <summary>Microseconds of this step: the ground and obstacle search, and the solver.</summary>
    public float SenseMicros, SolveMicros;

    /// <summary>Velocity of the centre of mass handed to the body (physics frame), and its speed along the rover's forward.</summary>
    public Vector3 Velocity;
    public float ForwardSpeed, SideSpeed;

    /// <summary>Turn rate of the body, rad/s.</summary>
    public float AngularSpeed;

    /// <summary>Where parking stood after this step (integration.md, "Parking and time compression").</summary>
    public ParkState Park;
    public bool HasForces, ChassisContact;
    public Vector3 WheelForce, Gravity, Forward;
    public float Weight, DriveDemand;

    /// <summary>Per rig wheel, as the solver reported its last substep.</summary>
    public readonly WheelReport[] Wheels = new WheelReport[wheels];

    /// <summary>The rig's pose at the end of the step, for the looks: joint coordinates, and per wheel steering and spin angle.</summary>
    public readonly float[] Q = new float[coords], Steer = new float[wheels], SpinAngle = new float[wheels], SpinRate = new float[wheels];

    /// <summary>
    /// Per rig wheel, for soft wheels' looks (<see cref="SoftWheelLooks"/>): how far its tread gives, m (0 when not touching or
    /// the looks are off), and the contact normal toward the hub in the vehicle's axes.
    /// </summary>
    public readonly float[] Give = new float[wheels];
    public readonly Vector3[] GiveNormal = new Vector3[wheels];

    /// <summary>Every field of another snapshot of the same rig (the main thread's copy, review 5).</summary>
    public void CopyAll(RoverSnapshot o)
    {
        Step = o.Step;
        Solved = o.Solved;
        Fallback = o.Fallback;
        Aloft = o.Aloft;
        ApparentGravity = o.ApparentGravity;
        Substeps = o.Substeps;
        WheelsTouching = o.WheelsTouching;
        ActiveAids = o.ActiveAids;
        SenseMicros = o.SenseMicros;
        SolveMicros = o.SolveMicros;
        Velocity = o.Velocity;
        ForwardSpeed = o.ForwardSpeed;
        SideSpeed = o.SideSpeed;
        AngularSpeed = o.AngularSpeed;
        Park = o.Park;
        HasForces = o.HasForces;
        ChassisContact = o.ChassisContact;
        WheelForce = o.WheelForce;
        Gravity = o.Gravity;
        Forward = o.Forward;
        Weight = o.Weight;
        DriveDemand = o.DriveDemand;
        o.Wheels.AsSpan(0, Math.Min(o.Wheels.Length, Wheels.Length)).CopyTo(Wheels);
        o.Q.AsSpan(0, Math.Min(o.Q.Length, Q.Length)).CopyTo(Q);
        o.Steer.AsSpan(0, Math.Min(o.Steer.Length, Steer.Length)).CopyTo(Steer);
        o.SpinAngle.AsSpan(0, Math.Min(o.SpinAngle.Length, SpinAngle.Length)).CopyTo(SpinAngle);
        o.SpinRate.AsSpan(0, Math.Min(o.SpinRate.Length, SpinRate.Length)).CopyTo(SpinRate);
        o.Give.AsSpan(0, Math.Min(o.Give.Length, Give.Length)).CopyTo(Give);
        o.GiveNormal.AsSpan(0, Math.Min(o.GiveNormal.Length, GiveNormal.Length)).CopyTo(GiveNormal);
    }

    public void CopyFrom(StepReport report)
    {
        Substeps = report.Substeps;
        WheelsTouching = report.WheelsTouching;
        ActiveAids = report.ActiveAids;
        report.Wheels.AsSpan(0, Math.Min(report.Wheels.Length, Wheels.Length)).CopyTo(Wheels);
    }

    public void CopyPose(RoverState state)
    {
        state.Q.AsSpan(0, Math.Min(state.Q.Length, Q.Length)).CopyTo(Q);
        state.Steer.AsSpan(0, Math.Min(state.Steer.Length, Steer.Length)).CopyTo(Steer);
        state.SpinAngle.AsSpan(0, Math.Min(state.SpinAngle.Length, SpinAngle.Length)).CopyTo(SpinAngle);
        state.Spin.AsSpan(0, Math.Min(state.Spin.Length, SpinRate.Length)).CopyTo(SpinRate);
    }
}
