using System;

namespace MeowSci.Home2.Core;

/// <summary>A change of the drum's turning rate: at once, or evenly over some simulated seconds. Rates in rad/s, times in s.</summary>
internal readonly record struct SpinPlan(double From, double To, double Start, double RampSeconds)
{
    public double RateAt(double time)
        // "Not more than" also catches a NaN and a clock that a loaded save set back.
        => IsDoneAt(time) ? To : !(time > Start) ? From : From + (To - From) * ((time - Start) / RampSeconds);

    public bool IsDoneAt(double time) => !(RampSeconds > 0.0) || time >= Start + RampSeconds;
}

/// <summary>
/// The game writes numbers in saves with four decimals, a turning rate too: a drum at 2 rpm comes back at 1.99962. Rates are set
/// in hundredths of a turn a minute, ten times coarser than that rounding, so the one that was meant can be told.
/// </summary>
internal static class SavedRate
{
    private const double SavedStep = 1e-4, RpmStep = 0.01;

    /// <summary>The rate that was saved, or null: not a rounded number, or no whole hundredth of an rpm rounds to it.</summary>
    public static double? Restore(double loaded)
    {
        if (loaded == 0.0 || !IsRounded(loaded)) return null;
        double meant = DrumDims.RpmToOmega(Math.Round(DrumDims.OmegaToRpm(loaded) / RpmStep) * RpmStep);
        return Math.Abs(Math.Round(meant / SavedStep, MidpointRounding.AwayFromZero) * SavedStep - loaded) < 1e-9 ? meant : null;
    }

    public static bool IsRounded(double rate)
        => double.IsFinite(rate) && Math.Abs(Math.Round(rate / SavedStep) * SavedStep - rate) < 1e-12;
}
