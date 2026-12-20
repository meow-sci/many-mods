namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>Assertions that say what was measured, so a failure reads as a result.</summary>
internal static class Check
{
    public static void True(bool condition, string what)
    {
        if (!condition) throw new CheckFailed(what);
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
        if (!(value < limit)) throw new CheckFailed($"{what} = {value:G5}, expected below {limit:G5}", value);
    }

    public static void Above(string what, double value, double limit)
    {
        if (!(value > limit)) throw new CheckFailed($"{what} = {value:G5}, expected above {limit:G5}");
    }
}

/// <param name="value">The value that was over its limit, when the check compares one; a known fault is held to it.</param>
internal sealed class CheckFailed(string message, double value = double.PositiveInfinity) : Exception(message)
{
    public double Value => value;
}
