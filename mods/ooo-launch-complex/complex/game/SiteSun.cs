using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// Local solar time at the site, and a harness tool that runs the clock to a given one (<c>complex.sun</c>), so that
/// pictures of the site at noon, dusk or night stay comparable whatever the clock showed before. Ticked from the site
/// camera's frame postfix: while a target is set the simulation runs fast and slows as it nears, then the speed is put
/// back. Only the harness calls it; a player's chosen speed is never touched otherwise.
/// </summary>
internal static class SiteSun
{
    private static double? _target;
    private static double _speedBefore;
    private static double _warp;
    private static double _set;

    internal static bool Running => _target.HasValue;

    internal static double? Target => _target;

    /// <summary>Hours from 0 to 24: 12 with the sun on the site's meridian, 18 a quarter turn after.</summary>
    internal static double SolarHours(SiteFrame site)
    {
        var sun = Universe.WorldSun ?? throw new InvalidOperationException("no sun");
        double3 toSunCcf = (sun.GetPositionEcl() - site.Body.GetPositionEcl()).Transform(site.Body.GetCce2Ccf()).Normalized();
        // Hour angle about the body's axis (Ccf z): the sun's direction against the site's up, both seen along the axis.
        double3 up = site.UpCcf, east = site.EastCcf;
        var axis = new double3(0, 0, 1);
        double3 s = toSunCcf - axis * double3.Dot(toSunCcf, axis);
        double3 u = up - axis * double3.Dot(up, axis);
        double3 e = east - axis * double3.Dot(east, axis);
        double hourAngle = Math.Atan2(-double3.Dot(s, e.Normalized()), double3.Dot(s, u.Normalized()));
        return ((12 + hourAngle * 12 / Math.PI) % 24 + 24) % 24;
    }

    /// <summary>The sun's height over the site's horizon, degrees.</summary>
    internal static double Elevation(SiteFrame site)
    {
        var sun = Universe.WorldSun ?? throw new InvalidOperationException("no sun");
        double3 toSunCcf = (sun.GetPositionEcl() - site.Body.GetPositionEcl()).Transform(site.Body.GetCce2Ccf()).Normalized();
        return Math.Asin(Math.Clamp(double3.Dot(toSunCcf, site.UpCcf), -1, 1)) * 180 / Math.PI;
    }

    internal static void Start(double hours, double warp)
    {
        if (_target == null) _speedBefore = Universe.GetSimulationSpeed();
        _target = ((hours % 24) + 24) % 24;
        _warp = warp;
        _set = double.NaN;
    }

    internal static void Tick()
    {
        if (_target is not { } target) return;
        if (!double.IsNaN(_set) && Universe.GetSimulationSpeed() != _set)
        {
            _target = null; // someone set another speed meanwhile (time.set): theirs stands
            return;
        }
        if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)) return;
        double ahead = ((target - SolarHours(site)) % 24 + 24) % 24;
        if (ahead > 23.99) ahead = 0;  // just passed by a rounding step: arrived
        double seconds = ahead * 3600;
        if (seconds < 20)
        {
            Speed(_speedBefore);
            _target = null;
            return;
        }
        // Slowing towards the target: two thirds of what is left in each second; never faster than asked.
        Speed(Math.Max(1, Math.Min(_warp, seconds / 0.7)));
        _set = Universe.GetSimulationSpeed();
    }

    private static void Speed(double speed)
    {
        if (Universe.IsAutoWarpActive) Universe.AutoWarpStop(resetSimulationSpeed: false);
        Universe.SetSimulationSpeed(speed, alert: false);
    }
}
