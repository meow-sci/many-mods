using System;

namespace MeowSci.OutOfOptions.Contracts;

/// <summary>One holder's limit on the clock's pace. Disposing it lets the clock go.</summary>
public interface IClockHold : IDisposable
{
    /// <summary>
    /// Game seconds per real second, more than zero (zero, negative or NaN throw); below 0.1 it is raised to 0.1, so no
    /// system can freeze the clock. Infinity: no hold for now.
    /// </summary>
    double MaximumPace { get; set; }
}
