using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

public static partial class MotorSettings
{
    public const int SchemaNow = 2;
    public const float LeastSpeed = 0.1f, LeastChange = 0.05f, MostChange = 20;

    /// <summary>MaxTurn and NoLoadSpeed in rad/s, SpeedChange in m/s per second, StallTorque in N m.
    /// NaN denotes the rated/default value. MaxTurn is the separate set-speed governor.</summary>
    public sealed record Values(float MaxTurn = float.NaN, float SpeedChange = float.NaN,
        float StallTorque = float.NaN, float NoLoadSpeed = float.NaN)
    {
        public bool IsDefault => float.IsNaN(MaxTurn) && float.IsNaN(SpeedChange)
            && float.IsNaN(StallTorque) && float.IsNaN(NoLoadSpeed);

        public MotorSpec Effective(MotorSpec rated)
        {
            MotorSpec motor = rated.Overdrive(StallTorque, NoLoadSpeed);
            return float.IsFinite(SpeedChange) ? motor with { SpeedChange = Math.Clamp(SpeedChange, LeastChange, MostChange) } : motor;
        }

        public float Top(MotorSpec effective, float radius)
        {
            return SetSpeed.Top(effective, radius, MaxTurn, LeastSpeed);
        }
    }

}
