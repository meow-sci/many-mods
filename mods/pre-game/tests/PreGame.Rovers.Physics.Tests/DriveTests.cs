using System.Numerics;
using MeowSci.PreGame.Rovers.Lab;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>Motors, steering and the driver aids (docs/rovers/physics.md, "Drivetrain"), on the ready-made rovers.</summary>
internal static class DriveTests
{
    public static readonly (string, Action)[] All =
    [
        ("Motor_at_stall_no_load_and_power_limit", Motor_at_stall_no_load_and_power_limit),
        ("Steering_angles_follow_Ackermann", Steering_angles_follow_Ackermann),
        ("Turn_on_the_spot_turns_in_place", Turn_on_the_spot_turns_in_place),
        ("Traction_limit_holds_slip_on_luna", Traction_limit_holds_slip_on_luna),
        ("Steering_limit_keeps_the_Moon_Buggy_upright", Steering_limit_keeps_the_Moon_Buggy_upright),
        ("Braking_from_5_m_s", Braking_from_5_m_s),
        ("Holding_a_15_degree_slope", Holding_a_15_degree_slope),
        ("Throttle_and_brake_in_the_air_pitch_the_rover", Throttle_and_brake_in_the_air_pitch_the_rover),
        ("Sideways_landing_recovers", Sideways_landing_recovers),
        ("Driven_stupidly_it_rolls_over", Driven_stupidly_it_rolls_over),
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
            Check.Near($"{id} braking against the spin", back, -m.StallTorque, 1e-3);
            Check.True(regen < 0 || m.CopperLoss * back * back > MotorModel.Regeneration * MathF.Abs(back * fast), $"{id} braking charges unless losses eat it");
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

    private static void Steering_limit_keeps_the_Moon_Buggy_upright()
    {
        float top = CourseRunner.TopSpeed(ReadyMade.MoonBuggy().Build(1.62f, []));
        foreach (float speed in new[] { 4f, 8f, 0.9f * top })
        {
            var (solver, host) = Make(ReadyMade.MoonBuggy(), "luna");
            host.Place(0, 0, speed);
            float worst = 0;
            for (int s = 0; s < 6 * 60; s++)
            {
                host.Step(Command(throttle: 1, steer: 1, speed: speed));
                worst = MathF.Max(worst, host.Tilt);
            }
            float allowed = DriverAids.CurvatureLimit(speed, DriverAids.TipAcceleration(1.62f, solver.Drive.HalfTrack, solver.Drive.Height));
            Console.WriteLine($"     Moon Buggy at {speed:F1} m/s, full steer for 6 s with the steering limit: worst tilt {worst / Deg:F1} deg, " +
                $"heading turned {host.Heading / Deg:F0} deg (the limit allows radius {1 / MathF.Min(allowed, solver.Drive.Geometry.MaxCurvature):F0} m), " +
                $"speed now {host.Speed:F1} m/s");
            Check.Below($"worst tilt at {speed:F1} m/s (deg)", worst / Deg, 20);
            Check.Above($"still going at {speed:F1} m/s", host.Speed, 0.7f * speed);
            // The sharper the speed allows, the more it turns; at top speed on the Moon only a gentle curve is allowed.
            Check.Above($"it turns at {speed:F1} m/s (deg of heading)", host.Heading / Deg, speed < 5 ? 40 : speed < 10 ? 15 : 3);
        }
    }

    private static void Braking_from_5_m_s()
    {
        foreach (var (design, body) in new[] { (ReadyMade.MoonBuggy(), "luna"), (ReadyMade.DuneRunner(), "earth") })
        {
            var (solver, host) = Make(design, body);
            host.Place(0, 0, 5);
            for (int s = 0; s < 30; s++) host.Step(Command(throttle: 1, speed: 5));
            float start = host.Position.Z, v0 = host.Speed;
            while (host.Speed > 0.02f && host.Time < 30) host.Step(Command(brake: 1));
            float distance = host.Position.Z - start, g = host.Gravity;
            // Between grip of 1 and of 0.2.
            float shortest = v0 * v0 / (2 * g), longest = v0 * v0 / (2 * 0.2f * g);
            Console.WriteLine($"     {design.Name} on {body}: braked from {v0:F2} m/s, stopped in {distance:F2} m ({v0 * v0 / (2 * distance) / g:F2} g), " +
                $"heading off by {host.Heading / Deg:F1} deg, worst tilt now {host.Tilt / Deg:F1} deg");
            Check.InRange($"{design.Name} stopping distance (m)", distance, shortest, longest);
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
        {
            var (_, host) = Make(ReadyMade.MoonBuggy(), "luna");
            host.Place(0, 0, 12);
            float worst = 0;
            for (int s = 0; s < 4 * 60; s++)
            {
                host.Step(Command(throttle: 1, steer: host.Time > 0.3f ? 1 : 0, speed: 12, aids: aids));
                worst = MathF.Max(worst, host.Tilt);
            }
            Console.WriteLine($"     Moon Buggy at 12 m/s, full steer for 4 s, aids {aids}: heading {host.Heading / Deg:F0} deg, speed along " +
                $"its nose {host.Speed:F1} m/s, worst tilt {worst / Deg:F0} deg");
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

}
