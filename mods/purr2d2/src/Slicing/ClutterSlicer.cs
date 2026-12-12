using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Force;
using Purr2D2.Rendering;
using Purr2D2.Runtime;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Slicing;

/// <summary>One tree or rock from the first touch to its two pieces, using the shared durable mesh arena and its existing retirement discipline.</summary>
internal sealed class ClutterSlicer : IDisposable
{
    private ClutterSliceSourceCapture? _capture;
    private BackgroundSliceWork<SlicePlan, LoadedSlice>? _work, _retiredWork;
    private RuntimeFragmentAssets.UploadJob? _upload, _retiredUpload;
    private LoadedSlice? _loaded;
    private ClutterSliceDescription? _source;
    private KittenEva? _owner;
    private string? _failure;
    private double3 _motion;
    private SliceTimeline? _timeline;
    /// <summary>When it was touched (Stopwatch ticks), if that was before Begin.</summary>
    internal long RequestedAt { get; set; }
    internal bool Active => _source != null;
    internal bool HasRetired => _retiredWork != null || _retiredUpload != null;
    internal bool NeedsCapture => _source != null && _capture is { Done: false };
    /// <summary>Everything is ready: the next step changes the world.</summary>
    internal bool WantsCommit => _source != null && (_failure != null || _upload is { Done: true });
    internal Action<Part, double3, double3, double>? CutSparks;
    internal Action<Part, double3, double3, double, double>? TreeFire;
    internal Action<Part>? FragmentCreated;
    internal string Status { get; private set; } = "";

    internal bool Begin(KittenEva owner, ClutterForceTarget target, double3 contactCci, double3 bladeCci, double3 motionCci)
    {
        if (Active || HasRetired || !target.IsLocalTo(owner) || !ClutterForceNative.TryDescribeSlice(target, out var source)
            || !ClutterForceNative.TrySliceFrame(source!, out var frame))
            return false;
        var inverse = frame.Object2Cci.Inverse();
        var point = (contactCci - frame.PositionCci).Transform(inverse);
        var blade = Point(bladeCci.Transform(inverse)); var motion = Point(motionCci.Transform(inverse));
        _source = source; _owner = owner; _motion = motionCci;
        _capture = new(source!, CutPlane.Through(Point(point), blade, motion)); Status = "Preparing ground-object cut...";
        _timeline = SliceTimeline.Start(source!.Tree ? "tree" : "rock", source.Tree ? "Tree" : "Rock", RequestedAt);
        return true;
    }

    internal void Update(KittenEva? owner, bool permitCommit, double now, double fireSeconds,
        bool permitCapture = true, bool permitUpload = true)
    {
        PumpRetired(permitUpload);
        if (_source == null) return;
        _timeline?.Tick();
        if (!ReferenceEquals(owner, _owner) || owner == null || !_source.Target.IsLocalTo(owner) || !_source.Target.IsValid)
        { Status = "Ground-object cut cancelled: its owner or scene changed."; Cancel(); return; }
        if (ClutterForceHold.IsHeld(_source.Target))
        { Status = "Ground-object cut cancelled: the object is held by Furce."; Cancel(); return; }
        bool committed = false;
        try
        {
            if (_failure != null) { Fallback(_failure, permitCommit); return; }
            if (!_capture!.Done)
            {
                if (permitCapture)
                {
                    using var zone = Purr2D2Profiler.Cpu(CpuRow.SliceCapture);
                    _capture.Advance();
                    if (_capture.Done) _timeline?.Mark(SliceMark.Captured);
                }
                if (!_capture.Done) return;
            }
            if (_work == null)
            {
                var input = _capture.Input!;
                var context = RuntimeFragmentAssets.CaptureWorkerContext();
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
                if (!_work!.TryTake(out var loaded, out var error)) return;
                if (error != null) { Fallback(error, permitCommit); return; }
                _loaded = loaded!; _upload = new(loaded!);
            }
            Status = "Preparing ground fragments...";
            if (!permitUpload && !_upload!.Done) return;
            if (_timeline is { Fragments: 0 } uploading)
            {
                uploading.Mark(SliceMark.UploadStarted);
                uploading.Fragments = _loaded!.Fragments.Length;
                uploading.UploadBytes = _loaded.Data.Fragments.Sum(f => f.Uploads.Sum(u => u.Bytes.LongLength));
            }
            using (Purr2D2Profiler.Cpu(CpuRow.SliceUpload)) _upload!.Advance();
            if (_upload.Done && _timeline is { } prepared)
            {
                prepared.UploadSteps = _upload.Steps;
                if (_upload.Error == null) prepared.Mark(SliceMark.Prepared);
            }
            if (_upload.Error != null) { Fallback(_upload.Error, permitCommit); return; }
            if (!_upload.Done || !permitCommit) return;
            bool replaced; IReadOnlyList<Vehicle> created; string reason;
            using (Purr2D2Profiler.Cpu(CpuRow.SliceCommit))
                replaced = NativeSlicePhysics.TryReplaceClutter(owner, _source, _upload.Fragments, _loaded!.Data.Plane, out created, out reason);
            if (!replaced) { Fallback(reason, permitCommit); return; }
            committed = true;
            _timeline?.Mark(SliceMark.Committed); _timeline?.Finish("cut");
            Status = (_source.Tree ? "Tree" : "Rock") + " cut into " + created.Count + " separating fragments. " + reason;
            for (int i = 0; i < created.Count; i++)
            {
                try { FragmentCreated?.Invoke(created[i].Parts.Root); }
                catch (Exception effect) { Console.WriteLine("[purr2d2] Ground cut provenance: " + effect.Message); }
                // The original is gone and the replacement vehicles own these
                // fragments. Optional bookkeeping/effects cannot undo that cut
                // or send the removed original through whole-object fallback.
                try { RuntimeFragmentAssets.MarkHot(_upload.Fragments[i].Asset, now); }
                catch (Exception effect) { Console.WriteLine("[purr2d2] Ground cut resource refresh: " + effect.Message); }
                // Both ends are attached to their own moving fragments. Bound each
                // fragment to four fire anchors even on dense cap triangulations.
                var sparks = _loaded.Fragments[i].Data.Sparks;
                for (int s = 0; s < Math.Min(4, sparks.Length); s++)
                {
                    try { CutSparks?.Invoke(created[i].Parts.Root, sparks[s].Point, sparks[s].Normal, now); }
                    catch (Exception effect) { Console.WriteLine("[purr2d2] Ground cut effect: " + effect.Message); }
                    try
                    { if (_source.Tree && fireSeconds > 0) TreeFire?.Invoke(created[i].Parts.Root, sparks[s].Point, sparks[s].Normal, now, fireSeconds); }
                    catch (Exception effect) { Console.WriteLine("[purr2d2] Ground cut fire: " + effect.Message); }
                }
            }
            Cancel();
        }
        catch (Exception error)
        {
            if (!committed) { Fallback(error.Message, permitCommit); return; }
            Console.WriteLine("[purr2d2] Ground cut completed; finalization reported: " + error.Message);
            Cancel();
        }
    }

    private void Fallback(string reason, bool permitCommit)
    {
        if (_source != null && ClutterForceHold.IsHeld(_source.Target))
        { Status = "Ground-object cut cancelled: the object is held by Furce."; Cancel(); return; }
        // Pause can still drain CPU/GPU preparation, but cannot wake/change native bodies.
        if (!permitCommit) { Status = "Waiting to finish the ground-object interaction..."; _failure = reason; return; }
        Console.WriteLine("[purr2d2] Ground mesh cut unavailable; trying native displacement: " + reason);
        _timeline?.Finish("displaced: " + reason);
        try
        {
            if (_source == null) return;
            bool displaced = ClutterForceNative.ToppleClutter(_source, _motion, out string fallback);
            Status = displaced ? fallback : "Ground-object displacement failed: " + fallback;
        }
        catch (Exception error) { Status = "Ground-object displacement failed: " + error.Message; }
        Cancel();
    }

    internal void Cancel()
    {
        _timeline?.Finish("cancelled"); _timeline = null;
        _capture?.Dispose(); _capture = null;
        if (_work != null) { _work.Cancel(); _retiredWork = _work; _work = null; }
        if (_upload != null) { _upload.Cancel(); _retiredUpload = _upload; _upload = null; }
        _source = null; _owner = null; _loaded = null; _failure = null;
    }
    internal void PumpRetired(bool permitUpload = true)
    {
        if (_retiredWork is { Finished: true }) { _retiredWork.TryTake(out _, out _); _retiredWork = null; }
        if (_retiredUpload == null || !permitUpload) return;
        _retiredUpload.Advance();
        if (_retiredUpload.Done) { _retiredUpload.Dispose(); _retiredUpload = null; }
    }
    public void Dispose() { Cancel(); _retiredUpload?.Dispose(); _retiredUpload = null; }
    private static CutPoint Point(double3 value) => new(value.X, value.Y, value.Z);
}
