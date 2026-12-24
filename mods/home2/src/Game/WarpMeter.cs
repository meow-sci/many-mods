using System;
using System.Collections.Generic;
using System.Diagnostics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>What one measurement of time warp gave.</summary>
/// <param name="SolverStepsPerFrame">Contact solver steps of all bubbles: the game cuts a sub-step in contact into slices of
/// 1/60 s and does not count those in <paramref name="SubstepsPerFrame"/>.</param>
internal sealed record WarpResult(double Requested, double Achieved, double AchievedMin, double RealSeconds, double SimSeconds, int Frames,
    double SubstepsPerFrame, double SolverStepsPerFrame, double MinStep, double MaxStep, double SolverMsPerFrame, IReadOnlyDictionary<string, long> Limits,
    double SpeedAtEnd, bool SpeedChanged);

/// <summary>
/// Measures the time warp the game reaches: simulated against real seconds over a while, with the solver's own account of
/// its sub-steps and what limited them. Sampled once a frame at the simulation point.
/// </summary>
internal static class WarpMeter
{
    private static readonly Dictionary<string, long> Limits = [];
    private static double _requested, _seconds, _warmUp, _simStart, _windowSim, _achievedMin, _minStep, _maxStep;
    private static long _realStart, _windowReal, _substeps, _ticks, _solverStart;
    private static int _frames;
    private static bool _warm, _speedChanged;
    private static Vehicle? _drum;

    public static bool Running { get; private set; }

    public static WarpResult? Last { get; private set; }

    /// <param name="warmUp">Real seconds to let the game find its pace before counting: it raises the speed step by step.</param>
    public static void Start(Vehicle drum, double speed, double seconds, double warmUp)
    {
        _drum = drum;
        _requested = speed;
        _seconds = seconds;
        _warmUp = warmUp;
        _warm = false;
        _realStart = Stopwatch.GetTimestamp();
        _speedChanged = false;
        Last = null;
        Universe.SetSimulationSpeed(speed, alert: false);
        Running = true;
    }

    public static void Sample()
    {
        if (!Running) return;
        long now = Stopwatch.GetTimestamp();
        double sim = Universe.GetElapsedSeconds();
        double real = Stopwatch.GetElapsedTime(_realStart, now).TotalSeconds;
        if (Math.Abs(Universe.GetSimulationSpeed() - _requested) > 1e-6 * _requested) _speedChanged = true;
        if (!_warm)
        {
            if (real < _warmUp) return;
            _warm = true;
            _realStart = _windowReal = now;
            _simStart = _windowSim = sim;
            _frames = 0;
            _substeps = _ticks = 0;
            _solverStart = Hits.Simulate;
            _achievedMin = _minStep = double.PositiveInfinity;
            _maxStep = 0;
            Limits.Clear();
            return;
        }

        _frames++;
        if (_drum is { IsDisposed: false } drum && InsideSpawner.Worker(drum).Bubble is { } bubble)
        {
            ref readonly PhysicsBubbleStepDetail detail = ref bubble.FrameStepDetail;
            _substeps += detail.Substeps;
            _ticks += detail.SolveTicks;
            _minStep = Math.Min(_minStep, detail.MinStep);
            _maxStep = Math.Max(_maxStep, detail.MaxStep);
            for (PhysicsStepLimit limit = PhysicsStepLimit.None; limit < PhysicsStepLimit.EnumCount; limit++)
                if (detail.SubstepsByLimit[limit] is > 0 and var count)
                    Limits[limit.ToString()] = Limits.GetValueOrDefault(limit.ToString()) + count;
        }
        double window = Stopwatch.GetElapsedTime(_windowReal, now).TotalSeconds;
        if (window >= 0.5)
        {
            _achievedMin = Math.Min(_achievedMin, (sim - _windowSim) / window);
            _windowReal = now;
            _windowSim = sim;
        }
        if (real < _seconds) return;
        Running = false;
        Last = new WarpResult(_requested, (sim - _simStart) / real, _achievedMin, real, sim - _simStart, _frames,
            (double)_substeps / _frames, (double)(Hits.Simulate - _solverStart) / _frames, _minStep, _maxStep, _ticks * 1000.0 / Stopwatch.Frequency / _frames,
            new Dictionary<string, long>(Limits), Universe.GetSimulationSpeed(), _speedChanged);
    }
}

/// <summary>Records how one body moves in the drum, one sample a frame.</summary>
internal sealed class Trace(Vehicle body, Vehicle drum, double until)
{
    private static readonly Dictionary<string, Trace> All = [];

    public readonly List<Readout> Samples = [];

    /// <summary>When the solver first saw it touch another vehicle, and when it was first not parked after being so.</summary>
    public double? TouchedAt, WokeAt;

    /// <summary>When it last came to be parked, after everything else.</summary>
    public double? ParkedAt;

    /// <summary>When it was gone: broken up, or taken over by another vehicle.</summary>
    public double? GoneAt;

    private bool _parked, _done;

    public bool Running => !_done;

    /// <summary>By vehicle id: the vehicle itself may be broken by now.</summary>
    public static Trace? Of(string id) => All.GetValueOrDefault(id);

    public static void Start(Vehicle body, Vehicle drum, double seconds)
        => All[body.Id] = new Trace(body, drum, Universe.GetElapsedSeconds() + seconds);

    public static void Clear() => All.Clear();

    public static void SampleAll()
    {
        foreach (Trace trace in All.Values) trace.Sample();
    }

    private void Sample()
    {
        if (_done) return;
        if (body.IsDisposed) GoneAt = Universe.GetElapsedSeconds();
        if (body.IsDisposed || drum.IsDisposed || Universe.GetElapsedSeconds() > until)
        {
            _done = true;
            return;
        }
        if (!(Universe.GetSimulationSpeed() > 0.0) || Samples.Count >= 100_000) return;
        Readout now = Readout.Of(body, drum);
        Samples.Add(now);
        bool parked = ParkRegistry.View(body)?.Phase == ParkPhase.Parked;
        if (parked && !_parked) ParkedAt = now.Time;
        if (!parked && _parked) WokeAt ??= now.Time;
        _parked = parked;
        if (InsideSpawner.Worker(body).HadVehicleContactThisFrame) TouchedAt ??= now.Time;
    }
}
