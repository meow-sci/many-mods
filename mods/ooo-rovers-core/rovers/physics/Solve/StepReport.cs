using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>What one wheel did in the last substep of a step.</summary>
public struct WheelReport
{
    /// <summary>Normal force of soil and rock on the wheel, N.</summary>
    public float Load;

    /// <summary>Longitudinal slip of the tread on soil, (tread speed - hub speed) / the larger.</summary>
    public float Slip;

    /// <summary>Signed tread and hub speeds along the tread, and contact slip along the axle, m/s.</summary>
    public float TreadSpeed, AlongSpeed, SideSlipSpeed;

    /// <summary>Sinkage in soil, m.</summary>
    public float Sinkage;

    /// <summary>Torque of motor and brake on the wheel about its axle, N m.</summary>
    public float Torque;
    /// <summary>Motor torque and the magnitude of its active limit at the start of the substep, N m.</summary>
    public float MotorTorque, MotorTorqueLimit;

    /// <summary>Electrical power the motor draws, W; negative while it charges the battery.</summary>
    public float Power;

    public bool TouchingSoil, TouchingRock;

    /// <summary>Centre of the strongest contact and its normal (toward the wheel), in the solver's frame.</summary>
    public Vector3 ContactPoint, ContactNormal;

    /// <summary>Hub and axle at the end of the step, in the solver's frame.</summary>
    public Vector3 Hub, Axle;
}

/// <summary>What a step hands back. Arrays are made once, for the rig the solver was made with.</summary>
public sealed class StepReport
{
    /// <summary>
    /// Velocity of the reference point and angular velocity of the craft at the end of the step, without what the host
    /// adds itself (<see cref="StepInput.Acceleration"/> times dt).
    /// </summary>
    public Vector3 Velocity, AngularVelocity;
    /// <summary>Net wheel contact force in the final substep, N, when requested by the host.</summary>
    public Vector3 WheelForce;
    public float Weight;

    public int Substeps, WheelsTouching;

    /// <summary>Driver aids that actually intervened in this successful step. Failed steps report none.</summary>
    public DriveAids ActiveAids;

    /// <summary>The step gave non-finite numbers and was undone: the host keeps its own velocity.</summary>
    public bool Failed;

    /// <summary>The linear solve needed its regularised retry or fell back to explicit forces.</summary>
    public bool Regularised, Explicit;

    public WheelReport[] Wheels;

    public StepReport(int wheels) => Wheels = new WheelReport[wheels];

    public StepReport(RoverRig rig) : this(rig.WheelCount) { }
}
