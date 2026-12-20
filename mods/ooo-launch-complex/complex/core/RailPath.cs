using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A place and heading on the site: metres, heading in radians counter-clockwise from east.</summary>
public readonly record struct SitePose(Vector3 Position, float Heading);

/// <summary>
/// The railway's centre line as in <c>art/complex/plan.py</c> <c>rail()</c>: straight out of the VAB along its axis,
/// one circular arc whose tangents are <c>rail.tangent</c> long, straight east onto the pad. Distance 0 is the VAB's
/// rail point, <see cref="Length"/> the pad's; the line runs straight on beyond both. Sums in double; no allocation.
/// </summary>
public sealed class RailPath
{
    private readonly double _vabX, _vabY, _cosA, _sinA, _axis, _radius, _straight, _arc, _arcX, _arcY, _lastX, _lastY, _z;
    private readonly double _bogieBack, _bogieFront;

    public RailPath(SiteLayout layout)
    {
        var rail = layout.Rail;
        _axis = rail.Axis * Math.PI / 180;
        _cosA = Math.Cos(_axis);
        _sinA = Math.Sin(_axis);
        _vabX = rail.Vab.X;
        _vabY = rail.Vab.Y;
        _z = rail.TopZ;
        double cornerX = rail.Vab.X + (rail.Pad.Y - rail.Vab.Y) / Math.Tan(_axis);     // where the two straights meet
        double run = Math.Sqrt((cornerX - _vabX) * (cornerX - _vabX) + (rail.Pad.Y - _vabY) * (rail.Pad.Y - _vabY));
        _radius = rail.Tangent / Math.Tan(_axis / 2);
        _straight = run - rail.Tangent;
        _arc = _radius * _axis;
        _arcX = cornerX - rail.Tangent * _cosA;
        _arcY = rail.Pad.Y - rail.Tangent * _sinA;
        _lastX = cornerX + rail.Tangent;
        _lastY = rail.Pad.Y;
        Length = _straight + _arc + (rail.Pad.X - _lastX);
        Start = -rail.BehindVab;
        End = Length + rail.EndX - rail.Pad.X;
        Joints = [_straight, _straight + _arc];
        _bogieBack = layout.Platform.BogieBack;
        _bogieFront = layout.Platform.BogieFront;
    }

    /// <summary>Rail distance from the VAB's rail point to the pad's centre.</summary>
    public double Length { get; }

    /// <summary>Where the track begins (behind the VAB) and ends (beyond the pad), in rail distance.</summary>
    public double Start { get; }

    public double End { get; }

    /// <summary>Radius of the arc.</summary>
    public double Radius => _radius;

    /// <summary>Distances where the straights meet the arc.</summary>
    public double[] Joints { get; }

    public SitePose At(double distance)
    {
        Locate(distance, out double x, out double y, out double heading);
        return new SitePose(new Vector3((float)x, (float)y, (float)_z), (float)heading);
    }

    /// <summary>The platform's pose: the middle of the chord between its two bogie groups, heading along the chord.</summary>
    public SitePose Platform(double distance)
    {
        PlatformPrecise(distance, out double x, out double y, out double heading);
        return new SitePose(new Vector3((float)x, (float)y, (float)_z), (float)heading);
    }

    /// <summary><see cref="At"/> in double, for sums that need it.</summary>
    public void Locate(double distance, out double x, out double y, out double heading)
    {
        if (distance < _straight)
        {
            x = _vabX + _cosA * distance;
            y = _vabY + _sinA * distance;
            heading = _axis;
        }
        else if (distance < _straight + _arc)
        {
            heading = _axis - (distance - _straight) / _radius;
            x = _arcX + _radius * (_sinA - Math.Sin(heading));
            y = _arcY + _radius * (Math.Cos(heading) - _cosA);
        }
        else
        {
            x = _lastX + (distance - _straight - _arc);
            y = _lastY;
            heading = 0;
        }
    }

    /// <summary><see cref="Platform"/> in double.</summary>
    public void PlatformPrecise(double distance, out double x, out double y, out double heading)
    {
        Locate(distance + _bogieBack, out double bx, out double by, out _);
        Locate(distance + _bogieFront, out double fx, out double fy, out _);
        x = (bx + fx) / 2;
        y = (by + fy) / 2;
        heading = Math.Atan2(fy - by, fx - bx);
    }
}
