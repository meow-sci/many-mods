using System.Diagnostics;
using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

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
        ShearLength: 0.001f, Density: 2000, Rebound: 1, DigRate: 0);

    public static readonly (string, Action)[] All =
    [
        ("Lrv_wheel_standing_on_luna", Lrv_wheel_standing_on_luna),
        ("Curiosity_wheel_standing_on_mars", Curiosity_wheel_standing_on_mars),
        ("Vertical_force_against_depth", Vertical_force_against_depth),
        ("Normal_stiffness_is_the_derivative", Normal_stiffness_is_the_derivative),
        ("Shear_derivative_matches_the_step", Shear_derivative_matches_the_step),
        ("Lateral_response_follows_tread_travel_in_either_direction", Lateral_response_follows_tread_travel_in_either_direction),
        ("Lrv_wheel_on_a_hard_floor", Lrv_wheel_on_a_hard_floor),
        ("Drawbar_pull_against_slip", Drawbar_pull_against_slip),
        ("Slip_against_slope", Slip_against_slope),
        ("Firm_ground_grip_at_1g", Firm_ground_grip_at_1g),
        ("Free_rolling", Free_rolling),
        ("Grousers_add_pull", Grousers_add_pull),
        ("Second_pass_in_the_same_rut", Second_pass_in_the_same_rut),
        ("Spun_wheel_digs_and_backs_out", Spun_wheel_digs_and_backs_out),
        ("Energy_never_rises", Energy_never_rises),
        ("Knocked_sideways_comes_to_rest", Knocked_sideways_comes_to_rest),
        ("Live_terrain_tuning_changes_lateral_force", Live_terrain_tuning_changes_lateral_force),
        ("Braked_on_a_slope_holds", Braked_on_a_slope_holds),
        ("Load_doubled_while_sliding", Load_doubled_while_sliding),
        ("Force_is_continuous_over_rut_cells", Force_is_continuous_over_rut_cells),
        ("Rut_read_is_continuous_at_rest", Rut_read_is_continuous_at_rest),
        ("Tread_pressure_is_continuous_at_zero_unload", Tread_pressure_is_continuous_at_zero_unload),
        ("Ruts_undo_to_the_mark", Ruts_undo_to_the_mark),
        ("Bad_input_does_not_stick", Bad_input_does_not_stick),
        ("Any_contact_is_finite_and_never_throws", Any_contact_is_finite_and_never_throws),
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
    /// The solver's derivative: over one implicit step, a change of slip velocity du changes the shear force by
    /// -(ShearStiffness dt + ShearDamping) du, along and across, at rest and while sliding.
    /// </summary>
    private static void Shear_derivative_matches_the_step()
    {
        const float dt = 0.002f, du = 1e-3f;
        foreach (var (name, speed) in new[] { ("at rest", 0f), ("sliding slowly", 0.02f), ("sliding", 0.3f) })
        {
            var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285);
            rig.Settle();
            var state = rig.State;
            // Load the soil a little first, so the step starts inside the elastic range or on the yield curve.
            for (int i = 0; i < 50; i++)
                TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle,
                    new Vector3(0, speed * 0.5f, speed), Vector3.Zero, MoonG, dt, ref state, out _);
            for (int axis = 0; axis < 2; axis++)
            {
                Vector3 dir = axis == 0 ? WheelRig.Forward : WheelRig.Axle;
                Vector3 v = new(0, speed * 0.5f, speed);
                TreadResult Step(Vector3 velocity)
                {
                    var s = state;
                    TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle, velocity,
                        Vector3.Zero, MoonG, dt, ref s, out var r);
                    return r;
                }
                var a = Step(v - du * dir);
                var b = Step(v + du * dir);
                float numeric = -Vector3.Dot(b.Force - a.Force, dir) / (2 * du);
                var mid = Step(v);
                float predicted = axis == 0
                    ? mid.ShearStiffness.X * dt + mid.ShearDamping.X
                    : mid.ShearStiffness.Y * dt + mid.ShearDamping.Y;
                Check.Near($"{name}, {(axis == 0 ? "along" : "across")}: predicted / numeric derivative", predicted / numeric, 1, 0.1);
            }
        }
    }

    private static void Lateral_response_follows_tread_travel_in_either_direction()
    {
        var rig = new WheelRig(Lrv, Soils.Luna, MoonG, 285);
        rig.Settle();
        Vector2 Stiffness(float speed)
        {
            ShearState state = default;
            TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle,
                WheelRig.Forward * speed + WheelRig.Axle * 0.1f, WheelRig.Axle * (speed / rig.Table.ShearRadius),
                MoonG, 0.002f, ref state, out _);
            return state.Stiffness;
        }

        Vector2 locked = Stiffness(0);
        foreach (float speed in new[] { -1f, -0.25f, 0.25f, 1f })
        {
            Vector2 ratio = Stiffness(speed) / locked;
            float response = MathF.Abs(speed) >= 0.5f ? Soils.Luna.LateralResponse : (1 + Soils.Luna.LateralResponse) / 2;
            Check.Near($"rolling at {speed} m/s, along", ratio.X, 1, 1e-5);
            Check.Near($"rolling at {speed} m/s, across", ratio.Y, response, 1e-5);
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

    /// <summary>One energy run: how the wheel starts and what drives it.</summary>
    private sealed record Motion(string Name, Vector3 Velocity, float Spin, float Lift, Func<float, float> Steer,
        Func<float, float, float> Drive, bool Locked = false);

    /// <summary>
    /// A free wheel (175 kg, hub free in three directions, free spin) for 20 s on every soil, out of an 80 mm pit and on
    /// flat ground, coasting four ways, diagonally, dropped 0.1 m while sliding, steered +-25 degrees at 1 Hz, driven by
    /// a torque of 0.6 W R alternating at 1 Hz, and locked. Its energy E: kinetic, spin, potential, the work the soil's
    /// pressure gives back lifting the hub, and the shear the soil holds, less the work of the drive.
    /// <list type="bullet">
    /// <item>On flat ground E never rises more than 0.5 J above its lowest so far.</item>
    /// <item>In the pit the trailing side's unloading line follows the deepest point, so the pressure is not quite a
    /// gradient there (physics.md, Known simplifications) and E bumps inside a swing. This limit only guards against
    /// that known bump growing: the larger of 1 J and 3 % of the energy the swing exchanges, never above 3 J (worst
    /// measured: 2.44 J of 3 on mars dropped 0.1 m, 0.73 J of 1 on luna rocking slowly, 0.54 J on mars). The swing
    /// exchanges the variation of kinetic and spin energy over the last 4 s (the longest swing period here), counted once
    /// each way, so half its total.</item>
    /// <item>The physical check, everywhere: the lowest E in each 4 s window is at most 0.1 J above the one before (no
    /// gain from swing to swing), and E at 20 s is below E at the start.</item>
    /// <item>A state step at a fixed place creates less than 0.05 J and moves the vertical pressure force by less than 2 %
    /// of the load.</item>
    /// </list>
    /// </summary>
    private static void Energy_never_rises()
    {
        const float mass = 175;
        var motions = new Motion[]
        {
            new("forward", new Vector3(0, 0, 1.5f), 1.5f / Lrv.Radius, 0, _ => 0, (_, _) => 0),
            new("backward", new Vector3(0, 0, -1.5f), -1.5f / Lrv.Radius, 0, _ => 0, (_, _) => 0),
            new("slowly", new Vector3(0, 0, 0.3f), 0.3f / Lrv.Radius, 0, _ => 0, (_, _) => 0),
            new("sideways", new Vector3(0, 1, 0), 0, 0, _ => 0, (_, _) => 0),
            new("diagonally", new Vector3(0, 1, 1), 1 / Lrv.Radius, 0, _ => 0, (_, _) => 0),
            new("dropped 0.1 m sliding", new Vector3(0, 1, 0.5f), 0, 0.1f, _ => 0, (_, _) => 0),
            new("steered +-25 deg", new Vector3(0, 0, 1.5f), 1.5f / Lrv.Radius, 0, t => 25 * Deg * MathF.Sin(2 * MathF.PI * t), (_, _) => 0),
            new("torque +-0.6 W R", Vector3.Zero, 0, 0, _ => 0, (t, weight) => 0.6f * weight * Lrv.Radius * MathF.Sin(2 * MathF.PI * t)),
            new("locked", new Vector3(0, 0, 1.5f), 0, 0, _ => 0, (_, _) => 0, Locked: true),
        };
        var runs = new List<(SoilDef Soil, float G, Motion Motion, float Depth)>();
        foreach (var (soil, g) in new[] { (Soils.Luna, MoonG), (Soils.Mars, MarsG), (Soils.Earth, EarthG) })
            foreach (var motion in motions)
                foreach (float depth in new[] { 0.08f, 0f })
                    runs.Add((soil, g, motion, depth));
        var results = new EnergyResult[runs.Count];
        Parallel.For(0, runs.Count, n =>
        {
            var (soil, g, motion, depth) = runs[n];
            results[n] = EnergyRun(soil, g, mass, motion, depth);
        });
        var found = new List<string>();
        for (int n = 0; n < runs.Count; n++)
        {
            var (soil, _, motion, depth) = runs[n];
            var e = results[n];
            found.Add($"{soil.Id} {motion.Name} {depth * 1000:F0} mm: {e.Rise:F2} J (limit {e.RiseLimit:F2}), " +
                      $"floor {e.FloorGain:+0.000;-0.000} J, 20 s {e.Change:+0.0;-0.0} J, {e.Created:F3} J, {e.Jump:P1}");
        }
        Report("rise above the lowest energy so far (limit), largest rise of the lowest energy from one 4 s window to the " +
               "next, change over 20 s, energy created by state steps, largest vertical force change by a state step / " +
               "load: " + string.Join("; ", found));
        for (int n = 0; n < runs.Count; n++)
        {
            var (soil, _, motion, depth) = runs[n];
            var e = results[n];
            string name = $"{soil.Id} {motion.Name}, pit {depth * 1000:F0} mm";
            Check.Below($"{name}: energy rise above its lowest so far (J)", e.Rise, e.RiseLimit);
            Check.Below($"{name}: rise of the lowest energy from one 4 s window to the next (J)", e.FloorGain, 0.1);
            Check.Below($"{name}: energy change over 20 s (J)", e.Change, 0);
            Check.Below($"{name}: energy created by state steps (J)", e.Created, 0.05);
            Check.Below($"{name}: vertical force change by a state step / load", e.Jump, 0.02);
        }
    }

    private readonly record struct EnergyResult(float Rise, float RiseLimit, float FloorGain, float Change, float Created, float Jump);

    private static EnergyResult EnergyRun(SoilDef soil, float g, float mass, Motion motion, float depth)
    {
        const float dt = 0.000125f, window = 4;
        const int every = 160, samples = 160_000 / every, perWindow = (int)(window / (every * dt));
        float weight = mass * g;
        var rig = new WheelRig(Lrv, soil, g, weight);
        rig.State = new ShearState { Dig = depth, PitCentre = rig.Ground.MapPoint(rig.Hub) };
        rig.Settle();
        var state = rig.State;
        Vector3 hub = rig.Hub + motion.Lift * WheelRig.Up, v = motion.Velocity;
        float spin = motion.Spin, t = 0, input = 0, created = 0, jump = 0;
        Vector3 AxleAt(float time)
        {
            float a = motion.Steer(time);
            return new Vector3(0, MathF.Cos(a), -MathF.Sin(a));
        }
        var energy = new float[samples + 1];
        var kinetic = new float[samples + 1];
        for (int i = 0; i <= 160_000; i++)
        {
            Vector3 axle = AxleAt(t), omega = -spin * axle;
            var before = state;
            float pressed = Pressing(rig, soil, g, hub, axle, state);
            TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, hub, axle, v, omega, g, i == 0 ? 0 : dt, ref state, out var r);
            float change = MathF.Abs(Pressing(rig, soil, g, hub, axle, state) - pressed);
            jump = MathF.Max(jump, change / weight);
            if (change > 0.002f * weight)
                created += MathF.Max(0, Elastic(rig, soil, g, hub, axle, state) - Elastic(rig, soil, g, hub, axle, before));

            float drive = motion.Drive(t, weight);
            Vector3 acceleration = r.Force / mass - g * WheelRig.Up;
            float spinAcceleration = motion.Locked ? 0 : (drive - Vector3.Dot(r.TorqueAtHub, axle)) / Lrv.SpinInertia;
            if (i % every == 0)
            {
                // The velocities here are half a step old (the bench steps velocity, then position); taken to now, the
                // bench's own error is second order in the step. (Without, a 0.1 m drop on earth gained 0.5 J.)
                Vector3 vNow = v + 0.5f * dt * acceleration;
                float spinNow = spin + 0.5f * dt * spinAcceleration;
                float moving = 0.5f * mass * vNow.LengthSquared() + 0.5f * Lrv.SpinInertia * spinNow * spinNow;
                kinetic[i / every] = moving;
                energy[i / every] = moving + weight * hub.X + Elastic(rig, soil, g, hub, axle, state) + ShearEnergy(state)
                    - (input + 0.5f * dt * drive * spinNow);
            }
            v += acceleration * dt;
            spin += spinAcceleration * dt;
            input += drive * spin * dt;
            hub += v * dt;
            t += dt;
        }

        float lowest = energy[0], rise = 0, limit = depth > 0 ? 3 : 0.5f;
        float worstShare = 0;   // rise over its limit
        for (int k = 0; k <= samples; k++)
        {
            lowest = MathF.Min(lowest, energy[k]);
            float bump = energy[k] - lowest;
            float allowed = 0.5f;
            if (depth > 0)
            {
                float exchanged = 0;
                for (int j = Math.Max(1, k - perWindow + 1); j <= k; j++) exchanged += MathF.Abs(kinetic[j] - kinetic[j - 1]);
                allowed = MathF.Min(3, MathF.Max(1, 0.03f * 0.5f * exchanged));
            }
            if (bump / allowed > worstShare)
            {
                worstShare = bump / allowed;
                rise = bump;
                limit = allowed;
            }
        }
        float floorGain = float.NegativeInfinity, floor = float.NaN;
        for (int start = 0; start + perWindow <= samples + 1; start += perWindow)
        {
            float m = float.PositiveInfinity;
            for (int k = start; k < start + perWindow; k++) m = MathF.Min(m, energy[k]);
            if (!float.IsNaN(floor)) floorGain = MathF.Max(floorGain, m - floor);
            floor = m;
        }
        return new EnergyResult(rise, limit, floorGain, energy[samples] - energy[0], created, jump);
    }

    /// <summary>
    /// Vertical push of the soil's pressure on a wheel held still at the hub: what a state step changes at a fixed place.
    /// The held shear is left out, as in <see cref="Elastic"/>; the slip that loads it is not a step of the state.
    /// </summary>
    private static float Pressing(WheelRig rig, SoilDef soil, float g, Vector3 hub, Vector3 axle, ShearState state)
    {
        state.Shear = default;
        state.Yield = 0;
        TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, hub, axle, Vector3.Zero, Vector3.Zero, g, 0, ref state, out var r);
        return Vector3.Dot(r.Force, WheelRig.Up);
    }

    /// <summary>Elastic energy of the shear the soil holds: F^2 / 2k along and across.</summary>
    private static float ShearEnergy(ShearState state) =>
        (state.Stiffness.X > 0 ? state.Shear.X * state.Shear.X / (2 * state.Stiffness.X) : 0)
        + (state.Stiffness.Y > 0 ? state.Shear.Y * state.Shear.Y / (2 * state.Stiffness.Y) : 0);

    /// <summary>
    /// Work the soil's pressure does lifting the hub from where it is until the wheel leaves the soil, J. The held shear
    /// is left out (it is counted as <see cref="ShearEnergy"/>): its pull does not depend on the height, so integrated
    /// upward it would count a store that the slip, not the height, fills.
    /// </summary>
    private static float Elastic(WheelRig rig, SoilDef soil, float g, Vector3 hub, Vector3 axle, ShearState state)
    {
        const float step = 0.0005f;
        float work = 0;
        state.Shear = default;
        state.Yield = 0;
        for (int i = 0; i < 2000; i++)
        {
            var at = hub + (i + 0.5f) * step * WheelRig.Up;
            var probe = state;
            TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, at, axle, Vector3.Zero, Vector3.Zero, g, 0, ref probe, out var r);
            if (!r.Touching) break;
            work += Vector3.Dot(r.Force, WheelRig.Up) * step;
        }
        return work;
    }

    /// <summary>A wheel knocked sideways at 1 m/s on firm ground stops within 2 s instead of swinging on its shear.</summary>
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
        Check.Below("sideways speed after 2 s (m/s)", fastest, 0.005);
    }

    private static void Live_terrain_tuning_changes_lateral_force()
    {
        var rig = new WheelRig(Lrv, Soils.Earth, EarthG, 175 * EarthG);
        rig.Settle();
        TreadResult Measure(Vector3 velocity, float grip, float response, int steps)
        {
            ShearState state = default;
            TreadResult result = default;
            for (int i = 0; i < steps; i++)
                TreadContact.Evaluate(Lrv, Soils.Earth, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle,
                    velocity, Vector3.Zero, EarthG, 0.001f, ref state, out result, grip, response);
            return result;
        }

        var slip = new Vector3(0, 0.25f, 0);
        var stock = Measure(slip, 1, 1, 200);
        var grippy = Measure(slip, 1.5f, 1, 200);
        Check.Near("lateral force ceiling scales with grip", grippy.Force.Y / stock.Force.Y, 1.5, 0.01);
        var smallSlip = new Vector3(0, 0.01f, 0);
        var early = Measure(smallSlip, 1, 1, 2);
        var responsive = Measure(smallSlip, 1, 2, 2);
        Check.Near("early side force scales with response", responsive.Force.Y / early.Force.Y, 2, 0.02);
        var straight = Vector3.UnitZ;
        Check.Near("straight-line force (N)", Measure(straight, 1.5f, 2, 200).Force.Z,
            Measure(straight, 1, 1, 200).Force.Z, 1e-5);
        Check.Near("normal force (N)", grippy.NormalForce, stock.NormalForce, 1e-5);
    }

    /// <summary>
    /// The suspension's damper on the hub's bounce, at 0.3 of critical. Standing, the soil presses back along the
    /// curve it was pressed in, so without it nothing damps a lone wheel's bounce.
    /// </summary>
    private static float SuspensionDamping(TreadResult settled, float mass) =>
        0.6f * MathF.Sqrt(settled.NormalStiffness * mass);

    /// <summary>
    /// An LRV wheel braked on a 15 degree slope of luna for 10 minutes, facing downhill, diagonally and across: over the
    /// last 5 minutes it creeps less than 0.1 mm; with its load shaking 5 % at 10 Hz, less than 1 mm a minute once
    /// settled (the first minute). Also across the slope on earth and mars at the solver's step sizes (1/240 and 1/720 s),
    /// where a force held right on the yield surface once lost float steps to rounding every step and crept.
    /// </summary>
    private static void Braked_on_a_slope_holds()
    {
        const float mass = 175, slope = 15 * Deg;
        var runs = new List<(string Name, SoilDef Soil, float G, float Yaw, float Shake, float Dt)>();
        foreach (var (name, yaw) in new[] { ("downhill", 0f), ("diagonally", 45 * Deg), ("across", 90 * Deg) })
            foreach (float shake in new[] { 0f, 0.05f })
                runs.Add(($"luna {name}", Soils.Luna, MoonG, yaw, shake, 0.001f));
        foreach (var (soil, g) in new[] { (Soils.Earth, EarthG), (Soils.Mars, MarsG) })
            foreach (float dt in new[] { 1f / 240, 1f / 720 })
                runs.Add(($"{soil.Id} across, steps of 1/{1 / dt:F0} s", soil, g, 90 * Deg, 0f, dt));
        var results = new (float Settled, float Late, float Shaken)[runs.Count];
        Parallel.For(0, runs.Count, n =>
        {
            var (_, soil, g, yaw, shake, dt) = runs[n];
            var rig = new WheelRig(Lrv, soil, g, mass * g * MathF.Cos(slope));
            float damping = SuspensionDamping(rig.Settle(), mass);
            var state = rig.State;
            Vector3 hub = rig.Hub, v = default;
            Vector3 downhill = MathF.Cos(yaw) * WheelRig.Forward + MathF.Sin(yaw) * WheelRig.Axle;
            Vector3 gravity = -g * (MathF.Cos(slope) * WheelRig.Up - MathF.Sin(slope) * downhill);
            Vector3 start = hub;
            // Mean place downhill over 10 s windows ending at 60, 300 and 600 s.
            int perSecond = (int)MathF.Round(1 / dt), window = 10 * perSecond;
            float at60 = 0, at300 = 0, at600 = 0;
            for (int i = 1; i <= 600 * perSecond; i++)
            {
                float t = i * dt;
                TreadContact.Evaluate(Lrv, soil, rig.Table, rig.Ground, null, hub, WheelRig.Axle, v, Vector3.Zero,
                    g, dt, ref state, out var r);
                v += ((r.Force - damping * v.X * WheelRig.Up) / mass + gravity * (1 + shake * MathF.Sin(2 * MathF.PI * 10 * t))) * dt;
                hub += v * dt;
                float place = Vector3.Dot(hub - start, downhill) / window;
                if (i > 50 * perSecond && i <= 60 * perSecond) at60 += place;
                if (i > 290 * perSecond && i <= 300 * perSecond) at300 += place;
                if (i > 590 * perSecond) at600 += place;
            }
            results[n] = (at60, (at600 - at300) * 1000, (at600 - at60) * 1000 / 9);
        });
        var found = new List<string>();
        for (int n = 0; n < runs.Count; n++)
        {
            var (name, _, _, _, shake, _) = runs[n];
            var (settled, late, shaken) = results[n];
            found.Add(shake == 0
                ? $"{name}: settled {settled * 1000:F1} mm down, last 5 min {late:F4} mm"
                : $"{name} shaken: {shaken:F4} mm/min");
        }
        Report("LRV wheel braked on 15 degrees for 10 min: " + string.Join("; ", found));
        for (int n = 0; n < runs.Count; n++)
        {
            var (name, _, _, _, shake, _) = runs[n];
            if (shake == 0) Check.Below($"{name}: creep over the last 5 minutes (mm)", MathF.Abs(results[n].Late), 0.1);
            else Check.Below($"{name} shaken: creep after the first minute (mm/min)", MathF.Abs(results[n].Shaken), 1);
        }
    }

    /// <summary>
    /// A locked wheel sliding on luna has its load doubled: soil newly loaded carries its share of the strength once
    /// sheared, so after 0.3 m the drag per load is back within 5 % of a wheel that slid under the double load all along.
    /// </summary>
    private static void Load_doubled_while_sliding()
    {
        const float speed = 0.2f, dt = 0.002f;
        float DragPerLoad(WheelRig rig) => -Vector3.Dot(rig.Last.Force, WheelRig.Forward) / rig.Load;
        WheelRig Sliding(float load) => new(Lrv, Soils.Luna, MoonG, load) { Speed = speed, Spin = 0 };
        var doubled = Sliding(285);
        for (int i = 0; i < 1000; i++) doubled.Step(dt);
        float before = DragPerLoad(doubled);
        doubled.Load *= 2;
        float travelled = 0;
        while (travelled < 0.3f)
        {
            doubled.Step(dt);
            travelled += speed * dt;
        }
        float after = DragPerLoad(doubled);
        var steady = Sliding(570);
        for (int i = 0; i < 1000 + (int)(0.3f / speed / dt); i++) steady.Step(dt);
        float reference = DragPerLoad(steady);
        Report($"locked LRV wheel sliding on luna: drag / load {before:F3} at 285 N, {after:F3} 0.3 m after doubling, " +
               $"{reference:F3} under 570 N all along");
        Check.Near("drag / load 0.3 m after doubling / under the double load all along", after / reference, 1, 0.05);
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
        rig.State.UnloadBehind = 1;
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
            var state = new ShearState { Shear = new Vector2(0.01f, 0), UnloadBehind = 1, Dig = 0.02f, PitCentre = rig.Ground.MapPoint(rig.Hub) };
            TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle, velocity,
                -spin * WheelRig.Axle, MoonG, 0.01f, ref state, out _);
            Check.True(float.IsFinite(state.Shear.X) && float.IsFinite(state.Shear.Y) && float.IsFinite(state.UnloadBehind) && float.IsFinite(state.UnloadAhead)
                && float.IsFinite(state.Dig) && float.IsFinite(state.PitCentre.X) && float.IsFinite(state.PitCentre.Y),
                $"state finite after v {velocity}, spin {spin}");
            Check.True(state.Dig == 0.02f, $"the pit keeps its depth after v {velocity}, spin {spin}");
            TreadContact.Evaluate(Lrv, Soils.Luna, rig.Table, rig.Ground, null, rig.Hub, WheelRig.Axle, Vector3.UnitZ,
                -WheelRig.Axle / Lrv.Radius, MoonG, 0.01f, ref state, out var next);
            Check.True(float.IsFinite(next.Force.X) && float.IsFinite(next.Force.Y) && float.IsFinite(next.Force.Z),
                $"next step finite after v {velocity}, spin {spin}");
        }
    }

    /// <summary>
    /// Every corner of the contact at once, on all soils and wheels at their 1 g loads: overlap from none to past the inner
    /// stop, level and sloped ground along and across the wheel, a pit, ruts shallower and deeper than the tread, and
    /// each mix of unload shares, rolling both ways. A throw in the step would freeze every vehicle in the bubble, so
    /// any exception or non-finite value fails.
    /// </summary>
    private static void Any_contact_is_finite_and_never_throws()
    {
        int cases = 0;
        foreach (var soil in new[] { Soils.Luna, Soils.Mars, Soils.Earth })
        foreach (var wheel in LabWheels.All.Append(Viper))
        {
            var rig = new WheelRig(wheel, soil, EarthG, LabWheels.TypicalMass(wheel) * EarthG, ruts: true);
            float radius = wheel.Radius;
            // Overlaps past the inner stop and on to a third of the radius.
            float deepest = MathF.Max(0.33f * radius, wheel.StopTravel * 3);
            foreach (var (along, across) in new[] { (0f, 0f), (0.35f, 0f), (-0.35f, 0f), (0f, 0.3f), (0.25f, -0.25f) })
            {
                var heights = rig.Ground.Heights;
                for (int row = 0; row < rig.Ground.Rows; row++)
                for (int column = 0; column < rig.Ground.Columns; column++)
                    heights[column + row * rig.Ground.Columns] = MathF.Tan(along) * (column * rig.Ground.Spacing - 12)
                        + MathF.Tan(across) * (row * rig.Ground.Spacing - 6);
                foreach (float pit in new[] { 0f, 0.1f * radius })
                foreach (float rut in new[] { 0f, 0.004f, 0.03f, 0.12f })
                foreach (var (behind, ahead) in new[] { (0f, 0f), (1f, 0f), (0f, 1f), (1f, 1f), (0.5f, 0.3f) })
                for (int step = 0; step <= 24; step++)
                {
                    float overlap = deepest * step / 24;
                    var hub = new Vector3(radius - overlap, 0.01f, 0.03f);
                    rig.Ruts!.Clear();
                    if (rut > 0)
                        for (float z = -1; z <= 1; z += RutField.CellSize)
                        for (float y = -0.6f; y <= 0.6f; y += RutField.CellSize)
                            rig.Ruts.Press(rig.Ground.MapPoint(new Vector3(0, y, z)), rut);
                    foreach (float speed in new[] { 0.7f, -0.7f })
                    foreach (float dt in new[] { 0f, 1f / 240 })
                    {
                        var state = new ShearState
                        {
                            Shear = new Vector2(0.01f, -0.005f), Yield = 0.5f, Stiffness = new Vector2(1e5f, 1e5f),
                            UnloadBehind = behind, UnloadAhead = ahead, Dig = pit, PitCentre = rig.Ground.MapPoint(hub),
                        };
                        string name = $"{wheel.Id} on {soil.Id}, slope {along:F2}/{across:F2}, pit {pit:F3}, rut {rut}, "
                            + $"unload {behind}/{ahead}, overlap {overlap:F4} m, v {speed}, dt {dt:F4}";
                        TreadResult r;
                        try
                        {
                            TreadContact.Evaluate(wheel, soil, rig.Table, rig.Ground, rig.Ruts, hub, WheelRig.Axle,
                                speed * WheelRig.Forward, -speed / radius * 1.2f * WheelRig.Axle, EarthG, dt, ref state, out r);
                        }
                        catch (Exception ex)
                        {
                            throw new CheckFailed($"{name}: threw {ex.GetType().Name}: {ex.Message}");
                        }
                        Check.True(Finite(r.Force) && Finite(r.TorqueAtHub) && Finite(r.Centre) && Finite(r.Normal)
                            && float.IsFinite(r.NormalForce) && float.IsFinite(r.NormalStiffness)
                            && float.IsFinite(r.ShearStiffness.X) && float.IsFinite(r.ShearStiffness.Y)
                            && float.IsFinite(r.ShearDamping.X) && float.IsFinite(r.ShearDamping.Y)
                            && float.IsFinite(r.ContactLength) && float.IsFinite(r.MeanPressure) && float.IsFinite(r.Sinkage)
                            && float.IsFinite(r.Slip), $"{name}: result finite");
                        Check.True(float.IsFinite(state.Shear.X) && float.IsFinite(state.Shear.Y) && float.IsFinite(state.Yield)
                            && float.IsFinite(state.Stiffness.X) && float.IsFinite(state.Stiffness.Y)
                            && float.IsFinite(state.UnloadBehind) && float.IsFinite(state.UnloadAhead) && float.IsFinite(state.Dig),
                            $"{name}: state finite");
                        cases++;
                    }
                }
            }
        }
        Report($"contact sweep: {cases} cases finite, none threw");
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// <summary>
    /// A wheel at rest in ruts pressed unevenly (deep ahead, shallow behind) gets the same force, within 1 % of its load,
    /// whichever way the unload shares lean by a hair, and as a rut starts to count: the step must not chatter between
    /// the front and back cells, or a parked rover bounces and creeps.
    /// </summary>
    private static void Rut_read_is_continuous_at_rest()
    {
        foreach (var (wheel, soil, g) in new[] { (Lrv, Soils.Luna, MoonG), (LabWheels.Scout, Soils.Luna, MoonG), (Curiosity, Soils.Mars, MarsG) })
        {
            var rig = new WheelRig(wheel, soil, g, LabWheels.TypicalMass(wheel) * g / 4, ruts: true);
            rig.Settle();
            for (float z = -1; z <= 1; z += RutField.CellSize / 2)
            for (float y = -0.6f; y <= 0.6f; y += RutField.CellSize / 2)
                rig.Ruts!.Press(rig.Ground.MapPoint(new Vector3(0, y, z)), z > 0 ? 0.05f : 0.004f);
            Vector3 Force(float behind, float ahead)
            {
                var state = new ShearState { UnloadBehind = behind, UnloadAhead = ahead };
                TreadContact.Evaluate(wheel, soil, rig.Table, rig.Ground, rig.Ruts, rig.Hub, WheelRig.Axle, Vector3.Zero,
                    Vector3.Zero, g, 0, ref state, out var r);
                return r.Force;
            }
            const float hair = 1e-4f;
            float lean = (Force(1, 1 - hair) - Force(1 - hair, 1)).Length() / rig.Load;
            float start = (Force(0, 0) - Force(hair, 0)).Length() / rig.Load;
            Report($"{wheel.Id} on {soil.Id} at rest in uneven ruts: force change / load when the shares lean the other way {lean:G3}, as a rut starts {start:G3}");
            Check.Below($"{wheel.Id}: force change / load, shares leaning the other way", lean, 0.01);
            Check.Below($"{wheel.Id}: force change / load, rut starting to count", start, 0.01);
        }
    }

    /// <summary>Starting to unload on the other side cannot move the pressure sampling points at a fixed pose.</summary>
    private static void Tread_pressure_is_continuous_at_zero_unload()
    {
        // Reproduce the deep pit contact that gained energy as the wheel reversed in Energy_never_rises.
        var rig = new WheelRig(Lrv, Soils.Earth, EarthG, 175 * EarthG)
        {
            Hub = new Vector3(0.23661108f, 0, -1.7177733f),
            State = new ShearState { Dig = 0.08487221f, PitCentre = new Vector2(10.052902f, 6), UnloadBehind = 1 },
        };
        var before = rig.Probe();
        rig.State.UnloadAhead = 5e-6f;
        var after = rig.Probe();
        Check.True(before.Touching && before.NormalForce > rig.Load, "the wheel is deeply pressed into the pit");
        float change = (after.Force - before.Force).Length();
        Report($"starting to unload at a fixed pose changes {before.NormalForce:F0} N by {change:F3} N");
        Check.Below("force change / normal load", change / before.NormalForce, 1e-4);
    }

    /// <summary>
    /// A failed solver step is undone whole, ruts included: after Mark, presses into new cells, deeper presses into old
    /// ones and a crowded hash are all taken back by Undo, without allocating.
    /// </summary>
    private static void Ruts_undo_to_the_mark()
    {
        var ruts = new RutField();
        var random = new Random(5);
        Vector2 Cell() => new(random.NextSingle() * 40 - 20, random.NextSingle() * 40 - 20);
        for (int i = 0; i < 2000; i++)
        {
            var c = Cell();
            ruts.Press(c, 0.01f + 0.05f * random.NextSingle());
        }
        var probes = new Vector2[6000];
        for (int i = 0; i < probes.Length; i++) probes[i] = Cell();
        var expected = probes.Select(ruts.Deepest).ToArray();

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        ruts.Mark();
        for (int i = 0; i < 3000; i++) ruts.Press(i % 2 == 0 ? probes[i] : Cell(), 0.02f + 0.1f * random.NextSingle());
        ruts.Undo();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        int wrong = 0;
        for (int i = 0; i < probes.Length; i++) if (ruts.Deepest(probes[i]) != expected[i]) wrong++;
        Report($"ruts: 3000 presses after Mark undone, {wrong} of {probes.Length} probes differ, {allocated} bytes allocated");
        Check.True(wrong == 0, "every probed cell as it was at the mark");
        Check.True(allocated == 0, "Mark, Press and Undo allocate nothing");

        // Undo without a new Mark takes back nothing.
        ruts.Press(probes[0], 0.5f);
        ruts.Undo();
        Check.True(ruts.Deepest(probes[0]) == 0.5f, "presses after an Undo stay until the next Mark");
    }

    private static void No_force_without_overlap()
    {
        foreach (var wheel in LabWheels.All)
        {
            var rig = new WheelRig(wheel, Soils.Mars, MarsG, 100);
            rig.Hub.X = wheel.Radius + 1e-4f;
            rig.Speed = 3;
            rig.Spin = 20;
            rig.State = new ShearState { Shear = new Vector2(0.05f, 0.01f), UnloadBehind = 1, Dig = 0 };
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
                foreach (float f in new[] { r.Force.X, r.Force.Y, r.Force.Z, r.TorqueAtHub.Y, r.NormalStiffness, r.ShearStiffness.X, r.ShearStiffness.Y, r.ShearDamping.X,
                             r.Sinkage, rig.State.Shear.X, rig.State.Yield, rig.State.Dig, rig.Hub.X, rig.Hub.Z, rig.Spin })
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
        // The runtime's own tiering may allocate on this thread while it recompiles a hot method (seen after the other
        // checks had run); an allocation by the call itself shows in every round.
        long allocated = 0;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++) Evaluate(rig, ref state);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated == 0) break;
            Thread.Sleep(200);
        }
        Check.True(allocated == 0, $"{allocated} bytes allocated in 10 000 calls, in each of 5 rounds");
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
        // Target 1.0 us per call on an idle AlexPC performance core (physics.md); the gate is the whole rover step in the
        // solver's benchmark, so this only catches a large slowdown.
        Report("benchmark TreadContact.Evaluate: " + string.Join(", ", found) + " (target 1.0 us)");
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
