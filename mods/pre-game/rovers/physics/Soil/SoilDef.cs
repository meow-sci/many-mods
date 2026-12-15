namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// Constants of one soil (docs/rovers/physics.md, "Soils"). SI units, <paramref name="Phi"/> in radians.
/// </summary>
/// <param name="N">Bekker sinkage exponent.</param>
/// <param name="Kc">Cohesive modulus, N/m^(n+1).</param>
/// <param name="Kphi">Frictional modulus, N/m^(n+2).</param>
/// <param name="Cohesion">c, Pa.</param>
/// <param name="Phi">Internal friction angle, rad.</param>
/// <param name="ShearLength">Janosi shear deformation modulus K, m.</param>
/// <param name="Density">Bulk density, kg/m3.</param>
/// <param name="Rebound">Share of the soil's sinkage that springs back when unloaded.</param>
/// <param name="SlipSinkage">How much a fully sheared patch loses of its bearing pressure.</param>
public sealed record SoilDef(string Id, float N, float Kc, float Kphi, float Cohesion, float Phi, float ShearLength,
    float Density, float Rebound, float SlipSinkage);
