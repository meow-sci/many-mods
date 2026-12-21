using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>Small allocation-free rolling window of timings for the harness. Multiple callbacks in one
/// game frame are summed. Percentiles only allocate when the harness asks for the state.</summary>
internal sealed class TrenchTimings
{
    private readonly double[] _milliseconds = new double[512];
    private int _next, _count;
    private ulong _frame;

    internal void Add(ulong frame, double milliseconds)
    {
        if (_count != 0 && frame == _frame)
        {
            _milliseconds[(_next + _milliseconds.Length - 1) % _milliseconds.Length] += milliseconds;
            return;
        }
        _milliseconds[_next] = milliseconds;
        _next = (_next + 1) % _milliseconds.Length;
        _count = Math.Min(_count + 1, _milliseconds.Length);
        _frame = frame;
    }

    internal (double Median, double P95, int Frames) Read()
    {
        if (_count == 0) return default;
        var sorted = new double[_count];
        Array.Copy(_milliseconds, sorted, _count);
        Array.Sort(sorted);
        return (sorted[(_count - 1) / 2], sorted[(int)Math.Ceiling(_count * .95) - 1], _count);
    }
}
