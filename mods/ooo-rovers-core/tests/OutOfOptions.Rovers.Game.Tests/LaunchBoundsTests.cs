using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

internal static class LaunchBoundsTests
{
    public static readonly (string, Action)[] All =
    [
        ("Launch bounds: wheel diameter is used radially and width along its axle", UprightWheel),
        ("Launch bounds: tilted wheels project both width and tread into assembly bounds", TiltedWheel),
    ];

    private static void UprightWheel()
    {
        Vector3 extent = WheelEnvelope.HalfExtents(Vector3.UnitY, 0.6f, 0.18f);
        Check.Near("vertical tread", extent.X, 0.6f, 0.00001);
        Check.Near("axle half-width", extent.Y, 0.09f, 0.00001);
        Check.Near("forward tread", extent.Z, 0.6f, 0.00001);
    }

    private static void TiltedWheel()
    {
        Vector3 axis = Vector3.Normalize(Vector3.UnitX + Vector3.UnitY);
        Vector3 extent = WheelEnvelope.HalfExtents(axis, 0.6f, 0.18f);
        double projection = (0.6 + 0.09) / Math.Sqrt(2);
        Check.Near("vertical envelope", extent.X, projection, 0.00001);
        Check.Near("side envelope", extent.Y, projection, 0.00001);
        Check.Near("radial forward extent", extent.Z, 0.6f, 0.00001);
        Check.Equal(extent, WheelEnvelope.HalfExtents(-axis, 0.6f, 0.18f), "mirrored axle has the same bounds");
    }
}
