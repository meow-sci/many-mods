using System;
using System.Collections.Generic;

namespace MeowSci.Home2.Core;

/// <summary>
/// The drum's inside as ground for a camera that looks at something in it. The floor does what terrain does in the game: a camera
/// under it is lifted straight up, here towards the axis, and looks the same way as before. At the ends, where terrain has no
/// example, it comes nearer along its line of sight until it is in front of what is in the way.
/// </summary>
/// <remarks>Solid are what is round: the floor with its tubes, the lip, and the hub. Spokes, columns and a spine along the axis are
/// ignored, so between the spokes, as over the lip, the camera may leave the drum.</remarks>
internal sealed class CameraGround
{
    private readonly DrumDims _dims;
    private readonly ProfileRect[] _ends;

    public CameraGround(DrumDims dims)
    {
        _dims = dims;
        double half = dims.LengthM / 2.0, floor = dims.FloorRadiusM;
        // Where the floor ends: a line that has gone through the floor by there does not come out into the open.
        var ends = new List<ProfileRect> { new(-half, -half, floor, double.PositiveInfinity), new(half, half, floor, double.PositiveInfinity) };
        foreach (ProfileRect part in dims.Profile)
        {
            bool fromAxis = part.MinR <= 0.0, toFloor = part.MaxR >= floor;
            bool hub = fromAxis && !toFloor && part.MaxX - part.MinX < half;
            bool lip = !fromAxis && toFloor && part.MinR < floor && (part.MinX <= -half || part.MaxX >= half);
            if (hub) ends.Add(part);
            if (lip) ends.Add(part with { MaxR = double.PositiveInfinity });
        }
        _ends = ends.ToArray();
    }

    /// <summary>The hub's and the lips' rings, and where the floor ends.</summary>
    public IReadOnlyList<ProfileRect> Ends => _ends;

    /// <summary>Whether a camera that looks at something here has the drum's floor under it.</summary>
    public bool IsInside(Vec3 focus)
        => Math.Abs(focus.X) < _dims.LengthM / 2.0 && DrumFrame.ToCylindrical(focus).Radius < _dims.FloorRadiusM;

    /// <summary>Where the camera goes instead, all in the drum's frame.</summary>
    /// <param name="clearance">How far it stays from what is solid; less in front of an end part that the focus is nearer to than twice that.</param>
    /// <returns>Whether it had to move.</returns>
    public bool Hold(Vec3 focus, Vec3 camera, double clearance, out Vec3 held)
    {
        Vec3 way = camera - focus;
        double free = 1.0, focusRadius = DrumFrame.ToCylindrical(focus).Radius;
        foreach (ProfileRect end in _ends)
        {
            double gap = Math.Min(clearance, end.Distance(focus.X, focusRadius) / 2.0);
            if (gap > 0.0) free = Math.Min(free, Reach(end, gap, focus, way));
        }
        held = free < 1.0 ? focus + free * way : camera;

        Cylindrical at = DrumFrame.ToCylindrical(held);
        if (Math.Abs(at.X) > _dims.LengthM / 2.0) return free < 1.0;
        // Not the edges between the flat plates, a few centimetres lower: the camera would tremble as it slides over them.
        double lowest = _dims.FloorRadiusM - _dims.Counterweights.GroundRise(at.X, at.Angle, _dims.FloorRadiusM) - clearance;
        if (at.Radius <= lowest) return free < 1.0;
        held = DrumFrame.FromCylindrical(at with { Radius = lowest });
        return true;
    }

    /// <summary>The share of a straight way after which it is as near as the gap to a ring round the axis; infinity when it never is.</summary>
    private static double Reach(ProfileRect ring, double gap, Vec3 from, Vec3 way)
    {
        double first = 0.0, last = 1.0, minX = ring.MinX - gap, maxX = ring.MaxX + gap;
        if (Math.Abs(way.X) < 1e-9)
        {
            if (from.X < minX || from.X > maxX) return double.PositiveInfinity;
        }
        else
        {
            double a = (minX - from.X) / way.X, b = (maxX - from.X) / way.X;
            first = Math.Max(first, Math.Min(a, b));
            last = Math.Min(last, Math.Max(a, b));
            if (first > last) return double.PositiveInfinity;
        }
        // The square of the distance from the axis along the way: p t^2 + 2 q t + s.
        double p = way.Y * way.Y + way.Z * way.Z, q = from.Y * way.Y + from.Z * way.Z, s = from.Y * from.Y + from.Z * from.Z;
        double inner = Math.Max(ring.MinR - gap, 0.0), outer = ring.MaxR + gap;
        double start = (p * first + 2.0 * q) * first + s;
        if (start >= inner * inner && start <= outer * outer) return first;
        return Math.Min(Crossing(inner), Crossing(outer));

        double Crossing(double radius)
        {
            double root = q * q - p * (s - radius * radius);
            if (!(p > 0.0 && radius > 0.0 && double.IsFinite(radius) && root >= 0.0)) return double.PositiveInfinity;
            double near = (-q - Math.Sqrt(root)) / p, far = (-q + Math.Sqrt(root)) / p;
            return near >= first && near <= last ? near : far >= first && far <= last ? far : double.PositiveInfinity;
        }
    }
}
