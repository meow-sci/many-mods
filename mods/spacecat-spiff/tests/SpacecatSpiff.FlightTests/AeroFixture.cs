using System.Runtime.CompilerServices;
using Brutal.Numerics;

namespace KSA;

// KSA 6067 Disturbances.cs and PhysicsStates.cs:990-1212, reduced to what adds torque: thrust, parachutes and the
// surface loads that only ComputeDerivatives calls.
public struct Disturbances
{
    public double3 ForceBody { get; private set; }
    public double3 TorqueBody { get; private set; }
    public void AddForceBody(double3 locationBody, double3 forceBody)
    {
        ForceBody += forceBody;
        TorqueBody += double3.Cross(locationBody, forceBody);
    }
    public void AddPureTorqueBody(double3 torqueBody) => TorqueBody += torqueBody;
}

public struct PhysicsStates
{
    public static readonly double3 Drag = new(0, 0, 300), AirTorque = new(0, 250, 0);
    public static readonly double3 Thrust = new(0, 0, -2000), ThrustArm = new(0.1, 0, 0), ChuteTorque = new(7, 0, 0);

    public readonly Disturbances ComputeDerivatives(double dt, PartTree? parts) => ComputeDerivatives(0, dt, parts);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Disturbances ComputeDerivatives(double baseIntraStepTime, double dt, PartTree? parts)
    {
        var disturbances = new Disturbances();
        ComputeAerodynamicLoads(ref disturbances, dt);
        disturbances.AddForceBody(ThrustArm, Thrust);
        disturbances.AddPureTorqueBody(ChuteTorque);
        return disturbances;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ComputeAerodynamicLoads(ref Disturbances disturbances, double dt)
    {
        disturbances.AddForceBody(double3.Zero, Drag);
        disturbances.AddPureTorqueBody(AirTorque);
    }
}
