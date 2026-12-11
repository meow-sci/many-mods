using System.Threading;

namespace MeowSci.WingWalkerLib;

/// <summary>
/// Running totals of what the patches did, for the in-game test harness (<c>wingwalker.state</c>,
/// docs/game-tests.md) and the managed fixture. Plain counters: nothing in the mod reads them.
/// </summary>
public static class WingWalkerStats
{
    /// <summary>External seats on non-controlled flight vessels submitted by the ClearBuckets postfix.</summary>
    public static long FlightSeatSubmits;
    /// <summary>Of those, submitted with the vessel reflection probe flag set (KSA 6016).</summary>
    public static long ProbeSeatSubmits;
    /// <summary>Vessels left out of a ReflectionProbe capture face because the probe is centred on them.</summary>
    public static long ProbeFaceSkips;
    /// <summary>External seats in editor part trees (craft and loose groups) submitted.</summary>
    public static long EditorSeatSubmits;
    /// <summary>Kitten draws in an external seat that took the helmeted appearance (any vessel, any viewport).</summary>
    public static long ExternalAppearances;
    /// <summary>Of those, draws in a Standing Mount that took the ground idle.</summary>
    public static long StandingAppearances;
    /// <summary>Zero-blend restarts of the standing idle (first draw of a body, or a new avatar or clip).</summary>
    public static long StandingPoseStarts;
    /// <summary>External seats unassigned by an editor selection, pick-up, gizmo grab or copy.</summary>
    public static long EditorCrewReleased;

    internal static void Add(ref long counter) => Interlocked.Increment(ref counter);

    /// <summary>Sets every counter back to zero.</summary>
    public static void Reset()
    {
        FlightSeatSubmits = ProbeSeatSubmits = ProbeFaceSkips = EditorSeatSubmits = 0;
        ExternalAppearances = StandingAppearances = StandingPoseStarts = EditorCrewReleased = 0;
    }
}
