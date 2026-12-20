using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A platform's visible centre, height offset and heading in the site frame.</summary>
public readonly record struct PlatformPose(double X, double Y, double HeightOffset, double Heading)
{
    /// <summary>The platform pose that places a captured local point at its visible position.</summary>
    public static PlatformPose FromCarriedPoint(double x, double y, double heightOffset, double heading, double along, double across)
    {
        double c = Math.Cos(heading), s = Math.Sin(heading);
        return new(x - c * along + s * across, y - s * along - c * across, heightOffset, heading);
    }

    public void Local(double x, double y, out double along, out double across)
    {
        double c = Math.Cos(Heading), s = Math.Sin(Heading), dx = x - X, dy = y - Y;
        along = c * dx + s * dy;
        across = -s * dx + c * dy;
    }
}

/// <summary>
/// Where a piece or collider that rides the platform (<c>"moves": "platform"</c> in scene.json) stands when the platform is
/// at a rail distance. The scene gives every such piece at rest in the VAB (distance 0); its pivot is carried as a point
/// of the platform from <see cref="RailPath.Platform"/>(0) to the platform's pose at the distance, the piece turned about
/// it by the change of heading. Heights stay as they are: the rail is level. Drawing and collision ask the same question
/// here, so what is drawn is what one stands on. No allocation.
/// </summary>
public sealed class MovingPose(RailPath rail)
{
    private readonly RailPath _rail = rail;
    private double _distance = double.NaN, _x, _y, _heading, _turn, _x0, _y0, _heading0;
    private bool _rest;

    /// <summary>The platform's change of heading (radians) and place for <paramref name="distance"/>; cached for the last distance.</summary>
    private void Prepare(double distance)
    {
        if (distance == _distance) return;
        PrepareRest();
        _rail.PlatformPrecise(distance, out _x, out _y, out _heading);
        _turn = _heading - _heading0;
        _distance = distance;
    }

    private void PrepareRest()
    {
        if (_rest) return;
        _rail.PlatformPrecise(0, out _x0, out _y0, out _heading0);
        _rest = true;
    }

    public PlatformPose AtDistance(double distance)
    {
        Prepare(distance);
        return new(_x, _y, 0, _heading);
    }

    /// <summary>
    /// The place and yaw (radians, counter-clockwise from east) of a platform piece given at rest by
    /// <paramref name="position"/>, <paramref name="yaw"/> and <paramref name="pivot"/>, with the platform at <paramref name="distance"/>.
    /// </summary>
    public void Platform(double distance, Vector3 position, float yaw, Vector3 pivot, out double x, out double y, out double z, out double turnedYaw)
    {
        Prepare(distance);
        Transform(_x, _y, 0, _turn, position, yaw, pivot, out x, out y, out z, out turnedYaw);
    }

    /// <summary>Places a visual piece at the same rigid pose as the displayed craft.</summary>
    public void Platform(PlatformPose pose, Vector3 position, float yaw, Vector3 pivot, out double x, out double y, out double z, out double turnedYaw)
    {
        PrepareRest();
        Transform(pose.X, pose.Y, pose.HeightOffset, pose.Heading - _heading0, position, yaw, pivot,
            out x, out y, out z, out turnedYaw);
    }

    private void Transform(double centreX, double centreY, double heightOffset, double turn,
        Vector3 position, float yaw, Vector3 pivot, out double x, out double y, out double z, out double turnedYaw)
    {
        double c = Math.Cos(turn), s = Math.Sin(turn);
        // The pivot as a point of the platform, then the piece about the pivot.
        double px = pivot.X - _x0, py = pivot.Y - _y0;
        double qx = centreX + c * px - s * py, qy = centreY + s * px + c * py;
        double ox = position.X - pivot.X, oy = position.Y - pivot.Y;
        x = qx + c * ox - s * oy;
        y = qy + s * ox + c * oy;
        z = position.Z + heightOffset;
        turnedYaw = yaw + turn;
    }

    /// <summary>A point of the platform given at rest (a sphere centre, a corner), with the platform at <paramref name="distance"/>.</summary>
    public Vector3 PlatformPoint(double distance, Vector3 point)
    {
        Platform(distance, point, 0, point, out double x, out double y, out double z, out _);
        return new Vector3((float)x, (float)y, (float)z);
    }

    public Vector3 PlatformPoint(PlatformPose pose, Vector3 point)
    {
        Platform(pose, point, 0, point, out double x, out double y, out double z, out _);
        return new Vector3((float)x, (float)y, (float)z);
    }

    /// <summary>
    /// The point of the platform that stands at <paramref name="x"/>, <paramref name="y"/> with the platform at rail distance
    /// <paramref name="from"/>, with the platform at <paramref name="to"/>; <paramref name="turn"/> is the platform's change of
    /// heading (radians). For what rides the deck while it rolls. Stateless: any thread.
    /// </summary>
    public void Carry(double from, double to, double x, double y, out double carriedX, out double carriedY, out double turn)
    {
        _rail.PlatformPrecise(from, out double fx, out double fy, out double fh);
        _rail.PlatformPrecise(to, out double tx, out double ty, out double th);
        turn = th - fh;
        double c = Math.Cos(turn), s = Math.Sin(turn), dx = x - fx, dy = y - fy;
        carriedX = tx + c * dx - s * dy;
        carriedY = ty + s * dx + c * dy;
    }

    /// <summary>A point in the platform's own axes (along its heading, to its left) at rail distance <paramref name="distance"/>.</summary>
    public void Local(double distance, double x, double y, out double along, out double across)
    {
        _rail.PlatformPrecise(distance, out double px, out double py, out double h);
        double c = Math.Cos(h), s = Math.Sin(h), dx = x - px, dy = y - py;
        along = c * dx + s * dy;
        across = -s * dx + c * dy;
    }

    /// <summary>The site point of <see cref="Local"/>'s axes at rail distance <paramref name="distance"/>.</summary>
    public void FromLocal(double distance, double along, double across, out double x, out double y)
    {
        _rail.PlatformPrecise(distance, out double px, out double py, out double h);
        double c = Math.Cos(h), s = Math.Sin(h);
        x = px + c * along - s * across;
        y = py + s * along + c * across;
    }
}
