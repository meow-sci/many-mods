using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The player's speed change and a lowered maximum on the set speed (integration.md, "Motor settings").</summary>
internal static class MotorSettingsTests
{
    public static readonly (string, Action)[] All =
    [
        ("Motor settings: W ramps at the speed change, Shift three times, the wait at zero stays 0.25 s, NaN is the default 1 m/s2", Ramp),
        ("Motor settings: a maximum lowered below the set speed brings it down at the speed change", Lowered_top),
        ("Motor settings: default, legacy governor, explicit boost and independent copy/reset", Effective_settings),
    ];

    private static void Effective_settings()
    {
        var rated = new MotorSpec("motor", 10, 40, 12, .7f, 20, .35f, 2);
        var defaults = new MotorSettings.Values();
        Check.True(defaults.IsDefault && ReferenceEquals(rated, defaults.Effective(rated)), "unset retains the rated curve");
        var legacy = new MotorSettings.Values(MaxTurn: 999, SpeedChange: 3);
        var governed = legacy.Effective(rated);
        Check.Near("legacy oversized governor retains rated motor", governed.NoLoadSpeed, rated.NoLoadSpeed, 0);
        Check.Near("legacy oversized governor retains rated cruise", legacy.Top(governed, .25f), rated.CruiseSpeed * .25f, 0);
        Check.Near("legacy speed change", governed.SpeedChange, 3, 0);
        var boost = legacy with { StallTorque = 999, NoLoadSpeed = 999 };
        var effective = boost.Effective(rated);
        Check.Near("limited torque", effective.StallTorque, 50, 0);
        Check.Near("limited no-load speed", effective.NoLoadSpeed, 36, 0);
        Check.Near("independent governor lower than boosted cruise", (boost with { MaxTurn = 2 }).Top(effective, .25f), .5, 1e-6);
        Check.True((boost with { StallTorque = float.NaN, NoLoadSpeed = float.NaN }) == legacy, "copy edit does not mutate source");
        Check.True(defaults.IsDefault && defaults.Effective(rated) == rated, "reset restores defaults");
        Check.True(new MotorSettings.Values(StallTorque: -1, NoLoadSpeed: float.PositiveInfinity).Effective(rated) == rated,
            "invalid overdrive retains rated values");
    }

    private static void Ramp()
    {
        float pause = 0, v = 0;
        for (int i = 0; i < 30; i++) v = DriveKeys.StepAt(v, true, false, false, 10, 1 / 30f, 0.5f, ref pause);
        Check.Near("1 s of W at 0.5 m/s2", v, 0.5, 1e-3);
        v = 0;
        for (int i = 0; i < 30; i++) v = DriveKeys.StepAt(v, true, false, true, 10, 1 / 30f, 0.5f, ref pause);
        Check.Near("1 s of Shift W", v, 1.5, 1e-3);
        // Through zero: S from 0.1 m/s reaches 0, waits 0.25 s of real time, then goes on.
        v = 0.1f;
        int steps = 0;
        while (v >= 0 && steps < 1000) { v = DriveKeys.StepAt(v, false, true, false, 10, 0.01f, 0.5f, ref pause); steps++; }
        Check.InRange("steps to reverse (0.2 s down, 0.25 s wait)", steps, 44, 48);
        v = 0; pause = 0;
        for (int i = 0; i < 30; i++) v = DriveKeys.StepAt(v, true, false, false, 10, 1 / 30f, float.NaN, ref pause);
        Check.Near("NaN: the default 1 m/s2, no 4 s rule", v, 1, 1e-3);
    }

    private static void Lowered_top()
    {
        float pause = 0, v = 3;
        v = DriveKeys.StepAt(v, false, false, false, 1, 0.5f, 2, ref pause);
        Check.Near("half a second at 2 m/s2 from 3 toward 1", v, 2, 1e-4);
        v = DriveKeys.StepAt(v, true, false, false, 1, 1f, 2, ref pause);
        Check.Near("never below the new top", v, 1, 1e-4);
        v = DriveKeys.StepAt(-3, false, false, false, 1, 0.5f, 2, ref pause);
        Check.Near("backward too", v, -2, 1e-4);
    }
}
