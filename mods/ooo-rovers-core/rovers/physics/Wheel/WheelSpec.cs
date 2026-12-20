namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// A wheel as the physics sees it (docs/rovers/parts.md, "Wheels"). SI units.
/// </summary>
/// <param name="CrownDrop">How much smaller the radius is at the outer slices (0.36 of the width from the middle).</param>
/// <param name="SpinInertia">About the axle, kg m2.</param>
/// <param name="RadialStiffness">Tread give, N/m, used up to <paramref name="StopTravel"/>.</param>
/// <param name="StopTravel">Tread deflection where the inner stop is met; 0 or less for none.</param>
/// <param name="StopStiffness">Radial stiffness on the inner stop, N/m.</param>
/// <param name="GrouserHeight">Height of each grouser, m.</param>
/// <param name="RockGrip">Friction against rock, grousers catching edges included.</param>
/// <param name="RollingResistance">Internal rolling loss coefficient (bearings, tread flexing).</param>
public sealed record WheelSpec(string Id, float Radius, float Width, float CrownDrop, float Mass, float SpinInertia,
    float RadialStiffness, float StopTravel, float StopStiffness, int Grousers, float GrouserHeight, float RockGrip,
    float RollingResistance)
{
    /// <summary>Geometrically similar tread of the same material and density, at its instance scale.</summary>
    internal WheelSpec AtScale(float scale)
    {
        if (scale == 1) return this;
        float area = scale * scale, volume = area * scale;
        return this with
        {
            Radius = Radius * scale, Width = Width * scale, CrownDrop = CrownDrop * scale,
            Mass = Mass * volume, SpinInertia = SpinInertia * volume * area,
            RadialStiffness = RadialStiffness * scale, StopTravel = StopTravel * scale,
            StopStiffness = StopStiffness * scale, GrouserHeight = GrouserHeight * scale,
        };
    }
}
