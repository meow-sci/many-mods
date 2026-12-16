using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// The driver aids of docs/rovers/physics.md, "Drivetrain", as pure functions; each can be switched off in
/// <see cref="DriveCommand.Aids"/>.
/// </summary>
public static class DriverAids
{
    /// <summary>The traction limit holds the wheels' slip near this.</summary>
    public const float TargetSlip = 0.3f;

    /// <summary>The steering limit keeps the sideways acceleration at this share of what tips the rover.</summary>
    public const float TipShare = 0.7f;

    /// <summary>Below this speed the steering limit leaves the wheel alone, m/s.</summary>
    public const float SteerLimitSpeed = 0.5f;

    /// <summary>Downhill hold brakes when the rover is slower than this and the driver asks for nothing, m/s.</summary>
    public const float HoldSpeed = 0.3f;

    /// <summary>Speed under which slip is measured against this speed, m/s.</summary>
    public const float SlipFloor = 0.3f;

    private const float TractionDrop = 6f;     // per second, per unit of slip over the target
    private const float TractionRecover = 2f;  // per second, while the slip is under the target
    private const float TractionFloor = 0.05f;

    /// <summary>
    /// Sideways acceleration that lifts the inner wheels: gravity times half the track over the centre of mass's height
    /// above the ground, m/s2.
    /// </summary>
    public static float TipAcceleration(float gravity, float halfTrack, float height) =>
        height > 1e-3f ? MathF.Max(gravity, 0) * halfTrack / height : float.MaxValue;

    /// <summary>The tightest curvature (1/m) the steering limit allows at <paramref name="speed"/>.</summary>
    public static float CurvatureLimit(float speed, float tipAcceleration)
    {
        if (MathF.Abs(speed) < SteerLimitSpeed) return float.MaxValue;
        return TipShare * tipAcceleration / (speed * speed);
    }

    /// <summary>
    /// The traction limit's share of the drive torque for one wheel, moved one step: it falls quickly while the wheel
    /// slips more than <see cref="TargetSlip"/> and comes back slowly below it. A wheel in the air may spin freely.
    /// </summary>
    public static float Traction(float share, float slip, bool touching, float dt)
    {
        if (!touching) return MathF.Min(1, share + 4 * TractionRecover * dt);
        float over = MathF.Abs(slip) - TargetSlip;
        share = over > 0 ? share - TractionDrop * over * dt : share + TractionRecover * dt;
        return Math.Clamp(share, TractionFloor, 1);
    }

    /// <summary>
    /// Slip of a wheel on a contact with normal <paramref name="normal"/> (toward the wheel):
    /// (tread speed - hub speed along the tread) over the larger, positive while the wheel drives harder than it rolls.
    /// </summary>
    public static float Slip(float spin, float radius, Vector3 axle, Vector3 normal, Vector3 hubVelocity)
    {
        Vector3 along = Vector3.Cross(axle, normal);
        float length = along.Length();
        if (!(length > 1e-3f)) return 0;
        float tread = spin * radius, hub = Vector3.Dot(hubVelocity, along / length);
        // Below a walking pace slip is measured against that pace: a wheel starting from rest is not "all slip".
        float larger = MathF.Max(MathF.Max(MathF.Abs(tread), MathF.Abs(hub)), SlipFloor);
        return (tread - hub) / larger;
    }

    /// <summary>
    /// Downhill hold: full brake while the driver asks for nothing and the rover is all but stopped; once on
    /// (<paramref name="holding"/>) it stays on until the driver asks for something, so a rover that lurches while it
    /// settles stays parked.
    /// </summary>
    public static bool Hold(in DriveCommand command, float speed, bool holding) =>
        (command.Aids & DriveAids.DownhillHold) != 0 && MathF.Abs(command.Throttle) < 0.02f && MathF.Abs(command.Spin) < 0.02f
        && MathF.Abs(command.Crab) < 0.02f && command.Brake < 0.02f && (holding || speed < HoldSpeed);
}
