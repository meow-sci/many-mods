using System.Diagnostics;
using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Rendering;
using Purr2D2.Runtime;
using Purr2D2.Slicing;

namespace Purr2D2.Cutting;

internal readonly record struct SliceAttempt(bool Success, string Message);

/// <summary>Copy on the settled game thread, compute once on a worker, stage native assets,
/// then commit only after the runtime authorizes the accepted trigger.</summary>
internal sealed class ArbitrarySlicer : IDisposable
{
    internal bool NeedsCapture => _capture is { Done: false };
    internal bool Active => _capture != null;
    /// <summary>When the player asked for this cut (Stopwatch ticks), if that was before Begin.</summary>
    internal long RequestedAt { get; set; }
    private SliceTimeline? _timeline;
    internal Action<Part, double3, double3, double>? CutSparks;
    private SliceSourceCapture? _capture;
    private BackgroundSliceWork<SlicePlan, LoadedSlice>? _work, _retiredWork;
    private RuntimeFragmentAssets.UploadJob? _upload, _retiredUpload;
    private LoadedSlice? _loaded;
    internal IsolatedSliceSource? Isolation { get; private set; }
    private long _workerStarted;
    private double _workerMs, _maxMainMs, _commitMs, _isolationMs;
    private string _isolationPhases = "";
    private long _handoff, _isolatedAtHandoff = -1;
    private string _slowestStep = "none", _commitPhases = "";
    private double _slowestStepMs;
    internal SlicePlan? Plan => _work?.Plan;
    internal IReadOnlyList<Part> CreatedParts { get; private set; } = Array.Empty<Part>();
    internal bool Ready => _upload is { Done: true, Error: null } && SliceJitWarmup.Completed;
    internal string? Error { get; private set; }
    internal bool Busy => _retiredWork is { Finished: false } || _retiredUpload is { Done: false };
    internal bool HasRetired => _retiredWork != null || _retiredUpload != null;
    internal string Diagnostics => !DebugTimings.Enabled ? "Debug timing collection is off." : $"Background preparation: {_workerMs:F1} ms; largest preparation update: {_maxMainMs:F2} ms"
        + $"; slowest preparation unit: {_slowestStep} {_slowestStepMs:F2} ms; native commit: {_commitMs:F2} ms"
        + $"; earlier-frame isolation: {_isolationMs:F2} ms"
        + (_isolationPhases.Length == 0 ? "" : "; isolation pass [" + _isolationPhases + "]")
        + (_commitPhases.Length == 0 ? "" : "; " + _commitPhases);
    internal string Phase => Isolation != null ? "Finishing the cut..."
        : _capture is { Done: false } ? "Reading nearby part..."
        : _upload != null ? "Preparing the pieces..." : "Preparing the cut...";

    /// <param name="plane">In the coordinates of the part's vehicle assembly.</param>
    /// <param name="assisted">The player pointed at the part instead of touching it with the blade.</param>
    internal void Begin(Part part, SlicePlane plane, bool assisted = false)
    {
        if (Busy || _capture != null) throw new InvalidOperationException("The previous slice is finishing cleanup; try again shortly.");
        Error = null; _workerMs = _maxMainMs = _commitMs = _isolationMs = 0;
        CreatedParts = Array.Empty<Part>();
        _isolationPhases = ""; _isolatedAtHandoff = -1;
        _slowestStep = "none"; _slowestStepMs = 0; _commitPhases = "";
        SliceJitWarmup.Start(); // Fallback if startup was bypassed; never waits for compilation.
        _capture = new(part, plane);
        _timeline = SliceTimeline.Start(assisted ? "assisted" : "contact", part.StructuralPart.Template.Id, RequestedAt); RequestedAt = 0;
        SliceFrameDiagnostics.Arm();
    }
    internal void Advance(bool permitCapture = true, bool permitUpload = true)
    {
        // Called once by the active assisted/manual coordinator at the joined physics hook.
        // Player/simulation time can stay unchanged on pause; use hook progress.
        _handoff++;
        _timeline?.Tick();
        long started = DebugTimings.Enabled ? Stopwatch.GetTimestamp() : 0;
        try
        {
            if (_capture == null || Error != null || Ready) return;
            if (!_capture.Done)
            {
                if (permitCapture)
                {
                    using var zone = Purr2D2Profiler.Cpu(CpuRow.SliceCapture);
                    _capture.Advance();
                    if (_capture.Done && _timeline != null)
                    {
                        _timeline.Mark(SliceMark.Captured);
                        _timeline.SourceTriangles = _capture.Input!.FaceCount;
                    }
                }
                if (!_capture.Done) return;
            }
            if (_work == null && _loaded == null)
            {
                var input = _capture.Input!;
                var context = RuntimeFragmentAssets.CaptureWorkerContext();
                _workerStarted = DebugTimings.Enabled ? Stopwatch.GetTimestamp() : 0;
                var timeline = _timeline;
                _work = new((cancel, publish) =>
                {
                    var calculated = SliceGeometryWork.Calculate(input, cancel, publish);
                    timeline?.Mark(SliceMark.Calculated);
                    try { return RuntimeFragmentAssets.LoadDetached(calculated, context.Directory, context.Mod, cancel); }
                    finally { timeline?.Mark(SliceMark.Loaded); }
                });
                return;
            }
            if (_loaded == null)
            {
                if (!permitUpload) return;
                if (!_work!.TryTake(out var result, out var error)) return;
                if (_workerStarted != 0 && DebugTimings.Enabled)
                    _workerMs = Stopwatch.GetElapsedTime(_workerStarted).TotalMilliseconds;
                if (error != null) { Error = error; return; }
                _loaded = result!; _upload = new(result!);
            }
            if (!permitUpload) return;
            if (_timeline is { Fragments: 0 } uploading) Describe(uploading, _loaded!.Data);
            using (Purr2D2Profiler.Cpu(CpuRow.SliceUpload)) _upload!.Advance();
            if (_upload.Done && _timeline is { } prepared)
            {
                prepared.UploadSteps = _upload.Steps;
                if (_upload.Error == null) prepared.Mark(SliceMark.Prepared);
            }
            if (DebugTimings.Enabled)
            { _slowestStep = _upload.SlowestStep; _slowestStepMs = _upload.SlowestStepMs; }
            if (_upload.Error != null) Error = _upload.Error;
        }
        catch (Exception error) { Error = error.Message; }
        finally
        {
            if (started != 0 && DebugTimings.Enabled)
                _maxMainMs = Math.Max(_maxMainMs, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    internal SliceAttempt Commit(Part part, double now)
    {
        if (!Ready || _loaded == null || _capture == null) return new(false, "Slice preparation is not ready.");
        using var zone = Purr2D2Profiler.Cpu(CpuRow.SliceCommit);
        SliceFrameDiagnostics.BeginOperation("swap", part.StructuralPart.Template.Id,
            part.Tree?.Count ?? 0, Isolation?.Parts.Length ?? -1, boundaryConnections: 0);
        long started = DebugTimings.Enabled ? Stopwatch.GetTimestamp() : 0;
        var timings = SliceCommitTimings.Start();
        try
        {
            if (Isolation == null) return new(false, "The source must be isolated on an earlier frame.");
            if (_handoff <= _isolatedAtHandoff) return new(false, "The fragment swap must wait for the next simulation handoff.");
            if (!_capture.IsCurrent(part, Isolation)) return new(false, "The isolated source geometry changed before the swap. Try again.");
            var plane = _loaded.Data.Plane;
            bool replaced = NativeSlicePhysics.TryReplace(Isolation, _upload!.Fragments,
                new(plane.Normal.X, plane.Normal.Y, plane.Normal.Z), out var created, out var reason, timings);
            timings.Stop();
            if (!replaced) return new(false, reason);
            _timeline?.Mark(SliceMark.Committed); _timeline?.Finish("cut");
            CreatedParts = created.Select(v => v.Parts.Root.StructuralPart).ToArray();
            for (int i = 0; i < created.Count; i++)
            {
                try { RuntimeFragmentAssets.MarkHot(_upload.Fragments[i].Asset, now); }
                catch (Exception effect) { Console.WriteLine("[purr2d2] Slice completed; resource refresh: " + effect.Message); }
                foreach (var spark in _loaded.Fragments[i].Data.Sparks)
                    try { CutSparks?.Invoke(created[i].Parts.Root, spark.Point, spark.Normal, now); }
                    catch (Exception effect) { Console.WriteLine("[purr2d2] Slice completed; spark effect: " + effect.Message); }
            }
            return new(true, reason + " Cut faces are cooling.");
        }
        catch (Exception error) { return new(false, "Slice commit failed: " + error.Message); }
        finally
        {
            timings.Stop();
            if (started != 0 && DebugTimings.Enabled)
            {
                _commitMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                _commitPhases = timings.ToString();
                Console.WriteLine("[purr2d2] " + Diagnostics);
            }
        }
    }
    internal SliceAttempt Isolate(Part part)
    {
        if (!Ready || _loaded == null || _capture == null || Isolation != null)
            return new(false, "Slice preparation is not ready for native isolation.");
        using var zone = Purr2D2Profiler.Cpu(CpuRow.SliceCommit);
        SliceFrameDiagnostics.BeginOperation("isolation", part.StructuralPart.Template.Id, part.Tree?.Count ?? 0);
        var timings = SliceCommitTimings.Start();
        long started = DebugTimings.Enabled ? Stopwatch.GetTimestamp() : 0;
        try
        {
            if (!_capture.IsCurrent(part)) return new(false, "The source geometry changed during preparation. Try again.");
            bool success = NativeSlicePhysics.TryIsolate(part, _capture.Frame, _upload!.Fragments, out var isolated, out string reason, timings);
            Isolation = isolated;
            if (isolated != null) { _isolatedAtHandoff = _handoff; _timeline?.Mark(SliceMark.Isolated); }
            if (success && !_capture.IsCurrent(part, isolated))
                return new(false, "Native isolation changed the captured geometry; the separated source is retained.");
            return new(success, reason);
        }
        catch (Exception error) { return new(false, "Slice isolation failed; any completed native separations remain: " + error.Message); }
        finally
        {
            timings.Stop();
            if (started != 0 && DebugTimings.Enabled)
            {
                _isolationMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                _isolationPhases = timings.ToString();
            }
        }
    }
    internal void Cancel()
    {
        _timeline?.Finish(Error != null ? "failed: " + Error : "cancelled"); _timeline = null;
        SliceFrameDiagnostics.Disarm(); // Already captured frame windows still finish.
        _capture?.Dispose(); _capture = null;
        if (_work != null) { _work.Cancel(); _retiredWork = _work; _work = null; }
        // Finish already-started asset registration without spawning anything. This avoids
        // corrupt partial IDs and lets a later cut reuse the prepared assets after cancellation.
        if (_upload != null) { _upload.Cancel(); _retiredUpload = _upload; _upload = null; }
        _loaded = null;
        Isolation?.Dispose(); Isolation = null;
    }
    internal void PumpRetired(bool permitUpload = true)
    {
        if (_retiredWork is { Finished: true }) { _retiredWork.TryTake(out _, out _); _retiredWork = null; }
        if (_retiredUpload == null || !permitUpload) return;
        _retiredUpload.Advance();
        if (_retiredUpload.Done) { _retiredUpload.Dispose(); _retiredUpload = null; }
    }
    public void Dispose()
    {
        Cancel(); // Never join a CPU task, including at shutdown.
        _retiredUpload?.Dispose(); _retiredUpload = null; // GPU teardown is allowed to wait at shutdown.
    }
    private static void Describe(SliceTimeline timeline, CpuSlice slice)
    {
        timeline.Mark(SliceMark.UploadStarted);
        long bytes = 0;
        foreach (var fragment in slice.Fragments)
            foreach (var upload in fragment.Uploads) bytes += upload.Bytes.LongLength;
        timeline.UploadBytes = bytes;
        timeline.Fragments = slice.Fragments.Length;
    }
}
