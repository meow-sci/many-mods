using Brutal.Numerics;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Between the game's vectors and the ones of src/Math.</summary>
internal static class Convert
{
    public static Vec3 ToVec3(this double3 v) => new(v.X, v.Y, v.Z);

    public static double3 ToDouble3(this Vec3 v) => new(v.X, v.Y, v.Z);

    /// <summary>The rotation that takes +X, +Y, +Z to these three directions (right-handed, unit length).</summary>
    public static doubleQuat FromAxes(double3 x, double3 y, double3 z)
        => doubleQuat.Normalize(doubleQuat.CreateFromRotationMatrix(new double4x4(
            x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
}
