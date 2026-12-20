namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Multipliers for terrain grip across the tread, its elastic response and the steering aid's curvature cap.</summary>
public readonly record struct RoverTuning(float LateralGrip, float LateralResponse, float SteeringAtSpeed)
{
    public const float MinGrip = 0.5f, MaxGrip = 1.5f;
    public const float MinResponse = 0.5f, MaxResponse = 2f;
    public const float MinSteering = 0.25f, MaxSteering = 1f;
    public static readonly RoverTuning Default = new(1, 1, 1);

    internal RoverTuning Clamped() => new(
        Clamp(LateralGrip, MinGrip, MaxGrip),
        Clamp(LateralResponse, MinResponse, MaxResponse),
        Clamp(SteeringAtSpeed, MinSteering, MaxSteering));

    private static float Clamp(float value, float min, float max) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : 1;
}
