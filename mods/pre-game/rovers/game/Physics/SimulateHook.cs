using System.Diagnostics;
using KSA;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// Prefix on <c>ConstraintSim.Simulate</c> (docs/rovers/integration.md, "Hooks" and "One step"): for each rover in this
/// simulation, read the ground and the obstacles around its wheels. The game only calls Simulate for a bubble with
/// contact work, so craft in orbit never get here. Nothing is changed in the game's physics yet: the solver and the
/// velocities going back to the body (steps 5 and 6) and the postfix join when the solver exists.
/// Worker thread: never throws, blocks or allocates.
/// </summary>
internal static class SimulateHook
{
    // Diagnostics for rover.state; plain fields, written by any worker, read for reports only.
    public static long Calls, CallsWithRovers, RoverSteps, NearGroundSteps;
    public static double LastMicros, MaxMicros, TotalMicros;
    public static int Faults;

    /// <summary>Hook time per call over all calls since the last reset (including calls with no rover in them).</summary>
    public static double MeanMicros => Calls == 0 ? 0 : TotalMicros / Calls;

    public static void Reset()
    {
        Calls = CallsWithRovers = RoverSteps = NearGroundSteps = 0;
        LastMicros = MaxMicros = TotalMicros = 0;
        Faults = 0;
    }

    public static void Prefix(ConstraintSim __instance, ref SimStep simStep)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            RoverInstance[] rovers = RoverRegistry.Published;
            bool any = false;
            for (int i = 0; i < rovers.Length; i++)
            {
                RoverInstance rover = rovers[i];
                VehicleUpdateState? state = rover.UpdateState;
                // A rover belongs to one bubble: only that bubble's step writes it.
                if (state == null || !ReferenceEquals(state.Bubble?.ConstraintSim, __instance)) continue;
                if (!__instance.HandleToState.TryGetValue(state.BepuHandles.Body, out VehicleUpdateState? stepped) || stepped != state) continue;
                any = true;
                RoverSteps++;
                if (rover.Sense(__instance, state, simStep.DeltaTime)) NearGroundSteps++;
            }
            Calls++;
            if (any) CallsWithRovers++;
        }
        catch (Exception)
        {
            Faults++;
        }
        double micros = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        LastMicros = micros;
        TotalMicros += micros;
        if (micros > MaxMicros) MaxMicros = micros;
    }
}
