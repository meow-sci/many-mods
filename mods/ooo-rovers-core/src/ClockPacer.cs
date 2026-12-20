using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions;

/// <summary>
/// Puts <see cref="ClockPace"/> into the game (docs/rovers/integration.md, "Parking and time compression"). A postfix on
/// <c>Universe.ApplyVehicleSolvers</c>, which clears the last limit, ends the next step at
/// <c>last step end + real frame time * pace</c> through <c>Universe.LimitNextStep</c>. Nothing else: the chosen time
/// compression is never touched, and with no hold this does nothing, so orbits run at any speed.
/// </summary>
internal static class ClockPacer
{
    // A hitch (loading, a breakpoint) must not open one huge step; below a millisecond the step would vanish.
    private const double MinFrame = 0.001, MaxFrame = 0.25;
    private const double MeasureSeconds = 0.5;

    private static MethodInfo? _target;
    private static ClockPace? _pace;
    private static long _lastTicks;
    private static double _windowReal, _windowGame, _lastGameSeconds = double.NaN;
    private static bool _measuring;

    public static bool IsApplied => _target != null;

    /// <summary>The first failure, kept for the harness; the clock is then left free.</summary>
    public static string? Error { get; private set; }

    /// <summary>Game seconds per real second over the last half second, for the harness; NaN until <see cref="MeasurePace"/>.</summary>
    public static double MeasuredPace { get; private set; } = double.NaN;

    /// <summary>The limit set for the step after the last frame, in game seconds; infinity when free.</summary>
    public static double LastLimit { get; private set; } = double.PositiveInfinity;

    /// <summary>Starts measuring the pace: diagnosis only, so shipped frames skip it until a test asks.</summary>
    public static void MeasurePace() => _measuring = true;

    public static void Apply(Harmony harmony, ClockPace pace)
    {
        _target = AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers))
            ?? throw new MissingMethodException(typeof(Universe).FullName, nameof(Universe.ApplyVehicleSolvers));
        _pace = pace;
        Error = null;
        _lastTicks = 0;
        // Last, so that a system's own postfix on the same method has set its hold for this frame.
        harmony.Patch(_target, postfix: new HarmonyMethod(typeof(ClockPacer), nameof(AfterVehicleSolvers)) { priority = Priority.Last });
    }

    public static void Remove(Harmony harmony)
    {
        if (_target != null) harmony.Unpatch(_target, AccessTools.Method(typeof(ClockPacer), nameof(AfterVehicleSolvers)));
        _target = null;
        _pace = null;
        _measuring = false;
        MeasuredPace = double.NaN;
        _windowReal = _windowGame = 0;
        _lastGameSeconds = double.NaN;
        LastLimit = double.PositiveInfinity;
    }

    private static void AfterVehicleSolvers()
    {
        if (_pace == null) return;
        try
        {
            long now = Stopwatch.GetTimestamp();
            double real = _lastTicks == 0 ? 1.0 / 60 : (now - _lastTicks) / (double)Stopwatch.Frequency;
            _lastTicks = now;
            // ApplyVehicleSolvers only clears the limit with a system loaded; a limit set without one would linger.
            if (Universe.CurrentSystem == null)
            {
                LastLimit = double.PositiveInfinity;
                _lastGameSeconds = double.NaN;
                return;
            }
            if (_measuring) Measure(real, Universe.GetElapsedSeconds());
            double limit = _pace.LimitStep(Math.Clamp(real, MinFrame, MaxFrame));
            LastLimit = limit;
            if (double.IsFinite(limit) && limit > 0) Universe.LimitNextStep(Universe.GetElapsedTime() + limit);
        }
        catch (Exception ex)
        {
            _pace = null;
            Error = ex.Message;
            Console.WriteLine($"ooo-rovers-core: clock pace stopped, the clock runs free: {ex}");
        }
    }

    private static void Measure(double real, double gameSeconds)
    {
        if (!double.IsNaN(_lastGameSeconds))
        {
            _windowReal += real;
            _windowGame += gameSeconds - _lastGameSeconds;
        }
        _lastGameSeconds = gameSeconds;
        if (_windowReal < MeasureSeconds) return;
        MeasuredPace = _windowGame / _windowReal;
        _windowReal = _windowGame = 0;
    }
}
