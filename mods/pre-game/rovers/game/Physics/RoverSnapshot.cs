using System.Numerics;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>Why a rover's step was left to the game's own contact (docs/rovers/integration.md, "Failure").</summary>
internal enum StepFallback : byte { None, SolverFailed, Threw, SwitchedOff }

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

    public int Substeps, WheelsTouching;

    /// <summary>Microseconds of this step: the ground and obstacle search, and the solver.</summary>
    public float SenseMicros, SolveMicros;

    /// <summary>Velocity of the centre of mass handed to the body (physics frame), and its speed along the rover's forward.</summary>
    public Vector3 Velocity;
    public float ForwardSpeed;

    /// <summary>Turn rate of the body, rad/s.</summary>
    public float AngularSpeed;

    /// <summary>Where parking stood after this step (integration.md, "Parking and time compression").</summary>
    public ParkState Park;

    /// <summary>Per rig wheel, as the solver reported its last substep.</summary>
    public readonly WheelReport[] Wheels = new WheelReport[wheels];

    /// <summary>The rig's pose at the end of the step, for the looks: joint coordinates, and per wheel steering and spin angle.</summary>
    public readonly float[] Q = new float[coords], Steer = new float[wheels], SpinAngle = new float[wheels], SpinRate = new float[wheels];

    public void CopyFrom(StepReport report)
    {
        Substeps = report.Substeps;
        WheelsTouching = report.WheelsTouching;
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
