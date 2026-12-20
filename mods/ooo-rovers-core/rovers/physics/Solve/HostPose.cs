using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// What the host does to the chassis after a step (docs/rovers/physics.md, "Handing the velocity back"): a body with
/// no Bepu constraint turns by the rate it was given, then the gyroscopic step of
/// <c>ConserveMomentumWithGyroscopicTorque</c> changes that rate at the new pose. The solver predicts both, so the
/// rate it hands back arrives as the momentum it means. Headless hosts (checks, the lab) step the chassis with these
/// two, in this order, to behave as the game does.
/// </summary>
public static class HostPose
{
    /// <summary>Bepu's <c>PoseIntegration.Integrate</c>: q' = dq(w dt) q, with Bepu's own sine and cosine.</summary>
    public static Quaternion Turn(Quaternion q, Vector3 w, float dt)
    {
        float length = w.Length();
        if (!(length > 1e-15f)) return q;
        float half = length * dt * 0.5f;
        Vector3 axis = w * (Sin(half) / length);
        var dq = new Quaternion(axis, Cos(half));
        return Quaternion.Normalize(Quaternion.Concatenate(q, dq));
    }

    /// <summary>
    /// Bepu's <c>IntegrateAngularVelocityConserveMomentumWithGyroscopicTorque</c> at the turned pose: in body axes
    /// w' = w - J^-T dt (I w x w), J = I + dt ([w]x I - [I w]x), one Newton step as Bepu takes it.
    /// </summary>
    public static Vector3 Gyro(Quaternion q, Vector3 w, Matrix4x4 inertia, float dt) => Gyro(q, w, Sym3.FromMatrix(inertia), dt);

    internal static Vector3 Gyro(Quaternion q, Vector3 w, in Sym3 inertia, float dt)
    {
        Vector3 wl = Vector3.Transform(w, Quaternion.Conjugate(q));
        Vector3 ll = inertia.Mul(wl);
        Vector3 residual = dt * Vector3.Cross(ll, wl);
        // J, row by row: I + dt ([wl]x I - [ll]x).
        Vector3 i0 = new(inertia.XX, inertia.XY, inertia.XZ), i1 = new(inertia.XY, inertia.YY, inertia.YZ),
            i2 = new(inertia.XZ, inertia.YZ, inertia.ZZ);
        // [a]x I: row r is (a x I e_c) over columns c, i.e. rows of the cross with each column of I (I is symmetric).
        Vector3 c0 = Vector3.Cross(wl, i0), c1 = Vector3.Cross(wl, i1), c2 = Vector3.Cross(wl, i2);
        var j = new Matrix4x4(
            inertia.XX + dt * c0.X, inertia.XY + dt * (c1.X + ll.Z), inertia.XZ + dt * (c2.X - ll.Y), 0,
            inertia.XY + dt * (c0.Y - ll.Z), inertia.YY + dt * c1.Y, inertia.YZ + dt * (c2.Y + ll.X), 0,
            inertia.XZ + dt * (c0.Z + ll.Y), inertia.YZ + dt * (c1.Z - ll.X), inertia.ZZ + dt * c2.Z, 0,
            0, 0, 0, 1);
        if (!Matrix4x4.Invert(j, out var inverse)) return w;
        // Row-vector Transform is v J^-1 = J^-T v, which is what Bepu applies.
        Vector3 step = Vector3.Transform(residual, inverse);
        Vector3 turned = Vector3.Transform(wl - step, q);
        return float.IsFinite(turned.X + turned.Y + turned.Z) ? turned : w;
    }

    // Bepu's MathHelper.Sin and Cos (rational fits), so the predicted pose is the host's to the last bit or two.
    public static float Sin(float x)
    {
        float turns = x * (1f / (2f * MathF.PI));
        float a = (turns - MathF.Floor(turns)) * (MathF.PI * 2f);
        float r = a > 4.712389f ? MathF.PI * 2f - a : a > MathF.PI ? a - MathF.PI : a > MathF.PI / 2f ? MathF.PI - a : a;
        float num = ((((0.004050771f * r - 0.0066858153f) * r - 0.13993701f) * r + 0.061745625f) * r + 1f) * r;
        float den = ((((9.0183705E-05f * r + 0.00017007842f) * r + 0.0036060144f) * r + 0.026729437f) * r + 0.06174565f) * r + 1f;
        float s = num / den;
        return a > MathF.PI ? -s : s;
    }

    public static float Cos(float x)
    {
        float turns = x * (1f / (2f * MathF.PI));
        float a = (turns - MathF.Floor(turns)) * (MathF.PI * 2f);
        float r = a > 4.712389f ? MathF.PI * 2f - a : a > MathF.PI ? a - MathF.PI : a > MathF.PI / 2f ? MathF.PI - a : a;
        float num = ((((-0.0034363084f * r + 0.021317031f) * r + 0.069558434f) * r - 0.45780882f) * r - 0.15082368f) * r + 1f;
        float den = ((((-7.650399E-05f * r + 0.0007451378f) * r - 0.0058532106f) * r + 0.042191166f) * r - 0.15082368f) * r + 1f;
        float c = num / den;
        return a > MathF.PI / 2f && a < 4.712389f ? -c : c;
    }
}
