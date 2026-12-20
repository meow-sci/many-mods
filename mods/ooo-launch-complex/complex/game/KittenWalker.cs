using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using Brutal.GlfwApi;
using RenderCore.Input;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// A walk by real input for the harness (<c>complex.walk</c>, scenario <c>complex-walk</c>): the controlled EVA kitten
/// is walked through site waypoints with the game's own movement key (<c>TranslateForward</c> pressed on the kitten as
/// its binding does) while the main camera is held behind it looking at the next waypoint, which is how a player
/// steers (the kitten walks where the camera looks). Every frame on the main thread it records where the kitten is;
/// it stops at the last waypoint, when the kitten makes no headway for <see cref="StuckSeconds"/> (caught on
/// something: where is reported) or falls more than <see cref="FallLimit"/> under a floor. Test code: nothing runs
/// unless the harness starts a walk.
/// </summary>
internal static class KittenWalker
{
    public const double Reach = 0.6;
    public const double StuckSeconds = 4;
    public const double FallLimit = 1.5;

    public readonly record struct Arrival(int Index, double X, double Y, double Z, double Seconds);

    public readonly record struct Sample(double Seconds, double X, double Y, double Z, string Mode);

    private static (double X, double Y, double Z)[] _route = [];
    private static int _next;
    private static KittenEva? _kitten;
    private static double _started, _lastProgressTime, _footOffset;
    private static double3 _lastProgressPos;
    private static bool _sprint;
    private static double _nextSample;

    private static double _stuckSeconds = StuckSeconds;

    public static bool Running { get; private set; }

    public static string? Outcome { get; private set; }

    public static List<Arrival> Arrivals { get; } = new(64);

    public static List<Sample> Trace { get; } = new(4096);

    /// <summary>Lowest feet height seen between consecutive waypoints, relative to the lower of the two hints.</summary>
    public static double WorstDip { get; private set; }

    public static (double X, double Y, double Z) WorstDipAt { get; private set; }

    public static double FootOffset => _footOffset;

    /// <summary>Waypoints in the platform's own axes (along its heading, to its left, floor height), carried with it as it rolls.</summary>
    public static bool OnPlatform { get; private set; }

    public static void Start(KittenEva kitten, (double X, double Y, double Z)[] route, bool sprint, double footOffset, bool onPlatform = false,
        double stuckSeconds = StuckSeconds)
    {
        Stop("restarted");
        _stuckSeconds = stuckSeconds;
        OnPlatform = onPlatform;
        _route = route;
        _next = 0;
        _kitten = kitten;
        _sprint = sprint;
        _footOffset = footOffset;
        _started = Universe.GetElapsedTime().Seconds();
        _lastProgressTime = _started;
        _lastProgressPos = new double3(double.NaN, 0, 0);
        _nextSample = 0;
        Arrivals.Clear();
        Trace.Clear();
        WorstDip = 0;
        WorstDipAt = default;
        Outcome = null;
        Running = true;
        if (sprint) kitten.ProcessInput(InputAction.Sprint, GlfwKeyAction.Press, default);
        kitten.ProcessInput(InputAction.TranslateForward, GlfwKeyAction.Press, default);
    }

    public static void Stop(string outcome)
    {
        if (!Running) return;
        Running = false;
        Outcome = outcome;
        if (_kitten is { IsDisposed: false } kitten)
        {
            kitten.ProcessInput(InputAction.TranslateForward, GlfwKeyAction.Release, default);
            if (_sprint) kitten.ProcessInput(InputAction.Sprint, GlfwKeyAction.Release, default);
        }
        SiteCamera.Release();
    }

    /// <summary>Main thread, once a frame (before the site camera is applied).</summary>
    public static void Tick()
    {
        if (!Running) return;
        if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)) return;
        if (_kitten is not { IsDisposed: false } kitten || !ReferenceEquals(Program.ControlledVehicle, kitten))
        {
            Stop("the kitten is gone or no longer controlled");
            return;
        }
        double now = Universe.GetElapsedTime().Seconds();
        double t = now - _started;
        var p = SiteProbe.Position(kitten, site);
        double feet = p.Z - _footOffset;
        if (t >= _nextSample)
        {
            Trace.Add(new Sample(Math.Round(t, 2), Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(feet, 3), kitten.LocomotionState.Mode.ToString()));
            _nextSample = t + 0.25;
        }

        var target = Point(system, _next);
        double dx = target.X - p.X, dy = target.Y - p.Y;
        double horizontal = Math.Sqrt(dx * dx + dy * dy);
        if (_next > 0)
        {
            var from = Point(system, _next - 1);
            double floor = Math.Min(from.Z, target.Z);
            double dip = feet - floor;
            if (dip < WorstDip)
            {
                WorstDip = dip;
                WorstDipAt = (p.X, p.Y, feet);
            }
            if (dip < -FallLimit)
            {
                Stop($"fell under the floor near ({p.X:F1}, {p.Y:F1}), feet at z {feet:F2}, floor {floor:F2}");
                return;
            }
        }
        if (horizontal < Reach)
        {
            Arrivals.Add(new Arrival(_next, Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(feet, 3), Math.Round(t, 2)));
            _next++;
            _lastProgressTime = now;
            if (_next >= _route.Length)
            {
                Stop("arrived");
                return;
            }
            target = Point(system, _next);
            dx = target.X - p.X;
            dy = target.Y - p.Y;
            horizontal = Math.Sqrt(dx * dx + dy * dy);
        }

        // Headway: half a metre in StuckSeconds.
        if (double.IsNaN(_lastProgressPos.X) || (new double3(p.X, p.Y, p.Z) - _lastProgressPos).Length() > 0.5)
        {
            _lastProgressPos = new double3(p.X, p.Y, p.Z);
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > _stuckSeconds)
        {
            Stop($"stuck at ({p.X:F2}, {p.Y:F2}), feet at z {feet:F2}, on the way to waypoint {_next} ({target.X:F1}, {target.Y:F1}, {target.Z:F1})");
            return;
        }

        // The camera behind the kitten, looking at the waypoint over its head: forward is the walking direction.
        double ux = dx / Math.Max(horizontal, 1e-6), uy = dy / Math.Max(horizontal, 1e-6);
        var eye = new double3(p.X - ux * 4, p.Y - uy * 4, p.Z + 1.6);
        var look = new double3(p.X + ux * 6, p.Y + uy * 6, p.Z + 0.6);
        SiteCamera.Hold(eye, look, null);
    }

    private static (double X, double Y, double Z) Point(LaunchComplexSystem system, int index)
    {
        var w = _route[index];
        if (!OnPlatform || system.Moving is not { } moving || system.Run is not { } run) return w;
        moving.FromLocal(run.Distance, w.X, w.Y, out double x, out double y);
        return (x, y, w.Z);
    }
}

/// <summary>Where a vehicle is in the site frame, how fast it moves over the ground and how its body axes lie.</summary>
internal static class SiteProbe
{
    public static double3 Position(Vehicle vehicle, SiteFrame site) =>
        site.FromCcf(vehicle.GetPositionCci().Transform(site.Body.GetCci2Ccf()));

    public static double3 GroundVelocity(Vehicle vehicle, SiteFrame site)
    {
        var body = site.Body;
        VehicleReferenceFrameEx.CciStatesToCcf(body.GetCci2Ccf(), ((IParentBody)body).GetAngularVelocityCci(),
            vehicle.GetPositionCci(), vehicle.GetVelocityCci(), out _, out double3 velocityCcf);
        return site.DirectionFromCcf(velocityCcf);
    }

    /// <summary>Each body axis (x, y, z) dotted with the site's up.</summary>
    public static double3 AxesUp(Vehicle vehicle, SiteFrame site)
    {
        var body2Ccf = vehicle.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
        return new double3(
            double3.Dot(double3.UnitX.Transform(body2Ccf), site.UpCcf),
            double3.Dot(double3.UnitY.Transform(body2Ccf), site.UpCcf),
            double3.Dot(double3.UnitZ.Transform(body2Ccf), site.UpCcf));
    }
}
