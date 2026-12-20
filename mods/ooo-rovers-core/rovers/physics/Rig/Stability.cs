using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// The static tipping angles of a rig at rest on level ground (docs/rovers/integration.md, "Window"): how far the ground may
/// lean across or along before the centre of mass passes over the outermost wheel contacts. Rover frame (+X up, +Y right,
/// +Z forward), centre of mass at the origin. Game-free, allocates nothing.
/// </summary>
public static class Stability
{
    /// <summary>Degrees to the left or right (the nearer side) and forward or back (the nearer end); NaN without three wheels.</summary>
    public static (float Side, float Along) TipAngles(RoverRig rig)
    {
        if (rig.WheelCount < 3) return (float.NaN, float.NaN);
        float low = float.MaxValue, right = float.MinValue, left = float.MaxValue, front = float.MinValue, back = float.MaxValue;
        foreach (WheelMount w in rig.Wheels)
        {
            Vector3 c = w.Hub - Vector3.UnitX * w.Wheel.Radius;   // the contact at rest
            low = MathF.Min(low, c.X);
            right = MathF.Max(right, c.Y);
            left = MathF.Min(left, c.Y);
            front = MathF.Max(front, c.Z);
            back = MathF.Min(back, c.Z);
        }
        float height = -low;
        if (height <= 0) return (90, 90);
        float side = MathF.Min(right, -left), along = MathF.Min(front, -back);
        return (Deg(MathF.Atan2(MathF.Max(side, 0), height)), Deg(MathF.Atan2(MathF.Max(along, 0), height)));
    }

    private static float Deg(float rad) => rad * 180 / MathF.PI;
}
