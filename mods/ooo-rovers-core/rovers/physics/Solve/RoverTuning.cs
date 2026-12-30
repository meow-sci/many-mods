namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Multipliers for terrain grip across the tread, its elastic response and the steering aid's curvature cap.</summary>
public readonly record struct RoverTuning(float LateralGrip, float LateralResponse, float SteeringAtSpeed,
    float SpeedGrip = RoverTuning.DefaultSpeedGrip)
{
    public const float MinGrip = 0.5f, MaxGrip = 1.5f;
    public const float MinResponse = 0.5f, MaxResponse = 2f;
    public const float MinSteering = 0.25f, MaxSteering = 1.5f;
    public const float MinSpeedGrip = 1f, DefaultSpeedGrip = 3f, MaxSpeedGrip = 5f;
    public const float GripStartSpeed = 1f, GripFullSpeed = 6f;
    public static readonly RoverTuning Default = new(1, 1, 1);

    /// <summary>Multiplier for lateral stiffness at planar chassis speed (m/s) and local gravity (m/s²).</summary>
    public float GripAtSpeed(float speed, float gravity)
    {
        // Compare turns at equal v²/g. Stronger gravity already provides more grip at the same speed.
        const float lunarGravity = 1.62f;
        float scale = MathF.Sqrt(MathF.Max(1, gravity / lunarGravity));
        float t = Math.Clamp((speed / scale - GripStartSpeed) / (GripFullSpeed - GripStartSpeed), 0, 1);
        return 1 + (SpeedGrip - 1) * t * t * (3 - 2 * t);
    }

    internal RoverTuning Clamped() => new(
        Clamp(LateralGrip, MinGrip, MaxGrip),
        Clamp(LateralResponse, MinResponse, MaxResponse),
        Clamp(SteeringAtSpeed, MinSteering, MaxSteering),
        Clamp(SpeedGrip, MinSpeedGrip, MaxSpeedGrip));

    private static float Clamp(float value, float min, float max) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : 1;
}
