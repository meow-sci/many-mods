namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>The soils of docs/rovers/physics.md, one per body.</summary>
public static class Soils
{
    private const float Deg = MathF.PI / 180f;

    // Tuned to the LRV wheel's measured pull against slip and VIPER's slip on slopes (docs/rovers/physics.md, Soils).
    public static readonly SoilDef Luna = new("luna", N: 1.0f, Kc: 1_400f, Kphi: 250_000f, Cohesion: 170f, Phi: 35f * Deg,
        ShearLength: 0.05f, Density: 1_600f, Rebound: 0.05f, DigRate: 0.01f,
        SteeringLimitG: 0.50f, LateralGrip: 1.40f, LateralResponse: 3f, ResponseRampSpeed: 0.5f);

    public static readonly SoilDef Mars = new("mars", N: 1.1f, Kc: 6_000f, Kphi: 1_500_000f, Cohesion: 600f, Phi: 33f * Deg,
        ShearLength: 0.016f, Density: 1_500f, Rebound: 0.06f, DigRate: 0.01f,
        SteeringLimitG: 0.60f, LateralGrip: 1.25f, LateralResponse: 1.5f);

    public static readonly SoilDef Earth = new("earth", N: 0.75f, Kc: 12_000f, Kphi: 2_600_000f, Cohesion: 4_000f, Phi: 31f * Deg,
        ShearLength: 0.010f, Density: 1_750f, Rebound: 0.12f, DigRate: 0.01f,
        SteeringLimitG: 0.75f, LateralGrip: 1.20f, LateralResponse: 1.4f);

    /// <summary>Mars and Earth by name; every other body takes Earth's soil if it has air, the Moon's if not.</summary>
    public static SoilDef ForBody(string id, bool hasAir)
    {
        if (string.Equals(id, "Mars", StringComparison.OrdinalIgnoreCase)) return Mars;
        if (string.Equals(id, "Earth", StringComparison.OrdinalIgnoreCase)) return Earth;
        if (string.Equals(id, "Luna", StringComparison.OrdinalIgnoreCase)) return Luna;
        return hasAir ? Earth : Luna;
    }
}
