using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

internal static class WheelControlTests
{
    public static readonly (string, Action)[] All =
    [
        ("Wheel_controls_default_to_the_parts", Defaults),
        ("Wheel_controls_select_steering_axles", SteeringAxles),
        ("Wheel_controls_limit_steering_rate_without_assist", SteeringRateLimits),
        ("Wheel_controls_crab_assist_measures_speed_along_the_treads", CrabPathSpeed),
        ("Wheel_controls_limit_each_motor_in_both_directions", TorqueCaps),
        ("Wheel_controls_overdrive_keeps_each_cap_and_internal_energy", Overdrive),
        ("Wheel_controls_bound_set_speed_under_load", SetSpeedUnderLoad),
        ("Wheel_controls_freespin_keeps_the_friction_brake", Freespin),
        ("Wheel_controls_coast_temporarily_releases_drive_and_hold", Coast),
        ("Wheel_controls_lock_and_release_passive_and_driven_wheels", LockAndRelease),
        ("Wheel_controls_survive_rejected_steps_and_part_loss", Rollback),
    ];

    private const float MoonG = 1.62f;
    private static readonly DriveCommand Full = new(1, 0, 0, 0, 0, 0, 0, 1, DriveAids.None);

    private static LabHost OnMoon(RoverRig rig) => new(new RoverSolver(rig, Soils.Luna), (_, _) => 0, [], MoonG);

    private static RoverRig WithWheels(RoverRig rig, WheelMount[] wheels) =>
        RoverRig.Create(rig.Joints.ToArray(), rig.Coords.ToArray(), wheels, rig.TotalMass, rig.TotalInertia, []);

    private static void Defaults()
    {
        Check.True(default(WheelControl) == new WheelControl(WheelMode.Drive, 100, true), "zero-filled controls keep stock settings");
        Check.True(default(WheelControl) is { Mode: WheelMode.Drive, TorquePercent: 100, Steering: true, SteeringRatePercent: 100 },
            "full capability by default");
        Check.Near("minimum", new WheelControl(TorquePercent: -1).TorquePercent, 0, 0);
        Check.Near("maximum", new WheelControl(TorquePercent: 250).TorquePercent, 100, 0);
        Check.Near("invalid input", new WheelControl(TorquePercent: float.NaN).TorquePercent, 100, 0);
        Check.Near("minimum steering rate", new WheelControl(SteeringRatePercent: -1).SteeringRatePercent, 0, 0);
        Check.Near("maximum steering rate", new WheelControl(SteeringRatePercent: 250).SteeringRatePercent, 100, 0);
        Check.Near("invalid steering rate", new WheelControl(SteeringRatePercent: float.NaN).SteeringRatePercent, 100, 0);
        var fixedWheel = ReadyMade.Plank().Build(MoonG, []).Wheels[0] with { Motor = null };
        Check.True(default(WheelControl).ForMount(fixedWheel) is { Mode: WheelMode.Freespin, Steering: false }, "no motor or actuator");
        Check.True(new WheelControl(WheelMode.Locked).ForMount(fixedWheel).Mode == WheelMode.Locked, "a passive wheel can lock");

        var rig = ReadyMade.Scout().Build(MoonG, []);
        var stock = OnMoon(rig);
        var reset = OnMoon(rig);
        var drive = reset.Solver.Drive;
        drive.SetWheelControls([new(WheelMode.Locked, 0, false), new(WheelMode.Freespin), new(TorquePercent: 40)]);
        drive.SetWheelControls([new(WheelMode.Drive, 100, true)]);
        stock.Place(0, 0, 1);
        reset.Place(0, 0, 1);
        for (int s = 0; s < 90; s++)
        {
            var command = Full with { TargetSpeed = 2, Steer = 0.2f, Aids = DriveAids.All };
            stock.Step(command);
            reset.Step(command);
        }
        Check.True(stock.Failures == 0 && reset.Failures == 0 && stock.Position == reset.Position
            && stock.Orientation == reset.Orientation && stock.Solver.State.Spin.SequenceEqual(reset.Solver.State.Spin),
            "returning to defaults and omitting entries restore the same motion to the bit");
    }

    private static void SteeringAxles()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var drive = new DriveControl(rig);
        var wheels = rig.Wheels.ToArray();
        float front = wheels.Max(w => w.SteerPivot.Z), rear = wheels.Min(w => w.SteerPivot.Z), middle = (front + rear) / 2;
        var angles = new float[wheels.Length];
        var command = Full with { TargetSpeed = 2, Steer = 0.7f };
        foreach (var (frontOn, rearOn, centre) in new[] { (true, false, rear), (false, true, front), (true, true, middle) })
        {
            var controls = wheels.Select(w => new WheelControl(Steering: w.SteerPivot.Z > middle ? frontOn : rearOn)).ToArray();
            drive.SetWheelControls(controls);
            drive.Plan(command, 2 * Vector3.UnitZ, MoonG, 3, angles);
            Check.Near("turning centre", drive.Geometry.CentreZ, centre, 1e-5);
            Check.Above("turn curvature", drive.Curvature, 0);
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                float dy = w.SteerPivot.Y - drive.Geometry.CentreY - 1 / drive.Curvature, dz = w.SteerPivot.Z - centre;
                Check.Near("Ackermann angle", angles[i], controls[i].Steering ? MathF.Atan(dz / dy) : 0, 1e-5);
                float speed = MathF.Abs(drive.SpinTarget[i]) * w.Wheel.Radius;
                Check.Near("speed follows the new turning circle", speed, 2 * drive.Curvature * MathF.Sqrt(dy * dy + dz * dz), 1e-5);
            }
        }

        var modes = new WheelControl[] { new(WheelMode.Freespin), new(WheelMode.Locked), new(Steering: false), new(Steering: false) };
        drive.SetWheelControls(modes);
        drive.Plan(Full with { Crab = 1 }, default, MoonG, 3, angles);
        Check.True(angles[0] == angles[1] && angles[0] < 0 && angles[2] == 0 && angles[3] == 0, "crab is independent of drive mode");
        drive.Plan(Full with { Spin = 1 }, default, MoonG, 3, angles);
        Check.True(angles[0] != 0 && angles[1] != 0 && angles[2] == 0 && angles[3] == 0, "only enabled actuators turn on the spot");
        drive.SetWheelControls(wheels.Select(_ => new WheelControl(Steering: false)).ToArray());
        drive.Plan(Full with { Spin = 1, Throttle = 0, TargetSpeed = 0 }, default, MoonG, 3, angles);
        Check.True(!drive.Geometry.AnySteers && drive.Geometry.MaxCurvature == 0 && angles.All(a => a == 0), "all fixed");
        for (int i = 0; i < wheels.Length; i++)
            Check.True(drive.Throttle[i] * rig.ForwardSpin[i] * drive.Geometry.Side(i) < 0, "spin skids the sides in opposite directions");
    }

    private static void TorqueCaps()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var wheels = rig.Wheels.ToArray();
        wheels[1] = wheels[1] with { Motor = ReadyMade.Scout().Build(MoonG, []).Wheels[0].Motor };
        var host = OnMoon(WithWheels(rig, wheels));
        host.Solver.ForcedSubsteps = 1;
        host.Dt = 0.001f;
        float[] caps = [25, 25, 0, 100];
        host.Solver.Drive.SetWheelControls(caps.Select(cap => new WheelControl(TorquePercent: cap)).ToArray());
        foreach (float demand in new[] { 1f, -1f, 0.1f, -0.1f })
        {
            host.Place(0, 0, 0, gap: 10);
            host.Step(Full with { Throttle = demand });
            for (int i = 0; i < caps.Length; i++)
            {
                float expected = MathF.Min(MathF.Abs(demand), caps[i] / 100) * wheels[i].Motor!.StallTorque;
                var report = host.Report.Wheels[i];
                Check.Near("limit from this part's stall torque", report.MotorTorqueLimit, expected, 1e-5);
                Check.Near("cap leaves a smaller request alone", report.MotorTorque * rig.ForwardSpin[i] * MathF.Sign(demand), expected, 1e-5);
            }
        }
        Check.True(host.Failures == 0, "mixed motors solved");
    }

    private static void SteeringRateLimits()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var wheels = rig.Wheels.ToArray();
        wheels[1] = wheels[1] with { Motor = null, MotorMass = 0 };
        var drive = new DriveControl(WithWheels(rig, wheels));
        float[] rates = [100, 50, 25, 0];
        drive.SetWheelControls(rates.Select(rate => new WheelControl(SteeringRatePercent: rate)).ToArray());
        var angles = new float[wheels.Length];
        var command = Full with { Steer = 1 };
        const float dt = .01f;

        drive.Plan(command, default, MoonG, dt, angles);
        var first = angles.ToArray();
        for (int i = 0; i < wheels.Length; i++)
            Check.Near("per-wheel rate from centre", MathF.Abs(first[i]), wheels[i].SteerRate * dt * rates[i] / 100, 1e-6);
        Check.True(drive.ActiveAids == DriveAids.None, "rate cap does not activate an assist");

        drive.Plan(command with { Steer = 0 }, default, MoonG, dt * .5f, angles);
        for (int i = 0; i < wheels.Length; i++)
            Check.Near("release recentres at the same rate", angles[i], first[i] * .5f, 1e-6);
        drive.Plan(command with { Steer = -1 }, default, MoonG, dt, angles);
        for (int i = 0; i < wheels.Length; i++)
            Check.Near("steering reversal uses the same rate", angles[i], -first[i] * .5f, 1e-6);

        var unrestricted = new float[wheels.Length];
        new DriveControl(WithWheels(rig, wheels)).Plan(command, default, MoonG, 30, unrestricted);
        drive.Plan(command, default, MoonG, 30, angles);
        for (int i = 0; i < wheels.Length - 1; i++)
            Check.Near("limited wheels still reach the same angle", angles[i], unrestricted[i], 1e-6);

        drive.SetWheelControls(wheels.Select(_ => new WheelControl(SteeringRatePercent: 0)).ToArray());
        var held = angles.ToArray();
        drive.Plan(command with { Steer = -1 }, default, MoonG, 30, angles);
        Check.True(angles.SequenceEqual(held), "zero rate holds the existing steering angles");
    }

    private static void Overdrive()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var wheels = rig.Wheels.ToArray();
        wheels[1] = wheels[1] with { Motor = ReadyMade.Scout().Build(MoonG, []).Wheels[0].Motor };
        var host = OnMoon(WithWheels(rig, wheels));
        var drive = host.Solver.Drive;
        MotorSpec?[] motors = [wheels[0].Motor!.Overdrive(float.MaxValue, float.MaxValue), wheels[1].Motor,
            wheels[2].Motor!.Overdrive(float.MaxValue, float.MaxValue), wheels[3].Motor];
        drive.SetMotors(motors);
        WheelControl[] controls = [new(TorquePercent: 25), new(TorquePercent: 100), new(TorquePercent: 0), default];
        drive.SetWheelControls(controls);
        host.Solver.ForcedSubsteps = 1;
        host.Dt = .001f;
        foreach (var command in new[] { Full, Full with { Throttle = -1 }, Full with { TargetSpeed = 100 }, Full with { TargetSpeed = -100 }, Full with { PowerShare = 0 } })
        {
            host.Place(0, 0, 0, gap: 10);
            host.Step(command);
            for (int i = 0; i < motors.Length; i++)
            {
                float limit = motors[i]!.StallTorque * controls[i].TorquePercent / 100;
                var w = host.Report.Wheels[i];
                Check.InRange("effective wheel torque", MathF.Abs(w.MotorTorque), 0, limit + .0001f);
                Check.InRange("effective torque cap", w.MotorTorqueLimit, 0, limit + .0001f);
                if (command.PowerShare == 0 || limit == 0) Check.True(w.MotorTorque == 0 && w.Power == 0, "no torque or draw without power/cap");
                if (command.HasTargetSpeed && limit > 0) Check.Near("cruise spin from effective motor", MathF.Abs(drive.SpinTarget[i]), motors[i]!.CruiseSpeed, .0001);
            }
        }
        Check.True(host.Failures == 0 && host.AllFinite && host.SolverBytes == 0, "boosted mixed motors solve without allocating");
        drive.SetMotors(default);
        Check.True(drive.Motors[0] == wheels[0].Motor && drive.WheelControls.SequenceEqual(controls), "reset keeps wheel cap, restores rating");
        var withoutMotor = wheels.ToArray();
        withoutMotor[0] = withoutMotor[0] with { Motor = null, MotorMass = 0 };
        var next = new RoverSolver(WithWheels(rig, withoutMotor), Soils.Luna);
        next.TakeOver(host.Solver, [0, 1, 2, 3], [0, 1, 2, 3]);
        next.Drive.SetMotors(motors);
        Check.True(next.Drive.Motors[0] == null && next.Drive.Motors[2] == motors[2], "lost motor cannot inherit an override, surviving one does");
    }

    private static void CrabPathSpeed()
    {
        const float target = .2f;
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var drive = new DriveControl(rig);
        var angles = new float[rig.WheelCount];
        foreach (int direction in new[] { -1, 1 })
        {
            var command = Full with { Crab = direction, TargetSpeed = target };
            drive.Plan(command, default, MoonG, 3, angles);
            var (sin, cos) = MathF.SinCos(angles[0]);
            var matched = target * new Vector3(0, -sin, cos);

            drive.Plan(command with { CrabPathSpeed = true }, matched, MoonG, .1f, angles);
            for (int i = 0; i < rig.WheelCount; i++)
                Check.Near("articulated wheels maintain matched tread speed", MathF.Abs(drive.SpinTarget[i]) * rig.Wheels[i].Wheel.Radius, target, 1e-6);

            drive.Plan(command, matched, MoonG, .1f, angles);
            Check.Above("manual Q/E still regulates forward speed", MathF.Abs(drive.SpinTarget[0]) * rig.Wheels[0].Wheel.Radius, target);
        }
    }

    private static void SetSpeedUnderLoad()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var host = OnMoon(rig);
        float[] caps = [3, 100, 19, 0];
        host.Solver.Drive.SetWheelControls(caps.Select(cap => new WheelControl(TorquePercent: cap)).ToArray());
        host.Place(0, 0, 1.9f);
        bool driving = false, slowing = false;
        for (int s = 0; s < 240; s++)
        {
            // A brake opposing a near-target motor pulls that wheel away from its target within the solve.
            host.Step(Full with { TargetSpeed = s == 0 ? 2 : s < 120 ? 4 : -4, Brake = s == 0 ? 1 : 0 });
            for (int i = 0; i < caps.Length; i++)
            {
                float cap = caps[i] / 100 * rig.Wheels[i].Motor!.StallTorque;
                var w = host.Report.Wheels[i];
                Check.InRange("available torque", w.MotorTorqueLimit, 0, cap);
                Check.InRange("actual torque including implicit response", MathF.Abs(w.MotorTorque), 0, w.MotorTorqueLimit);
                if (caps[i] == 0) Check.True(w.Power == 0, "no current at zero percent");
                driving |= w.MotorTorque * rig.ForwardSpin[i] > 0;
                slowing |= w.Power < 0;
            }
        }
        Check.True(driving && slowing && host.Failures == 0 && host.AllFinite, "limited motors drive and regenerate");
        Check.True(host.SolverBytes == 0, $"no allocation while torque-limited ({host.SolverBytes} bytes)");
    }

    private static void Freespin()
    {
        var rig = ReadyMade.Plank().Build(MoonG, []);
        var host = OnMoon(rig);
        host.Place(0, 0, 3, gap: 20);
        var drive = host.Solver.Drive;
        drive.SetWheelControls([new(WheelMode.Freespin), new(TorquePercent: 0)]);
        foreach (var command in new[] { Full, Full with { TargetSpeed = 0 }, Full with { Spin = 1 }, Full with { Brake = 1, Throttle = 0 } })
        {
            host.Step(command);
            for (int i = 0; i < 2; i++)
            {
                var w = host.Report.Wheels[i];
                Check.True(w.MotorTorque == 0 && w.MotorTorqueLimit == 0 && w.Power == 0
                    && drive.Throttle[i] == 0 && float.IsNaN(drive.SpinTarget[i]), "no motor drag or power");
                if (command.Brake == 0) Check.True(w.Torque == 0 && host.Solver.State.Spin[i] != 0, "free rolling");
                else Check.True(w.Torque * rig.ForwardSpin[i] < 0 && drive.Brake[i] == 1, "friction brake still works");
            }
        }
        Check.True(host.Failures == 0, "free wheels solved");
    }

    private static void Coast()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var host = OnMoon(rig);
        host.Place(0, 0, 0, gap: 10);
        var drive = host.Solver.Drive;
        WheelControl[] controls = [new(TorquePercent: 35), new(WheelMode.Freespin), new(WheelMode.Locked), default];
        drive.SetWheelControls(controls);
        var hold = Full with { Throttle = 0, Aids = DriveAids.All, TargetSpeed = 0 };
        host.Step(hold);
        Check.True(drive.Brake[0] == 1, "automatic hold engaged before coasting");
        var coast = hold with { Coast = true };
        host.Step(coast);
        Check.True(drive.Brake[0] == 0 && drive.Brake[1] == 0, "coasting releases automatic hold");
        host.Solver.State.Spin[2] = 8;
        host.Step(coast with { Steer = 1, TargetSpeed = 3 });
        Check.True(host.Solver.State.Steer[0] != 0 && host.Solver.State.Spin[2] == 0, "coasting keeps steering and locks");
        Check.True(drive.WheelControls.SequenceEqual(controls) && drive.SpinTarget.All(float.IsNaN), "coast overrides the target only temporarily");
        host.Step(coast with { Brake = 1 });
        Check.True(drive.Brake[0] == 1 && drive.Brake[1] == 1, "explicit brake still works");
        host.Step(Full);
        Check.True(host.Failures == 0 && host.Report.Wheels[0].MotorTorque != 0 && host.Report.Wheels[1].MotorTorque == 0
            && host.Report.Wheels[2].MotorTorque == 0, "resuming drive respects the saved modes");

        var skid = OnMoon(ReadyMade.Plank().Build(MoonG, []));
        skid.Place(0, 0, 2, gap: 10);
        foreach (var command in new[] { coast with { Steer = 1 }, coast with { Spin = 1 }, coast with { TargetSpeed = 0 } })
        {
            skid.Step(command);
            Check.True(skid.Report.Wheels.All(w => w.MotorTorque == 0 && w.MotorTorqueLimit == 0 && w.Power == 0),
                "steering and zero-speed commands cannot power or brake a coasting skid rig");
        }
        Check.True(skid.Failures == 0 && skid.SolverBytes == 0, "skid coast steps allocate nothing");
    }

    private static void LockAndRelease()
    {
        var rig = ReadyMade.Plank().Build(MoonG, []);
        var wheels = rig.Wheels.ToArray();
        wheels[0] = wheels[0] with { Motor = null, MotorMass = 0 };
        var solver = new RoverSolver(WithWheels(rig, wheels), Soils.Luna);
        var host = new LabHost(solver, (_, _) => 0, [], 0);
        host.Place(0, 0, 0, gap: 20);
        solver.State.Spin[0] = 15;
        solver.Drive.SetWheelControls([new(WheelMode.Locked), new(WheelMode.Locked)]);
        host.Momentum(out _, out var before);
        host.Step(default);
        host.Momentum(out _, out var after);
        Check.Above("locking a moving wheel turns the chassis", host.AngularVelocity.Length(), 0);
        Check.Below("internal lock preserves angular momentum", Vector3.Distance(before, after) / before.Length(), 1e-4);

        host = new LabHost(solver, (_, _) => 0, [], MoonG);
        host.Place(0, 0, 3, gap: -0.005f);
        solver.State.SpinAngle[0] = solver.State.SpinAngle[1] = 1.25f;
        bool touched = false;
        for (int s = 0; s < 30; s++)
        {
            host.Step(Full with { TargetSpeed = 3 });
            touched |= host.Report.Wheels[0].TouchingSoil && host.Report.Wheels[1].TouchingSoil;
            for (int i = 0; i < 2; i++)
            {
                Check.True(solver.State.Spin[i] == 0 && solver.State.SpinAngle[i] == 1.25f, "lock holds exactly");
                Check.True(host.Report.Wheels[i].MotorTorqueLimit == 0 && host.Report.Wheels[i].Power == 0, "lock draws nothing");
            }
        }
        solver.Drive.SetWheelControls(default);
        for (int s = 0; s < 30; s++) host.Step(Full with { TargetSpeed = 3 });
        Check.True(touched && solver.State.Spin[0] != 0 && solver.State.Spin[1] != 0, "both wheels roll after unlocking on soil");
        Check.True(host.Failures == 0 && host.SolverBytes == 0, "no failed steps or allocation with wheel locks");
    }

    private static void Rollback()
    {
        var rig = ReadyMade.MoonBuggy().Build(MoonG, []);
        var host = OnMoon(rig);
        host.Place(0, 0, 3);
        host.Prepare();
        var solver = host.Solver;
        var input = new StepInput { Dt = host.Dt, Velocity = host.Velocity, Orientation = host.Orientation, Up = LabHost.Up, Gravity = MoonG };
        WheelControl[] controls = [new(WheelMode.Freespin), new(WheelMode.Locked), new(TorquePercent: 37, Steering: false), default];
        solver.Drive.SetWheelControls(controls);
        float spin = solver.State.Spin[1];
        solver.Step(input, host.Patch, host.Obstacles, Full with { Steer = 1 }, host.Report);
        Check.True(!host.Report.Failed && solver.State.Spin[1] == 0 && solver.State.Steer[0] != 0, "locked and steered");
        solver.RejectHandoff(input, host.Obstacles, host.Report);
        Check.True(host.Report.Failed && solver.State.Spin[1] == spin && solver.State.Steer[0] == 0, "handoff rejection restores motion");
        Check.True(solver.Drive.WheelControls.SequenceEqual(controls), "rejected step keeps controls");
        host.Step(Full);
        Check.True(!host.Report.Failed && solver.State.Spin[1] == 0, "lock reapplied on retry");
        var next = new RoverSolver(HandOverTests.Without(rig, 0), Soils.Luna);
        next.TakeOver(solver, [1, 2, 3], [0, 1, 2, 3]);
        Check.True(next.Drive.WheelControls.SequenceEqual(controls.AsSpan(1)), "surviving wheels retain their own controls after part loss");
    }
}
