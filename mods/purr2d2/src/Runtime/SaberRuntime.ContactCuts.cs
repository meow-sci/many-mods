using System.Diagnostics;
using Brutal.Numerics;
using KSA;
using Purr2D2.Cutting;
using Purr2D2.Force;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Runtime;

// The cuts being worked on. Several run at once, also in one vessel: each has its own worker and remembers where its
// part was, so separating one part does not disturb the others. They share what the game thread may spend per frame,
// oldest first. A clicked tree or rock goes through here too; a clicked part follows the swing that is shown for it.
internal sealed partial class SaberRuntime
{
    private sealed class ContactCut
    {
        internal ArbitrarySlicer? Vessel;
        internal ClutterSlicer? Ground;
        /// <summary>What is being cut; nothing else may cut it meanwhile.</summary>
        internal required object Thing;
        internal Part? Part;
        internal double3 PointLocal;
        internal ulong Stroke;
        internal bool WantsNative => Vessel?.Ready ?? Ground!.WantsCommit;
        internal bool Separated => Vessel?.Isolation != null;
    }

    /// <summary>Workers, leaving two processors for the game.</summary>
    internal static readonly int MaximumCuts = Math.Clamp(Environment.ProcessorCount - 2, 1, 4);
    // Per frame. The oldest cut always gets its turn; another one only while time is left.
    private const double CopyMs = 2, UploadMs = 2, NativeMs = 4;

    private readonly List<ContactCut> _cuts = [];
    private readonly List<ArbitrarySlicer> _vesselCutters = [];
    private readonly List<ClutterSlicer> _groundCutters = [];

    /// <summary>Starts a cut; gives the reason when the part cannot be cut.</summary>
    private string? BeginVesselCut(Part struck, double3 pointLocal, SlicePlane plane, ulong stroke, long found)
    {
        var cutter = _vesselCutters.Find(c => !c.Active && !c.HasRetired);
        if (cutter == null) _vesselCutters.Add(cutter = new() { CutSparks = _renderer.AddCutSparks });
        cutter.RequestedAt = found;
        try { cutter.Begin(struck, plane); }
        catch (Exception error) { cutter.Cancel(); return error.Message; }
        _cuts.Add(new() { Vessel = cutter, Thing = struck.StructuralPart, Part = struck, PointLocal = pointLocal, Stroke = stroke });
        ShowCutStatus("Cutting " + struck.StructuralPart.DisplayName + "...");
        return null;
    }

    private bool BeginGroundCut(ClutterForceTarget target, double3 point, double3 blade, double3 motion, ulong stroke, long found = 0)
    {
        var cutter = _groundCutters.Find(c => !c.Active && !c.HasRetired);
        if (cutter == null) _groundCutters.Add(cutter = new() { CutSparks = _renderer.AddCutSparks, TreeFire = _renderer.AddTreeCutFire });
        cutter.RequestedAt = found;
        cutter.FragmentCreated = part => _vesselProvenance.Mark(part.StructuralPart, stroke);
        if (!cutter.Begin(_owner!, target, point, blade, motion)) return false;
        _cuts.Add(new() { Ground = cutter, Thing = target.StableKey, Stroke = stroke });
        ShowCutStatus("Cutting " + target.DisplayName + "...");
        return true;
    }

    private void ShowCutStatus(string text) { _sliceStatus = text; _sliceMessageUntil = _playerTime + 5; }

    // What was touched is cut to the end, whatever the saber does in the meantime.
    private void AdvanceCuts(bool simulationAdvancing)
    {
        double copy = CopyMs, upload = UploadMs, native = NativeMs;
        PumpRetiredCuts(ref upload);
        for (int i = 0; i < _cuts.Count; i++)
        {
            var cut = _cuts[i];
            bool copying = cut.Vessel?.NeedsCapture ?? cut.Ground!.NeedsCapture;
            long started = Stopwatch.GetTimestamp();
            if (cut.Vessel != null) cut.Vessel.Advance(copy > 0, upload > 0);
            else cut.Ground!.Update(_owner, false, _playerTime, _settings.TreeCutFireSeconds, copy > 0, upload > 0);
            double spent = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (copying) copy -= spent; else upload -= spent;
            string? ended = cut.Vessel is { Error: { } error } ? "Cannot cut " + cut.Part!.StructuralPart.DisplayName + ": " + error
                : cut.Ground is { Active: false } ground ? ground.Status : null;
            if (ended != null) EndCut(i--, ended);
        }
        if (!simulationAdvancing) return;
        // Pieces of parts that are already separated first. Separating and swapping one part take two physics steps.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < _cuts.Count && native > 0; i++)
            {
                var cut = _cuts[i];
                if (!cut.WantsNative || cut.Separated != (pass == 0)) continue;
                long started = Stopwatch.GetTimestamp();
                if (CutNatively(cut) is { } ended) EndCut(i--, ended);
                native -= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
    }

    private string? CutNatively(ContactCut cut)
    {
        if (cut.Ground is { } ground)
        {
            ground.Update(_owner, true, _playerTime, _settings.TreeCutFireSeconds, false, false);
            return ground.Active ? null : ground.Status;
        }
        var cutter = cut.Vessel!; string name = cut.Part!.StructuralPart.DisplayName;
        if (cutter.Isolation == null)
        {
            var separated = cutter.Isolate(cut.Part);
            return separated.Success ? null : "Cannot cut " + name + ": " + separated.Message;
        }
        var done = cutter.Commit(cut.Part, _playerTime);
        foreach (var part in cutter.CreatedParts) _vesselProvenance.Mark(part, cut.Stroke);
        if (done.Success) _targeting.CountSlicedPart();
        return (done.Success ? "Cut " + name + ": " : "Cannot cut " + name + ": ") + done.Message;
    }

    private void EndCut(int index, string status)
    {
        var cut = _cuts[index];
        _cuts.RemoveAt(index);
        cut.Vessel?.Cancel(); cut.Ground?.Cancel();
        if (status.Length != 0) ShowCutStatus(status);
    }

    private void CancelCuts() { while (_cuts.Count != 0) EndCut(_cuts.Count - 1, ""); }

    private void PumpRetiredCuts()
    {
        double upload = UploadMs;
        PumpRetiredCuts(ref upload);
    }

    private void PumpRetiredCuts(ref double upload)
    {
        foreach (var cutter in _vesselCutters)
        {
            if (!cutter.HasRetired) continue;
            long started = Stopwatch.GetTimestamp();
            cutter.PumpRetired(upload > 0);
            upload -= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        foreach (var cutter in _groundCutters)
        {
            if (!cutter.HasRetired) continue;
            long started = Stopwatch.GetTimestamp();
            cutter.PumpRetired(upload > 0);
            upload -= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }

    private void DisposeCuts()
    {
        CancelCuts();
        foreach (var cutter in _vesselCutters) cutter.Dispose();
        foreach (var cutter in _groundCutters) cutter.Dispose();
        _vesselCutters.Clear(); _groundCutters.Clear();
    }
}
