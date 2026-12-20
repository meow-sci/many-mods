using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Where a wheel hangs, in the rover frame at rest relative to the craft's centre of mass.
/// </summary>
/// <param name="Joint">Joint it hangs on; -1 for straight on the chassis.</param>
/// <param name="Hub">Wheel centre.</param>
/// <param name="Axle">Unit axle, outboard.</param>
/// <param name="KeepsCamber">The wheel stays upright while its joint swings (double wishbone): it moves with the joint but turns with the joint's parent.</param>
/// <param name="SteerPivot">Steering turns hub and axle about the rover's up axis (+X) through this point.</param>
/// <param name="SteerLimit">Largest steering angle either way, rad; 0 for a wheel that does not steer.</param>
/// <param name="SteerRate">Steering speed, rad/s.</param>
/// <param name="Motor">Its hub motor; null for a free wheel without brake.</param>
/// <param name="MotorMass">Mass of the motor, kg, carried at the hub without spinning.</param>
public readonly record struct WheelMount(int Joint, Vector3 Hub, Vector3 Axle, bool KeepsCamber, Vector3 SteerPivot, float SteerLimit,
    float SteerRate, WheelSpec Wheel, MotorSpec? Motor, float MotorMass);
