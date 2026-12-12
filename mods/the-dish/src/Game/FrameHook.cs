using System;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.TheDish.Game;

/// <summary>
/// Runs the dishes once a frame on the main thread, at the point where no physics worker is running: a prefix on
/// <c>Universe.ExecuteNextVehicleSolvers</c>, after the previous step's results (and the comms network) were applied
/// and before the next vehicle snapshot. The frame drawn next shows the new pose. It runs with the interface hidden
/// too, unlike StarMap's GUI hooks.
/// </summary>
internal static class FrameHook
{
    private static MethodInfo? _target;
    private static Action<double>? _onFrame;

    public static bool IsApplied => _target != null;

    /// <summary>The first failure, kept for the harness; the hook then stops calling.</summary>
    public static string? Error { get; private set; }

    public static void Apply(Harmony harmony, Action<double> onFrame)
    {
        _target = AccessTools.Method(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))
            ?? throw new MissingMethodException(typeof(Universe).FullName, nameof(Universe.ExecuteNextVehicleSolvers));
        _onFrame = onFrame;
        Error = null;
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(FrameHook), nameof(BeforeVehicleSolvers)));
    }

    public static void Remove(Harmony harmony)
    {
        if (_target != null) harmony.Unpatch(_target, AccessTools.Method(typeof(FrameHook), nameof(BeforeVehicleSolvers)));
        _target = null;
        _onFrame = null;
    }

    private static void BeforeVehicleSolvers(double dtPlayer)
    {
        if (_onFrame == null) return;
        try { _onFrame(dtPlayer); }
        catch (Exception ex)
        {
            _onFrame = null;
            Error = ex.Message;
            Console.WriteLine($"the-dish: frame update stopped: {ex}");
        }
    }
}
