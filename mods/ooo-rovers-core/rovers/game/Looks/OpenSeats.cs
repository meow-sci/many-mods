using System;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using KSA;
using MeowSci.ExternalCrew;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Crew in open seats (integration.md, "Open seats"): every <c>IVASeat</c> on a part whose XML carries
/// <see cref="OutOfOptionsSeat"/>, whichever mod brought the part, shows its kitten in a helmet on every craft and in the editor,
/// through the shared open-seat drawing (shared/ExternalCrew). Its own Harmony id, apart from the rovers system: if the
/// game changed and the patches cannot go in, this says so once and the rovers carry on.
/// </summary>
public static class OpenSeats
{
    public const string HarmonyId = "MeowSci.OutOfOptions.Seats";

    private static Harmony? _harmony;

    // Per part template: does it carry OutOfOptionsSeat. Templates live as long as the game's content.
    private static readonly ConditionalWeakTable<PartTemplate, object> Open = new();
    private static readonly object Yes = true, No = false;

    /// <summary>Why the patches are not in (null while they are or before <see cref="Apply"/>).</summary>
    public static string? Problem { get; private set; }

    public static bool IsApplied => ExternalCrewPatches.IsApplied;

    /// <summary>What the patches did, for the harness (rover.seats).</summary>
    internal static long FlightSeatSubmits, EditorSeatSubmits, ProbeSeatSubmits, ProbeFaceSkips, Appearances, EditorCrewReleased;

    /// <summary>Puts the patches in; on failure logs once and leaves everything else as it was.</summary>
    public static void Apply(Action<string> log)
    {
        if (_harmony != null) return;
        var harmony = new Harmony(HarmonyId);
        try
        {
            ExternalCrewPatches.Apply(harmony, Hooks.Instance);
            _harmony = harmony;
            Problem = null;
        }
        catch (Exception ex)
        {
            try { harmony.UnpatchAll(HarmonyId); } catch { /* already reported below */ }
            Problem = "Open seats show no crew outside the controlled craft: " + ex.Message;
            log("open seats: " + Problem);
        }
    }

    public static void Remove()
    {
        if (_harmony == null) return;
        ExternalCrewPatches.Remove(_harmony);
        _harmony = null;
    }

    /// <summary>True for a seat on a part that carries <see cref="OutOfOptionsSeat"/>.</summary>
    public static bool IsOpen(IVASeat seat) => IsOpen(seat.Parent.FullPart.Template);

    /// <summary>True for a part template that carries <see cref="OutOfOptionsSeat"/> in its components.</summary>
    public static bool IsOpen(PartTemplate template)
    {
        if (Open.TryGetValue(template, out object? known)) return (bool)known;
        bool open = false;
        foreach (ModuleBase.TemplateDataBase component in template.Components)
            if (component is OutOfOptionsSeat) { open = true; break; }
        Open.AddOrUpdate(template, open ? Yes : No);
        return open;
    }

    internal static void ResetStats() =>
        FlightSeatSubmits = EditorSeatSubmits = ProbeSeatSubmits = ProbeFaceSkips = Appearances = EditorCrewReleased = 0;

    private sealed class Hooks : ExternalCrewHooks
    {
        public static readonly Hooks Instance = new();

        public override string LogName => "ooo-rovers-core";

        public override bool IsOwnSeat(IVASeat seat) => IsOpen(seat);

        public override void Count(ExternalCrewEvent what)
        {
            switch (what)
            {
                case ExternalCrewEvent.FlightSeatSubmit: Interlocked.Increment(ref FlightSeatSubmits); break;
                case ExternalCrewEvent.EditorSeatSubmit: Interlocked.Increment(ref EditorSeatSubmits); break;
                case ExternalCrewEvent.ProbeSeatSubmit: Interlocked.Increment(ref ProbeSeatSubmits); break;
                case ExternalCrewEvent.ProbeFaceSkip: Interlocked.Increment(ref ProbeFaceSkips); break;
                case ExternalCrewEvent.Appearance: Interlocked.Increment(ref Appearances); break;
                case ExternalCrewEvent.EditorCrewReleased: Interlocked.Increment(ref EditorCrewReleased); break;
            }
        }
    }
}
