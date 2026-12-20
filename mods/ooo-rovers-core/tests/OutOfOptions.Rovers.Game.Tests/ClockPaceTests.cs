namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The clock's pace: only holds limit it, the lowest wins, and letting go restores the next.</summary>
internal static class ClockPaceTests
{
    public static readonly (string, Action)[] All =
    [
        (nameof(ClockPaceTests.Lowest_pace_wins_and_disposing_restores_the_next), ClockPaceTests.Lowest_pace_wins_and_disposing_restores_the_next),
        (nameof(ClockPaceTests.No_hold_means_no_limit), ClockPaceTests.No_hold_means_no_limit),
        (nameof(ClockPaceTests.Infinite_pace_is_no_hold), ClockPaceTests.Infinite_pace_is_no_hold),
        (nameof(ClockPaceTests.Tiny_pace_is_raised_to_the_floor_and_zero_is_refused), ClockPaceTests.Tiny_pace_is_raised_to_the_floor_and_zero_is_refused),
    ];

    public static void Lowest_pace_wins_and_disposing_restores_the_next()
    {
        var pace = new ClockPace();
        var cruise = pace.Hold("cruise");
        cruise.MaximumPace = 50;
        var keys = pace.Hold("drive keys");
        keys.MaximumPace = 10;

        Check.Equal<double?>(10, pace.Current, "pace with both holds");
        Check.Equal("drive keys", pace.Reason, "reason");
        Check.Equal(0.5, pace.LimitStep(0.05), "longest step in 0.05 s at 10x");

        keys.Dispose();
        Check.Equal<double?>(50, pace.Current, "pace after the lower hold is gone");
        Check.Equal("cruise", pace.Reason, "reason after");
        keys.Dispose();
        keys.MaximumPace = 1;
        Check.Equal<double?>(50, pace.Current, "a disposed hold changes nothing");

        cruise.Dispose();
        Check.Equal<double?>(null, pace.Current, "pace after both are gone");
        Check.Equal(double.PositiveInfinity, pace.LimitStep(0.05), "no limit after both are gone");
    }

    public static void No_hold_means_no_limit()
    {
        var pace = new ClockPace();
        Check.Equal<double?>(null, pace.Current, "pace");
        Check.Equal<string?>(null, pace.Reason, "reason");
        Check.Equal(double.PositiveInfinity, pace.LimitStep(1.0 / 60), "longest step");
    }

    public static void Infinite_pace_is_no_hold()
    {
        var pace = new ClockPace();
        using var hold = pace.Hold("standing rover");
        Check.Equal(double.PositiveInfinity, hold.MaximumPace, "a new hold holds nothing yet");
        Check.Equal<double?>(null, pace.Current, "pace");
        Check.Equal<string?>(null, pace.Reason, "reason");
        Check.Equal(double.PositiveInfinity, pace.LimitStep(1.0 / 60), "longest step");
        hold.MaximumPace = 20;
        Check.Equal<double?>(20, pace.Current, "pace once it holds");
        hold.MaximumPace = double.PositiveInfinity;
        Check.Equal<double?>(null, pace.Current, "pace once it lets go again");
    }

    public static void Tiny_pace_is_raised_to_the_floor_and_zero_is_refused()
    {
        var pace = new ClockPace();
        using var hold = pace.Hold("tiny");
        hold.MaximumPace = 0.001;
        Check.Equal<double?>(ClockPace.MinimumPace, pace.Current, "a pace below the floor");
        Check.Equal(0.1, ClockPace.MinimumPace, "the documented floor");
        foreach (double bad in new[] { 0.0, -1.0, double.NaN })
        {
            bool refused = false;
            try { hold.MaximumPace = bad; }
            catch (System.ArgumentOutOfRangeException) { refused = true; }
            Check.True(refused, $"a pace of {bad} is refused");
        }
        Check.Equal<double?>(ClockPace.MinimumPace, pace.Current, "a refused pace changes nothing");
    }
}
