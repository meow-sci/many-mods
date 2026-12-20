using System;
using System.Collections.Generic;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions;

/// <summary>
/// The lowest of all holds, read once a frame by <c>ClockPacer</c>. With no finite hold the clock is free: the
/// player's chosen time compression runs as the game sets it. Main thread only; no game types.
/// </summary>
public sealed class ClockPace : IClockPace
{
    /// <summary>The slowest pace a hold can ask for; lower values are raised to it so that no system can freeze the clock.</summary>
    public const double MinimumPace = 0.1;

    private readonly List<PaceHold> _holds = [];

    public double? Current => Lowest()?.MaximumPace;

    public string? Reason => Lowest()?.Reason;

    public IClockHold Hold(string reason)
    {
        var hold = new PaceHold(this, reason);
        _holds.Add(hold);
        return hold;
    }

    /// <summary>Longest game time allowed in <paramref name="realSeconds"/>, infinity when free.</summary>
    public double LimitStep(double realSeconds)
    {
        double? pace = Current;
        return pace is { } p ? realSeconds * p : double.PositiveInfinity;
    }

    private PaceHold? Lowest()
    {
        PaceHold? lowest = null;
        foreach (PaceHold hold in _holds)
            if (double.IsFinite(hold.MaximumPace) && (lowest == null || hold.MaximumPace < lowest.MaximumPace))
                lowest = hold;
        return lowest;
    }

    private sealed class PaceHold(ClockPace owner, string reason) : IClockHold
    {
        private double _pace = double.PositiveInfinity;
        private bool _disposed;

        public string Reason => reason;

        public double MaximumPace
        {
            get => _pace;
            set
            {
                // Zero would stop the clock, which no simulation may do (AGENTS.md article 7).
                if (!(value > 0)) throw new ArgumentOutOfRangeException(nameof(value), value, "a pace is more than zero");
                if (!_disposed) _pace = Math.Max(value, MinimumPace);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _pace = double.PositiveInfinity;
            owner._holds.Remove(this);
        }
    }
}
