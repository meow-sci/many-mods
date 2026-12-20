namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One suspension coordinate (an angle, rad). It grows in bump, when the wheels on it move up toward the chassis, so
/// <see cref="BumpDamping"/> acts while it grows and <see cref="ReboundDamping"/> while it falls.
/// </summary>
/// <param name="Min">Lowest angle (full droop), rad.</param>
/// <param name="Max">Highest angle (full bump), rad.</param>
/// <param name="Spring">N m/rad; the spring pushes toward <paramref name="FreeAngle"/>, so a free angle below the rest angle is preload.</param>
/// <param name="BumpDamping">N m s/rad while the angle grows.</param>
/// <param name="ReboundDamping">N m s/rad while it falls.</param>
/// <param name="Friction">Dry friction, N m.</param>
/// <param name="Locked">Held at 0 (one rocker-bogie side without its partner).</param>
public readonly record struct CoordSpec(float Min, float Max, float Spring, float FreeAngle, float BumpDamping, float ReboundDamping,
    float Friction, bool Locked);
