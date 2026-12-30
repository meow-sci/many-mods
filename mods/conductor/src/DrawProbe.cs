using System.Diagnostics;
using System.Text.Json;

namespace MeowSci.Conductor;

// The bridge opts into a short sample. Never include JSON serialization or other mods in a frame.
internal static class DrawProbe
{
    private static int _remaining, _frames;
    private static long _ticks, _bytes, _maxBytes;
    internal static bool Sampling => _remaining > 0;

    [AgentCommand("conductor.profile", Summary = "Start a draw sample or read its results.", Params = ["frames:int"])]
    internal static string Profile(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        if (args.RootElement.TryGetProperty("frames", out var n))
        {
            _remaining = Math.Clamp(n.GetInt32(), 0, 1800);
            _frames = 0;
            _ticks = _bytes = _maxBytes = 0;
        }
        return JsonSerializer.Serialize(new { frames = _frames, remaining = _remaining, bytes = _bytes,
            maxBytes = _maxBytes, meanUs = _ticks * 1e6 / Stopwatch.Frequency / Math.Max(1,_frames) });
    }

    internal readonly struct Sample : IDisposable
    {
        private readonly long _start, _allocated;
        public Sample()
        {
            _allocated = GC.GetAllocatedBytesForCurrentThread();
            _start = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            _ticks += Stopwatch.GetTimestamp() - _start;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - _allocated;
            _bytes += bytes;
            _maxBytes = Math.Max(_maxBytes, bytes);
            _frames++;
            _remaining--;
        }
    }
}
