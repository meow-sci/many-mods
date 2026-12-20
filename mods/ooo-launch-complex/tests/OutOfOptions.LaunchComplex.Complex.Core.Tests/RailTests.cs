using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class RailTests
{
    // The plan's own construction (art/complex/plan.py, rail()): straight out of the VAB along its axis, one arc of
    // tangent length T, straight east to the pad.
    private static (double A, double Cx, double R, double Run) Plan()
    {
        var r = ModFiles.Layout.Rail;
        double a = r.Axis * Math.PI / 180;
        double cx = r.Vab.X + (r.Pad.Y - r.Vab.Y) / Math.Tan(a);
        double radius = r.Tangent / Math.Tan(a / 2);
        double run = Math.Sqrt((cx - r.Vab.X) * (cx - r.Vab.X) + (r.Pad.Y - r.Vab.Y) * (r.Pad.Y - r.Vab.Y));
        return (a, cx, radius, run);
    }

    public static void Path_length_is_that_of_the_plan()
    {
        var layout = ModFiles.Layout;
        var (a, cx, radius, run) = Plan();
        double expected = (run - layout.Rail.Tangent) + radius * a + (layout.Rail.Pad.X - (cx + layout.Rail.Tangent));
        var path = new RailPath(layout);
        Check.Near(expected, path.Length, 1e-9, "length from VAB centre to pad centre");
        Check.That(path.Length > 330 && path.Length < 350, $"about 345 m as the design says: {path.Length:F2}");
        Check.Near(-layout.Rail.BehindVab, path.Start, 1e-12, "track start behind the VAB");
        Check.Near(path.Length + layout.Rail.EndX - layout.Rail.Pad.X, path.End, 1e-9, "track end beyond the pad");
    }

    public static void Path_follows_the_plan_through_the_arc()
    {
        var layout = ModFiles.Layout;
        var (a, cx, radius, run) = Plan();
        var path = new RailPath(layout);
        double t = layout.Rail.Tangent, py = layout.Rail.Pad.Y;
        double x1 = cx - t * Math.Cos(a), y1 = py - t * Math.Sin(a);
        for (int i = 0; i <= 24; i++)
        {
            double h = a * (1 - i / 24.0);
            double px = x1 + radius * (Math.Sin(a) - Math.Sin(h)), pyy = y1 + radius * (Math.Cos(h) - Math.Cos(a));
            var pose = path.At(run - t + radius * a * i / 24.0);
            Check.Near(px, pose.Position.X, 1e-3, $"arc point {i} x");
            Check.Near(pyy, pose.Position.Y, 1e-3, $"arc point {i} y");
            Check.Near(h, pose.Heading, 1e-6, $"arc point {i} heading");
            Check.Near(layout.Rail.TopZ, pose.Position.Z, 1e-6, "rail top");
        }
    }

    public static void Position_and_heading_are_continuous()
    {
        var path = new RailPath(ModFiles.Layout);
        const double h = 0.01;
        var (_, _, radius, _) = Plan();
        var previous = path.At(path.Start);
        for (double d = path.Start + h; d <= path.End; d += h)
        {
            var pose = path.At(d);
            double dx = pose.Position.X - previous.Position.X, dy = pose.Position.Y - previous.Position.Y;
            double step = Math.Sqrt(dx * dx + dy * dy);
            Check.Near(h, step, 1e-4, $"distance between samples at {d:F2}");
            Check.That(Math.Abs(pose.Heading - previous.Heading) <= h / radius + 1e-6, $"heading jumps at {d:F2}");
            previous = pose;
        }
        for (double d = path.Start; d + 0.5 <= path.End; d += 0.5)
        {
            var from = path.At(d);
            var to = path.At(d + 0.5);
            double chord = Math.Atan2(to.Position.Y - from.Position.Y, to.Position.X - from.Position.X);
            Check.Near(path.At(d + 0.25).Heading, chord, 5e-4, $"heading is the tangent at {d:F2}");
        }
        foreach (double joint in path.Joints)
        {
            var before = path.At(joint - 1e-9);
            var after = path.At(joint + 1e-9);
            Check.Near(before.Heading, after.Heading, 1e-8, $"heading at the joint {joint:F3}");
            Check.Near(before.Position.X, after.Position.X, 1e-4, $"x at the joint {joint:F3}");
            Check.Near(before.Position.Y, after.Position.Y, 1e-4, $"y at the joint {joint:F3}");
        }
    }

    public static void End_poses_and_straight_beyond_both()
    {
        var layout = ModFiles.Layout;
        var path = new RailPath(layout);
        double a = layout.Rail.Axis * Math.PI / 180;
        var vab = path.At(0);
        Check.Near(layout.Rail.Vab.X, vab.Position.X, 1e-4, "VAB x");
        Check.Near(layout.Rail.Vab.Y, vab.Position.Y, 1e-4, "VAB y");
        Check.Near(a, vab.Heading, 1e-7, "VAB heading");
        var pad = path.At(path.Length);
        Check.Near(layout.Rail.Pad.X, pad.Position.X, 1e-4, "pad x");
        Check.Near(layout.Rail.Pad.Y, pad.Position.Y, 1e-4, "pad y");
        Check.Near(0, pad.Heading, 1e-7, "pad heading");
        var behind = path.At(-50);
        Check.Near(layout.Rail.Vab.X - 50 * Math.Cos(a), behind.Position.X, 1e-4, "50 m behind the VAB, x");
        Check.Near(layout.Rail.Vab.Y - 50 * Math.Sin(a), behind.Position.Y, 1e-4, "50 m behind the VAB, y");
        var beyond = path.At(path.Length + 20);
        Check.Near(layout.Rail.Pad.X + 20, beyond.Position.X, 1e-4, "20 m beyond the pad, x");
        Check.Near(0, beyond.Heading, 1e-7, "beyond the pad heading");
    }

    public static void Platform_chord_heading_is_8_and_0_degrees_at_the_ends()
    {
        var layout = ModFiles.Layout;
        var path = new RailPath(layout);
        Check.Near(8, path.Platform(0).Heading * 180 / Math.PI, 1e-6, "chord heading in the VAB");
        Check.Near(0, path.Platform(path.Length).Heading * 180 / Math.PI, 1e-6, "chord heading at the pad");
        Check.Near(layout.Rail.Vab.X, path.Platform(0).Position.X, 1e-4, "platform centre in the VAB");
        Check.Near(0, path.Platform(path.Length).Position.X, 1e-4, "platform centre at the pad");
        double previous = path.Platform(0).Heading;
        for (double d = 0; d <= path.Length; d += 0.5)
        {
            double heading = path.Platform(d).Heading;
            Check.That(heading <= previous + 1e-9 && heading >= -1e-9 && heading <= 8 * Math.PI / 180 + 1e-9,
                $"chord heading turns steadily from 8 to 0 degrees, at {d}: {heading * 180 / Math.PI}");
            previous = heading;
        }
    }
}
