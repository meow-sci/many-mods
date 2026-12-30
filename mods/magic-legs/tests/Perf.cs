using System.Diagnostics;
using System.Text.Json;
using Brutal.ImGuiApi;
using KSA;

namespace MeowSci.MagicLegs;

// Opt-in Release instrumentation. Only main-thread scopes use KSA's thread-affine CPU profiler.
// The fixed arrays retain the first 8192 calls per scope, enough for several seconds of landings.
internal static class Perf
{
    internal enum Phase { Hud, Settings, Publish, Detect, Before, Probe, Stop, Solve, Report, Map, Rows }
    private static readonly Phase[] Phases = Enum.GetValues<Phase>();
    private static readonly ProfilerTag[] Tags = Phases.Take(3)
        .Select(p => Profiler.GetOrRegisterTag($"Magic Legs {p}")).ToArray();
    private static Capture? _active;
    private static bool _previousGpu;

    private sealed class Capture
    {
        public readonly Samples[] Counters = Phases.Select(_ => new Samples()).ToArray();
        public int Lists, Commands, Vertices, GpuIndex = Profiler.Gpu.LastCompleteFrameIndex;
        public readonly Samples GpuUi = new();
    }

    private sealed class Samples
    {
        private readonly long[] _ticks = new long[8192];
        private int _count;
        private long _bytes;

        public void Record(long ticks, long bytes)
        {
            int index = Interlocked.Increment(ref _count) - 1;
            if (index >= _ticks.Length) return;
            _ticks[index] = ticks;
            if (bytes != 0) Interlocked.Add(ref _bytes, bytes);
        }

        public object Summary()
        {
            int n = Math.Min(_ticks.Length, _count);
            var sorted = _ticks[..n];
            Array.Sort(sorted);
            double Us(double ticks) => Math.Round(ticks * 1e6 / Stopwatch.Frequency, 2);
            return new { n, bytes = _bytes, meanUs = n == 0 ? 0 : Us(sorted.Average()),
                p50 = Us(sorted.ElementAtOrDefault(n / 2)), p95 = Us(sorted.ElementAtOrDefault(n * 95 / 100)) };
        }
    }

    internal readonly struct Scope : IDisposable
    {
        private readonly Samples? _bucket;
        private readonly bool _main;
        private readonly long _start, _bytes;

        internal Scope(Phase phase)
        {
            var capture = Volatile.Read(ref _active);
            if (capture == null) return;
            _bucket = capture.Counters[(int)phase];
            _main = (int)phase < Tags.Length;
            if (_main) Profiler.MainThread.Begin(Tags[(int)phase]);
            if (phase == Phase.Hud)
            {
                var gpu = Profiler.Gpu;
                int index = gpu.LastCompleteFrameIndex;
                if (index >= 0 && index != capture.GpuIndex)
                {
                    capture.GpuIndex = index;
                    foreach (var sample in gpu.Frames[index].AsSpan())
                        if (sample.IdIndex == Profiler.GpuTag.DrawImGui.Index) capture.GpuUi.Record(sample.Ticks, 0);
                }
            }
            _bytes = GC.GetAllocatedBytesForCurrentThread();
            _start = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_bucket == null) return;
            _bucket.Record(Stopwatch.GetTimestamp() - _start, GC.GetAllocatedBytesForCurrentThread() - _bytes);
            if (_main) Profiler.MainThread.End();
        }
    }

    // The panel and its scroll child each have their own draw list.
    internal static void DrawList(ImDrawListPtr list)
    {
        if (_active is not { } capture) return;
        capture.Lists++;
        capture.Commands += list.CmdBuffer.Count;
        capture.Vertices += list.VtxBuffer.Count;
    }

    internal static void Stop()
    {
        if (Interlocked.Exchange(ref _active, null) != null) Profiler.Gpu.IsActive = _previousGpu;
    }

    [AgentCommand("legs.profile", Summary = "Start or finish a bounded performance sample.", Params = ["start:bool"])]
    internal static string Profile(string parameters)
    {
        using var input = JsonDocument.Parse(parameters);
        if (input.RootElement.TryGetProperty("start", out var start) && start.GetBoolean())
        {
            if (_active == null) _previousGpu = Profiler.Gpu.IsActive;
            Profiler.Gpu.IsActive = true;
            Volatile.Write(ref _active, new Capture());
            return "{}";
        }
        var capture = Volatile.Read(ref _active);
        if (capture == null) return "{}";
        Stop();
        return JsonSerializer.Serialize(new
        {
            phases = Phases.ToDictionary(p => p.ToString(), p => capture.Counters[(int)p].Summary()),
            capture.Lists, capture.Commands, capture.Vertices, gpuUi = capture.GpuUi.Summary()
        }, JsonSerializerOptions.Web);
    }
}
