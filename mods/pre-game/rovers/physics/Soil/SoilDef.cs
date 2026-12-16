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
/// <param name="DigRate">Depth dug per metre of slip the soil cannot hold, at high pressure.</param>
/// <param name="DenseDepth">Sinkage, m, below which the soil packs dense: Bekker's pressure is multiplied by
/// exp(((z - D) / (D / 2))^2) beyond it. 0 for none.</param>
public sealed record SoilDef(string Id, float N, float Kc, float Kphi, float Cohesion, float Phi, float ShearLength,
    float Density, float Rebound, float DigRate, float DenseDepth = 0.12f);
