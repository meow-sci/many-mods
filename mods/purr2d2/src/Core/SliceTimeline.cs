using System.Diagnostics;

namespace Purr2D2.Core;

/// <summary>Moments of one slice, in the order they happen.</summary>
internal enum SliceMark
{
    /// <summary>The request was accepted (a click, or a blade contact that entered the queue).</summary>
    Requested,
    /// <summary>Copying the source geometry started.</summary>
    Begun,
    /// <summary>The source geometry is copied; the worker can start.</summary>
    Captured,
    /// <summary>Worker: the cut meshes are calculated.</summary>
    Calculated,
    /// <summary>Worker: the fragments are loaded as detached game meshes.</summary>
    Loaded,
    /// <summary>The main thread started registering and uploading the fragments.</summary>
    UploadStarted,
    /// <summary>Every fragment is registered, uploaded and natively prepared.</summary>
    Prepared,
    /// <summary>The source part was split off its vessel.</summary>
    Isolated,
    /// <summary>The fragments replaced the source: the moment the player sees the cut.</summary>
    Committed,
    Count,
}

/// <summary>
/// When each step of one slice happened: one timestamp per step, always recorded (a slice writes about ten numbers),
/// so a slow cut can be explained without turning on timing collection beforehand. Worker steps are written by the
/// worker; everything else by the settled thread.
/// </summary>
internal sealed class SliceTimeline
{
    private const int Capacity = 32;
    private static readonly SliceTimeline?[] Recent = new SliceTimeline?[Capacity];
    private static int _next;

    private readonly long[] _stamps = new long[(int)SliceMark.Count];
    private readonly int[] _frames = new int[(int)SliceMark.Count];
    private int _frame;

    internal string Target { get; }
    internal string Kind { get; }
    internal string Outcome { get; private set; } = "running";
    internal int SourceTriangles { get; set; }
    internal int Fragments { get; set; }
    /// <summary>Main-thread upload and preparation time per kind of step; set once they all ran.</summary>
    internal IReadOnlyDictionary<string, (int Count, double TotalMs, double MaximumMs)>? UploadSteps { get; set; }
    internal long UploadBytes { get; set; }

    private SliceTimeline(string kind, string target) { Kind = kind; Target = target; }

    /// <summary>Starts a record and keeps it among the last <see cref="Capacity"/>. Settled thread only.</summary>
    internal static SliceTimeline Start(string kind, string target, long requested = 0)
    {
        var timeline = new SliceTimeline(kind, target);
        timeline._stamps[(int)SliceMark.Requested] = requested != 0 ? requested : Stopwatch.GetTimestamp();
        timeline.Mark(SliceMark.Begun);
        Recent[_next] = timeline;
        _next = (_next + 1) % Capacity;
        return timeline;
    }

    /// <summary>One settled update passed while the slice was running.</summary>
    internal void Tick() => Interlocked.Increment(ref _frame);

    /// <summary>Records the first time a step is reached; later calls keep the first.</summary>
    internal void Mark(SliceMark mark)
    {
        int i = (int)mark;
        if (Interlocked.CompareExchange(ref _stamps[i], Stopwatch.GetTimestamp(), 0) == 0)
            Volatile.Write(ref _frames[i], Volatile.Read(ref _frame));
    }

    internal void Finish(string outcome) { if (Outcome == "running") Outcome = outcome; }

    /// <summary>Milliseconds from the request to a step, or NaN when it was never reached.</summary>
    internal double Ms(SliceMark mark)
    {
        long stamp = Interlocked.Read(ref _stamps[(int)mark]);
        return stamp == 0 ? double.NaN : (stamp - _stamps[(int)SliceMark.Requested]) * 1000d / Stopwatch.Frequency;
    }

    /// <summary>The steps of the kept cuts that were reached in a span of time.</summary>
    internal static IEnumerable<string> Between(long from, long to)
    {
        foreach (var timeline in Latest())
            for (int i = 0; i < (int)SliceMark.Count; i++)
                if (Interlocked.Read(ref timeline._stamps[i]) is var stamp && stamp >= from && stamp < to) yield return ((SliceMark)i).ToString();
    }

    /// <summary>Settled updates between the start of the copy and a step.</summary>
    internal int Frame(SliceMark mark) => Volatile.Read(ref _frames[(int)mark]);

    /// <summary>The kept records, newest first. Settled thread only.</summary>
    internal static IEnumerable<SliceTimeline> Latest()
    {
        for (int i = 1; i <= Capacity; i++)
            if (Recent[(_next - i + Capacity) % Capacity] is { } timeline) yield return timeline;
    }

    /// <summary>The steps of the kept cuts: how long after the request each was reached, in the middle and at worst.</summary>
    internal static string Describe()
    {
        var cuts = Latest().Where(t => t.Outcome == "cut").ToArray();
        string text = $"Last {cuts.Length} finished cuts, ms after the request (middle / worst):";
        for (var mark = SliceMark.Captured; mark < SliceMark.Count; mark++)
        {
            var times = cuts.Select(t => t.Ms(mark)).Where(double.IsFinite).Order().ToArray();
            if (times.Length != 0) text += $"\n  {mark}: {times[times.Length / 2]:F0} / {times[^1]:F0}";
        }
        foreach (var other in Latest().Where(t => t.Outcome is not ("cut" or "running")).Take(5)) text += $"\n  {other.Kind} {other.Target}: {other.Outcome}";
        return text;
    }

    internal static void Reset() { Array.Clear(Recent); _next = 0; }
}
