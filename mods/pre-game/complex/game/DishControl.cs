using System;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Complex.Core;

namespace MeowSci.PreGame.Complex;

/// <summary>
/// The ground station's dish (docs/complex/integration.md, "Dish"; design.md, "Ground station"): <see cref="DishMotion"/>
/// turns it toward what the player asks, by slider, stow, or tracking the controlled craft. Stepped with the simulation
/// (Platform/PlatformCarrier.cs, once a step), so it covers a time compression jump in one step and stays put after it.
/// The pieces' rest pose (art/complex/m_dish.py): pointing at the zenith with the turret facing north; the turret turns
/// about the vertical through its pivot, the bowl tips about the east-west axis through its pivot. Main thread.
/// </summary>
internal sealed class DishControl
{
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
        if (Tracking && Program.ControlledVehicle is { IsDisposed: false } target && ReferenceEquals(target.Parent, site.Body)
            && !double.IsNaN(BowlPivot.X))
        {
            var p = SiteProbe.Position(target, site) - BowlPivot;
            double horizontal = Math.Sqrt(p.X * p.X + p.Y * p.Y);
            if (horizontal > 1 || p.Z > 1)
            {
                double azimuth = Math.Atan2(p.X, p.Y) * 180 / Math.PI;
                double zenith = Math.Atan2(horizontal, p.Z) * 180 / Math.PI;
                Motion.Aim(azimuth, Math.Min(zenith, DishMotion.MaximumZenith));
            }
        }
        Motion.Advance(seconds);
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
