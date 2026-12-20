using System;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// The ground station's dish (docs/complex/integration.md, "Dish"; design.md, "Ground station"): <see cref="DishMotion"/>
/// turns it toward what the player asks, by slider, stow, or tracking the controlled craft. Stepped with the simulation
/// (Platform/PlatformCarrier.cs, once a step), so it covers a time compression jump in one step and stays put after it.
/// The pieces' rest pose (art/complex/m_dish.py): pointing at the zenith with the turret facing north; the turret turns
/// about the vertical through its pivot, the bowl tips about the east-west axis through its pivot. Main thread.
/// </summary>
internal sealed class DishControl
{
    internal enum AimState { Pointing, Slewing, Waiting, BelowHorizon, TravelLimit, Acquired }
    internal readonly record struct Status(AimState State, string? Target, string? Reason, DishSight? Requested);

    public DishMotion Motion { get; } = new();

    public bool LightsEnabled { get; set; } = true;

    /// <summary>Follows the controlled vehicle while it is in sight above the horizon.</summary>
    public bool Tracking { get; private set; }

    /// <summary>Where the bowl's pivot is (site metres), from scene.json's dish-bowl pieces; NaN until the scene says.</summary>
    public double3 BowlPivot { get; set; } = new(double.NaN, double.NaN, double.NaN);

    public void Aim(double azimuth, double zenith)
    {
        Tracking = false;
        Motion.Aim(azimuth, zenith);
    }

    public void AimAltitude(double altitude, double azimuth) => Aim(azimuth, 90 - altitude);

    /// <summary>Straight up, as the real telescope parks.</summary>
    public void Stow() => Aim(Motion.Azimuth, 0);

    public void Track(bool on) => Tracking = on;

    /// <summary>One simulation step of <paramref name="seconds"/>.</summary>
    public void Step(LaunchComplexSystem system, SiteFrame site, double seconds)
    {
        if (Tracking && Sight(site, out _, out _) is { } sight)
            Motion.Aim(sight.Azimuth, 90 - sight.ReachableAltitude);
        Motion.Advance(seconds);
    }

    /// <summary>A live report, also while time is paused and the player changes which vessel is controlled.</summary>
    internal Status ReadStatus(LaunchComplexSystem system)
    {
        if (!Tracking)
            return new Status(Motion.IsMoving ? AimState.Slewing : AimState.Pointing, null, null,
                new DishSight(Motion.TargetAzimuth, Motion.TargetAltitude));
        var sight = Sight(system.TryGetSite(out SiteFrame site) ? site : null, out string? target, out string? reason);
        if (sight is not { } direction) return new Status(AimState.Waiting, target, reason, null);
        AimState state = direction.BelowHorizon ? AimState.BelowHorizon : direction.OutOfTravel ? AimState.TravelLimit
            : direction.Acquired(Motion.Azimuth, Motion.Altitude) ? AimState.Acquired : AimState.Slewing;
        return new Status(state, target, null, direction);
    }

    private DishSight? Sight(SiteFrame? site, out string? name, out string? reason)
    {
        name = null;
        if (Program.ControlledVehicle is not { IsDisposed: false } target)
        {
            reason = "No controlled vessel.";
            return null;
        }
        name = target.Id;
        if (site == null || !double.IsFinite(BowlPivot.X) || !double.IsFinite(BowlPivot.Y) || !double.IsFinite(BowlPivot.Z))
        {
            reason = "Ground station unavailable.";
            return null;
        }
        if (!ReferenceEquals(target.Parent, site.Body))
        {
            reason = "Target is on a different celestial body.";
            return null;
        }
        var p = SiteProbe.Position(target, site) - BowlPivot;
        if (!DishSight.TryFromOffset(p.X, p.Y, p.Z, Motion.TargetAzimuth, out DishSight sight))
        {
            reason = "Target direction is unavailable.";
            return null;
        }
        reason = null;
        return sight;
    }

    /// <summary>
    /// The rotation of a dish piece in the site frame (columns: where its east, north and up go) for the current angles:
    /// the turret by the azimuth, the bowl by the azimuth and then the zenith angle.
    /// </summary>
    public void Rotation(bool bowl, out double3 east, out double3 north, out double3 up)
    {
        double az = Motion.Azimuth * Math.PI / 180, zen = bowl ? Motion.Zenith * Math.PI / 180 : 0;
        // Tip toward north by the zenith angle (a turn of -zen about east), then turn clockwise by the azimuth (-az about up).
        double cz = Math.Cos(zen), sz = Math.Sin(zen), ca = Math.Cos(-az), sa = Math.Sin(-az);
        static double3 Turn(double3 v, double ca, double sa) => new(ca * v.X - sa * v.Y, sa * v.X + ca * v.Y, v.Z);
        east = Turn(new double3(1, 0, 0), ca, sa);
        north = Turn(new double3(0, cz, -sz), ca, sa);
        up = Turn(new double3(0, sz, cz), ca, sa);
    }
}
