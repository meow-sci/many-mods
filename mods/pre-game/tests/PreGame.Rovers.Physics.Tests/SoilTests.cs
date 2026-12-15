using MeowSci.PreGame.Rovers.Lab;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>The soils and the pressure table (docs/rovers/physics.md, "Soil" and "Soils").</summary>
internal static class SoilTests
{
    public static readonly (string, Action)[] All =
    [
        ("Soils_for_bodies", Soils_for_bodies),
        ("Pressure_table_balances_soil_and_tread", Pressure_table_balances_soil_and_tread),
        ("Pressure_slope_is_the_derivative", Pressure_slope_is_the_derivative),
        ("Unloading_springs_back_by_the_tread_and_a_little_soil", Unloading_springs_back_by_the_tread_and_a_little_soil),
    ];

    private static void Soils_for_bodies()
    {
        Check.True(Soils.ForBody("Luna", false) == Soils.Luna, "Luna");
        Check.True(Soils.ForBody("Mars", true) == Soils.Mars, "Mars");
        Check.True(Soils.ForBody("Earth", true) == Soils.Earth, "Earth");
        Check.True(Soils.ForBody("Ceres", false) == Soils.Luna, "an unlisted airless body is lunar");
        Check.True(Soils.ForBody("Titan", true) == Soils.Earth, "an unlisted body with air is earthen");
    }

    /// <summary>At every overlap the soil pressure at sinkage z equals the tread pressure at give d - z.</summary>
    private static void Pressure_table_balances_soil_and_tread()
    {
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        {
            var table = new PressureTable(wheel, soil);
            double soilModulus = soil.Kc / wheel.Width + soil.Kphi;
            double carcass = wheel.RadialStiffness / (wheel.Width * 0.5 * wheel.Radius);
            for (float d = 0.0005f; d < 0.1f * wheel.Radius; d *= 1.7f)
            {
                float p = table.Pressure(d, out _);
                float z = table.SoilShare(d);
                double soilPressure = soilModulus * Math.Pow(z, soil.N);
                double treadPressure = carcass * (d - z);
                string at = $"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm";
                Check.Near($"{at}: soil pressure / table", soilPressure / p, 1, 0.01);
                if (wheel.StopTravel <= 0 || d - z < wheel.StopTravel)
                    Check.Near($"{at}: tread pressure / table", treadPressure / p, 1, 0.01);
            }
        }
    }

    private static void Pressure_slope_is_the_derivative()
    {
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        {
            var table = new PressureTable(wheel, soil);
            float previous = 0;
            for (float d = 0.0002f; d < 0.7f * wheel.Radius; d *= 1.15f)
            {
                float h = 1e-3f * d;
                float p = table.Pressure(d, out float slope);
                float give = d - table.SoilShare(d);
                bool nearStop = wheel.StopTravel > 0 && MathF.Abs(give - wheel.StopTravel) < 0.1f * wheel.StopTravel;
                float numeric = (table.Pressure(d + h, out _) - table.Pressure(d - h, out _)) / (2 * h);
                // The inner stop is a kink the table rounds over a node or two; away from it the slope is exact.
                if (!nearStop) Check.Near($"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm: slope / numeric", slope / numeric, 1, 0.02);
                Check.True(p > previous, $"{wheel.Id} on {soil.Id}: pressure rises at {d * 1000:F2} mm");
                previous = p;
            }
            Check.True(table.Pressure(0, out float s0) == 0 && s0 == 0, "nothing at zero overlap");
            Check.True(table.Pressure(-0.01f, out _) == 0, "nothing without overlap");
        }
    }

    private static void Unloading_springs_back_by_the_tread_and_a_little_soil()
    {
        var table = new PressureTable(LabWheels.Mesh, Soils.Luna);
        float deepest = 0.03f;
        float pDeep = table.Pressure(deepest, out _);
        Check.Near("unload at the deepest point", table.Unload(deepest, deepest, out _), pDeep, 1e-3 * pDeep);
        float z = table.SoilShare(deepest);
        float give = deepest - z;
        float reach = give + Soils.Luna.Rebound * z;
        Check.Near("half way back", table.Unload(deepest - 0.5f * reach, deepest, out float slope), 0.5 * pDeep, 0.01 * pDeep);
        Check.Near("unloading slope", slope, pDeep / reach, 0.01 * pDeep / reach);
        Check.True(table.Unload(deepest - 1.01f * reach, deepest, out _) == 0, "the tread has left the soil");
        Check.True(table.Unload(0.04f, deepest, out _) == table.Pressure(0.04f, out _), "deeper than before loads again");
    }
}
