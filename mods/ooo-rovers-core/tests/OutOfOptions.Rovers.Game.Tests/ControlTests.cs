using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Keys to drive command, the set speed, parking, the clock's pace, the power split and the HUD's bar (integration.md, "Keys", "Parking", "Power", "HUD").</summary>
internal static class ControlTests
{
    private const float Dt = 1 / 60f, Top = 4;

    public static (string, Action)[] All =>
    [
        ("W drives with the traction limit on, Left Shift turns it off", Shift_turns_traction_limit_off),
        ("Pressed drive keys survive other releases and clear on focus loss", Held_movement),
        ("HUD spin shortcuts share J/L commands and release independently of physical and action keys", Hud_spin_shortcuts),
        ("W and S use the faster motor defaults with the same reversal wait and player override", Keyboard_rates),
        ("W ramps the set speed at the default speed change (1 m/s2, no 4 s rule) and it stays when W is let go", Ramps_and_stays),
        ("Car: releasing W or S coasts and steering works, pressing again ramps from the measured speed", Car_coasting),
        ("Car: brake, spin, speed bar, steps and stop still work, reset and load hold at zero", Car_commands),
        ("Car starts braked and stationary Space release holds the brake", Car_brake_latch),
        ("Through zero the set speed waits 250 ms both ways, then changes direction", Waits_at_zero_both_ways),
        ("Shift ramps three times as fast and gives full power", Shift_fast_and_full_power),
        ("X, Space, turning on the spot and Reset set the speed to zero", Zero_on_keys),
        ("H and N step 0.5 m/s and stop at zero on the way through", Steps),
        ("The key table becomes the command: steer, crab, spin, brake, ride height", Key_table),
        ("The set speed is kept however long no key is held (map open, clock compressed)", Kept_without_keys),
        ("The window's limit caps the set speed", Limit_caps),
        ("A still rover parks after 1 s, a creeping one after 10 s, a driven one never", Parking_states),
        ("Parking checks the body's motion and pose after contacts", Parking_after_contacts),
        ("The clock is held to 10x with keys, 50x on cruise, never off, standing or in the air", Pace_rules),
        ("Regeneration lowers the others' draw, never below zero", Power_split),
        ("The bar maps rows to speeds and back, snapping to zero at the notch", Speed_bar),
    ];

    private static void Run(DriveKeys keys, DriveKey held, float seconds, float top = Top)
    {
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++) keys.Command(held, Dt, top);
    }

    private static void Held_movement()
    {
        var keys = new HeldDriveKeys();
        const int forward = 100, left = 101, shift = 102;
        keys.Press(forward, DriveKey.Up);
        keys.Press(left, DriveKey.Left);
        keys.Release(999);
        Check.True(keys.Held == (DriveKey.Up | DriveKey.Left), "unrelated release preserves both keys");
        keys.Press(shift, DriveKey.Fast);
        keys.Release(left);
        Check.True(keys.Held == (DriveKey.Up | DriveKey.Fast), "A released while Shift held");
        keys.Action(DriveKey.Up, true);
        keys.Release(forward);
        Check.True(keys.Held == (DriveKey.Up | DriveKey.Fast), "action still holds forward");
        keys.Press(left, DriveKey.Right);
        keys.Action(DriveKey.Up, false);
        Check.True(keys.Held == (DriveKey.Right | DriveKey.Fast), "new binding after release");
        keys.Action(DriveKey.Fast, true);
        keys.Action(DriveKey.Brake, true);
        keys.Action(DriveKey.Fast, false);
        keys.Action(DriveKey.Brake, false);
        Check.True(keys.Held == (DriveKey.Right | DriveKey.Fast), "action releases leave the physical Shift held");
        keys.Release(shift);
        Check.True(keys.Held == DriveKey.Right, "neither boost nor brake stuck");
        keys.Action(DriveKey.Brake, true);
        keys.Clear();
        Check.True(keys.Held == DriveKey.None && !keys.Has(left), "focus lost clears physical keys and actions");
    }

    private static void Hud_spin_shortcuts()
    {
        var keys = new HeldDriveKeys();
        keys.SetHudSpin(DriveKey.SpinLeft);
        keys.Press(1, DriveKey.SpinRight);
        Check.True(keys.Held == (DriveKey.SpinLeft | DriveKey.SpinRight), "opposite button and physical key are both held");
        Check.Near("opposite spin keys cancel", new DriveKeys().Command(keys.Held, Dt, Top).Spin, 0, 0);
        keys.SetHudSpin(DriveKey.None);
        Check.True(keys.Held == DriveKey.SpinRight, "releasing the button leaves the physical key");
        keys.SetHudSpin(DriveKey.SpinRight);
        keys.Release(1);
        Check.True(keys.Held == DriveKey.SpinRight, "releasing a physical key leaves the same held HUD direction");
        keys.Action(DriveKey.SpinLeft, true);
        keys.SetHudSpin(DriveKey.None);
        Check.True(keys.Held == DriveKey.SpinLeft, "action-held direction is independent too");
        keys.Clear();
        foreach (var direction in new[] { DriveKey.SpinLeft, DriveKey.SpinRight })
        foreach (var mode in new[] { DriveMode.Sticky, DriveMode.Car })
        {
            var physical = new HeldDriveKeys();
            physical.Press(1, direction);
            physical.Press(2, DriveKey.Fast);
            physical.Press(3, DriveKey.Up);
            keys.SetHudSpin(direction);
            keys.Press(2, DriveKey.Fast);
            keys.Press(3, DriveKey.Up);
            var a = new DriveKeys { Mode = mode };
            var b = new DriveKeys { Mode = mode };
            a.SetFromMouse(2, Top);
            b.SetFromMouse(2, Top);
            Check.True(a.Command(physical.Held, Dt, Top) == b.Command(keys.Held, Dt, Top), "same command with spin, boost and forward together");
            Check.Near("spin clears the requested speed exactly as J/L", b.SetSpeed, 0, 0);
            keys.Clear();
            Check.True(keys.HudSpin == DriveKey.None && keys.Held == DriveKey.None, "focus/control clear releases virtual keys");
        }
    }

    private static void Keyboard_rates()
    {
        foreach (var (name, expected) in new[] { ("S", 1f), ("M", 2f), ("L", 4f), ("XL", 6f) })
        {
            float rate = Lab.LabParts.Catalogue.Motor("OutOfOptions_Rover_Motor" + name)!.SpeedChange;
            var keys = new DriveKeys();
            for (int i = 0; i < 30; i++) keys.Command(DriveKey.Up, Dt, 10, change: rate);
            Check.Near(name + " W after 500 ms", keys.SetSpeed, expected / 2, 1e-4);
            for (int i = 0; i < 40; i++) keys.Command(DriveKey.Down, Dt, 10, change: rate);
            Check.Near(name + " S stays at neutral", keys.SetSpeed, 0, 0);
            for (int i = 0; i < 35; i++) keys.Command(DriveKey.Down, Dt, 10, change: rate);
            Check.Near(name + " reaches reverse after dwell", keys.SetSpeed, -expected / 2, expected * Dt + 1e-4);
            keys.Zero();
            keys.Command(DriveKey.Down, .2f, 10, change: .5f);
            Check.Near(name + " honours a slower setting", keys.SetSpeed, -.1, 1e-5);
        }
    }

    private static void Ramps_and_stays()
    {
        var keys = new DriveKeys { Mode = DriveMode.Sticky };
        Check.True(keys.Mode == DriveMode.Sticky, "Sticky mode selected");
        Run(keys, DriveKey.Up, 2);
        Check.Near("set speed after 2 s of W", keys.SetSpeed, 2, 0.05);
        Run(keys, DriveKey.Up, 2.5f);
        Check.Near("set speed at the top", keys.SetSpeed, Top, 1e-4);
        Run(keys, DriveKey.None, 5);
        Check.Near("set speed 5 s after W was let go", keys.SetSpeed, Top, 1e-4);
        DriveCommand c = keys.Command(DriveKey.None, Dt, Top);
        Check.True(!c.Coast && !keys.Coasting, "Sticky holds the target");
        Check.Near("command's target speed", c.TargetSpeed, Top, 1e-4);
        Check.Near("command's throttle (unused with a set speed)", c.Throttle, 0, 0);
    }

    private static void Car_coasting()
    {
        var keys = new DriveKeys { Mode = DriveMode.Sticky };
        Run(keys, DriveKey.Up, 1);
        keys.Mode = DriveMode.Car;
        DriveCommand c = keys.Command(DriveKey.None, Dt, Top);
        Check.True(c.Coast && !c.HasTargetSpeed && keys.SetSpeed == 0, "switching to Car releases Sticky");
        c = keys.Command(DriveKey.Up, .1f, Top, change: 2, forwardSpeed: 2);
        Check.True(!c.Coast && c.HasTargetSpeed, "W drives");
        Check.Near("W starts at actual speed", c.TargetSpeed, 2.2, 1e-5);
        c = keys.Command(DriveKey.Right, .1f, Top);
        Check.True(c.Coast && keys.Coasting && !c.HasTargetSpeed && c.Brake == 0 && c.Steer > 0, "release W and steer while coasting");
        c = keys.Command(DriveKey.Down, .1f, Top, change: 2, forwardSpeed: 1.5f);
        Check.True(!c.Coast && c.HasTargetSpeed, "S drives again");
        Check.Near("S slows from actual speed", c.TargetSpeed, 1.3, 1e-5);
        c = keys.Command(DriveKey.Down, .1f, Top, change: 2, forwardSpeed: 1.48f);
        Check.Near("only seed once per press", c.TargetSpeed, 1.1, 1e-5);
        c = keys.Command(DriveKey.None, Dt, Top);
        Check.True(c.Coast && !c.HasTargetSpeed && c.Brake == 0, "release S to coast");
        c = keys.Command(DriveKey.Up, .1f, Top, forwardSpeed: -1);
        Check.Near("W slows from reverse", c.TargetSpeed, -.9, 1e-5);
        keys.Mode = DriveMode.Sticky;
        Run(keys, DriveKey.Down, 1);
        c = keys.Command(DriveKey.None, Dt, Top);
        Check.True(!c.Coast && c.TargetSpeed < 0, "Sticky holds reverse again");
    }

    private static void Car_commands()
    {
        var keys = new DriveKeys { Mode = DriveMode.Car };
        DriveCommand Next(DriveKey key = DriveKey.None) => keys.Command(key, Dt, Top);
        Check.True(Next(DriveKey.Brake).Brake == 1 && Next().Coast, "Space brakes until released");
        Check.True(Next(DriveKey.SpinLeft) is { Coast: false, Spin: -1 } && Next().Coast, "J commands a turn until released");
        keys.SetFromMouse(2, Top);
        Check.True(Next().TargetSpeed == 2, "bar target holds");
        keys.Step(-1, Top);
        Check.True(Next().TargetSpeed == 1.5f, "N adjusts the target");
        keys.Zero();
        Check.True(Next() is { Coast: false, TargetSpeed: 0 }, "X commands stop");
        Check.True(Next(DriveKey.Up).TargetSpeed > 0 && Next().Coast, "W cancels the explicit stop");
        keys.Step(1, Top);
        keys.Reset();
        Check.True(keys.Mode == DriveMode.Car && Next() is { Coast: false, TargetSpeed: 0 }, "reset keeps Car and holds at zero");
        keys.Restore(2, .4f);
        Check.True(Next() is { Coast: false, TargetSpeed: 0, RideHeight: .4f } && keys.SetSpeed == 0, "a load never simulates holding W");
    }

    private static void Car_brake_latch()
    {
        var keys = new DriveKeys();
        DriveCommand Next(DriveKey key = DriveKey.None, bool stationary = false) =>
            keys.Command(key, Dt, Top, stationary: stationary);
        Check.True(keys.Mode == DriveMode.Car && Next() is { Coast: false, TargetSpeed: 0 }, "new rover is braked in Car");
        Check.True(Next(DriveKey.Up).TargetSpeed > 0 && Next().Coast, "pedal releases the brake and coasts on release");
        Check.True(Next(DriveKey.Brake).Brake == 1 && Next().Coast, "releasing while moving coasts");
        Check.True(Next(DriveKey.Brake).Brake == 1, "hold Space to brake");
        var latched = Next(stationary: true);
        keys.SetFromMouse(0, Top);
        Check.True(latched == Next(), "stationary release is identical to clicking the HUD brake");
        Check.True(Next(DriveKey.Down).TargetSpeed < 0 && Next().Coast, "reverse releases brake too");
        Next(DriveKey.Brake);
        Check.True(Next(DriveKey.Up, stationary: true).TargetSpeed > 0, "pedal takes priority over stationary release");
    }

    private static void Waits_at_zero_both_ways()
    {
        foreach (var (start, key) in new[] { (DriveKey.Up, DriveKey.Down), (DriveKey.Down, DriveKey.Up) })
        {
            var keys = new DriveKeys();
            Run(keys, start, 0.5f);
            float sign = MathF.Sign(keys.SetSpeed);
            Check.True(sign != 0, "moving before the reverse key");
            float zeroAt = float.NaN, otherAt = float.NaN;
            for (int i = 1; i <= 120; i++)
            {
                keys.Command(key, Dt, Top);
                if (float.IsNaN(zeroAt) && keys.SetSpeed == 0) zeroAt = i * Dt;
                if (float.IsNaN(otherAt) && MathF.Sign(keys.SetSpeed) == -sign) otherAt = i * Dt;
            }
            Check.True(!float.IsNaN(otherAt), $"{key} reaches the other direction");
            Check.InRange($"{key}: wait at zero, s", otherAt - zeroAt, 0.25 - 1e-3, 0.25 + Dt + 1e-3);
        }
    }

    private static void Shift_fast_and_full_power()
    {
        var keys = new DriveKeys();
        Run(keys, DriveKey.Up | DriveKey.Fast, 0.5f);
        Check.Near("set speed after 0.5 s with Shift (three times 1 m/s2)", keys.SetSpeed, 1.5, 0.05);
        Check.Near("power share with Shift", keys.Command(DriveKey.Fast, Dt, Top).PowerShare, 1, 0);
        Check.Near("power share without", keys.Command(DriveKey.None, Dt, Top).PowerShare, DriveKeys.NormalPower, 0);
    }

    private static void Zero_on_keys()
    {
        var keys = new DriveKeys();
        Run(keys, DriveKey.Up, 1);
        keys.Zero();
        Check.Near("after X", keys.SetSpeed, 0, 0);
        Run(keys, DriveKey.Up, 1);
        DriveCommand c = keys.Command(DriveKey.Brake, Dt, Top);
        Check.Near("after Space", keys.SetSpeed, 0, 0);
        Check.Near("Space brakes", c.Brake, 1, 0);
        Run(keys, DriveKey.Up, 1);
        c = keys.Command(DriveKey.SpinLeft, Dt, Top);
        Check.Near("turning on the spot", keys.SetSpeed, 0, 0);
        Check.Near("spin left", c.Spin, -1, 0);
        Run(keys, DriveKey.Up | DriveKey.Left, 1);
        keys.Reset();
        Check.True(keys.SetSpeed == 0 && keys.Steer == 0, "reset (power off, control lost, another vehicle)");
    }

    private static void Steps()
    {
        var keys = new DriveKeys();
        keys.Step(1, Top);
        keys.Step(1, Top);
        Check.Near("two H", keys.SetSpeed, 1, 1e-5);
        keys.SetFromMouse(0.3f, Top);
        keys.Step(-1, Top);
        Check.Near("N from 0.3 stops at zero", keys.SetSpeed, 0, 1e-5);
        keys.Step(-1, Top);
        Check.Near("N again goes into reverse", keys.SetSpeed, -0.5, 1e-5);
        for (int i = 0; i < 20; i++) keys.Step(1, Top);
        Check.Near("H stops at the top", keys.SetSpeed, Top, 1e-5);
    }

    private static void Key_table()
    {
        var keys = new DriveKeys { Mode = DriveMode.Sticky };
        Run(keys, DriveKey.Right, 0.1f);
        Check.Near("steering after 0.1 s of D", keys.Steer, 0.4, 0.02);
        Run(keys, DriveKey.Right, 0.2f);
        Check.Near("steering after 0.3 s of D", keys.Steer, 1, 1e-5);
        Run(keys, DriveKey.None, 0.25f);
        Check.Near("steering 0.25 s after D let go", keys.Steer, 0, 1e-5);
        Run(keys, DriveKey.CrabLeft, 0.3f);
        Check.Near("Q crabs left", keys.Crab, -1, 1e-5);
        Run(keys, DriveKey.Lower, 0.5f);
        Check.Near("I lowers the ride, and it stays", keys.Command(DriveKey.None, Dt, Top).RideHeight, -0.5, 0.02);
        Check.Near("J/L spin right", keys.Command(DriveKey.SpinRight, Dt, Top).Spin, 1, 0);
        Check.True(keys.Command(DriveKey.None, Dt, Top).HasTargetSpeed, "a set speed always drives the motors");
    }

    private static void Kept_without_keys()
    {
        var keys = new DriveKeys { Mode = DriveMode.Sticky };
        Run(keys, DriveKey.Down, 1);
        float before = keys.SetSpeed;
        for (int i = 0; i < 1000; i++) keys.Command(DriveKey.None, 0.25f, Top);
        Check.Near("set speed after 250 s without a key", keys.SetSpeed, before, 0);
        Check.Below("and it is reverse", keys.SetSpeed, 0);
    }

    private static void Limit_caps()
    {
        var keys = new DriveKeys { Limit = 1.5f };
        Run(keys, DriveKey.Up, 5);
        Check.Near("set speed with a 1.5 m/s limit", keys.SetSpeed, 1.5, 1e-5);
        keys.SetFromMouse(9, Top);
        Check.Near("the bar is capped too", keys.SetSpeed, 1.5, 1e-5);
    }

    private static void Parking_states()
    {
        var park = new Parking();
        bool parked = false;
        int steps = 0;
        while (!parked && steps < 600)
        {
            parked = park.Update(new ParkingInput(true, false, 0.001f, 0.001f, 6, 6, Dt));
            steps++;
        }
        Check.Near("still rover parks after, s", steps * Dt, 1, 2 * Dt);
        Check.True(park.State == ParkState.Idle, "standing and on: Idle");

        park.Reset();
        parked = false;
        steps = 0;
        while (!parked && steps < 1200)
        {
            parked = park.Update(new ParkingInput(false, false, 0.2f, 0.001f, 6, 6, Dt));
            steps++;
        }
        Check.Near("switched off and creeping at 0.2 m/s parks after, s", steps * Dt, 10, 2 * Dt);
        Check.True(park.State == ParkState.Off, "Off");

        park.Reset();
        bool any = false;
        for (int i = 0; i < 1200; i++) any |= park.Update(new ParkingInput(true, true, 0, 0, 6, 6, Dt));
        Check.True(!any, "a driven rover held up by a rock is never parked");
        Check.True(park.State == ParkState.Moving, "driven: Moving");
        park.Reset();
        any = false;
        for (int i = 0; i < 120; i++) any |= park.Update(new ParkingInput(true, false, 0, 0, 2, 6, Dt));
        Check.True(!any, "two of six wheels touching is not standing");
        Check.True(Parking.Needed(2) == 2 && Parking.Needed(6) == 3, "a two-wheeler stands on two");
    }

    private static void Parking_after_contacts()
    {
        var park = new Parking();
        var still = new ParkingInput(true, false, 0, 0, 6, 6, Dt);
        for (int i = 0; i < 59; i++)
            Check.True(!park.UpdateAfterStep(still, default, Quaternion.Identity, default, default), "waiting for one second");
        Check.True(!park.UpdateAfterStep(still, default, Quaternion.Identity, Vector3.UnitX, default), "pushed on the last step");
        Check.True(park.StillFor == 0 && park.State == ParkState.Moving, "push resets the still time");
        for (int i = 0; i < 660; i++)
            Check.True(!park.UpdateAfterStep(still, default, Quaternion.Identity, default, Vector3.UnitY), "a spinning body cannot creep to rest");
        bool parked = false;
        for (int i = 0; i < 62; i++) parked = park.UpdateAfterStep(still, default, Quaternion.Identity, default, default);
        Check.True(parked, "parks again after settling");

        var invalid = new Vector3(float.NaN);
        var elapsed = still with { Dt = Parking.CreepSeconds };
        Check.True(!park.UpdateAfterStep(elapsed, default, Quaternion.Identity, invalid, default), "bad linear velocity remains visible");
        Check.True(!park.UpdateAfterStep(elapsed, default, Quaternion.Identity, default, invalid), "bad spin remains visible");
        Check.True(!park.UpdateAfterStep(elapsed, invalid, Quaternion.Identity, default, default), "bad position remains visible");
        Check.True(!park.UpdateAfterStep(elapsed, default, default, default, default), "zero rotation quaternion");
        Check.True(!park.UpdateAfterStep(elapsed, default, new Quaternion(invalid, 1), default, default), "bad orientation remains visible");
    }

    private static void Pace_rules()
    {
        Check.Near("keys held, moving", DrivePace.For(ParkState.Moving, true, true), 10, 0);
        Check.Near("cruise", DrivePace.For(ParkState.Moving, true, false), 50, 0);
        Check.True(double.IsPositiveInfinity(DrivePace.For(ParkState.Off, true, true)), "off: free");
        Check.True(double.IsPositiveInfinity(DrivePace.For(ParkState.Idle, true, false)), "standing: free");
        Check.True(double.IsPositiveInfinity(DrivePace.For(ParkState.Moving, false, true)), "away from the ground: free");
    }

    private static void Power_split()
    {
        Span<float> draw = stackalloc float[3];
        float total = PowerSplit.Share([100, 50, -30], draw);
        Check.Near("total", total, 120, 1e-3);
        Check.Near("first motor", draw[0], 80, 1e-3);
        Check.Near("regenerating motor draws nothing", draw[2], 0, 0);
        total = PowerSplit.Share([10, -30, float.NaN], draw);
        Check.Near("net charging: no draw", total, 0, 0);
        Check.Near("first motor then", draw[0], 0, 0);
    }

    private static void Speed_bar()
    {
        var bar = new SpeedBar(100, 300, 4);
        Check.Near("zero at the middle", bar.RowOf(0), 200, 0);
        Check.Near("top speed at the top", bar.RowOf(4), 100, 0);
        Check.Near("beyond the top clamps", bar.RowOf(9), 100, 0);
        Check.Near("full reverse at the bottom", bar.RowOf(-4), 300, 0);
        Check.Near("click at the top", bar.SpeedAt(100), 4, 1e-5);
        Check.Near("click a quarter down", bar.SpeedAt(150), 2, 1e-5);
        Check.Near("click 3 % of half from the middle snaps", bar.SpeedAt(197), 0, 0);
        Check.Near("click 5 % of half from the middle does not", bar.SpeedAt(195), 0.2, 1e-4);
        Check.Near("drag below the bar", bar.SpeedAt(400), -4, 1e-5);
        for (float v = -4; v <= 4; v += 0.37f) Check.Near($"round trip {v}", bar.SpeedAt(bar.RowOf(v)), MathF.Abs(v) <= 0.16f ? 0 : v, 1e-4);
    }

    private static void Shift_turns_traction_limit_off()
    {
        var keys = new DriveKeys();
        DriveCommand normal = keys.Command(DriveKey.Up, 0.1f, 2);
        Check.True(normal.Assists == new AidSettings(2, 2, true), "default driving levels");
        var custom = new AidSettings(1, 3, false);
        Check.True(keys.Command(DriveKey.Fast, .1f, 2, custom).Assists == new AidSettings(0, 3, false), "Shift only bypasses TRAC");
        Check.True(keys.Command(DriveKey.Up, .1f, 2, custom).Assists == custom, "Shift release restores TRAC");
        Check.True((normal.Aids & DriveAids.TractionLimit) != 0, "W: traction limit on");
        DriveCommand fast = keys.Command(DriveKey.Up | DriveKey.Fast, 0.1f, 2);
        Check.True((fast.Aids & DriveAids.TractionLimit) == 0 && fast.PowerShare == 1, "Shift+W: traction limit off, full power");
        Check.True((fast.Aids & DriveAids.SteeringLimit) != 0, "Shift keeps the other aids");
    }
}
