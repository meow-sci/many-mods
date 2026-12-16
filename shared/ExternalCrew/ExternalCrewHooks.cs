using KSA;

namespace MeowSci.ExternalCrew;

/// <summary>What <see cref="ExternalCrewPatches"/> counts, for a consumer's stats (README.md).</summary>
internal enum ExternalCrewEvent
{
    /// <summary>An own seat on a flight vessel the player does not control, submitted for drawing.</summary>
    FlightSeatSubmit,
    /// <summary>Of those, submitted with the vessel reflection probe flag set.</summary>
    ProbeSeatSubmit,
    /// <summary>A vessel left out of a reflection probe face because the probe is centred on it.</summary>
    ProbeFaceSkip,
    /// <summary>An own seat in an editor part tree (craft or loose group), submitted for drawing.</summary>
    EditorSeatSubmit,
    /// <summary>A kitten draw in an own seat that took the helmeted appearance.</summary>
    Appearance,
    /// <summary>An own seat emptied by an editor selection, pick-up, gizmo grab or copy.</summary>
    EditorCrewReleased,
}

// A consumer without a posture of its own never sets these fields.
#pragma warning disable CS0649
/// <summary>
/// A consumer's own posture change of one kitten draw, made in <see cref="ExternalCrewHooks.BeginAppearance"/> and undone
/// in <see cref="ExternalCrewHooks.FinishAppearance"/>. <see cref="Changed"/> false: nothing to undo.
/// </summary>
internal struct ExternalCrewPose
{
    public bool Changed;
    public AnimatedRenderable? Model;
    public AnimationAssetRef? SeatedClip;
    public bool Frozen;
}
#pragma warning restore CS0649

/// <summary>
/// What a consumer of the shared open-seat drawing brings: which seats are its own, a log name, and optional counters and
/// posture hooks. One instance per consumer; the patches of each consumer's copy touch only that consumer's seats.
/// </summary>
internal abstract class ExternalCrewHooks
{
    /// <summary>The log prefix, for example <c>wing-walker</c>.</summary>
    public abstract string LogName { get; }

    /// <summary>True for a seat this consumer draws and helmets. Called per seat per viewport: keep it cheap.</summary>
    public abstract bool IsOwnSeat(IVASeat seat);

    public virtual void Count(ExternalCrewEvent what) { }

    /// <summary>
    /// Called inside the kitten draw of an own seat after the helmet and ears are set, with the kitten's idle clips
    /// (<c>KittenRenderable._seatedIdleAnim</c>, <c>_groundIdleAnim</c>). A consumer may change the posture here and must
    /// record what to undo in <paramref name="pose"/>.
    /// </summary>
    public virtual void BeginAppearance(IVASeat seat, KittenRenderable kitten, AnimatedRenderable model,
        ref AnimationAssetRef? seatedIdle, AnimationAssetRef? groundIdle, ref ExternalCrewPose pose) { }

    /// <summary>Undoes <see cref="BeginAppearance"/>; runs when the draw ends, also when it threw.</summary>
    public virtual void FinishAppearance(ref AnimationAssetRef? seatedIdle, in ExternalCrewPose pose) { }

    /// <summary>Clears the consumer's per-kitten caches when the patches are removed.</summary>
    public virtual void Reset() { }
}
