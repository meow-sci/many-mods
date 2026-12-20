using System.Threading;
using System.Diagnostics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The physics hooks of docs/rovers/integration.md, "Hooks" (first three rows). The prefix on <c>ConstraintSim.Simulate</c>
/// senses and solves every rover of that simulation and hands the velocity to its body; the postfix tells the game about
/// wheel contact and boulder hits; the postfix on <c>UpdateIsAnyConstrained</c> asks for the contact step while a rover is
/// near ground, since its wheels are no Bepu contact. The game only steps contact for a bubble that needs it, so craft in
/// orbit never get here. Worker thread: never throws, blocks or allocates.
/// </summary>
internal static class SimulateHook
{
    // Diagnostics for rover.state; plain fields, written by any worker, read for reports only.
    public static long Calls, CallsWithRovers, RoverSteps, NearGroundSteps, ContactStepsAsked;
    public static double LastMicros, MaxMicros, TotalMicros;
    public static int Faults;
    // Managed bytes allocated inside our step hooks (worker threads), for the "nothing allocated per step" check (P4).
    public static long AllocatedBytes;

    /// <summary>Hook time per call over all calls since the last reset (including calls with no rover in them).</summary>
    public static double MeanMicros => Calls == 0 ? 0 : TotalMicros / Calls;

    public static void Reset()
    {
        Calls = CallsWithRovers = RoverSteps = NearGroundSteps = ContactStepsAsked = 0;
        LastMicros = MaxMicros = TotalMicros = 0;
        Faults = 0;
        AllocatedBytes = 0;
    }

    public static void Prefix(ConstraintSim __instance, ref SimStep simStep)
    {
        long start = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            RoverInstance[] rovers = RoverRegistry.Published;
            bool any = false;
            double time = simStep.PreviousTime.Seconds();
            bool trace = NativeRoverTrace.IsRecording;
            for (int i = 0; i < rovers.Length; i++)
            {
                RoverInstance rover = rovers[i];
                if (!IsIn(rover, __instance, out VehicleUpdateState? state)) continue;
                if (!any && trace) NativeRoverTrace.Sample(__instance, NativeRoverTrace.Point.BeforeRovers, time, simStep.DeltaTime);
                any = true;
                RoverSteps++;
                if (rover.Step(__instance, state, simStep.DeltaTime, time)) NearGroundSteps++;
            }
            Calls++;
            if (any) CallsWithRovers++;
            if (any && trace) NativeRoverTrace.Sample(__instance, NativeRoverTrace.Point.BeforeNative, time, simStep.DeltaTime);
        }
        catch (Exception)
        {
            Faults++;
        }
        Interlocked.Add(ref AllocatedBytes, GC.GetAllocatedBytesForCurrentThread() - bytes);
        double micros = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        LastMicros = micros;
        TotalMicros += micros;
        if (micros > MaxMicros) MaxMicros = micros;
    }

    /// <summary>
    /// After the game's own step and its clutter pass: contact flags and boulder hits. Hits go through
    /// <c>ReportHit</c> and <c>ApplyPendingHits</c> here, since the pass start inside <c>Simulate</c> clears earlier reports.
    /// </summary>
    public static void Postfix(ConstraintSim __instance)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            RoverInstance[] rovers = RoverRegistry.Published;
            bool hits = false;
            bool trace = NativeRoverTrace.IsRecording;
            bool sampled = false;
            for (int i = 0; i < rovers.Length; i++)
            {
                RoverInstance rover = rovers[i];
                if (!IsIn(rover, __instance, out VehicleUpdateState? state)) continue;
                if (!sampled && trace)
                {
                    NativeRoverTrace.Sample(__instance, NativeRoverTrace.Point.AfterNative,
                        __instance.SimStep.PreviousTime.Seconds(), __instance.SimStep.DeltaTime);
                    sampled = true;
                }
                hits |= rover.AfterStep(__instance, state);
            }
            if (hits) __instance.ClutterStatics?.ApplyPendingHits(__instance);
            if (sampled) NativeRoverTrace.Sample(__instance, NativeRoverTrace.Point.AfterRovers,
                __instance.SimStep.PreviousTime.Seconds(), __instance.SimStep.DeltaTime);
        }
        catch (Exception)
        {
            Faults++;
        }
        Interlocked.Add(ref AllocatedBytes, GC.GetAllocatedBytesForCurrentThread() - bytes);
    }

    // The step the contact pass is for: DetectCollisions(dt) sets it just before it asks UpdateIsAnyConstrained, so it is the
    // length of the step to come, which for a fast fall under time compression can be far longer than 1/60 s.
    private static readonly HarmonyLib.AccessTools.FieldRef<ConstraintSim, float>? ContactPassDt = ContactDtField();

    private static HarmonyLib.AccessTools.FieldRef<ConstraintSim, float>? ContactDtField()
    {
        try { return HarmonyLib.AccessTools.FieldRefAccess<ConstraintSim, float>("_contactPassDt"); }
        catch (Exception) { return null; }
    }

    /// <summary>Postfix on <c>UpdateIsAnyConstrained</c>: the contact step is needed while a rover is near ground.</summary>
    public static void ConstrainedPostfix(ConstraintSim __instance)
    {
        try
        {
            if (__instance.IsAnyConstrained) return;
            RoverInstance[] rovers = RoverRegistry.Published;
            float dt = ContactPassDt is { } f ? f(__instance) : 0;
            dt = float.IsFinite(dt) ? MathF.Max(dt, 1 / 60f) : 1 / 60f;
            for (int i = 0; i < rovers.Length; i++)
            {
                RoverInstance rover = rovers[i];
                if (!IsIn(rover, __instance, out VehicleUpdateState? state) || !rover.WantsContactStep(__instance, state, dt)) continue;
                __instance.IsAnyConstrained = true;
                ContactStepsAsked++;
                return;
            }
        }
        catch (Exception)
        {
            Faults++;
        }
    }

    // A rover belongs to one bubble: only that bubble's simulation steps it.
    private static bool IsIn(RoverInstance rover, ConstraintSim sim, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out VehicleUpdateState? state)
    {
        state = rover.UpdateState;
        if (state == null || !ReferenceEquals(state.Bubble?.ConstraintSim, sim)) return false;
        return sim.HandleToState.TryGetValue(state.BepuHandles.Body, out VehicleUpdateState? stepped) && stepped == state;
    }
}
