namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Assertions that say what was measured, so a failure reads as a result.</summary>
internal static class Check
{
    public static void True(bool condition, string what)
    {
        if (!condition) throw new CheckFailed(what);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!Equals(expected, actual)) throw new CheckFailed($"{what}: expected {expected}, got {actual}");
    }

    public static void InRange(string what, double value, double low, double high)
    {
        if (!(value >= low && value <= high)) throw new CheckFailed($"{what} = {value:G5}, expected {low:G5} to {high:G5}");
    }

    public static void Near(string what, double value, double expected, double tolerance)
    {
        if (!(Math.Abs(value - expected) <= tolerance))
            throw new CheckFailed($"{what} = {value:G5}, expected {expected:G5} within {tolerance:G3}");
    }

    public static void Below(string what, double value, double limit)
    {
        if (!(value < limit)) throw new CheckFailed($"{what} = {value:G5}, expected below {limit:G5}");
    }

    public static void Above(string what, double value, double limit)
    {
        if (!(value > limit)) throw new CheckFailed($"{what} = {value:G5}, expected above {limit:G5}");
    }
}

internal sealed class CheckFailed(string message) : Exception(message);
