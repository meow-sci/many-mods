namespace MeowSci.OutOfOptions.Contracts;

/// <summary>
/// For simulations that need short steps for a while. The player's chosen time compression stays as it is; the clock
/// just runs no faster than this until the hold is disposed, then returns to the chosen speed by itself.
/// </summary>
public interface IClockPace
{
    IClockHold Hold(string reason);

    /// <summary>Game seconds per real second, null when nobody holds. The lowest hold wins.</summary>
    double? Current { get; }

    /// <summary>The reason of the hold that sets <see cref="Current"/>.</summary>
    string? Reason { get; }
}
