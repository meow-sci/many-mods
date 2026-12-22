using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>The soils and the pressure table (docs/rovers/physics.md, "Soil" and "Soils").</summary>
internal static class SoilTests
{
    public static readonly (string, Action)[] All =
    [
        ("Soils_for_bodies", Soils_for_bodies),
        ("Pressure_table_balances_soil_and_tread", Pressure_table_balances_soil_and_tread),
        ("Pressure_slope_is_the_derivative", Pressure_slope_is_the_derivative),
        ("Unloading_springs_back_by_the_tread_and_a_little_soil", Unloading_springs_back_by_the_tread_and_a_little_soil),
        ("Dense_layer_leaves_driving_alone", Dense_layer_leaves_driving_alone),
        ("Dense_layer_stops_hard_landings", Dense_layer_stops_hard_landings),
        ("Tread_give_stiffens_toward_the_rim", Tread_give_stiffens_toward_the_rim),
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
            for (float d = 0.0005f; d < MathF.Max(0.1f * wheel.Radius, 3 * soil.DenseDepth); d *= 1.7f)
            {
                float p = table.Pressure(d, out _);
                float z = table.SoilShare(d);
                double dense = (z - soil.DenseDepth) / (0.5 * soil.DenseDepth);
                double soilPressure = soilModulus * Math.Pow(z, soil.N) * (z > soil.DenseDepth ? Math.Exp(dense * dense) : 1);
                // The inner stop is a kink the table rounds over a node or two (see Pressure_slope_is_the_derivative).
                bool nearStop = wheel.StopTravel > 0 && MathF.Abs(d - z - wheel.StopTravel) < 0.1f * wheel.StopTravel;
                double treadPressure = WheelGive.Force(wheel, d - z, out _) / (wheel.Width * 0.5 * wheel.Radius);
                string at = $"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm";
                Check.Near($"{at}: soil pressure / table", soilPressure / p, 1, nearStop ? 0.02 : 0.01);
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
            for (float d = 0.0002f; d < MathF.Max(0.7f * wheel.Radius, 3.2f * soil.DenseDepth); d *= 1.15f)
            {
                float h = 1e-3f * d;
                float p = table.Pressure(d, out float slope);
                float give = d - table.SoilShare(d);
                bool nearStop = wheel.StopTravel > 0 && MathF.Abs(give - wheel.StopTravel) < 0.1f * wheel.StopTravel;
                float numeric = (table.Pressure(d + h, out _) - table.Pressure(d - h, out _)) / (2 * h);
                // The inner stop is a kink the table rounds over a node or two; away from it the slope is exact.
                // Deep in the dense layer the soil is all but rigid and the pressure the tread's straight line: a float
                // difference of it loses most digits, so compare there to a tenth.
                bool rigid = table.SoilShare(d) > 1.5f * soil.DenseDepth;
                if (!nearStop && rigid) Check.Near($"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm: slope / numeric", slope / numeric, 1, 0.1);
                if (!nearStop && !rigid) Check.Near($"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm: slope / numeric", slope / numeric, 1, 0.02);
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

    /// <summary>
    /// The dense layer under the soil changes nothing while the soil is sunk no deeper than 0.9 of its dense depth (10 cm
    /// and more on every soil): the pressure and the sinkage there are exactly those without it, over the table's first
    /// 0.6 wheel radii of overlap.
    /// </summary>
    private static void Dense_layer_leaves_driving_alone()
    {
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        {
            Check.True(soil.DenseDepth >= 0.1f && soil.DenseDepth <= 0.3f, $"{soil.Id}: dense within 10 to 30 cm ({soil.DenseDepth} m)");
            var table = new PressureTable(wheel, soil);
            var plain = new PressureTable(wheel, soil with { DenseDepth = 0 });
            int compared = 0;
            // Past 0.6 radii of overlap the table without it went on as a straight line; with it, Bekker's curve goes on.
            // The table's last cubic below the dense depth reaches a node past it, hence 0.9.
            for (float d = 0.0002f; plain.SoilShare(d) <= 0.9f * soil.DenseDepth && d < 0.6f * wheel.Radius; d *= 1.02f, compared++)
            {
                bool same = table.Pressure(d, out float slope) == plain.Pressure(d, out float plainSlope) && slope == plainSlope
                            && table.SoilShare(d) == plain.SoilShare(d);
                if (!same) Check.True(false, $"{wheel.Id} on {soil.Id} at {d * 1000:F2} mm: same as without the dense layer");
            }
            Check.True(compared > 100, $"{wheel.Id} on {soil.Id}: compared over the driving range");
        }
        Report($"pressure and sinkage unchanged while the soil sinks up to 0.9 of the dense depth (luna {Soils.Luna.DenseDepth * 100:F0} cm, " +
               $"mars {Soils.Mars.DenseDepth * 100:F0} cm, earth {Soils.Earth.DenseDepth * 100:F0} cm)");
    }

    /// <summary>
    /// A wheel carrying a quarter of its typical rover, landing flat at 10 and 30 m/s: the soil takes the energy within
    /// 2.5 dense depths of sinkage on every soil (real regolith is dense within 10 to 30 cm). What the tread itself gives
    /// on top is reported, with how deep the hub would go on rigid ground.
    /// </summary>
    private static void Dense_layer_stops_hard_landings()
    {
        foreach (var (soil, g) in new[] { (Soils.Earth, 9.81f), (Soils.Mars, 3.71f), (Soils.Luna, 1.62f) })
        foreach (var wheel in LabWheels.All)
        {
            float mass = LabWheels.TypicalMass(wheel) / 4;
            string line = $"{wheel.Id} on {soil.Id}, {mass:F0} kg:";
            foreach (float speed in new[] { 10f, 30f })
            {
                var (depth, sinkage) = Landing(wheel, soil, g, mass, speed);
                var (rigid, _) = Landing(wheel, soil with { Kc = 0, Kphi = 1e12f }, g, mass, speed);
                line += $" {speed} m/s: hub {depth / wheel.Radius:F2} R down, soil {sinkage * 100:F0} cm (rigid ground {rigid / wheel.Radius:F2} R);";
                Check.Below($"{wheel.Id} on {soil.Id} at {speed} m/s: soil sinkage / dense depth", sinkage / soil.DenseDepth, 2.5);
            }
            Report(line);
        }

        // Hub travel (m) that takes the landing's energy, pushing the wheel straight down, and the soil's share of it.
        static (float Depth, float Sinkage) Landing(WheelSpec wheel, SoilDef soil, float g, float mass, float speed)
        {
            var rig = new WheelRig(wheel, soil, g, mass * g);
            float energy = 0.5f * mass * speed * speed, work = 0, depth = 0, step = wheel.Radius / 2000, previous = 0;
            while (work < energy + mass * g * depth && depth < 3 * wheel.Radius)
            {
                depth += step;
                rig.Hub.X = wheel.Radius - depth;
                rig.State = default;
                float force = Vector3.Dot(rig.Probe().Force, WheelRig.Up);
                work += 0.5f * (force + previous) * step;
                previous = force;
            }
            return (depth, rig.Table.SoilShare(depth));
        }
    }

    private static void Report(string line) => Console.WriteLine($"     {line}");

    /// <summary>
    /// WheelGive: the plain springs bit for bit before the stiffening starts; past it force and stiffness are continuous,
    /// the stiffness is the derivative, reaches RimStiffening times at the rim, and Energy is the integral of Force.
    /// </summary>
    private static void Tread_give_stiffens_toward_the_rim()
    {
        foreach (var wheel in LabWheels.All)
        {
            float k = wheel.RadialStiffness, stop = wheel.StopTravel, stopK = MathF.Max(wheel.StopStiffness, k), rim = WheelGive.Rim(wheel);
            float start = stop > 0 ? stop : 0, onset = start + 0.6f * (rim - start);
            for (float t = 1e-4f; t < onset; t *= 1.05f)
            {
                float plain = stop > 0 && t > stop ? k * stop + stopK * (t - stop) : k * t;
                if (WheelGive.Force(wheel, t, out _) != plain) Check.True(false, $"{wheel.Id} at {t * 1000:F2} mm: plain spring");
            }
            float last = 0, lastSlope = 0;
            for (float t = onset - 0.01f * rim; t < rim * 1.3f; t += 0.002f * rim)
            {
                float f = WheelGive.Force(wheel, t, out float slope);
                float h = 1e-4f * rim;
                float numeric = (WheelGive.Force(wheel, t + h, out _) - WheelGive.Force(wheel, t - h, out _)) / (2 * h);
                Check.Near($"{wheel.Id} at {t * 1000:F2} mm: stiffness / numeric", slope / numeric, 1, 0.01);
                if (last > 0) Check.Below($"{wheel.Id} at {t * 1000:F2} mm: stiffness step", MathF.Abs(slope - lastSlope) / slope, 0.2);
                last = f;
                lastSlope = slope;
            }
            WheelGive.Force(wheel, rim * 1.01f, out float atRim);
            Check.Near($"{wheel.Id}: stiffness past the rim / last spring", atRim / (stop > 0 ? stopK : k), WheelGive.RimStiffening, 0.01);
            double integral = 0;
            float end = rim * 1.2f;
            for (int i = 0; i < 20000; i++)
            {
                float t = (i + 0.5f) * end / 20000;
                integral += WheelGive.Force(wheel, t, out _) * end / 20000;
            }
            Check.Near($"{wheel.Id}: energy / integral of force", WheelGive.Energy(wheel, end) / integral, 1, 0.002);
        }
        Report($"tread give: plain springs before the stiffening, continuous after, {WheelGive.RimStiffening} times stiffer at the rim " +
               $"({WheelGive.RimPastStop} R past the stop, {WheelGive.RimSolid} R without one)");
    }
}
