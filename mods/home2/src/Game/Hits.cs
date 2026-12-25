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
    public static long KittenFacts, KittenStep, KittenServo, BootsPulled, RiderCarried, CabinPlaced, CabinPairs, CameraFrame, CameraGround, CameraHeld, SpotlightFrame, BeamPass;
    public static long Followed, Rewritten, WokenInStep, DrumTurned, InertiaMended, MassWritten, DrumAxes, DrumHeld, AttitudeMended, Faults;
    public static volatile string? LastFault;

    public static void Count(ref long counter) => Interlocked.Increment(ref counter);

    public static void Fault(Exception ex)
    {
        Interlocked.Increment(ref Faults);
        LastFault = ex.ToString();
    }
}

/// <summary>
/// The torque times time that turned the drum in steps off rails, about its own axes, N m s, since the last <c>home2.state</c> with mark:
/// what a test compares the spin with. Written by the solver's thread, read between steps.
/// </summary>
internal static class DrumPush
{
    public static MeowSci.Home2.Core.Vec3 Impulse { get; private set; }

    public static void Add(MeowSci.Home2.Core.Vec3 torque, double seconds) => Impulse += seconds * torque;

    public static void Reset() => Impulse = MeowSci.Home2.Core.Vec3.Zero;
}
