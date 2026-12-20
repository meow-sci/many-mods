using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One hinge of the suspension tree (docs/rovers/physics.md, "The vehicle as a small mechanism"), in the rover frame at
/// rest, relative to the whole craft's centre of mass. Its angle is <c>Factor * q[Coord]</c> about <see cref="Axis"/>.
/// </summary>
/// <param name="Parent">Index of the parent joint, below this one's own index; -1 for the chassis.</param>
/// <param name="Coord">Coordinate that drives it; -1 for a hinge that never moves.</param>
/// <param name="Mass">Mass of the link that swings on it, kg, at <paramref name="MassCentre"/>.</param>
public readonly record struct JointSpec(int Parent, Vector3 Pivot, Vector3 Axis, int Coord, float Factor, float Mass, Vector3 MassCentre);
