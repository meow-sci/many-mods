using System;

namespace MeowSci.Home2.Core;

/// <summary>A point in the drum's frame: along the axis, distance from it, and angle about +X from +Y towards +Z.</summary>
internal readonly record struct Cylindrical(double X, double Radius, double Angle);

/// <summary>Where a body is put: its centre and the three directions it lines up with, all in the drum's frame.</summary>
/// <param name="Up">Towards the spin axis: what a body standing there calls up.</param>
/// <param name="Axial">Along the drum, towards the open end.</param>
/// <param name="Spinward">The way the floor moves.</param>
internal readonly record struct AnchorPose(Vec3 Position, Vec3 Up, Vec3 Axial, Vec3 Spinward);

/// <summary>Geometry of the turning drum, in its own frame: +X the axis, the origin at its centre.</summary>
internal static class DrumFrame
{
    public static Cylindrical ToCylindrical(Vec3 p)
        => new(p.X, Math.Sqrt(p.Y * p.Y + p.Z * p.Z), p.Y == 0 && p.Z == 0 ? 0.0 : Math.Atan2(p.Z, p.Y));

    public static Vec3 FromCylindrical(Cylindrical c)
        => new(c.X, c.Radius * Math.Cos(c.Angle), c.Radius * Math.Sin(c.Angle));

    /// <summary>Velocity of the drum's material at a point, against its centre: omega x r.</summary>
    public static Vec3 WallVelocity(Vec3 angularVelocity, Vec3 fromCentre) => Vec3.Cross(angularVelocity, fromCentre);

    /// <summary>What a body riding the wall at this radius is pushed with (m/s^2).</summary>
    public static double SpinGravity(double omega, double radius) => omega * omega * radius;

    public static AnchorPose Anchor(double x, double radius, double angle)
    {
        var outward = new Vec3(0, Math.Cos(angle), Math.Sin(angle));
        return new AnchorPose(FromCylindrical(new Cylindrical(x, radius, angle)), -outward, new Vec3(1, 0, 0),
            Vec3.Cross(new Vec3(1, 0, 0), outward));
    }

    /// <summary>The same place for a body turned about its up axis: at 90 degrees what looked with the spin looks at the open end.</summary>
    public static AnchorPose Turned(in AnchorPose anchor, double headingDeg)
    {
        double heading = headingDeg * Math.PI / 180.0;
        return anchor with { Axial = Math.Cos(heading) * anchor.Axial - Math.Sin(heading) * anchor.Spinward };
    }

    /// <summary>
    /// The directions of a body's +X, +Y and +Z in the drum's frame when its <paramref name="bodyUp"/> axis points at the
    /// spin axis and the axis after it (X, Y, Z, X...) along the drum to the open end. A kitten, up along -Z, looks along its
    /// +X that way.
    /// </summary>
    public static (Vec3 X, Vec3 Y, Vec3 Z) Stand(in AnchorPose anchor, Vec3 bodyUp)
    {
        Vec3 bodyAhead = new(Math.Abs(bodyUp.Z), Math.Abs(bodyUp.X), Math.Abs(bodyUp.Y));
        Vec3 bodySide = Vec3.Cross(bodyUp, bodyAhead);
        Vec3 up = anchor.Up, ahead = anchor.Axial, side = Vec3.Cross(anchor.Up, anchor.Axial);
        return (bodyUp.X * up + bodyAhead.X * ahead + bodySide.X * side,
            bodyUp.Y * up + bodyAhead.Y * ahead + bodySide.Y * side,
            bodyUp.Z * up + bodyAhead.Z * ahead + bodySide.Z * side);
    }

    /// <summary>Radius of the flat-sided floor's surface at an angle: the apothem in the middle of a facet, more at its edges.</summary>
    public static double FloorRadiusAt(DrumDims dims, double angle)
    {
        double step = 2.0 * Math.PI / dims.FloorFacets;
        double off = Math.IEEERemainder(angle - dims.FloorFacetPhaseDeg * Math.PI / 180.0, step);
        return dims.FloorRadiusM / Math.Cos(off);
    }

    /// <summary>The same at a place along the drum: nearer to the axis on a counterweight's tube.</summary>
    public static double GroundRadiusAt(DrumDims dims, double x, double angle)
        => FloorRadiusAt(dims, angle) - dims.Counterweights.GroundRise(x, angle, dims.FloorRadiusM);

    /// <summary>Time a body released at a radius, moving with the drum there, flies straight before it meets the floor.</summary>
    public static double FreeFallTime(double floorRadius, double omega, double releaseRadius)
        => Math.Sqrt(floorRadius * floorRadius - releaseRadius * releaseRadius) / (omega * releaseRadius);
}
