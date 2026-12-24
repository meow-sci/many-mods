using System;

namespace MeowSci.Home2.Core;

/// <summary>A symmetric 3 by 3 matrix in doubles: a body's inertia about its centre of mass, or the inverse of it.</summary>
internal readonly record struct Moments(double XX, double YX, double YY, double ZX, double ZY, double ZZ)
{
    public static Moments operator +(Moments a, Moments b)
        => new(a.XX + b.XX, a.YX + b.YX, a.YY + b.YY, a.ZX + b.ZX, a.ZY + b.ZY, a.ZZ + b.ZZ);

    public Vec3 Apply(Vec3 v) => new(XX * v.X + YX * v.Y + ZX * v.Z, YX * v.X + YY * v.Y + ZY * v.Z, ZX * v.X + ZY * v.Y + ZZ * v.Z);

    /// <summary>
    /// The inverse. The game works it out in floats, where the determinant on the way is infinite once the three moments' product
    /// passes 3.4e38 (the drum's is 1e40), and gets 0. The inverse itself, about 1e-14, fits a float well.
    /// </summary>
    public Moments Inverse()
    {
        double a = YY * ZZ - ZY * ZY, b = ZY * ZX - ZZ * YX, c = YX * ZY - ZX * YY;
        double scale = 1.0 / (a * XX + b * YX + c * ZX);
        return new Moments(a * scale, b * scale, (ZZ * XX - ZX * ZX) * scale, c * scale, (ZX * YX - XX * ZY) * scale, (XX * YY - YX * YX) * scale);
    }
}

/// <summary>An attitude: the rotation from body to space, as a unit quaternion.</summary>
internal readonly record struct Attitude(double X, double Y, double Z, double W)
{
    public Vec3 Rotate(Vec3 v)
    {
        var axis = new Vec3(X, Y, Z);
        Vec3 t = 2.0 * Vec3.Cross(axis, v);
        return v + W * t + Vec3.Cross(axis, t);
    }

    public Vec3 RotateBack(Vec3 v) => new Attitude(-X, -Y, -Z, W).Rotate(v);

    /// <summary>How fast the four numbers change while the body turns at these rates about its own axes.</summary>
    public Attitude Change(Vec3 w) => new(
        0.5 * (W * w.X + Y * w.Z - Z * w.Y), 0.5 * (W * w.Y + Z * w.X - X * w.Z),
        0.5 * (W * w.Z + X * w.Y - Y * w.X), 0.5 * (-X * w.X - Y * w.Y - Z * w.Z));

    public Attitude Plus(double h, Attitude d) => new(X + h * d.X, Y + h * d.Y, Z + h * d.Z, W + h * d.W);

    public Attitude Unit()
    {
        double s = 1.0 / Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return new Attitude(s * X, s * Y, s * Z, s * W);
    }
}

/// <summary>
/// Turns a rigid body under a torque, all in doubles. The game keeps turning rates in doubles too, but takes them through the
/// inertia and its inverse as floats twice a step. That rounds a rate by up to 1 part in 10^7 each time, a thousand times
/// more than a ship's thrusters change the drum's in that step.
/// </summary>
internal static class RigidTurn
{
    /// <summary>The most a body may turn in one Runge-Kutta step, rad.</summary>
    private const double MaxArc = 0.02;
    private const int MaxSteps = 2000;

    /// <param name="rates">Turning rates about the body's own axes, rad/s.</param>
    /// <param name="torque">About the body's own axes and turning with it, as a thruster's does, N m.</param>
    public static (Attitude Attitude, Vec3 Rates) Step(Attitude attitude, Vec3 rates, in Moments inertia, Vec3 torque, double seconds)
    {
        Moments body = inertia, inverse = inertia.Inverse();
        int steps = Math.Clamp((int)Math.Ceiling(rates.Length * seconds / MaxArc), 1, MaxSteps);
        double h = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            Vec3 a1 = Acceleration(rates);
            Attitude q1 = attitude.Change(rates);
            Vec3 w2 = rates + 0.5 * h * a1;
            Vec3 a2 = Acceleration(w2);
            Attitude q2 = attitude.Plus(0.5 * h, q1).Change(w2);
            Vec3 w3 = rates + 0.5 * h * a2;
            Vec3 a3 = Acceleration(w3);
            Attitude q3 = attitude.Plus(0.5 * h, q2).Change(w3);
            Vec3 w4 = rates + h * a3;
            Vec3 a4 = Acceleration(w4);
            Attitude q4 = attitude.Plus(h, q3).Change(w4);
            rates += h / 6.0 * (a1 + 2.0 * a2 + 2.0 * a3 + a4);
            attitude = attitude.Plus(h / 6.0, q1).Plus(h / 3.0, q2).Plus(h / 3.0, q3).Plus(h / 6.0, q4).Unit();
        }
        return (attitude, rates);

        Vec3 Acceleration(Vec3 w) => inverse.Apply(torque - Vec3.Cross(w, body.Apply(w)));
    }
}
