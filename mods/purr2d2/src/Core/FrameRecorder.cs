using System.Diagnostics;
using System.Runtime;

namespace Purr2D2.Core;

internal enum FrameStep { VehicleWait, Settled, DirtyDerived, ResourceFlush, VehicleDispatch, Count }

/// <summary>One frame, from one settled update to the next. Times in stopwatch ticks, allocations in bytes.</summary>
internal struct RecordedFrame
{
    internal long Start, End, Allocated, AllocatedHere, Pause, Jit;
    internal int Collections;
    internal FrameSteps Steps;
}

[System.Runtime.CompilerServices.InlineArray((int)FrameStep.Count)]
internal struct FrameSteps { private long _ticks; }

/// <summary>
/// The length of every frame and what was in it, for measuring hitches with the harness. Off unless a command started it,
/// and then it allocates nothing: the frames go into an array made at the start. Main thread only.
/// </summary>
internal static class FrameRecorder
{
    private const int Capacity = 16384;
    private static RecordedFrame[] _frames = [];
    private static RecordedFrame _before;
    private static FrameSteps _steps;
    private static int _count;
    private static bool _running;

    internal static bool Running => _running;

    internal static void Start() { _frames = new RecordedFrame[Capacity]; _count = 0; _before = default; _steps = default; _running = true; }

    internal static ReadOnlySpan<RecordedFrame> Stop() { _running = false; return _frames.AsSpan(0, _count); }

    internal static void Clear() { _running = false; _frames = []; _count = 0; }

    /// <summary>Zero when nothing is recorded.</summary>
    internal static long Enter() => _running ? Stopwatch.GetTimestamp() : 0;

    internal static void Leave(FrameStep step, long entered)
    { if (entered != 0) _steps[(int)step] += Stopwatch.GetTimestamp() - entered; }

    /// <summary>At the same place in every frame.</summary>
    internal static void NextFrame()
    {
        if (!_running) return;
        var now = new RecordedFrame
        {
            Start = Stopwatch.GetTimestamp(), Allocated = GC.GetTotalAllocatedBytes(false),
            AllocatedHere = GC.GetAllocatedBytesForCurrentThread(), Pause = GC.GetTotalPauseDuration().Ticks,
            Jit = JitInfo.GetCompilationTime(currentThread: true).Ticks, Collections = GC.CollectionCount(0),
        };
        if (_before.Start != 0)
        {
            if (_count == _frames.Length) { _running = false; return; }
            _frames[_count++] = new()
            {
                Start = _before.Start, End = now.Start, Allocated = now.Allocated - _before.Allocated,
                AllocatedHere = now.AllocatedHere - _before.AllocatedHere, Pause = now.Pause - _before.Pause,
                Jit = now.Jit - _before.Jit, Collections = now.Collections - _before.Collections, Steps = _steps,
            };
        }
        _before = now; _steps = default;
    }
}
