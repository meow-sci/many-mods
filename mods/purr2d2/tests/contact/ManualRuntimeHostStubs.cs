using Brutal.Numerics;
using KSA;

namespace KSA
{
    internal sealed class PbrMaterialReference
    {
        internal PbrMaterialReference Get() => this;
    }
}

// The cutters, with a worker that is done when the check says so. Finding and cutting trees and rocks needs the game's
// physics; what is found is given by the check.
namespace Purr2D2.Cutting
{
    internal sealed class ArbitrarySlicer
    {
        internal static readonly List<ArbitrarySlicer> All = [];
        internal static int Begins, Isolations, Commits, Refusals;
        internal static string? BeginError;
        internal static List<Part>? NextCreatedParts;
        internal static void Reset() { All.Clear(); Begins = Isolations = Commits = Refusals = 0; BeginError = null; NextCreatedParts = null; }

        internal bool Active { get; private set; }
        internal bool NeedsCapture { get; private set; }
        internal bool HasRetired { get; private set; }
        internal bool Ready;
        internal string? Error;
        internal int Advances, UploadTurns;
        internal long RequestedAt { get; set; }
        internal Part? Part;
        internal SlicePlane Plane;
        internal Action<Part, double3, double3, double>? CutSparks;
        internal Purr2D2.Slicing.IsolatedSliceSource? Isolation;
        internal IReadOnlyList<Part> CreatedParts { get; private set; } = [];

        internal ArbitrarySlicer() => All.Add(this);
        internal void Begin(Part part, SlicePlane plane, bool assisted = false)
        {
            if (BeginError != null) throw new InvalidOperationException(BeginError);
            if (Refusals > 0) { Refusals--; throw new InvalidOperationException("this part cannot be cut"); }
            if (Active || HasRetired) throw new InvalidOperationException("the cutter is in use");
            Begins++; Part = part; Plane = plane; Active = NeedsCapture = true; Ready = false; Error = null;
        }
        internal void Advance(bool capture, bool upload) { Advances++; if (capture) NeedsCapture = false; if (upload) UploadTurns++; }
        internal SliceAttempt Isolate(Part part)
        {
            Isolations++;
            var source = part.StructuralPart; var old = source.Tree!.OwningVehicle; var vehicle = new Vehicle { Parent = old.Parent };
            old.Parts.Parts.Remove(source); source.Tree = vehicle.Parts; vehicle.Parts.Parts.Add(source);
            Universe.CurrentSystem!.All.Items = [..Universe.CurrentSystem.All.Items, vehicle];
            Isolation = new(source, vehicle, source.MatrixAsmb2VehicleAsmb, double4x4.Identity);
            return new(true, "isolated");
        }
        internal SliceAttempt Commit(Part part, double now)
        {
            Commits++; CreatedParts = NextCreatedParts ?? []; NextCreatedParts = null;
            return new(true, "committed");
        }
        internal void Cancel() { Active = NeedsCapture = Ready = false; Isolation = null; HasRetired = true; }
        internal void PumpRetired(bool upload) { if (upload) HasRetired = false; }
        internal void Dispose() { }
    }
}

namespace Purr2D2.Force
{
    internal enum BubbleFrame { Ccf }
    internal readonly record struct BubbleOrigin(double Time, BubbleFrame BubFrame);
    internal sealed record OwnerBubbleSnapshot(BubbleOrigin Origin);

    internal sealed class ClutterForceTarget
    {
        internal string DisplayName => "fixture tree";
        internal object StableKey => this;
    }

    internal static class ClutterForceNative
    {
        internal static OwnerBubbleSnapshot? OwnerBubble(KittenEva owner) => new(new(0, BubbleFrame.Ccf));
    }

    internal static class ClutterCoordinateExtensions
    {
        internal static doubleQuat GetCci2Ccf(this object parent, double time) => doubleQuat.Identity;
        internal static doubleQuat GetBody2Cci(this Vehicle owner) => doubleQuat.Identity;
        internal static double3 GetPositionCci(this Vehicle owner) => owner.PositionEgo;
    }
}

namespace Purr2D2.Slicing
{
    internal sealed record IsolatedSliceSource(Part Source, Vehicle Owner, double4x4 PartTransform, double4x4 SourceToIsolated);

    internal sealed class ClutterSlicer
    {
        internal static int Begins;
        internal static bool Refuses;
        internal bool Active { get; private set; }
        internal bool HasRetired => false;
        internal bool NeedsCapture => false;
        internal bool WantsCommit => Active;
        internal string Status => "cut";
        internal long RequestedAt { get; set; }
        internal Action<Part, double3, double3, double>? CutSparks;
        internal Action<Part, double3, double3, double, double>? TreeFire;
        internal Action<Part>? FragmentCreated;
        internal bool Begin(KittenEva owner, Purr2D2.Force.ClutterForceTarget target, double3 point, double3 blade, double3 motion)
        { if (Refuses) return false; Begins++; Active = true; return true; }
        internal void Update(KittenEva? owner, bool commit, double now, double fire, bool capture, bool upload) { if (commit) Active = false; }
        internal void Cancel() => Active = false;
        internal void PumpRetired(bool upload) { }
        internal void Dispose() { }
    }
}

namespace Purr2D2.Slicing.Detection
{
    internal sealed class GroundContactDetector
    {
        internal const double Thickness = .4;
        internal sealed record Contact(Purr2D2.Force.ClutterForceTarget Target, SwingWay Way, double Time, ulong Stroke)
        {
            internal bool Current(KittenEva owner) => true;
            internal bool TryPlace(double scale, out double3 point, out double3 blade, out double3 motion)
            { point = default; (blade, motion) = Way.Cut(Thickness, scale); return true; }
        }
        internal readonly List<Contact> Next = [];
        internal int Rays => 0;
        internal void Touch(double time, ulong stroke)
        {
            var way = new SwingWay([new(time - .02, new(-.3, -1, 0), new(-.3, 1, 0))], new(time, new(0, -1, 0), new(0, 1, 0)), .5);
            way.Add(new(time + .01, new(.3, -1, 0), new(.3, 1, 0)));
            Next.Add(new(new(), way, time, stroke));
        }
        internal void Reset() => Next.Clear();
        internal void Advance(KittenEva owner, SwingPath path, in BladePose pose, SwingPath.Step? step, double scale, List<Contact> output)
        { output.Clear(); if (step == null) return; output.AddRange(Next); Next.Clear(); }
    }
}
