using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>Motors, steering and the driver aids (docs/rovers/physics.md, "Drivetrain"), on the ready-made rovers.</summary>
internal static class DriveTests
{
    public static readonly (string, Action)[] All =
    [
        ("Motor_at_stall_no_load_and_power_limit", Motor_at_stall_no_load_and_power_limit),
        ("Motor_overdrive_preserves_the_power_curve_and_brake", Motor_overdrive_preserves_the_power_curve_and_brake),
        ("Steering_angles_follow_Ackermann", Steering_angles_follow_Ackermann),
        ("Live_steering_tuning_scales_the_speed_cap", Live_steering_tuning_scales_the_speed_cap),
        ("Speed_grip_ramps_from_crawl_and_clamps_live_settings", Speed_grip_ramps_from_crawl_and_clamps_live_settings),
        ("Speed_grip_reduces_slide_without_widening_turns", Speed_grip_reduces_slide_without_widening_turns),
        ("Steering_limit_uses_planar_speed_and_local_grip", Steering_limit_uses_planar_speed_and_local_grip),
        ("Soil_turns_change_course_and_recover_after_release", Soil_turns_change_course_and_recover_after_release),
        ("Partial_aids_blend_only_the_correction", Partial_aids_blend_only_the_correction),
        ("Driver_aid_indicators_report_actual_interventions", Driver_aid_indicators_report_actual_interventions),
        ("Turn_on_the_spot_turns_in_place", Turn_on_the_spot_turns_in_place),
        ("Traction_limit_holds_slip_on_luna", Traction_limit_holds_slip_on_luna),
        ("Steering_limit_keeps_the_Moon_Buggy_upright", Steering_limit_keeps_the_Moon_Buggy_upright),
        ("Braking_from_5_m_s", Braking_from_5_m_s),
        ("Holding_a_15_degree_slope", Holding_a_15_degree_slope),
        ("Throttle_and_brake_in_the_air_pitch_the_rover", Throttle_and_brake_in_the_air_pitch_the_rover),
        ("Sideways_landing_recovers", Sideways_landing_recovers),
        ("Driven_stupidly_it_rolls_over", Driven_stupidly_it_rolls_over),
        ("Top_speed_from_motor_power_and_rolling_resistance", Top_speed_from_motor_power_and_rolling_resistance),
        ("Flight_over_the_ridge_is_ballistic", Flight_over_the_ridge_is_ballistic),
        ("Sliding_sideways_into_a_kerb_trips_it_over", Sliding_sideways_into_a_kerb_trips_it_over),
        ("Ride_height_raises_and_lowers_the_body", Ride_height_raises_and_lowers_the_body),
        ("Tipping_line_from_the_support_polygon", Tipping_line_from_the_support_polygon),
        ("Hold_lets_go_for_any_input", Hold_lets_go_for_any_input),
        ("A_steerable_corner_steers_without_a_motor", A_steerable_corner_steers_without_a_motor),
        ("Set_speed_is_held_on_level_and_downhill", Set_speed_is_held_on_level_and_downhill),
        ("Set_speed_after_a_climb_does_not_overshoot", Set_speed_after_a_climb_does_not_overshoot),
        ("Set_speed_in_a_turn_and_to_a_stop", Set_speed_in_a_turn_and_to_a_stop),
        ("Set_speed_ramp_follows_the_keys", Set_speed_ramp_follows_the_keys),
    ];

    private const float Deg = MathF.PI / 180;

    private static DriveCommand Command(float throttle = 0, float brake = 0, float steer = 0, float spin = 0, float speed = 0,
        DriveAids aids = DriveAids.All) => new(throttle, brake, steer, 0, spin, 0, speed, 1, aids);

    private static (RoverSolver Solver, LabHost Host) Make(Design design, string body, Func<float, float, float>? ground = null)
    {
        var (soil, gravity) = CourseRunner.BodyOf(body);
        var warnings = new List<string>();
        var rig = design.Build(gravity, warnings);
        var solver = new RoverSolver(rig, soil);
        return (solver, new LabHost(solver, ground ?? ((_, _) => 0), [], gravity));
    }

    private static void Live_steering_tuning_scales_the_speed_cap()
    {
        var (solver, host) = Make(ReadyMade.MoonBuggy(), "earth");
        host.Place(0, 0, 12);
        var command = Command(steer: 1);
        host.Step(command);
        float normal = solver.Drive.Curvature;
        Check.Above("stock steering curvature", normal, 0);
        solver.SetTuning(new RoverTuning(1, 1, 0.5f));
        host.Step(command);
        Check.Near("reduced curvature at speed", solver.Drive.Curvature / normal, 0.5, 0.02);
        solver.SetTuning(RoverTuning.Default);
        host.Step(command);
        Check.Near("default curvature restored", solver.Drive.Curvature / normal, 1, 0.03);
        solver.SetTuning(RoverTuning.Default with { SteeringAtSpeed = 1.25f });
        host.Step(command);
        Check.Near("tighter assisted turn", solver.Drive.Curvature / normal, 1.25, 0.03);
        Check.Near("max steering still respects tipping", DriverAids.CurvatureLimit(5, 1, 3, RoverTuning.MaxSteering),
            DriverAids.TipShare / 25, 1e-6);
    }

    private static void Speed_grip_ramps_from_crawl_and_clamps_live_settings()
    {
        var (solver, _) = Make(ReadyMade.MoonBuggy(), "luna");
        var tuning = RoverTuning.Default;
        Check.Near("100% is the previous 5x maximum", tuning.SpeedGrip, 5, 0);
        solver.SetTuning(tuning with { SpeedGrip = RoverTuning.MinPlayerSpeedGrip });
        Check.Near("50% at full speed", solver.Tuning.GripAtSpeed(6, 1.62f), 2.5, 0);
        Check.Near("crawl in low gravity", tuning.GripAtSpeed(1, 0.1f), 1, 0);
        Check.Near("halfway", tuning.GripAtSpeed(3.5f, 1.62f), (1 + tuning.SpeedGrip) / 2, 1e-6);
        Check.Near("full", tuning.GripAtSpeed(6, 1.62f), tuning.SpeedGrip, 1e-6);
        Check.Below("later on Earth", tuning.GripAtSpeed(6, 9.81f), tuning.GripAtSpeed(6, 3.71f));
        solver.SetTuning(tuning with { SpeedGrip = 100 });
        Check.Near("bounded well above full speed", solver.Tuning.GripAtSpeed(40, 9.81f), 10, 0);
        solver.SetTuning(tuning with { SpeedGrip = float.NaN });
        Check.Near("invalid input restores default grip", solver.Tuning.GripAtSpeed(40, 1.62f), 5, 0);
    }

    private static void Speed_grip_reduces_slide_without_widening_turns()
    {
        foreach (string body in new[] { "luna", "mars", "earth" })
        {
            var original = Turn(body, RoverTuning.MinSpeedGrip);
            var boosted = Turn(body, RoverTuning.DefaultSpeedGrip);
            Console.WriteLine($"     {body} at 10 m/s, 1x vs default: peak sideslip {original.Slip:F2} -> {boosted.Slip:F2} deg, " +
                $"course change {original.Turn:F1} -> {boosted.Turn:F1} deg");
            Check.Below($"{body} peak sideslip", boosted.Slip, original.Slip * 0.75f);
            Check.Above($"{body} course change", boosted.Turn, original.Turn * 0.95f);
        }

        static (float Slip, float Turn) Turn(string body, float multiplier)
        {
            var (solver, host) = Make(ReadyMade.MoonBuggy(), body);
            host.Place(0, 0, 10);
            for (int i = 0; i < 60; i++) host.Step(Command() with { TargetSpeed = 10 });
            solver.SetTuning(RoverTuning.Default with { SpeedGrip = multiplier });
            float peak = 0;
            for (int i = 0; i < 120; i++)
            {
                host.Step(Command(steer: 1) with { TargetSpeed = 10 });
                var v = host.RoverVelocity;
                peak = MathF.Max(peak, MathF.Atan2(MathF.Abs(v.Y), v.Z) / Deg);
            }
            Check.True(host.Failures == 0 && host.AllFinite, body);
            Check.Above($"{body} forward speed", host.Speed, 9);
            return (peak, MathF.Atan2(host.Velocity.Y, host.Velocity.Z) / Deg);
        }
    }

    private static void Steering_limit_uses_planar_speed_and_local_grip()
    {
        const float lunarBudget = 0.81f;
        Check.Near("original grip retains the original cap", DriverAids.CorneringBudget(lunarBudget, 1, 6, 0), lunarBudget, 1e-6);
        Check.Near("full grip on Luna", DriverAids.CorneringBudget(lunarBudget, 3, 6, 0), 1.62, 1e-6);
        Check.Near("a slide halves the extra steering", DriverAids.CorneringBudget(lunarBudget, 3, 6, -0.35f), 1.215, 1e-6);
        Check.Near("fast driving reduces the extra steering", DriverAids.CorneringBudget(lunarBudget, 3, 12, 0), 1.0125, 1e-6);
        Check.Near("strong gravity keeps its own limit", DriverAids.CorneringBudget(7, 3, 6, 0), 7, 1e-6);
        var (solver, host) = Make(ReadyMade.MoonBuggy(), "mars");
        var turn = Command(steer: 1);
        float gravity = host.Gravity;
        foreach (var soil in new[] { Soils.Mars, Soils.Luna, Soils.Earth })
        {
            solver.SetSoil(soil);
            float straightLimit = 0;
            foreach (var velocity in new[] { new Vector3(0, 0, 5), new Vector3(0, 4, 3), new Vector3(0, -5, 0), new Vector3(0, 0, -5) })
            {
                host.Place(0, 0, velocity.Z);
                host.Velocity = velocity;
                host.Step(turn);
                float budget = DriverAids.CorneringBudget(gravity * soil.SteeringLimitG, solver.Tuning.GripAtSpeed(5, gravity), 5, velocity.Y);
                Check.Near($"{soil.Id} curvature at {velocity}", solver.Drive.Curvature, budget / 25, 1e-5);
                if (velocity.Z == 5) straightLimit = solver.Drive.Curvature;
                else if (velocity.Z == -5) Check.Near("reverse has the same limit", solver.Drive.Curvature, straightLimit, 1e-6);
                else Check.True(solver.Drive.Curvature <= straightLimit, "sliding cannot open the steering limit");
                Check.True((host.Report.ActiveAids & DriveAids.SteeringLimit) != 0, "the steering aid intervened");
            }
        }
        host.Step(turn with { Aids = DriveAids.None });
        Check.Near("unassisted full lock", solver.Drive.Curvature, solver.Drive.Geometry.MaxCurvature, 1e-6);
        host.Velocity = default;
        host.Step(turn);
        Check.Near("low-speed full lock", solver.Drive.Curvature, solver.Drive.Geometry.MaxCurvature, 1e-6);
        Check.Near("tip limit still binds on a tall rig", DriverAids.CurvatureLimit(5, 1, 3), DriverAids.TipShare / 25, 1e-6);
    }

    // W to a retained speed, D for three seconds, then hands off. A yawing rover can still be travelling
    // almost straight. Measure the change in direction of travel and the slide that remains after release.
    private static void Soil_turns_change_course_and_recover_after_release()
    {
        var buggy = ReadyMade.MoonBuggy();
        var dune = ReadyMade.DuneRunner();
        foreach (var (design, body, speed, runUp, minTurn, maxSlip, recovery) in new[]
        {
            (buggy, "earth", 2, 4, 105, 12, 3), (dune, "earth", 6, 5, 140, 12, 3),
            (buggy, "mars", 5, 5, 75, 8, 3), (dune, "mars", 6, 6, 58, 8, 3),
            (buggy, "luna", 2, 8, 50, 12, 3), (buggy, "luna", 5, 8, 32, 6, 3),
            (buggy, "luna", 8, 16, 13, 6, 3),
            // The heavier Dune Runner needs a longer approach to reach 6 m/s on the Moon, and more room to recover.
            (dune, "luna", 2, 8, 45, 15, 3), (dune, "luna", 6, 21, 20, 10, 6),
        })
        {
            var (solver, host) = Make(design, body);
            host.Place(0, 0, 0);
            for (int i = 0; i < 120; i++) host.Step(Command(brake: 1));
            float rate = SetSpeed.Rate(solver.Rig);
            float steer = 0, peak = 0, slip = 0, turn = 0, slowest = speed, lastCourse = 0;
            for (int i = -runUp * 60; i < (3 + recovery) * 60; i++)
            {
                float target = MathF.Min(speed, (runUp * 60 + i + 1) * host.Dt * rate);
                steer = Math.Clamp(steer + (i is >= 0 and < 180 ? 1 : -1) * host.Dt / 0.25f, 0, 1);
                host.Step(new DriveCommand(0, 0, steer, 0, 0, 0, speed, 0.6f, DriveAids.All, target));
                if (i < 0) continue;
                var v = host.RoverVelocity;
                slip = MathF.Atan2(MathF.Abs(v.Y), v.Z) / Deg;
                peak = MathF.Max(peak, slip);
                slowest = MathF.Min(slowest, v.Z);
                // A grippy rover can turn past 180 degrees on Earth. Count signed changes across the wrap.
                if (i < 180)
                {
                    float course = MathF.Atan2(host.Velocity.Y, host.Velocity.Z);
                    turn += MathF.IEEERemainder(course - lastCourse, MathF.Tau) / Deg;
                    lastCourse = course;
                }
            }
            string name = $"{design.Name} on {body} at {speed} m/s";
            Console.WriteLine($"     {name}: turned {turn:F1} deg, sideslip peak {peak:F1} deg, after release {slip:F1} deg, minimum forward {slowest:F2} m/s");
            Check.True(host.Failures == 0 && host.AllFinite, name);
            Check.Above($"{name} change of course (deg)", turn, minTurn);
            Check.Above($"{name} forward speed", slowest, 0.9f * speed);
            Check.Below($"{name} peak sideslip (deg)", peak, maxSlip);
            Check.Below($"{name} sideslip {recovery} s after release (deg)", slip, 2);
        }
    }

    private static void Partial_aids_blend_only_the_correction()
    {
        var (solver, _) = Make(ReadyMade.MoonBuggy(), "luna");
        var drive = solver.Drive;
        var steer = new float[solver.Rig.WheelCount];
        for (int i = 0; i < steer.Length; i++) drive.Observe(i, true, 1, 1);
        void CheckLevels(string what, Func<int, float> measure)
        {
            float off = measure(0), full = measure(3);
            Check.True(MathF.Abs(off - full) > .001f, what + " actually limits");
            for (int level = 1; level <= 2; level++)
                Check.Near(what, measure(level), off + (full - off) * level / 3, .00001);
        }

        foreach (float speed in new[] { 6f, 15f, -10f })
        foreach (float direction in new[] { -1f, 1f })
            CheckLevels("turn at speed", level =>
            {
                drive.Plan(Command(steer: direction) with { Assists = new(0, level, false) },
                    Vector3.UnitZ * speed, 1.62f, .02f, steer);
                Check.True((drive.ActiveAids == DriveAids.SteeringLimit) == (level != 0), "only assisted turns light STEER");
                return drive.Curvature;
            });
        foreach (float direction in new[] { -1f, 1f })
        {
            CheckLevels("wheel torque", level =>
            {
                drive.Plan(Command(direction) with { Assists = new(level, 0, false) }, default, 1.62f, .02f, steer);
                return drive.Throttle[0];
            });
            CheckLevels("tread speed above motor cap", level =>
            {
                drive.Plan(Command() with { TargetSpeed = 100 * direction, Assists = new(level, 0, false) }, default, 1.62f, .02f, steer);
                Check.True((drive.ActiveAids == DriveAids.TractionLimit) == (level != 0), "only assisted pulls light TRAC");
                return drive.SpinTarget[0];
            });
        }
        drive.SetWheelControls(Enumerable.Repeat(new WheelControl(Steering: false), steer.Length).ToArray());
        // The skid path radius changes linearly in curvature, not in individual wheel speed.
        float limit = DriverAids.CurvatureLimit(4, DriverAids.TipAcceleration(1.62f, drive.HalfTrack, drive.Height));
        for (int level = 0; level <= 3; level++)
        {
            drive.Plan(Command(steer: 1) with { TargetSpeed = 4, Assists = new(0, level, false) },
                Vector3.UnitZ * 4, 1.62f, .02f, steer);
            float requested = drive.Geometry.SkidCurvature;
            float curvature = requested + (MathF.Min(limit, requested) - requested) * level / 3;
            float target = 4 * drive.Geometry.PathRatio(0, curvature) / solver.Rig.Wheels[0].Wheel.Radius;
            Check.Near("skid steering", MathF.Abs(drive.SpinTarget[0]), MathF.Min(target, drive.Motors[0]!.CruiseSpeed), .00001);
        }
    }

    private static void Driver_aid_indicators_report_actual_interventions()
    {
        var (solver, host) = Make(ReadyMade.MoonBuggy(), "luna");
        var drive = solver.Drive;
        var rig = solver.Rig;
        var steer = new float[rig.WheelCount];
        var start = Command() with { TargetSpeed = 1 };
        drive.Plan(start, default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.TractionLimit, "traction clips a requested tread target from rest");
        drive.Plan(start with { PowerShare = 0 }, default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "no motor power means no traction intervention");
        drive.Plan(start with { Aids = DriveAids.None }, default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "disabled aid reports none");
        drive.Plan(Command(steer: 1), Vector3.UnitZ * 20, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.SteeringLimit, "tight turn is clipped at speed");
        drive.Plan(Command(steer: 1), default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "steering input alone is not an intervention");
        drive.SetWheelControls(Enumerable.Repeat(new WheelControl(Steering: false), rig.WheelCount).ToArray());
        var skid = Command(steer: 1) with { TargetSpeed = 10 };
        drive.Plan(skid, Vector3.UnitZ * 10, 1.62f, .02f, steer);
        Check.True((drive.ActiveAids & DriveAids.SteeringLimit) != 0, "skid-steer limiter actually changes driven wheel path ratios");
        drive.SetWheelControls(Enumerable.Repeat(new WheelControl(WheelMode.Freespin, Steering: false), rig.WheelCount).ToArray());
        drive.Plan(skid, Vector3.UnitZ * 10, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "no wheel receives a skid-steer command when every wheel free-spins");
        drive.SetWheelControls(default);
        drive.Plan(Command(), default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.DownhillHold && drive.Brake.All(x => x == 1), "automatic brake engages hold");
        drive.Plan(Command(brake: 1), default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "manual brake does not light the automatic hold");
        drive.Plan(Command() with { Coast = true }, default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "coasting clears traction and hold");
        drive.SetWheelControls(Enumerable.Repeat(new WheelControl(WheelMode.Locked), rig.WheelCount).ToArray());
        drive.Plan(Command(), default, 1.62f, .02f, steer);
        Check.True(drive.ActiveAids == DriveAids.None, "no automatic friction brake command reaches locked wheels");
        drive.SetWheelControls(default);

        // True raw torque limiting: deliberately reduce the traction feedback before applying a throttle.
        host.Place(0, 0, 0, gap: 20);
        host.Dt = .001f;
        solver.ForcedSubsteps = 1;
        for (int i = 0; i < rig.WheelCount; i++) drive.Observe(i, true, 1, 1);
        var throttle = Command(1, aids: DriveAids.TractionLimit);
        host.Step(throttle);
        Check.True(host.Report.ActiveAids == DriveAids.TractionLimit, "applied wheel torque is reduced");
        host.Place(0, 0, 0, gap: 20);
        host.Step(throttle with { Throttle = 0 });
        Check.True(host.Report.ActiveAids == DriveAids.None, "an unused reduced traction share stays idle");
        host.Place(0, 0, 0, gap: 20);
        host.Step(throttle with { PowerShare = 0 });
        Check.True(host.Report.ActiveAids == DriveAids.None, "a zero-power motor has no torque to constrain");
        drive.SetWheelControls(Enumerable.Repeat(new WheelControl(TorquePercent: 1), rig.WheelCount).ToArray());
        host.Place(0, 0, 0, gap: 20);
        host.Step(throttle);
        Check.True(host.Report.ActiveAids == DriveAids.None, "a smaller independent wheel cap already limits torque");
        drive.SetWheelControls(default);
        for (int i = 0; i < rig.WheelCount; i++) drive.Observe(i, true, 1, 1);
        host.Place(0, 0, 1, gap: 20);
        host.Step(throttle with { Throttle = 0, TargetSpeed = 1 });
        Check.True(host.Report.ActiveAids == DriveAids.None, "set speed matched by the wheels leaves a reduced but unused torque share idle");
        host.Place(0, 0, 1, gap: 20);
        host.Step(throttle with { Throttle = 0, TargetSpeed = 1.1f });
        Check.True(host.Report.ActiveAids == DriveAids.TractionLimit, "set-speed controller is actually torque-limited even below the tread clamp");
        host.Place(0, 0, 1, gap: 20);
        host.Step(throttle with { Throttle = 0, TargetSpeed = 1.001f, Brake = 1 });
        Check.True(host.Report.ActiveAids == DriveAids.TractionLimit, "implicit speed law saturates against the reduced torque limit when the brake slows the wheel");
        host.Place(0, 0, 0, gap: 20);
        host.Prepare();
        var input = new StepInput { Dt = host.Dt, Velocity = host.Velocity, Orientation = host.Orientation, Up = LabHost.Up, Gravity = host.Gravity };
        solver.Step(input, host.Patch, host.Obstacles, throttle, host.Report);
        Check.True(!host.Report.Failed && host.Report.ActiveAids == DriveAids.TractionLimit, "a successful step reports the torque limit");
        solver.RejectHandoff(input, host.Obstacles, host.Report);
        Check.True(host.Report.Failed && host.Report.ActiveAids == DriveAids.None, "a rejected step reports no stale intervention");
        host.Place(0, 0, 0, gap: 20);
        host.Step(throttle with { Aids = DriveAids.None });
        Check.True(host.Report.ActiveAids == DriveAids.None, "bypassing traction clears the intervention immediately");
        Check.True(host.AllFinite && host.Failures == 0 && host.SolverBytes == 0, "diagnostics add no solver failures or allocations");
    }

    private static void Motor_at_stall_no_load_and_power_limit()
    {
        foreach (var id in new[] { "MotorS", "MotorM", "MotorL", "MotorXL" })
        {
            var m = LabParts.Catalogue.Motor(LabParts.Prefix + id)!;
            float stall = MotorModel.Torque(m, 1, 0, m.NoLoadSpeed, m.PeakPower, out _);
            float none = MotorModel.Torque(m, 1, m.NoLoadSpeed, m.NoLoadSpeed, m.PeakPower, out _);
            float corner = m.PeakPower / m.StallTorque;               // where the power limit begins
            float fast = MathF.Min(2 * corner, 0.8f * m.NoLoadSpeed);
            float powered = MotorModel.Torque(m, 1, fast, m.NoLoadSpeed, m.PeakPower, out float slope);
            float back = MotorModel.Torque(m, -1, fast, m.NoLoadSpeed, m.PeakPower, out _);
            float stallPower = MotorModel.Power(m, stall, 0);
            float drivePower = MotorModel.Power(m, powered, fast);
            float regen = MotorModel.Power(m, back, fast);
            Console.WriteLine($"     {id}: stall {stall:F1} N m drawing {stallPower:F1} W; at {fast:F1} rad/s {powered:F1} N m " +
                $"({powered * fast:F0} W out, {drivePower:F0} W in); braking there {back:F1} N m gives back {-regen:F0} W; top " +
                $"{m.NoLoadSpeed:F0} rad/s");
            Check.Near($"{id} stall torque", stall, m.StallTorque, 1e-3);
            Check.Near($"{id} torque at no-load speed", none, 0, 1e-6);
            Check.Near($"{id} stall power (copper loss only)", stallPower, m.CopperLoss * m.StallTorque * m.StallTorque, 1e-3);
            if (fast > corner * 1.01f && fast < (1 - MotorModel.NoLoadFall) * m.NoLoadSpeed)
            {
                Check.Near($"{id} power-limited torque", powered, m.PeakPower / fast, 1e-3 * m.StallTorque);
                Check.Near($"{id} power-limited slope", slope, -m.PeakPower / (fast * fast), 1e-3 * MathF.Abs(slope));
                Check.Near($"{id} electrical power", drivePower, m.PeakPower / m.Efficiency + m.CopperLoss * powered * powered, 1e-2);
            }
            Check.Near($"{id} held against the spin there", back, -MathF.Min(m.StallTorque, m.PeakPower / fast), 1e-3);
            Check.True(-regen <= m.Efficiency * MathF.Abs(back * fast) + 1e-3f, $"{id}: what goes back to the battery is at most efficiency x mechanical power");
            Check.Near($"{id} with no power share", MotorModel.Torque(m, 1, 0, m.NoLoadSpeed, 0, out _), 0, 0);
            Check.Near($"{id} against the spin with no power share", MotorModel.Torque(m, -1, fast, m.NoLoadSpeed, 0, out _), 0, 0);

            // Over a grid of spins (both ways, to three times the no-load speed), demands and power shares: the
            // mechanical power never exceeds the share of the peak power, at standstill the copper loss stays within
            // it, and what flows back never exceeds efficiency x mechanical power.
            float worstPower = 0, worstReturn = 0, worstCopper = 0;
            for (int a = -30; a <= 30; a++)
            for (int d = -4; d <= 4; d++)
            foreach (float share in new[] { 0f, 0.1f, 0.5f, 1f })
            {
                float spinNow = a / 10f * m.NoLoadSpeed;
                float power = share * m.PeakPower;
                float torque = MotorModel.Torque(m, d / 4f, spinNow, m.NoLoadSpeed, power, out _);
                worstPower = MathF.Max(worstPower, MathF.Abs(torque * spinNow) - power);
                worstCopper = MathF.Max(worstCopper, m.CopperLoss * torque * torque - power);
                float electrical = MotorModel.Power(m, torque, spinNow);
                if (electrical < 0) worstReturn = MathF.Max(worstReturn, -electrical - m.Efficiency * MathF.Abs(torque * spinNow));
            }
            Console.WriteLine($"     {id}: over the grid, |T s| beyond P share by at most {worstPower:G3} W, copper loss beyond it by " +
                $"{worstCopper:G3} W, return beyond efficiency by {worstReturn:G3} W");
            Check.Below($"{id}: |T s| over the power share (W)", worstPower, 1e-3 * m.PeakPower);
            Check.Below($"{id}: copper loss over the power share (W)", worstCopper, 1e-3 * m.PeakPower);
            Check.Below($"{id}: return over efficiency (W)", worstReturn, 1e-3 * m.PeakPower);
        }
    }

    private static void Motor_overdrive_preserves_the_power_curve_and_brake()
    {
        foreach (string id in new[] { "MotorS", "MotorM", "MotorL", "MotorXL" })
        {
            var rated = LabParts.Catalogue.Motor(LabParts.Prefix + id)!;
            var boosted = rated.Overdrive(float.MaxValue, float.MaxValue);
            Check.Near("stall factor", boosted.StallTorque / rated.StallTorque, 5, 1e-6);
            Check.Near("no-load factor", boosted.NoLoadSpeed / rated.NoLoadSpeed, 3, 1e-6);
            Check.Near("peak power factor", boosted.PeakPower / rated.PeakPower, 15, 1e-6);
            Check.Near("brake remains rated", boosted.BrakeTorque, rated.BrakeTorque, 0);
            Check.Near("achieves boosted stall", MotorModel.Torque(boosted, 1, 0, boosted.NoLoadSpeed, boosted.PeakPower, out _), boosted.StallTorque, .001);
            foreach (float speed in new[] { 0, .2f, .7f, .9f, 1 })
            foreach (float throttle in new[] { -1, -.25f, .25f, 1 })
            foreach (float share in new[] { 0, .5f, 1 })
            {
                float spin = speed * rated.NoLoadSpeed;
                float original = MotorModel.Torque(rated, throttle, spin, rated.NoLoadSpeed, rated.PeakPower * share, out _);
                float overdrive = MotorModel.Torque(boosted, throttle, spin * 3, boosted.NoLoadSpeed, boosted.PeakPower * share, out _);
                Check.Near("proportional torque incl zero power", overdrive, original * 5, .001 * rated.StallTorque);
                Check.Near("proportional electrical draw or regeneration", MotorModel.Power(boosted, overdrive, spin * 3),
                    MotorModel.Power(rated, original, spin) * 15, .001 * rated.PeakPower);
            }
        }
    }

    private static void Steering_angles_follow_Ackermann()
    {
        foreach (var design in new[] { ReadyMade.MoonBuggy(), ReadyMade.Hauler(), ReadyMade.Surveyor() })
        {
            var rig = design.Build(1.62f, []);
            var control = new DriveControl(rig);
            var geometry = control.Geometry;
            var angles = new float[rig.WheelCount];
            var drive = new float[rig.WheelCount];
            // The turning centre lies across the rover through the mean place of the wheels that do not steer, or
            // halfway along the steered ones when all steer; sideways at the middle of the wheels.
            var mounts = rig.Wheels.ToArray();
            var fixedZ = mounts.Where(w => w.SteerLimit <= 0).Select(w => w.SteerPivot.Z).ToArray();
            var steeredZ = mounts.Where(w => w.SteerLimit > 0).Select(w => w.SteerPivot.Z).ToArray();
            float centreZ = fixedZ.Length > 0 ? fixedZ.Average() : 0.5f * (steeredZ.Min() + steeredZ.Max());
            Check.Near($"{design.Name}: turning centre along (m)", geometry.CentreZ, centreZ, 1e-5);
            Check.Near($"{design.Name}: turning centre across (m)", geometry.CentreY, mounts.Average(w => w.SteerPivot.Y), 1e-5);
            foreach (float share in new[] { 0.3f, 1f, -0.6f })
            {
                float curvature = share * geometry.MaxCurvature;
                geometry.Targets(SteerMode.Ackermann, curvature, 0, 0, angles, drive);
                float radius = 1 / curvature, centreY = geometry.CentreY + radius;
                float largest = 0;
                for (int i = 0; i < rig.WheelCount; i++)
                {
                    var w = rig.Wheels[i];
                    if (w.SteerLimit <= 0)
                    {
                        Check.Near($"{design.Name}: fixed wheel {i} angle", angles[i], 0, 0);
                        continue;
                    }
                    // Ackermann: tan(angle) = (z - zc) / (y - R): the axle's line passes through the turning centre.
                    float expected = MathF.Atan((w.SteerPivot.Z - geometry.CentreZ) / (w.SteerPivot.Y - centreY));
                    Check.Near($"{design.Name} at {share}: wheel {i} angle (deg)", angles[i] / Deg, expected / Deg, 0.01);
                    largest = MathF.Max(largest, MathF.Abs(angles[i]));
                    // Steered toward the turn: a right turn heads the front wheels right (negative about +X).
                    if (w.SteerPivot.Z > geometry.CentreZ + 0.05f) Check.True(MathF.Sign(angles[i]) == -MathF.Sign(share), $"{design.Name}: front wheel {i} turns the right way");
                }
                if (MathF.Abs(share) == 1)
                {
                    float limit = rig.Wheels.ToArray().Where(w => w.SteerLimit > 0).Min(w => MathF.Min(w.SteerLimit, Steering.AckermannLimit));
                    Console.WriteLine($"     {design.Name}: tightest turn radius {radius:F2} m about z = {geometry.CentreZ:F2} m, largest angle {largest / Deg:F1} deg");
                    Check.Near($"{design.Name}: at full steer the inner wheel reaches its limit (deg)", largest / Deg, limit / Deg, 0.05);
                }
            }
        }
    }

    private static void Turn_on_the_spot_turns_in_place()
    {
        foreach (var (design, body) in new[] { (ReadyMade.Surveyor(), "mars"), (ReadyMade.Scout(), "mars"), (ReadyMade.Plank(), "luna") })
        {
            var (_, host) = Make(design, body);
            host.Place(0, 0, 0);
            Vector3 start = host.Position;
            float turned = 0, last = host.Heading, wander = 0;
            while (turned < 2 * MathF.PI && host.Time < 60)
            {
                host.Step(Command(spin: 1));
                float now = host.Heading, step = now - last;
                if (step > MathF.PI) step -= 2 * MathF.PI;
                if (step < -MathF.PI) step += 2 * MathF.PI;
                turned += step;
                last = now;
                wander = MathF.Max(wander, new Vector2(host.Position.Y - start.Y, host.Position.Z - start.Z).Length());
            }
            Console.WriteLine($"     {design.Name} on {body}: one turn to the right in {host.Time:F1} s, centre wandered at most {wander:F3} m");
            Check.True(turned >= 2 * MathF.PI, $"{design.Name} turns a whole circle to the right within 60 s (turned {turned / Deg:F0} deg)");
            Check.Below($"{design.Name}: centre moved during the turn (m)", wander, 0.3);
        }
    }

    private static void Traction_limit_holds_slip_on_luna()
    {
        float WorstMean(DriveAids aids)
        {
            var (_, host) = Make(ReadyMade.MoonBuggy(), "luna");
            host.Place(0, 0, 0);
            double sum = 0;
            int count = 0;
            for (int s = 0; s < 8 * 60; s++)
            {
                host.Step(Command(throttle: 1, aids: aids));
                if (host.Time < 2) continue;
                foreach (var w in host.Report.Wheels)
                    if (w.TouchingSoil)
                    {
                        sum += MathF.Abs(w.Slip);
                        count++;
                    }
            }
            Console.WriteLine($"     Moon Buggy, full throttle from rest on luna, aids {aids}: mean slip {sum / count:F2} from 2 to 8 s, " +
                $"{host.Position.Z:F1} m, {host.Speed:F2} m/s");
            return (float)(sum / count);
        }
        float with = WorstMean(DriveAids.All), without = WorstMean(DriveAids.None);
        Check.Below("mean slip with the traction limit", with, 0.4);
        Check.Above("mean slip without it (so the limit does something)", without, 0.5);
    }

    /// <summary>
    /// Full steer at 4, 8 and 0.9 of top speed on the Moon: with the steering limit the path's curvature (yaw rate over
    /// speed, mean of the last 3 s) stays within 10 % of what the limit allows, so the sideways acceleration stays at
    /// most 0.7 of what tips the rover, and it keeps its speed. Without the limit, where it binds, the same steer curves
    /// tighter than it allows (or spins out), so the check can tell. Tilt is only reported: on soil the Moon Buggy's grip
    /// gives out long before it leans (about 2 degrees even spinning out without the limit), so no tilt bound could fail.
    /// </summary>
    private static void Steering_limit_keeps_the_Moon_Buggy_upright()
    {
        float top = CourseRunner.TopSpeed(ReadyMade.MoonBuggy().Build(1.62f, []));
        foreach (float speed in new[] { 4f, 8f, 0.9f * top })
        {
            (float Curvature, float Tilt, float Speed, float Heading, float Allowed, float Tip, float Max) Drive(DriveAids aids)
            {
                var (solver, host) = Make(ReadyMade.MoonBuggy(), "luna");
                host.Place(0, 0, speed);
                float worst = 0;
                double curvature = 0;
                int count = 0;
                for (int s = 0; s < 6 * 60; s++)
                {
                    host.Step(Command(throttle: 1, steer: 1, speed: speed, aids: aids));
                    worst = MathF.Max(worst, host.Tilt);
                    if (host.Time > 3 && host.Speed > 0.5f)
                    {
                        curvature += MathF.Abs(host.AngularVelocity.X) / host.Speed;
                        count++;
                    }
                }
                float tip = DriverAids.TipAcceleration(1.62f, solver.Drive.HalfTrack, solver.Drive.Height);
                return ((float)(curvature / Math.Max(count, 1)), worst, host.Speed, MathF.Abs(host.Heading),
                    DriverAids.CurvatureLimit(speed, tip, DriverAids.CorneringBudget(solver.Soil.SteeringLimitG * host.Gravity,
                        solver.Tuning.GripAtSpeed(speed, host.Gravity), speed, 0)), tip, solver.Drive.Geometry.MaxCurvature);
            }
            var with = Drive(DriveAids.All);
            var without = Drive(DriveAids.None);
            float allowed = MathF.Min(with.Allowed, with.Max);
            Console.WriteLine($"     Moon Buggy at {speed:F1} m/s, full steer for 6 s: with the steering limit radius {1 / with.Curvature:F0} m " +
                $"(allowed {1 / allowed:F0} m, sideways {with.Curvature * with.Speed * with.Speed / with.Tip:F2} of tipping), worst tilt " +
                $"{with.Tilt / Deg:F1} deg, heading {with.Heading / Deg:F0} deg, {with.Speed:F1} m/s; without it radius {1 / without.Curvature:F0} m, " +
                $"heading {without.Heading / Deg:F0} deg, worst tilt {without.Tilt / Deg:F1} deg");
            Check.Below($"curvature over the allowed at {speed:F1} m/s", with.Curvature / allowed, 1.1);
            Check.Below($"sideways acceleration over tipping at {speed:F1} m/s", with.Curvature * with.Speed * with.Speed / with.Tip, 0.77);
            Check.Above($"still going at {speed:F1} m/s", with.Speed, 0.7f * speed);
            // The sharper the speed allows, the more it turns; at top speed on the Moon only a gentle curve is allowed.
            Check.Above($"it turns at {speed:F1} m/s (deg of heading)", with.Heading / Deg, speed < 5 ? 40 : speed < 10 ? 15 : 3);
            if (with.Allowed < with.Max)
                Check.True(without.Curvature > 1.1f * allowed || without.Heading > MathF.PI / 2,
                    $"without the limit at {speed:F1} m/s it turns tighter than the limit allows");
        }
    }

    private static void Braking_from_5_m_s()
    {
        // Locked wheels slide; the soil's shear strength c A + W tan(phi) bounds the grip from above (A at most the
        // wheel's width times its radius, the longest contact our sinkages give), with up to 0.1 more for the soil
        // the wheels push ahead; below, the friction alone, tan(phi), less 10 %.
        foreach (var (design, body) in new[] { (ReadyMade.MoonBuggy(), "luna"), (ReadyMade.DuneRunner(), "earth"), (ReadyMade.Hauler(), "luna") })
        {
            var (solver, host) = Make(design, body);
            var (soil, g) = CourseRunner.BodyOf(body);
            host.Place(0, 0, 5);
            for (int s = 0; s < 30; s++) host.Step(Command(throttle: 1, speed: 5));
            float start = host.Position.Z, v0 = host.Speed;
            while (host.Speed > 0.02f && host.Time < 30) host.Step(Command(brake: 1, aids: DriveAids.None));
            float distance = host.Position.Z - start;
            var wheel = solver.Rig.Wheels[0].Wheel;
            float load = design.Mass * g / solver.Rig.WheelCount;
            float low = 0.9f * MathF.Tan(soil.Phi), high = MathF.Tan(soil.Phi) + soil.Cohesion * wheel.Width * wheel.Radius / load + 0.1f;
            float mu = v0 * v0 / (2 * distance * g);
            Console.WriteLine($"     {design.Name} on {body}: braked from {v0:F2} m/s, stopped in {distance:F2} m: {mu:F2} g against " +
                $"{low:F2} to {high:F2} from the soil; heading off by {host.Heading / Deg:F1} deg");
            Check.InRange($"{design.Name} deceleration over g", mu, low, high);
            Check.Below($"{design.Name} goes straight while braking (deg)", MathF.Abs(host.Heading) / Deg, 5);
        }
    }

    private static void Holding_a_15_degree_slope()
    {
        float tan = MathF.Tan(15 * Deg);
        foreach (var (design, body) in new[] { (ReadyMade.Hauler(), "luna"), (ReadyMade.Surveyor(), "mars") })
        foreach (var (what, command) in new[] { ("brakes on", Command(brake: 1, aids: DriveAids.None)), ("downhill hold, no input", Command()) })
        {
            var (_, host) = Make(design, body, (e, _) => e * tan);
            host.Place(0, 0, 0, gap: 0.005f);
            for (int s = 0; s < 3 * 60; s++) host.Step(command);
            Vector3 settled = host.Position;
            for (int s = 0; s < 20 * 60; s++) host.Step(command);
            float creep = Vector3.Distance(settled, host.Position);
            Console.WriteLine($"     {design.Name} on a 15 degree slope of {body}, {what}: crept {creep * 1000:F2} mm in 20 s");
            Check.Below($"{design.Name}, {what}: creep in 20 s (m)", creep, 0.005);
        }
    }

    private static void Throttle_and_brake_in_the_air_pitch_the_rover()
    {
        var (solver, host) = Make(ReadyMade.DuneRunner(), "earth");
        host.Place(0, 0, 0, gap: 50);   // high in the air, falling freely: only the wheels can turn it
        float pitchInertia = solver.Rig.TotalInertia.M22;
        for (int s = 0; s < 30; s++) host.Step(Command(throttle: 1, aids: DriveAids.None));
        float afterThrottle = host.AngularVelocity.Y;
        host.Momentum(out _, out Vector3 l0);
        for (int s = 0; s < 30; s++) host.Step(Command(brake: 1, aids: DriveAids.None));
        float afterBrake = host.AngularVelocity.Y;
        host.Momentum(out _, out Vector3 l1);
        float spin = solver.State.Spin.Select(MathF.Abs).Max();
        Console.WriteLine($"     Dune Runner in the air: 0.5 s full throttle pitches it at {afterThrottle / Deg:F1} deg/s (nose up +), " +
            $"0.5 s of brakes then {afterBrake / Deg:F1} deg/s; wheels left spinning at {spin:F1} rad/s; angular momentum " +
            $"{l0.Length():E2} then {l1.Length():E2}");
        // Nose up is a turn about +Y; the wheels spin forward, so the body turns the other way.
        Check.Above("pitch rate after throttle (rad/s, nose up)", afterThrottle, 0.1);
        Check.Below("pitch rate after braking the wheels (rad/s, nose back down)", afterBrake, afterThrottle - 0.1);
        Check.Below("wheels stopped by the brakes (rad/s)", spin, 1);
        Check.Below("angular momentum kept (N m s)", (l1 - l0).Length(), 0.01 * pitchInertia);
    }

    private static void Sideways_landing_recovers()
    {
        var (_, host) = Make(ReadyMade.DuneRunner(), "earth");
        host.Place(0, 0, 15, gap: 1.0f);
        // Thrown off a ridge a little crossed up: yawed 10 degrees from its path and rolled 5 degrees.
        host.Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 10 * Deg) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 5 * Deg);
        host.Velocity = new Vector3(1, 0, 15);
        float worst = 0;
        for (int s = 0; s < 4 * 60; s++)
        {
            host.Step(Command(throttle: 0.5f, speed: 15));
            worst = MathF.Max(worst, host.Tilt);
        }
        Console.WriteLine($"     Dune Runner landing at 15 m/s crossed 10 degrees: worst tilt {worst / Deg:F1} deg, after 4 s tilt " +
            $"{host.Tilt / Deg:F1} deg, speed {host.Speed:F1} m/s, heading {host.Heading / Deg:F1} deg");
        Check.Below("worst tilt (deg)", worst / Deg, 45);
        Check.Below("upright again after 4 s (deg)", host.Tilt / Deg, 5);
        Check.Above("still going (m/s)", host.Speed, 5);
    }

    private static void Driven_stupidly_it_rolls_over()
    {
        // Thrown into a full turn at 12 m/s with every aid off, the Moon Buggy spins out on the Moon's loose soil;
        // with the steering limit on it turns without losing the rear.
        foreach (var aids in new[] { DriveAids.None, DriveAids.All })
        foreach (var multiplier in new[] { RoverTuning.MinSpeedGrip, RoverTuning.MinPlayerSpeedGrip, RoverTuning.DefaultSpeedGrip, RoverTuning.MaxSpeedGrip })
        {
            var (solver, host) = Make(ReadyMade.MoonBuggy(), "luna");
            solver.SetTuning(RoverTuning.Default with { SpeedGrip = multiplier });
            host.Place(0, 0, 12);
            float worst = 0;
            for (int s = 0; s < 4 * 60; s++)
            {
                host.Step(Command(throttle: 1, steer: host.Time > 0.3f ? 1 : 0, speed: 12, aids: aids));
                worst = MathF.Max(worst, host.Tilt);
            }
            Console.WriteLine($"     Moon Buggy at 12 m/s, {multiplier}x grip, full steer for 4 s, aids {aids}: heading {host.Heading / Deg:F0} deg, speed along " +
                $"its nose {host.Speed:F1} m/s, worst tilt {worst / Deg:F0} deg");
            Check.Below("no rollover on level soil (deg)", worst / Deg, 45);
            if (aids == DriveAids.None) Check.Above("spun out without aids (deg of heading)", MathF.Abs(host.Heading) / Deg, 90);
            else
            {
                Check.Below("heading with the steering limit (deg)", MathF.Abs(host.Heading) / Deg, 60);
                Check.Above("still going forward with the steering limit (m/s)", host.Speed, 8);
            }
        }

        // Flat out over a sharp ridge it flips end over end; at a sane 4 m/s it crosses.
        var sharp = Course.Find("ridge-sharp")!;
        var fast = CourseRunner.Run(sharp, ReadyMade.MoonBuggy(), trace: false);
        sharp.Speed = 4;
        var slow = CourseRunner.Run(sharp, ReadyMade.MoonBuggy(), trace: false);
        Console.WriteLine("     " + fast.Line());
        Console.WriteLine("     " + slow.Line());
        Check.True(fast.Verdict == "rolled", "flat out over the sharp ridge it rolls");
        Check.True(slow.Verdict == "pass", "at 4 m/s it crosses");
    }


    /// <summary>
    /// Steady speed on level ground at full throttle: the motors' torque curve (stall, power, no-load fall) at the
    /// wheels' measured spin gives the drive force, which at steady speed is the rolling resistance. As a share of the
    /// weight it must lie between the wheel's own rolling resistance (the least anything can cost) and 0.25 (0.15 is
    /// the most Checks allow an LRV at walking pace on luna; more at speed, where the wheels bounce and sink). The ground
    /// speed is the spin times the radius less a slip under 0.15 (a rocker-bogie's wheels may run a little ahead of
    /// the ground: down to -0.02).
    /// </summary>
    private static void Top_speed_from_motor_power_and_rolling_resistance()
    {
        foreach (var design in ReadyMade.All)
        {
            var (solver, host) = Make(design, design.Body);
            var rig = solver.Rig;
            host.Place(0, 0, 0.7f * CourseRunner.TopSpeed(rig));
            double speedSum = 0, spinSum = 0;
            int count = 0;
            for (int s = 0; s < 12 * 60; s++)
            {
                host.Step(Command(throttle: 1, aids: DriveAids.None));
                if (host.Time <= 9) continue;
                speedSum += host.Speed;
                for (int i = 0; i < rig.WheelCount; i++) spinSum += MathF.Abs(solver.State.Spin[i]) / rig.WheelCount;
                count++;
            }
            float speed = (float)(speedSum / count), spin = (float)(spinSum / count);
            float force = 0;
            foreach (var w in rig.Wheels)
                force += MotorModel.Torque(w.Motor!, 1, spin, w.Motor!.NoLoadSpeed, w.Motor!.PeakPower, out _) / w.Wheel.Radius;
            float resistance = force / (design.Mass * host.Gravity);
            float slip = 1 - speed / (spin * rig.Wheels[0].Wheel.Radius);
            Console.WriteLine($"     {design.Name} on {design.Body}: {speed:F2} m/s at full throttle, wheels at {spin:F2} rad/s of " +
                $"{rig.Wheels[0].Motor!.NoLoadSpeed} (slip {slip:F3}); the motors push {resistance:F3} of the weight there");
            Check.InRange($"{design.Name} rolling resistance over weight", resistance, rig.Wheels[0].Wheel.RollingResistance, 0.25);
            Check.InRange($"{design.Name} slip", slip, -0.02, 0.15);
        }
    }

    /// <summary>
    /// Over <c>ridge-jump</c>, in the longest flight: the rover's centre of mass falls at g and keeps its speed along
    /// the ground (the chassis alone need not: the wheels drop on their springs). It lands when a body thrown from the
    /// take-off point with the take-off velocity, turning as the rover did, brings its lowest wheel back to the
    /// height over the ground it had at take-off: within 15 % (the wheels hang lower on their springs in the air).
    /// </summary>
    private static void Flight_over_the_ridge_is_ballistic()
    {
        var course = Course.Find("ridge-jump")!;
        var height = course.Terrain.Function();
        // The rovers that fly: on earth the Dune Runner only hops off this ridge (0.07 s).
        foreach (var design in new[] { ReadyMade.Hauler(), ReadyMade.MoonBuggy(), ReadyMade.TankCrawler() })
        {
            var (soil, g) = CourseRunner.BodyOf(design.Body);
            var rig = design.Build(g, []);
            var host = new LabHost(new RoverSolver(rig, soil), height, [], g);
            float speed = MathF.Min(course.Speed, 0.9f * CourseRunner.TopSpeed(rig));
            host.Place(-2 * speed, 0, speed);
            // The lowest wheel's height over the ground, for a reference point at p turned by q.
            float Lowest(Vector3 p, Quaternion q)
            {
                float lowest = float.MaxValue;
                foreach (var w in rig.Wheels)
                {
                    Vector3 hub = p + Vector3.Transform(w.Hub, q);
                    lowest = MathF.Min(lowest, hub.X - w.Wheel.Radius - height(hub.Z, hub.Y));
                }
                return lowest;
            }
            var flights = new List<(float T0, float T1, Vector3 P0, Vector3 V0, float Clearance, List<Quaternion> Turn, float Fall, float Along)>();
            List<Quaternion>? turn = null;
            float t0 = -1, fall = 0, along = 0, clearance = 0;
            Vector3 p0 = default, v0 = default, last = default;
            while (host.Time < 8 && host.Position.Z < course.Finish + 10 * speed)
            {
                float lowestBefore = Lowest(host.Position, host.Orientation);
                host.Step(Command(throttle: 1, speed: speed));
                host.Momentum(out Vector3 linear, out _);
                Vector3 velocity = linear / design.Mass;
                bool flying = host.Report.WheelsTouching == 0;
                if (flying && t0 < 0)
                {
                    (t0, p0, v0, fall, along, clearance) = (host.Time, host.Position, velocity, 0, 0, MathF.Max(lowestBefore, 0));
                    turn = [host.Orientation];
                }
                else if (flying)
                {
                    fall = MathF.Max(fall, MathF.Abs((velocity.X - last.X) / host.Dt + g));
                    along = MathF.Max(along, MathF.Abs(velocity.Z - last.Z));
                    turn!.Add(host.Orientation);
                }
                else if (t0 >= 0)
                {
                    flights.Add((t0, host.Time, p0, v0, clearance, turn!, fall, along));
                    t0 = -1;
                }
                last = velocity;
            }
            Check.True(flights.Count > 0, $"{design.Name} leaves the ground and lands");
            var f = flights.MaxBy(x => x.T1 - x.T0);
            float tPred = 0;
            for (int k = 1; k < 10 * 60; k++)
            {
                float t = k * host.Dt;
                var p = f.P0 + f.V0 * t - new Vector3(0.5f * g * t * t, 0, 0);
                if (Lowest(p, f.Turn[Math.Min(k, f.Turn.Count - 1)]) <= f.Clearance) { tPred = t; break; }
            }
            float flight = f.T1 - f.T0;
            Console.WriteLine($"     {design.Name} at {speed:F1} m/s: longest of {flights.Count} flights {flight:F2} s from {f.P0.Z:F1} m east, " +
                $"ballistics give {tPred:F2} s; in the air its centre of mass fell off g by at most {f.Fall:G3} m/s2 and changed " +
                $"speed along by {f.Along:G3} m/s a step");
            Check.Below($"{design.Name}: centre of mass falls off g (m/s2)", f.Fall, 1e-3 * g);
            Check.Below($"{design.Name}: centre of mass changes speed along (m/s a step)", f.Along, 1e-4);
            Check.InRange($"{design.Name}: time of flight over ballistics", flight / tPred, 0.85, 1.15);
        }
    }

    /// <summary>
    /// A rover sliding sideways into a kerb 0.2 m high: the wheels' sides stop against it and the body turns about
    /// its top edge. Rigid-body estimate: the turn starts at <c>w = m v a / I</c> (a the centre of mass's height over
    /// the edge, I the roll inertia about the edge) and tips over if <c>I w^2 / 2</c> exceeds the lift
    /// <c>m g (r - a)</c>, r the distance from the edge to the centre of mass: <c>v^2 = 2 g (r - a) I / (m a^2)</c>.
    /// Arriving at over 1.3 times that speed it must roll over; under 0.7 times it must stay on its wheels (measured:
    /// the Dune Runner, Moon Buggy and Hauler tip from about 0.9 of it). This is the sideways
    /// rollover soil alone does not give: on flat soil the wheels slide before the rover leans that far.
    /// </summary>
    private static void Sliding_sideways_into_a_kerb_trips_it_over()
    {
        const float Kerb = 0.2f;
        foreach (var (design, body) in new[] { (ReadyMade.DuneRunner(), "earth"), (ReadyMade.MoonBuggy(), "luna"), (ReadyMade.Hauler(), "luna") })
        {
            var (probe, _) = Make(design, body);
            var rig = probe.Rig;
            float g = CourseRunner.BodyOf(body).Gravity;
            float outer = rig.Wheels.ToArray().Max(w => w.Hub.Y + 0.5f * w.Wheel.Width);
            float a = probe.Drive.Height - Kerb, r = MathF.Sqrt(a * a + outer * outer);
            float inertia = rig.TotalInertia.M33 + design.Mass * r * r;
            float critical = MathF.Sqrt(2 * g * (r - a) * inertia / (design.Mass * a * a));
            foreach (float share in new[] { 0.6f, 1.6f })
            {
                var (solver, flat) = Make(design, body);
                // 0.2 m high, 0.3 m deep, 10 m long, its face 1 m past the right wheels; the speed that counts is the one at
                // the first touch, the soil having slowed the slide a little.
                var kerb = Box(new Vector3(Kerb / 2, outer + 1 + 0.15f, 0), new Vector3(Kerb / 2, 0.15f, 5));
                var host = new LabHost(solver, (_, _) => 0, [kerb], flat.Gravity);
                host.Place(0, 0, 0);
                host.Velocity = new Vector3(0, share * critical, 0);
                float worst = 0, atKerb = -1;
                for (int s = 0; s < 5 * 60 && worst < CourseRunner.RolledTilt; s++)
                {
                    float before = host.Velocity.Y;
                    host.Step(Command(aids: DriveAids.None));
                    if (atKerb < 0 && host.Report.Wheels.Any(w => w.TouchingRock)) atKerb = before;
                    worst = MathF.Max(worst, host.Tilt);
                }
                Console.WriteLine($"     {design.Name} on {body}, tipping estimate {critical:F2} m/s: slid into the kerb at {atKerb:F2} m/s " +
                    $"({atKerb / critical:F2} of it), worst tilt {worst / Deg:F0} deg");
                Check.True(host.AllFinite && host.Failures == 0, "finite");
                Check.True(atKerb > 0, $"{design.Name} reaches the kerb");
                if (atKerb > 1.3f * critical) Check.Above($"{design.Name} well over the estimate rolls (deg)", worst / Deg, CourseRunner.RolledTilt / Deg);
                else if (atKerb < 0.7f * critical) Check.Below($"{design.Name} well under it stays on its wheels (deg)", worst / Deg, 45);
                else throw new CheckFailed($"{design.Name}: reached the kerb at {atKerb / critical:F2} of the estimate; start faster or slower");
            }
        }
    }

    private static Rock Box(Vector3 centre, Vector3 half)
    {
        var corners = new Vector3[8];
        for (int k = 0; k < 8; k++)
            corners[k] = new Vector3((k & 1) != 0 ? half.X : -half.X, (k & 2) != 0 ? half.Y : -half.Y, (k & 4) != 0 ? half.Z : -half.Z);
        return new Rock(centre, corners, half.Length());
    }

    /// <summary>Ride height +1 raises the body by half the corners' droop travel, -1 lowers it by half their bump travel.</summary>
    private static void Ride_height_raises_and_lowers_the_body()
    {
        float Rest(float ride)
        {
            var (_, host) = Make(ReadyMade.Hauler(), "luna");
            host.Place(0, 0, 0, gap: 0.005f);
            var command = new DriveCommand(0, 1, 0, 0, 0, ride, 0, 1, DriveAids.None);
            for (int s = 0; s < 8 * 60; s++) host.Step(command);
            Check.Below($"at rest with ride height {ride} (m/s)", host.Velocity.Length(), 0.01);
            return host.Position.X;
        }
        float low = Rest(-1), normal = Rest(0), high = Rest(1);
        Console.WriteLine($"     Hauler on luna: body at {low:F3} m lowered, {normal:F3} m normal, {high:F3} m raised");
        Check.Above("raised over normal (m)", high - normal, 0.03);
        Check.Above("normal over lowered (m)", normal - low, 0.03);
    }

    /// <summary>The steering limit's tipping reach is to the support polygon's edge, whatever the wheel layout.</summary>
    private static void Tipping_line_from_the_support_polygon()
    {
        // Across (X) and along (Y), centre of mass at the origin.
        Check.Near("box of four wheels", DriverAids.SidewaysReach([new(-0.6f, 1), new(0.6f, 1), new(-0.6f, -1), new(0.6f, -1)]), 0.6, 1e-5);
        Check.Near("narrower at the back", DriverAids.SidewaysReach([new(-0.8f, 1), new(0.8f, 1), new(-0.4f, -1), new(0.4f, -1)]), 0.6, 1e-5);
        // Tricycle, one wheel ahead on the centre line, two 0.6 m out at the back, 1 m behind: halfway along, the edge
        // from a rear wheel to the front one is 0.3 m out.
        Check.Near("tricycle", DriverAids.SidewaysReach([new(0, 1), new(-0.6f, -1), new(0.6f, -1)]), 0.3, 1e-5);
        Check.Near("all on the centre line", DriverAids.SidewaysReach([new(0, 1), new(0, 0), new(0, -1)]), 0, 0);
        Check.Near("centre of mass behind the wheels", DriverAids.SidewaysReach([new(-0.6f, 2), new(0.6f, 2), new(-0.6f, 1), new(0.6f, 1)]), 0, 0);
        Check.Near("two wheels", DriverAids.SidewaysReach([new(-0.6f, 0), new(0.6f, 0)]), 0, 0);
        // Six wheels, middle pair wider: still the middle pair's edge where the push crosses.
        Check.Near("six wheels", DriverAids.SidewaysReach([new(-0.5f, 1), new(0.5f, 1), new(-0.7f, 0), new(0.7f, 0), new(-0.5f, -1), new(0.5f, -1)]), 0.7, 1e-5);
        var rig = ReadyMade.Hauler().Build(1.62f, []);
        Check.Near("Hauler: half its track", new DriveControl(rig).HalfTrack, rig.Wheels.ToArray().Max(w => w.Hub.Y), 1e-4);
    }

    /// <summary>Downhill hold lets go for any input: throttle, brake, steer (on a skid-steer rig it drives), crab, spin.</summary>
    private static void Hold_lets_go_for_any_input()
    {
        var parked = Command();
        Check.True(DriverAids.Hold(parked, 0, false) && DriverAids.Hold(parked, 5, true), "nothing asked: holds, and keeps holding");
        Check.True(DriverAids.Hold(parked with { TargetSpeed = 0 }, 0, false), "zero set speed holds");
        foreach (var (what, command) in new[] { ("throttle", Command(throttle: 0.5f)), ("brake", Command(brake: 0.5f)), ("steer", Command(steer: 0.5f)),
                     ("spin", Command(spin: 0.5f)), ("crab", parked with { Crab = 0.5f }), ("aid off", Command(aids: DriveAids.None)),
                     ("microgravity set speed", parked with { TargetSpeed = 0.005f }),
                     ("microgravity reverse", parked with { TargetSpeed = -0.005f }) })
            Check.True(!DriverAids.Hold(command, 0, true), $"{what} lets go");
    }

    /// <summary>
    /// The steering actuator belongs to the suspension: a wheel straight on a steerable corner, without a motor, still
    /// steers (and rolls freely); on a craft without a core nothing steers.
    /// </summary>
    private static void A_steerable_corner_steers_without_a_motor()
    {
        var hauler = ReadyMade.Hauler();
        var parts = hauler.Parts.ToArray();
        // The first motor becomes a part we do not know and its wheel sits straight on the corner.
        int motor = Array.FindIndex(parts, p => p.PartId == LabParts.Prefix + "MotorL");
        int wheel = Array.FindIndex(parts, p => p.Parent == motor);
        parts[wheel] = parts[wheel] with { Parent = parts[motor].Parent };
        parts[motor] = parts[motor] with { PartId = "" };
        var rig = (hauler with { Parts = parts }).Build(1.62f, []);
        var solver = new RoverSolver(rig, Soils.Luna);
        var host = new LabHost(solver, (_, _) => 0, [], 1.62f);
        host.Place(0, 0, 1);
        for (int s = 0; s < 60; s++) host.Step(Command(throttle: 0.3f, steer: 1));
        int bare = Enumerable.Range(0, rig.WheelCount).Single(i => rig.Wheels[i].Motor is null);
        Console.WriteLine($"     Hauler with wheel {bare} on its corner without a motor: steered to {solver.State.Steer[bare] / Deg:F1} deg " +
            $"(steerable {Steering.Steers(rig.Wheels[bare])})");
        Check.True(Steering.Steers(rig.Wheels[bare]), "the bare wheel's corner steers");
        Check.Above("the bare wheel's angle (deg)", MathF.Abs(solver.State.Steer[bare]) / Deg, 5);

        var noCore = hauler with { Parts = [.. hauler.Parts.Select(p => LabParts.Catalogue.IsCore(p.PartId) ? p with { PartId = "" } : p)] };
        var loose = noCore.Build(1.62f, []);
        Check.True(loose.Wheels.ToArray().All(w => !Steering.Steers(w)), "without a core nothing steers");
    }

    private static DriveCommand AtSpeed(float target, float steer = 0, float share = 1) =>
        new(0, 0, steer, 0, 0, 0, 0, share, DriveAids.All, target);

    /// <summary>
    /// Every ready-made rover at half its top set speed: on level `earth` and `luna` the mean speed from 7 to 10 s is
    /// within 5 % of it, down 10 degrees (on its own body) within 10 %; the solver still allocates nothing.
    /// </summary>
    private static void Set_speed_is_held_on_level_and_downhill()
    {
        float down = MathF.Tan(10 * Deg);
        foreach (var design in ReadyMade.All)
        foreach (var (body, slope) in new[] { ("earth", 0f), ("luna", 0f), (design.Body, down) })
        {
            var (solver, host) = Make(design, body, slope > 0 ? (e, _) => -slope * e : null);
            float target = 0.5f * SetSpeed.Top(solver.Rig);
            host.Place(0, 0, target);
            double sum = 0;
            int count = 0;
            for (int s = 0; s < 10 * 60; s++)
            {
                host.Step(AtSpeed(target));
                if (host.Time < 7) continue;
                sum += host.Speed;
                count++;
            }
            float mean = (float)(sum / count), off = MathF.Abs(mean / target - 1);
            Console.WriteLine($"     {design.Name} on {body}{(slope > 0 ? ", 10 deg down" : "")}: set {target:F2} m/s, held {mean:F2} m/s ({off * 100:F1} % off)");
            Check.True(host.Failures == 0 && host.AllFinite, $"{design.Name} on {body}: finite");
            Check.Below($"{design.Name} on {body}{(slope > 0 ? " downhill" : "")}: off the set speed", off, slope > 0 ? 0.10 : 0.05);
            Check.True(host.SolverBytes == 0, $"{design.Name}: the solver allocates nothing ({host.SolverBytes} bytes)");
        }
    }

    /// <summary>
    /// A 15 degree climb of 10 m with 30 % power slows the rover below its set speed; on the level after it, it comes
    /// back to the set speed and never goes more than 5 % past it.
    /// </summary>
    private static void Set_speed_after_a_climb_does_not_overshoot()
    {
        float rise = MathF.Tan(15 * Deg), length = 10;
        foreach (var design in new[] { ReadyMade.Hauler(), ReadyMade.Scout(), ReadyMade.DuneRunner() })
        {
            var (solver, host) = Make(design, design.Body, (e, _) => Math.Clamp(e, 0, length) * rise);
            float target = 0.5f * SetSpeed.Top(solver.Rig);
            host.Place(-2, 0, target);
            float slowest = float.MaxValue, fastest = 0, after = float.NaN;
            for (int s = 0; s < 30 * 60 && host.Position.Z < length + 4 * target + 3; s++)
            {
                host.Step(AtSpeed(target, share: 0.3f));
                if (host.Position.Z > 0.5f && host.Position.Z < length) slowest = MathF.Min(slowest, host.Speed);
                if (host.Position.Z > length + 1)
                {
                    fastest = MathF.Max(fastest, host.Speed);
                    after = host.Speed;
                }
            }
            Console.WriteLine($"     {design.Name}: set {target:F2} m/s, slowest on the climb {slowest:F2}, fastest after it {fastest:F2}, last {after:F2}");
            Check.Below($"{design.Name}: slowed by the climb (share of the set speed)", slowest / target, 0.95);
            Check.Below($"{design.Name}: fastest after the climb (share of the set speed)", fastest / target, 1.05);
        }
    }

    /// <summary>
    /// Moon Buggy at half its top set speed, full steer for 6 s: its path curves no tighter than the steering limit
    /// allows and it keeps at least the speed full throttle keeps in the same turn; then set speed 0 stops it with the motors and the hold parks it.
    /// </summary>
    private static void Set_speed_in_a_turn_and_to_a_stop()
    {
        var (solver, host) = Make(ReadyMade.MoonBuggy(), "luna");
        float target = 0.5f * SetSpeed.Top(solver.Rig);
        host.Place(0, 0, target);
        double curvature = 0;
        int count = 0;
        for (int s = 0; s < 6 * 60; s++)
        {
            host.Step(AtSpeed(target, steer: 1));
            if (host.Time < 3) continue;
            curvature += MathF.Abs(host.AngularVelocity.X) / MathF.Max(host.Speed, 0.1f);
            count++;
        }
        float turn = (float)(curvature / count), speed = host.Speed;
        float allowed = MathF.Min(solver.Drive.Geometry.MaxCurvature,
            DriverAids.CurvatureLimit(speed, DriverAids.TipAcceleration(host.Gravity, solver.Drive.HalfTrack, solver.Drive.Height),
                DriverAids.CorneringBudget(solver.Soil.SteeringLimitG * host.Gravity, solver.Tuning.GripAtSpeed(speed, host.Gravity), speed, 0)));
        for (int s = 0; s < 10 * 60; s++) host.Step(AtSpeed(0));
        Console.WriteLine($"     Moon Buggy at a set {target:F2} m/s, full steer: {speed:F2} m/s, radius {1 / turn:F0} m (allowed {1 / allowed:F0} m); " +
            $"set to 0: {host.Speed * 1000:F1} mm/s after 10 s, brakes {solver.Drive.Brake[0]:F1}");
        Check.Below("curvature over the allowed", turn / allowed, 1.1);
        // The same turn driven the old way, full throttle with the set speed as a speed limit: a set speed must cost
        // the turn no more speed than that.
        var (_, plain) = Make(ReadyMade.MoonBuggy(), "luna");
        plain.Place(0, 0, target);
        for (int s = 0; s < 6 * 60; s++) plain.Step(Command(throttle: 1, steer: 1, speed: target));
        Console.WriteLine($"     the same turn at full throttle limited to {target:F2} m/s: {plain.Speed:F2} m/s");
        Check.Above("speed in the turn against full throttle's", speed / plain.Speed, 0.95);
        Check.Below("stopped (m/s)", MathF.Abs(host.Speed), 0.02);
        Check.True(solver.Drive.Brake[0] == 1, "parked by the hold");
    }

    /// <summary>The ramp of the keys: at the motors' speed change, three times with Shift, 0.25 s at zero either way, stays when released.</summary>
    private static void Set_speed_ramp_follows_the_keys()
    {
        float pause = 0, v = 0, dt = 1 / 60f;
        for (int s = 0; s < 120; s++) v = SetSpeed.Step(v, true, false, false, 8, 2, dt, ref pause);
        Check.Near("8 m/s top: after 2 s", v, 4, 1e-3);
        for (int s = 0; s < 60; s++) v = SetSpeed.Step(v, false, false, false, 8, 0.5f, dt, ref pause);
        Check.Near("released, it stays", v, 4, 1e-3);
        for (int s = 0; s < 600; s++) v = SetSpeed.Step(v, true, false, false, 8, 2, dt, ref pause);
        Check.Near("never past top", v, 8, 1e-6);
        v = 1; pause = 0;
        int down = 0;
        while (v > 0 && down < 200) { v = SetSpeed.Step(v, false, true, true, 1, 0.5f, dt, ref pause); down++; }
        Check.Near("slow rover, Shift: 1.5 m/s2 brings 1 m/s to zero (s)", down * dt, 1 / 1.5f, 1.5 * dt);
        Check.Near("and stops there", v, 0, 0);
        int waited = 0;
        while (v == 0 && waited < 200) { v = SetSpeed.Step(v, false, true, false, 1, 0.5f, dt, ref pause); waited++; }
        Console.WriteLine($"     waited {waited} steps at zero, then {v:F4} m/s");
        Check.Near("waits 0.25 s at zero", waited * dt, 0.25 + dt, dt);
        Check.True(v < 0, "then reverse");
        float p2 = 0, w = 0;
        w = SetSpeed.Step(w, true, false, false, 8, 0.5f, dt, ref p2);
        Check.Above("from rest it starts at once", w, 0);
        Check.Near("Hauler top set speed (m/s)", SetSpeed.Top(ReadyMade.Hauler().Build(1.62f, [])),
            45 * 0.85f * ReadyMade.Hauler().Build(1.62f, []).Wheels[0].Wheel.Radius, 1e-3);
    }
}
