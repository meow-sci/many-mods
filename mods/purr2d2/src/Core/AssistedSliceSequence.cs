namespace Purr2D2.Core;

internal enum SliceCue { None, BeginSwing, Isolate, Commit }

/// <summary>
/// The stroke of a clicked cut. The blade passes through the clicked point half-way, and the cut
/// lands there as soon as the main view has shown it; a result that is later lands when it is ready.
/// </summary>
internal sealed class AssistedSliceSequence
{
    internal const double Crossing = .5;
    internal bool Active { get; private set; }
    internal bool Swinging { get; private set; }
    internal double Progress { get; private set; }
    /// <summary>The blade was drawn at or past the clicked point.</summary>
    internal bool CrossingPresented { get; private set; }
    internal bool IsolationRequested { get; private set; }
    /// <summary>The stroke still needs the saber arm. A late result can wait without it.</summary>
    internal bool Stroking => Active && Progress < 1;
    internal void Start() { Cancel(); Active = true; }
    internal void Cancel() { Active = Swinging = CrossingPresented = IsolationRequested = false; Progress = 0; }
    internal void NotifyRendered() { if (Active && Progress >= Crossing) CrossingPresented = true; }
    internal SliceCue Advance(double playerDt, bool ready, bool freshPose, bool resultReady)
    {
        if (!Active || !ready || !freshPose || !double.IsFinite(playerDt) || playerDt <= 0) return SliceCue.None;
        if (!Swinging && Progress == 0) { Swinging = true; return SliceCue.BeginSwing; }
        // The frame that passes the clicked point stops there first, so a slow frame cannot skip it.
        double next = Progress + Math.Min(playerDt, .1) / SaberSwing.Duration;
        Progress = Math.Min(1, Progress < Crossing ? Math.Min(Crossing, next) : CrossingPresented ? next : Progress);
        if (Progress >= 1) Swinging = false;
        if (!CrossingPresented || !resultReady) return SliceCue.None;
        // The runtime calls Advance once per joined BeforePhysics handoff.
        // Returning here leaves a complete PrepareFrame/render/solver cycle
        // between native separation and the indivisible replacement swap.
        if (!IsolationRequested) { IsolationRequested = true; return SliceCue.Isolate; }
        Active = Swinging = false; // Consume before the native transaction, including one that fails.
        return SliceCue.Commit;
    }
}
