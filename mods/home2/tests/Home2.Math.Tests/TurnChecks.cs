using System;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The inverse inertia and the turning of a body as heavy as the drum.</summary>
internal static class TurnChecks
{
    // The drum as first built, 280 m long: the numbers that overflow in floats.
    private static readonly Moments Drum = new(3.0800880e13, 0, 1.9903107e13, 0, 0, 1.9903107e13);
    private const double Spin = 0.2094395;

    public static readonly (string Name, Action Run)[] All =
    [
        ("the drum's determinant is infinite in floats, its inverse in doubles fits a float", Inverts),
        ("an inverse with products of inertia undoes the matrix", InvertsSkewed),
        ("a free drum keeps its spin through an hour of steps and turns by rate times time", KeepsSpin),
        ("a torque about the axis changes the spin by torque times time over inertia", Torque),
        ("a wobbling drum keeps its angular momentum and wobbles at the known rate", Wobbles),
    ];

    private static void Inverts()
    {
        True(float.IsInfinity((float)Drum.YY * (float)Drum.ZZ * (float)Drum.XX));
        Moments inverse = Drum.Inverse();
        Near(inverse.XX * Drum.XX, 1, 1e-14);
        Near(inverse.YY * Drum.YY, 1, 1e-14);
        True((float)inverse.XX > 3.2e-14f && (float)inverse.XX < 3.3e-14f);
    }

    private static void InvertsSkewed()
    {
        var m = new Moments(5e13, 1e11, 6e13, -2e11, 3e11, 6.1e13);
        var v = new Vec3(0.2, -0.01, 0.03);
        Near(m.Inverse().Apply(m.Apply(v)), v);
    }

    private static void KeepsSpin()
    {
        var q = new Attitude(0, 0, 0, 1);
        var w = new Vec3(Spin, 0, 0);
        for (int i = 0; i < 3600 * 60; i++) (q, w) = RigidTurn.Step(q, w, Drum, Vec3.Zero, 1.0 / 60.0);
        Near(w.X, Spin, 1e-15);
        double angle = Spin * 3600;
        Vec3 y = q.Rotate(new Vec3(0, 1, 0));
        Near(y.Y, Math.Cos(angle), 1e-7);
        Near(y.Z, Math.Sin(angle), 1e-7);
    }

    private static void Torque()
    {
        var q = new Attitude(0, 0, 0, 1);
        var w = new Vec3(Spin, 0, 0);
        const double torque = 10_000;
        for (int i = 0; i < 600; i++) (q, w) = RigidTurn.Step(q, w, Drum, new Vec3(torque, 0, 0), 1.0 / 60.0);
        double expected = torque * 10 / Drum.XX;
        Near((w.X - Spin) / expected, 1, 1e-5);
        // Floats cannot hold a change this small beside the spin.
        True((float)(Spin + expected) == (float)Spin);
    }

    private static void Wobbles()
    {
        var q = new Attitude(0, 0, 0, 1);
        var w = new Vec3(Spin, 0.002, 0);
        Vec3 before = q.Rotate(Drum.Apply(w));
        const double seconds = 100;
        for (int i = 0; i < 50; i++) (q, w) = RigidTurn.Step(q, w, Drum, Vec3.Zero, seconds / 50);
        Near((q.Rotate(Drum.Apply(w)) - before).Length / before.Length, 0, 1e-10);
        double phase = (Drum.XX - Drum.YY) / Drum.YY * Spin * seconds;
        Near(w.Y, 0.002 * Math.Cos(phase), 1e-9);
        Near(w.Z, 0.002 * Math.Sin(phase), 1e-9);
        Near(w.X, Spin, 1e-14);
    }
}
