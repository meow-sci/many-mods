using System;

namespace MeowSci.Home2.Core;

/// <summary>What it takes for a kitten to stand on the turning floor.</summary>
internal static class FloorStand
{
    /// <summary>How much further from the floor than its bounding sphere's radius a kitten's centre may be and still stand on it.</summary>
    public const double ReachM = 0.3;

    /// <summary>Whether a body's centre is where it would be standing on the open floor or on a tube there, between the spokes and the lip.</summary>
    /// <param name="centre">In the drum's frame.</param>
    public static bool IsAtFloor(DrumDims dims, Vec3 centre, double boundingRadius)
    {
        if (!(Math.Abs(centre.X) < dims.LengthM / 2.0 - dims.LipThicknessM)) return false;
        Cylindrical at = DrumFrame.ToCylindrical(centre);
        double height = dims.FloorRadiusM - dims.Counterweights.GroundRise(at.X, at.Angle, dims.FloorRadiusM) - at.Radius;
        return height > 0.0 && height <= boundingRadius + ReachM;
    }

    /// <summary>Over the drum's end, m: this far out a kitten is judged by the deck.</summary>
    public const double NearDeckM = 10.0;

    /// <summary>
    /// The outer faces of the spokes and hubs, where magnetic boots hold: whether a place is over one of them, away from the drum's floor.
    /// Between the spokes the hubs are sunk to where the elevators stop, with a ramp up in each quarter.
    /// </summary>
    /// <param name="height">Out from the face, m.</param>
    /// <param name="up">Away from the face, in the drum's frame.</param>
    public static bool IsOverDeck(DrumDims dims, Vec3 centre, out double height, out Vec3 up)
    {
        height = Math.Abs(centre.X) - dims.SpokeOuterX;
        up = new Vec3(Math.Sign(centre.X), 0, 0);
        Cylindrical at = DrumFrame.ToCylindrical(centre);
        double spokes = 2.0 * Math.PI / dims.SpokeCount, off = Math.IEEERemainder(at.Angle - dims.SpokePhaseDeg * Math.PI / 180.0, spokes);
        bool overSpoke = Math.Abs(at.Radius * Math.Sin(off)) <= dims.SpokeWidthM / 2.0;
        ElevatorSystem lift = dims.Elevators;
        if (!overSpoke && at.Radius > lift.DeckRadiusM && at.Radius <= dims.HubRadiusM)
        {
            height = Math.Abs(centre.X) - lift.InnerX;
            // From the middle line between two spokes, where the ramp is.
            double turn = Math.Abs(off) - spokes / 2.0, along = at.Radius * Math.Cos(turn), aside = at.Radius * Math.Sin(turn);
            double rise = dims.SpokeOuterX - lift.InnerX, run = lift.RampFootM - lift.DeckRadiusM, length = Math.Sqrt(rise * rise + run * run);
            double overRamp = (height * run - (lift.RampFootM - along) * rise) / length;
            if (Math.Abs(aside) <= lift.RampWidthM / 2.0 && along < lift.RampFootM && overRamp < height)
            {
                height = overRamp;
                double middle = at.Angle - Math.Sign(off) * turn;
                up = new Vec3(Math.Sign(centre.X) * run / length, rise / length * Math.Cos(middle), rise / length * Math.Sin(middle));
            }
        }
        else if (at.Radius > dims.HubRadiusM && (!overSpoke || at.Radius > dims.FloorRadiusM - NearDeckM)) return false;
        return height > 0.0 && height < NearDeckM;
    }

    /// <summary>
    /// How much a flying kitten's view has the floor's up and not the planet's: 1 to halfway to the axis, from there less and less, 0
    /// round the axis, where there is no up. Its jetpack turns it as the camera is, so a sudden change would turn it over.
    /// </summary>
    public static double ViewShare(DrumDims dims, double radius)
    {
        const double noneBelowM = 25.0;
        double t = Math.Clamp((radius - noneBelowM) / (dims.FloorRadiusM / 2.0 - noneBelowM), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// Where the game's upright servo has to aim so that the kitten really turns with the drum. The servo asks for a turning
    /// rate of the angle off its aim times <paramref name="servoGain"/>, in a frame that does not turn, so it needs to be off
    /// by omega / gain, on top of the angle it ignores, for ever to keep up: aim that much ahead of the true up.
    /// </summary>
    /// <param name="up">Unit vector to the axis.</param>
    /// <param name="angularVelocity">The drum's, in the same frame.</param>
    /// <param name="deadband">The angle the servo ignores, rad.</param>
    public static Vec3 ServoAim(Vec3 up, Vec3 angularVelocity, double servoGain, double deadband)
    {
        Vec3 turning = angularVelocity - Vec3.Dot(angularVelocity, up) * up;
        double rate = turning.Length;
        if (!(rate > 1e-9) || !(servoGain > 0.0)) return up;
        double lead = Math.Min(rate / servoGain + deadband, 0.5);
        return Math.Cos(lead) * up + (Math.Sin(lead) / rate) * Vec3.Cross(turning, up);
    }

    /// <summary>A direction carried round with the drum for a while (Rodrigues).</summary>
    public static Vec3 Carry(Vec3 direction, Vec3 angularVelocity, double seconds)
    {
        double rate = angularVelocity.Length, angle = rate * seconds;
        if (!(Math.Abs(angle) > 1e-12)) return direction;
        Vec3 axis = (1.0 / rate) * angularVelocity;
        return Math.Cos(angle) * direction + Math.Sin(angle) * Vec3.Cross(axis, direction)
               + (Vec3.Dot(axis, direction) * (1.0 - Math.Cos(angle))) * axis;
    }
}
