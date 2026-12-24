using System;
using System.Threading;

namespace MeowSci.Home2.Game;

/// <summary>
/// How often each patch ran (<c>home2.state</c>, "patches"). A patched method that the JIT inlines into its caller stops
/// running without any other sign; here it stays at 0.
/// </summary>
internal static class Hits
{
    public static long SimPoint, ParkTick, PairScan, DetectCollisions, Simulate, ConstrainedStep, UnconstrainedStep;
    public static long KittenFacts, KittenStep, KittenServo, CameraFrame;
    public static long Followed, Rewritten, WokenInStep, DrumTurned, Faults;
    public static volatile string? LastFault;

    public static void Count(ref long counter) => Interlocked.Increment(ref counter);

    public static void Fault(Exception ex)
    {
        Interlocked.Increment(ref Faults);
        LastFault = ex.ToString();
    }
}
