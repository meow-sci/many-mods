using System;

namespace MeowSci.PreGame.Contracts;

/// <summary>One holder's limit on the clock's pace. Disposing it lets the clock go.</summary>
public interface IClockHold : IDisposable
{
    /// <summary>Game seconds per real second, more than zero; infinity: no hold for now.</summary>
    double MaximumPace { get; set; }
}
