using System.Diagnostics;
using System.Numerics;
using MeowSci.PreGame.Rovers.Lab;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>One wheel on soil: the single-wheel rows of docs/rovers/physics.md "Checks", plus the solver's needs.</summary>
internal static class TreadTests
{
    private const float MoonG = 1.62f, MarsG = 3.71f, EarthG = 9.81f;
    private const float Deg = MathF.PI / 180f;

    private static readonly WheelSpec Lrv = LabWheels.Mesh;
    private static readonly WheelSpec Curiosity = LabWheels.Chevron;

    /// <summary>VIPER's wheel: 0.5 m to the grouser tips, 0.2 m wide, 24 grousers of 25 mm.</summary>
    private static readonly WheelSpec Viper = new("Viper", Radius: 0.225f, Width: 0.2f, CrownDrop: 0.005f, Mass: 4f,
        SpinInertia: 0.15f, RadialStiffness: 100_000f, StopTravel: 0, StopStiffness: 0, Grousers: 24, GrouserHeight: 0.025f,
        RockGrip: 0.7f, RollingResistance: 0.01f);

    /// <summary>A floor that does not give: only the tread deflects.</summary>
    private static readonly SoilDef HardFloor = new("hard-floor", N: 1, Kc: 0, Kphi: 1e11f, Cohesion: 0, Phi: 35 * Deg,
        ShearLength: 0.001f, Density: 2000, Rebound: 1, SlipSinkage: 0);

    public static readonly (string, Action)[] All =
    [
        ("Lrv_wheel_standing_on_luna", Lrv_wheel_standing_on_luna),
        ("Curiosity_wheel_standing_on_mars", Curiosity_wheel_standing_on_mars),
        ("Vertical_force_against_depth", Vertical_force_against_depth),
        ("Normal_stiffness_is_the_derivative", Normal_stiffness_is_the_derivative),
        ("Shear_stiffness_is_the_secant", Shear_stiffness_is_the_secant),
        ("Lrv_wheel_on_a_hard_floor", Lrv_wheel_on_a_hard_floor),
        ("Drawbar_pull_against_slip", Drawbar_pull_against_slip),
        ("Slip_against_slope", Slip_against_slope),
        ("Firm_ground_grip_at_1g", Firm_ground_grip_at_1g),
        ("Free_rolling", Free_rolling),
        ("Grousers_add_pull", Grousers_add_pull),
        ("Second_pass_in_the_same_rut", Second_pass_in_the_same_rut),
        ("Spun_wheel_digs_and_backs_out", Spun_wheel_digs_and_backs_out),
        ("Coasting_never_gains_energy", Coasting_never_gains_energy),
        ("Knocked_sideways_comes_to_rest", Knocked_sideways_comes_to_rest),
        ("Braked_on_a_slope_holds", Braked_on_a_slope_holds),
        ("Force_is_continuous_over_rut_cells", Force_is_continuous_over_rut_cells),
        ("Bad_input_does_not_stick", Bad_input_does_not_stick),
        ("No_force_without_overlap", No_force_without_overlap),
        ("Same_input_same_bits", Same_input_same_bits),
        ("Evaluate_allocates_nothing", Evaluate_allocates_nothing),
        ("Benchmark", Benchmark),
    ];

    private static void Lrv_wheel_standing_on_luna()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285);
        var r = rig.Settle();
        Report($"LRV on luna, 285 N: sinkage {r.Sinkage * 1000:F1} mm, mean pressure {r.MeanPressure / 1000:F2} kPa, " +
               $"contact {r.ContactLength * 1000:F0} mm, hub drop {(Lrv.Radius - rig.Hub.X) * 1000:F1} mm");
        Check.InRange("sinkage (m)", r.Sinkage, 0.005, 0.030);
        Check.InRange("mean pressure (Pa)", r.MeanPressure, 2000, 8000);
    }

    private static void Curiosity_wheel_standing_on_mars()
    {
        var rig = new WheelRig(Curiosity, Soils.Mars, MarsG, 556);
        var r = rig.Settle();
        Report($"Curiosity on mars, 556 N: sinkage {r.Sinkage * 1000:F1} mm, mean pressure {r.MeanPressure / 1000:F2} kPa, " +
               $"contact {r.ContactLength * 1000:F0} mm");
        Check.InRange("sinkage (m)", r.Sinkage, 0.002, 0.025);
    }

    private static void Vertical_force_against_depth()
    {
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        {
            var rig = new WheelRig(wheel, soil, MoonG, 100);
            float step = 2e-5f * wheel.Radius;
            float previous = 0, previousStiffness = 0;
            for (float drop = -0.01f * wheel.Radius; drop < 0.25f * wheel.Radius; drop += step)
            {
                rig.Hub.X = wheel.Radius - drop;
                var r = rig.Probe();
                float force = Vector3.Dot(r.Force, WheelRig.Up);
                string at = $"{wheel.Id} on {soil.Id}, {drop * 1000:F3} mm";
                if (rig.Hub.X >= wheel.Radius)
                {
                    Check.True(!r.Touching && r.Force == Vector3.Zero, $"{at}: no force without overlap");
                    continue;
                }
                Check.True(force >= previous, $"{at}: force {force:G6} N fell from {previous:G6} N");
                float allowed = 2 * MathF.Max(r.NormalStiffness, previousStiffness) * step + 1e-4f * force + 1e-6f;
                Check.True(force - previous <= allowed, $"{at}: force jumps by {force - previous:G4} N, allowed {allowed:G4}");
                previous = force;
                previousStiffness = r.NormalStiffness;
            }
        }
    }

    /// <summary>The implicit solver needs NormalStiffness to be the true derivative, standing and rolling, sunk and in a rut.</summary>
    private static void Normal_stiffness_is_the_derivative()
    {
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        foreach (bool rolling in new[] { false, true })
        {
            float g = LabWheels.Gravity(soil);
            var rig = new WheelRig(wheel, soil, g, LabWheels.TypicalMass(wheel) * g);
            if (rolling) rig.RunSteady(0.15f, 0.5f, 1.0f);
            else rig.Settle();
            float x0 = rig.Hub.X;
            foreach (float scale in new[] { 0.5f, 1f, 1.5f })
            {
                float drop = (wheel.Radius - x0) * scale;
                float h = 1e-3f * MathF.Max(drop, 1e-3f);
                rig.Hub.X = wheel.Radius - drop;
                var r = rig.Probe();
                rig.Hub.X = wheel.Radius - drop - h;
                float deeper = rig.Probe().NormalForce;
                rig.Hub.X = wheel.Radius - drop + h;
                float shallower = rig.Probe().NormalForce;
                float numeric = (deeper - shallower) / (2 * h) / (r.Normal.X);
                Check.Near($"{wheel.Id} on {soil.Id}, {(rolling ? "rolling" : "standing")}, {drop * 1000:F1} mm: stiffness / numeric",
                    r.NormalStiffness / numeric, 1, 0.05);
            }
        }
    }

    /// <summary>
    /// F_shear = -G B: G B must be the shear force itself. Slip sinkage is switched off so that the pressure stays the same while B
    /// changes, and the force difference is then all shear.
    /// </summary>
    private static void Shear_stiffness_is_the_secant()
    {
        var rig = new WheelRig(Lrv, Soils.Luna with { SlipSinkage = 0 }, MoonG, 285);
        rig.Settle();
        var baseline = rig.Probe();
        Check.True(baseline.ShearStiffness > 0, "standing still the tread is a spring");
        foreach (float b in new[] { 1e-5f, 0.002f, 0.01f, 0.04f, 0.2f })
        {
            rig.State.Shear = new Vector2(b, 0);
            var r = rig.Probe();
            rig.State.Shear = default;
            float shear = -Vector3.Dot(r.Force - baseline.Force, WheelRig.Forward);
            Check.Near($"B = {b * 1000:F2} mm: G B / shear force", r.ShearStiffness * b / shear, 1, 0.002);
        }
    }

    private static void Lrv_wheel_on_a_hard_floor()
    {
        var rig = new WheelRig(Lrv, HardFloor, MoonG, 280);
        rig.Settle();
        float deflection = Lrv.Radius - rig.Hub.X;
        rig.Hub.X = Lrv.Radius - 0.070f;
        float before = rig.Probe().NormalStiffness;
        rig.Hub.X = Lrv.Radius - 0.095f;
        float after = rig.Probe().NormalStiffness;
        Report($"LRV wheel on a hard floor: 280 N gives {deflection * 1000:F1} mm; stiffness {before / 1000:F1} kN/m at 70 mm, " +
               $"{after / 1000:F1} kN/m at 95 mm");
        Check.InRange("deflection at 280 N (m)", deflection, 0.035, 0.050);
        Check.Above("stiffness past the inner stop / before it", after / before, 4);
    }

    private static readonly (float Slip, float Pull)[] LrvMeasured = [(0.10f, 0.20f), (0.20f, 0.33f), (0.30f, 0.40f), (0.50f, 0.45f)];

    private static void Drawbar_pull_against_slip()
    {
        float[] slips = [0f, 0.05f, 0.10f, 0.20f, 0.30f, 0.50f, 0.75f, 0.9f];
        var pulls = new float[slips.Length];
        for (int i = 0; i < slips.Length; i++)
        {
            var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 254);
            pulls[i] = rig.RunSteady(slips[i], 0.3f, 3f).Pull / 254;
        }
        Report("LRV on luna, 254 N, pull / load: " + string.Join(", ", slips.Select((s, i) => $"{s:F2}: {pulls[i]:F3}")));
        foreach (var (slip, measured) in LrvMeasured)
            Check.Near($"pull / load at slip {slip:F2}", pulls[Array.IndexOf(slips, slip)], measured, 0.10);
        for (int i = 1; i < slips.Length; i++)
            Check.True(pulls[i] > pulls[i - 1], $"pull rises from slip {slips[i - 1]} to {slips[i]}");
    }

    private static void Slip_against_slope()
    {
        float load = 450 * MoonG / 4;
        (float Slope, float Low, float High)[] rows = [(10, 0.05f, 0.25f), (15, 0.20f, 0.60f), (20, 0.45f, 0.90f)];
        var found = new List<string>();
        foreach (var (slope, low, high) in rows)
        {
            float slip = SlipToHold(Viper, Soils.Luna, MoonG, load, slope * Deg);
            found.Add($"{slope} deg: {slip:F3}");
            Check.InRange($"slip on {slope} degrees", slip, low, high);
        }
        Report("VIPER-size wheel on luna, slip against slope: " + string.Join(", ", found));
    }

    /// <summary>Slip at which the wheel pulls its own share of the weight up the slope; 1 if it cannot.</summary>
    private static float SlipToHold(WheelSpec wheel, SoilDef soil, float gravity, float load, float slope)
    {
        float Pull(float slip)
        {
            var rig = new WheelRig(wheel, soil, gravity, load) { Slope = slope };
            return rig.RunSteady(slip, 0.2f, 2f).Pull - load * MathF.Sin(slope);
        }
        float low = 0, high = 0.98f;
        if (Pull(high) < 0) return 1;
        if (Pull(low) >= 0) return 0;
        for (int i = 0; i < 12; i++)
        {
            float mid = 0.5f * (low + high);
            if (Pull(mid) >= 0) high = mid; else low = mid;
        }
        return 0.5f * (low + high);
    }

    private static void Firm_ground_grip_at_1g()
    {
        var found = new List<string>();
        foreach (var wheel in LabWheels.All)
        {
            float load = LabWheels.TypicalMass(wheel) * EarthG;
            var rig = new WheelRig(wheel, Soils.Earth, EarthG, load);
            var run = rig.RunSteady(0.2f, 0.5f, 2f);
            found.Add($"{wheel.Id} {run.Pull / load:F2} (contact {run.ContactLength * 1000:F0} mm)");
            Check.Above($"{wheel.Id} on earth: pull / load at 20 % slip", run.Pull / load, 0.45);
        }
        Report("pull / load at 20 % slip on earth at 1 g: " + string.Join(", ", found));
    }

    private static void Free_rolling()
    {
        // Towed at 1 m/s, wheel turning freely: what it takes to pull it is its motion resistance.
        var towed = new WheelRig(Lrv, Soils.Luna, MoonG, 285) { FreeSpin = true, Speed = 1f };
        towed.Spin = 1f / Lrv.Radius;
        float resistance = 0;
        int n = 0;
        for (int i = 0; i < 2000; i++)
        {
            towed.Step(0.002f);
            if (i < 1500) continue;
            resistance -= Vector3.Dot(towed.Last.Force, WheelRig.Forward);
            n++;
        }
        resistance /= n * 285f;
        Report($"LRV towed on luna: resistance {resistance:F3} of the load, slip {towed.Last.Slip:F3}");
        Check.InRange("resistance / load", resistance, 0.015, 0.12);

        // Let go at 1 m/s: it slows down and never gains energy.
        var coast = new WheelRig(Lrv, Soils.Luna, MoonG, 285) { FreeSpin = true, FreeHub = true, Speed = 1f };
        coast.Spin = 1f / Lrv.Radius;
        coast.Settle();
        float start = coast.Energy, energy = start;
        for (int i = 0; i < 2000; i++)
        {
            coast.Step(0.002f);
            Check.True(coast.Energy <= energy + 1e-6f * start, $"energy rose at {coast.Time:F3} s: {energy:G7} to {coast.Energy:G7} J");
            energy = coast.Energy;
        }
        Check.Below("speed after 4 s (m/s)", coast.Speed, 1f);

        // Every wheel on every soil: towing a free wheel always takes force, also past the inner stop.
        var found = new List<string>();
        foreach (var wheel in LabWheels.All)
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        {
            float g = LabWheels.Gravity(soil), load = LabWheels.TypicalMass(wheel) * g;
            var rig = new WheelRig(wheel, soil, g, load) { FreeSpin = true, Speed = 0.5f };
            rig.Spin = 0.5f / wheel.Radius;
            float drag = 0;
            for (int i = 0; i < 1000; i++)
            {
                rig.Step(0.002f);
                if (i >= 750) drag -= Vector3.Dot(rig.Last.Force, WheelRig.Forward) / (250 * load);
            }
            found.Add($"{wheel.Id}/{soil.Id} {drag:F3}");
            Check.Above($"{wheel.Id} on {soil.Id}: towed resistance / load", drag, 0);
        }
        Report("towed resistance / load: " + string.Join(", ", found));
    }

    private static void Grousers_add_pull()
    {
        foreach (var wheel in new[] { Lrv, Curiosity })
        {
            float load = LabWheels.TypicalMass(wheel) * MoonG;
            float with = new WheelRig(wheel, Soils.Luna, MoonG, load).RunSteady(0.2f, 0.3f, 2f).Pull;
            float without = new WheelRig(wheel with { Grousers = 0 }, Soils.Luna, MoonG, load).RunSteady(0.2f, 0.3f, 2f).Pull;
            Report($"{wheel.Id} on luna at 20 % slip: pull {with / load:F3} with grousers, {without / load:F3} without");
            Check.Above($"{wheel.Id}: pull with grousers - without (N)", with - without, 0);
        }
    }

    private static void Second_pass_in_the_same_rut()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285, ruts: true) { FreeSpin = true };
        float Pass()
        {
            rig.Hub.Z = -3;
            rig.Speed = 0.5f;
            rig.Spin = 0.5f / Lrv.Radius;
            rig.State.Shear = default;
            float sum = 0;
            int n = 0;
            while (rig.Hub.Z < 3)
            {
                rig.Step(0.002f);
                if (rig.Hub.Z < -1.5f || rig.Hub.Z > 1.5f) continue;
                sum -= Vector3.Dot(rig.Last.Force, WheelRig.Forward);
                n++;
            }
            return sum / n;
        }
        float first = Pass(), second = Pass();
        Report($"LRV towed on luna: resistance {first / 285:F4} of the load on the first pass, {second / 285:F4} in the rut");
        Check.Below("second / first resistance", second / first, 0.75);
    }

    private static void Spun_wheel_digs_and_backs_out()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285) { Spin = 2f };
        float dug = 0;
        for (int i = 0; i < 12000; i++)
        {
            rig.Step(0.005f);
            dug = MathF.Max(dug, rig.State.Dig);
        }
        float start = rig.Hub.Z;
        Report($"LRV spun on the spot on luna for 60 s: dug {dug * 1000:F1} mm ({dug / Lrv.Radius:F3} R), " +
               $"sinkage {rig.Last.Sinkage * 1000:F1} mm");
        Check.Above("dug (m)", dug, 0.05f * Lrv.Radius);
        Check.True(dug <= 0.3f * Lrv.Radius + 1e-6f, "digs at most 0.3 R");

        rig.FreeHub = true;
        rig.Spin = -1f;
        for (int i = 0; i < 4000; i++) rig.Step(0.005f);
        Report($"reversing for 20 s: moved {start - rig.Hub.Z:F2} m back, dig left {rig.State.Dig * 1000:F2} mm");
        Check.Above("distance backed out (m)", start - rig.Hub.Z, 1);
        Check.Below("dig left / dug", rig.State.Dig / dug, 0.1);
    }

    /// <summary>
    /// A wheel with a vertical degree of freedom coasting for 20 s, out of a pit it dug and on flat ground, forward,
    /// backward, slowly and sideways, on every soil: kinetic + spin + potential + elastic energy never rises. Elastic
    /// energy is the work the soil and tread would give back lifting the hub from where it is.
    /// </summary>
    private static void Coasting_never_gains_energy()
    {
        var found = new List<string>();
        var checks = new List<Action>();
        foreach (var (soil, g) in new[] { (Soils.Luna, MoonG), (Soils.Mars, MarsG), (Soils.Earth, EarthG) })
        foreach (var (name, velocity) in new[]
        {
            ("forward", new Vector3(0, 0, 1.5f)), ("backward", new Vector3(0, 0, -1.5f)),
            ("slowly", new Vector3(0, 0, 0.3f)), ("sideways", new Vector3(0, 1f, 0)),
        })
        foreach (float depth in new[] { 0.08f, 0f })
        {
            const float mass = 175;
            var rig = new WheelRig(Lrv, soil, g, mass * g);
            rig.State = new ShearState { Dig = depth, PitCentre = rig.Ground.MapPoint(rig.Hub) };
            rig.Settle();
            var state = rig.State;
            Vector3 hub = rig.Hub, v = velocity;
            float spin = velocity.Z / Lrv.Radius;
            float Energy() => 0.5f * mass * v.LengthSquared() + 0.5f * Lrv.SpinInertia * spin * spin + mass * g * hub.X
                + Elastic(rig, soil, g, hub, v, spin, state);
            float start = Energy(), highest = start;
            const float dt = 0.0005f;
            for (int i = 1; i <= 40_000; i++)
            {
                TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, hub, WheelRig.Axle, v, -spin * WheelRig.Axle,
                    g, dt, ref state, out var r);
                v += (r.Force / mass - g * WheelRig.Up) * dt;
                spin -= Vector3.Dot(r.TorqueAtHub, WheelRig.Axle) / Lrv.SpinInertia * dt;
                hub += v * dt;
                if (i % 40 == 0) highest = MathF.Max(highest, Energy());
            }
            float rise = highest - start, end = Energy() - start;
            found.Add($"{soil.Id} {name} {depth * 1000:F0} mm: rise {rise:F2} J, at 20 s {end:F1} J");
            checks.Add(() => Check.Below($"{soil.Id} {name}, pit {depth * 1000:F0} mm: energy rise (J)", rise, 0.5));
        }
        Report("coasting 20 s from a pit of 80 mm and from flat ground: " + string.Join("; ", found));
        foreach (var check in checks) check();
    }

    /// <summary>Work the vertical force does lifting the hub from where it is until the wheel leaves the soil, J.</summary>
    private static float Elastic(WheelRig rig, SoilDef soil, float g, Vector3 hub, Vector3 v, float spin, ShearState state)
    {
        const float step = 0.0005f;
        float work = 0;
        for (int i = 0; i < 2000; i++)
        {
            var at = hub + (i + 0.5f) * step * WheelRig.Up;
            var probe = state;
            TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, at, WheelRig.Axle, v, -spin * WheelRig.Axle, g, 0,
                ref probe, out var r);
            if (!r.Touching) break;
            work += Vector3.Dot(r.Force, WheelRig.Up) * step;
        }
        return work;
    }

    /// <summary>A wheel knocked sideways at 1 m/s on firm ground stops within 2 s instead of swinging on its shear spring.</summary>
    private static void Knocked_sideways_comes_to_rest()
    {
        const float mass = 175, dt = 0.0005f;
        var rig = new WheelRig(Lrv, Soils.Earth, EarthG, mass * EarthG);
        float damping = SuspensionDamping(rig.Settle(), mass);
        var state = rig.State;
        Vector3 hub = rig.Hub, v = new(0, 1, 0);
        float spin = 0, fastest = 0;
        for (int i = 1; i <= 6000; i++)
        {
            TreadContact.Evaluate(Lrv, Soils.Earth, rig.Table, rig.Ground, null, hub, WheelRig.Axle, v, -spin * WheelRig.Axle,
                EarthG, dt, ref state, out var r);
            v += ((r.Force - damping * v.X * WheelRig.Up) / mass - EarthG * WheelRig.Up) * dt;
            spin -= Vector3.Dot(r.TorqueAtHub, WheelRig.Axle) / Lrv.SpinInertia * dt;
            hub += v * dt;
            if (i * dt > 2) fastest = MathF.Max(fastest, MathF.Abs(v.Y));
        }
        Report($"knocked sideways at 1 m/s on earth: slid {hub.Y * 1000:F0} mm, fastest sideways after 2 s {fastest * 1000:F2} mm/s");
        Check.Below("sideways speed after 2 s (m/s)", fastest, 0.01);
    }

    /// <summary>
    /// The suspension's damper on the hub's bounce, at 0.3 of critical. Standing, the soil presses back along the
    /// curve it was pressed in, so without it nothing damps a lone wheel's bounce.
    /// </summary>
    private static float SuspensionDamping(TreadResult settled, float mass) =>
        0.6f * MathF.Sqrt(settled.NormalStiffness * mass);

    /// <summary>
    /// An LRV wheel braked on a 15 degree slope of luna holds for 60 s without creeping, and creeps less than 1 mm/s
    /// when its load shakes by 5 % at 10 Hz.
    /// </summary>
    private static void Braked_on_a_slope_holds()
    {
        const float mass = 175, dt = 0.0005f, slope = 15 * Deg;
        var found = new List<string>();
        var checks = new List<Action>();
        foreach (float shake in new[] { 0f, 0.05f })
        {
            var rig = new WheelRig(Lrv, Soils.Luna, MoonG, mass * MoonG * MathF.Cos(slope));
            float damping = SuspensionDamping(rig.Settle(), mass);
            var state = rig.State;
            Vector3 hub = rig.Hub, v = default;
            // Gravity tilted against the rig's level ground: down the slope is -Z.
            Vector3 gravity = -MoonG * (MathF.Cos(slope) * WheelRig.Up + MathF.Sin(slope) * WheelRig.Forward);
            float early = 0, late = 0, lowest = float.MaxValue, highest = float.MinValue;
            for (int i = 1; i <= 120_000; i++)
            {
                float t = i * dt;
                TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, hub, WheelRig.Axle, v, Vector3.Zero,
                    MoonG, dt, ref state, out var r);
                v += ((r.Force - damping * v.X * WheelRig.Up) / mass + gravity * (1 + shake * MathF.Sin(2 * MathF.PI * 10 * t))) * dt;
                hub += v * dt;
                if (i > 10_000 && i <= 30_000) early += hub.Z / 20_000;
                if (i > 100_000)
                {
                    late += hub.Z / 20_000;
                    lowest = MathF.Min(lowest, hub.Z);
                    highest = MathF.Max(highest, hub.Z);
                }
            }
            // Mean place over 5 to 15 s against 50 to 60 s, so a swing does not count as creep.
            float creep = (early - late) / 45;
            found.Add($"shaking {shake:P0}: settled {-early * 1000:F1} mm down, then creeps {creep * 1000:F4} mm/s, " +
                      $"swinging {(highest - lowest) * 1000:F3} mm over the last 10 s");
            // Still: the mean place stays within 0.1 mm. Shaken: slow creep below 1 mm/s is accepted. The swing left from
            // settling dies slowly (the soil's loops take work in proportion to the swing cubed) and is only reported.
            float drift = MathF.Abs(early - late) * 1000;
            if (shake == 0) checks.Add(() => Check.Below("creep held still (mm over 45 s)", drift, 0.1f));
            else checks.Add(() => Check.Below("creep shaken (mm/s)", drift / 45, 1));
        }
        Report("LRV wheel braked on 15 degrees of luna: " + string.Join("; ", found));
        foreach (var check in checks) check();
    }

    /// <summary>A wheel rolling over remembered ruts feels no step where the 0.12 m cells meet.</summary>
    private static void Force_is_continuous_over_rut_cells()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285, ruts: true);
        rig.Settle();
        // Cells along the path pressed alternately shallower and deeper than the wheel sits, so every border is a change.
        var start = rig.Ground.MapPoint(rig.Hub);
        for (int i = -10; i < 20; i++)
            for (int j = -2; j <= 2; j++)
                rig.Ruts!.Press(start + new Vector2((i + 0.5f) * RutField.CellSize, j * RutField.CellSize), i % 2 == 0 ? 0.03f : 0.08f);
        rig.State.RollSide = 1;
        rig.Speed = 0.5f;
        rig.Spin = 0.5f / Lrv.Radius;
        const float step = 0.0005f;
        var plain = new WheelRig(Lrv, Soils.Luna, MoonG, 285) { Hub = rig.Hub, State = rig.State, Speed = rig.Speed, Spin = rig.Spin };
        (float Force, float Stiffness) At(float z)
        {
            rig.Hub.Z = z;
            var r = rig.Probe();
            return (Vector3.Dot(r.Force, WheelRig.Up), r.NormalStiffness);
        }
        var changes = new List<(float Change, float StiffnessChange, float From)>();
        float effect = 0;
        var previous = At(0);
        for (int i = 1; i < 1000; i++)
        {
            var now = At(i * step);
            plain.Hub.Z = i * step;
            effect = MathF.Max(effect, MathF.Abs(now.Force - Vector3.Dot(plain.Probe().Force, WheelRig.Up)));
            changes.Add((MathF.Abs(now.Force - previous.Force), MathF.Abs(now.Stiffness - previous.Stiffness), (i - 1) * step));
            previous = now;
        }
        Check.Above("rut effect / load (the check must see ruts)", effect / 285, 0.05);

        // Continuity by refinement: over the steps where force or stiffness change most, a tenth of the step changes
        // them by about a tenth as much. A step in the force would come back whole in one of the tenths.
        var found = new List<string>();
        foreach (var worst in changes.OrderByDescending(c => c.Change).Take(3)
                     .Concat(changes.OrderByDescending(c => c.StiffnessChange).Take(3)))
        {
            float tenth = 0, tenthStiffness = 0;
            var last = At(worst.From);
            for (int k = 1; k <= 10; k++)
            {
                var now = At(worst.From + k * step / 10);
                tenth = MathF.Max(tenth, MathF.Abs(now.Force - last.Force));
                tenthStiffness = MathF.Max(tenthStiffness, MathF.Abs(now.Stiffness - last.Stiffness));
                last = now;
            }
            found.Add($"at {worst.From * 1000:F1} mm: force {worst.Change:F3} > {tenth:F4} N, stiffness {worst.StiffnessChange:F0} > {tenthStiffness:F1} N/m");
            Check.Below($"force change over a tenth / over the step at {worst.From * 1000:F1} mm", tenth, 0.2f * worst.Change + 1e-3f);
            Check.Below($"stiffness change over a tenth / over the step at {worst.From * 1000:F1} mm", tenthStiffness,
                0.2f * worst.StiffnessChange + 1f);
        }
        Report($"over rut cells (ruts change the force by up to {effect / 285:P1} of the load), 0.5 mm step > its largest tenth: " +
               string.Join("; ", found));
    }

    /// <summary>NaN or infinite velocity or spin from a broken step gives a bad answer for that step only.</summary>
    private static void Bad_input_does_not_stick()
    {
        foreach (var (velocity, spin) in new[] { (new Vector3(float.NaN, 0, 1), 1f), (Vector3.UnitZ, float.NaN), (new Vector3(0, 0, float.PositiveInfinity), 1f) })
        {
            var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285);
            rig.Settle();
            var state = new ShearState { Shear = new Vector2(0.01f, 0), RollSide = 1, Dig = 0.02f, PitCentre = rig.Ground.MapPoint(rig.Hub) };
            TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle, velocity,
                -spin * WheelRig.Axle, MoonG, 0.01f, ref state, out _);
            Check.True(float.IsFinite(state.Shear.X) && float.IsFinite(state.Shear.Y) && float.IsFinite(state.RollSide)
                && float.IsFinite(state.Dig) && float.IsFinite(state.PitCentre.X) && float.IsFinite(state.PitCentre.Y),
                $"state finite after v {velocity}, spin {spin}");
            TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle, Vector3.UnitZ,
                -WheelRig.Axle / Lrv.Radius, MoonG, 0.01f, ref state, out var next);
            Check.True(float.IsFinite(next.Force.X) && float.IsFinite(next.Force.Y) && float.IsFinite(next.Force.Z),
                $"next step finite after v {velocity}, spin {spin}");
        }
    }

    private static void No_force_without_overlap()
    {
        foreach (var wheel in LabWheels.All)
        {
            var rig = new WheelRig(wheel, Soils.Mars, MarsG, 100);
            rig.Hub.X = wheel.Radius + 1e-4f;
            rig.Speed = 3;
            rig.Spin = 20;
            rig.State = new ShearState { Shear = new Vector2(0.05f, 0.01f), RollSide = 1, Dig = 0 };
            var state = rig.State;
            TreadContact.Evaluate(wheel, Soils.Mars, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle,
                rig.Speed * WheelRig.Forward, rig.WheelOmega, MarsG, 0.01f, ref state, out var r);
            Check.True(!r.Touching, $"{wheel.Id}: not touching");
            Check.True(r.Force == Vector3.Zero && r.TorqueAtHub == Vector3.Zero && r.NormalStiffness == 0, $"{wheel.Id}: no force");
            Check.True(state.Shear == Vector2.Zero, $"{wheel.Id}: shear forgotten in the air");
        }
    }

    private static void Same_input_same_bits()
    {
        static long Run()
        {
            var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285, ruts: true) { FreeSpin = true, FreeHub = true, Speed = 1, DriveTorque = 40 };
            long hash = 17;
            for (int i = 0; i < 1500; i++)
            {
                rig.Step(0.002f);
                var r = rig.Last;
                foreach (float f in new[] { r.Force.X, r.Force.Y, r.Force.Z, r.TorqueAtHub.Y, r.NormalStiffness, r.ShearStiffness,
                             r.Sinkage, rig.State.Shear.X, rig.State.Dig, rig.Hub.X, rig.Hub.Z, rig.Spin })
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(f);
            }
            return hash;
        }
        Check.True(Run() == Run(), "two runs from the same start give the same bits");
    }

    private static void Evaluate_allocates_nothing()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285, ruts: true) { Speed = 1, Spin = 3 };
        rig.RunSteady(0.2f, 1f, 0.2f);
        var state = rig.State;
        for (int i = 0; i < 100; i++) Evaluate(rig, ref state);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++) Evaluate(rig, ref state);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check.True(allocated == 0, $"{allocated} bytes allocated in 10 000 calls");
    }

    /// <summary>
    /// The budget is for AlexPC (docs/rovers/physics.md, Goals): on shared CI machines the time is only reported.
    /// The thread runs at the highest priority so that other work on the machine disturbs it less.
    /// </summary>
    private static void Benchmark()
    {
        var found = new List<string>();
        double worst = 0;
        var priority = Thread.CurrentThread.Priority;
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
        try
        {
            foreach (var (wheel, soil, g) in new[] { (Lrv, Soils.Luna, MoonG), (Curiosity, Soils.Mars, MarsG), (LabWheels.Scout, Soils.Earth, EarthG) })
            {
                var rig = new WheelRig(wheel, soil, g, LabWheels.TypicalMass(wheel) * g, ruts: true);
                rig.RunSteady(0.2f, 1f, 0.5f);
                var state = rig.State;
                for (int i = 0; i < 20_000; i++) Evaluate(rig, ref state, 0);
                const int calls = 200_000;
                double best = double.MaxValue;
                for (int round = 0; round < 6; round++)
                {
                    var clock = Stopwatch.StartNew();
                    for (int i = 0; i < calls; i++) Evaluate(rig, ref state, 0);
                    best = Math.Min(best, clock.Elapsed.TotalMilliseconds * 1000 / calls);
                }
                worst = Math.Max(worst, best);
                found.Add($"{wheel.Id} on {soil.Id} {best:F3} us");
            }
        }
        finally
        {
            Thread.CurrentThread.Priority = priority;
        }
        // Target 1.2 us per call on AlexPC (physics.md); the gate is the whole rover step in the solver's benchmark, so this
        // only catches a large slowdown.
        Report("benchmark TreadContact.Evaluate: " + string.Join(", ", found) + " (target 1.2 us)");
        if (Environment.GetEnvironmentVariable("CI") == "true") return;
        Check.Below("microseconds per call", worst, 2.5);
    }

    private static void Evaluate(WheelRig rig, ref ShearState state, float dt = 1f / 240)
    {
        TreadContact.Evaluate(rig.Wheel, rig.Soil, rig.Table, rig.Ground, rig.Ruts, rig.Hub, WheelRig.Axle,
            rig.Speed * WheelRig.Forward, rig.WheelOmega, rig.Gravity, dt, ref state, out _);
    }

    private static void Report(string line) => Console.WriteLine("     " + line);
}
