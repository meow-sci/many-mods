using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using Vector3 = System.Numerics.Vector3;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>Samples the firing solid nozzles while the vehicle solver is idle, and advects their impinging
/// exhaust through the physical trench opening and its east-running channel. The native trail store owns
/// the subsequent visible cloud, independent of the firing vehicle or current camera target.</summary>
internal static class TrenchSmoke
{
    private const int Stages = 10;
    private const float ViewLimit = 1800f;
    private static readonly TrenchFlow Flow = new();
    private static readonly TrenchTimings Timings = new();
    private static readonly TrenchFlowSample[] StageSamples = new TrenchFlowSample[Stages];
    private static readonly List<(System.Reflection.MethodBase Target, System.Reflection.MethodInfo Patch)> Applied = [];
    private static SiteFrame? _site;
    private static FlameTrench? _geometry;
    private static Action<string>? _log;
    private static string? _fault;
    private static bool _installed, _hasFlow;
    private static double _now, _lastTime = double.NaN, _nextScan, _flowUntil;
    private static double _cpuMs, _cpuMsTotal;
    private static long _cpuSamples, _allocatedBytes, _frames;
    private static float _dt, _lod, _frontDistance, _lastRateChannel, _lastRateExit;
    private static int _hitEngines;
    private static TrenchFlowSample _latest, _exitSample;

    internal static void Install(Harmony harmony, Action<string> log)
    {
        _log = log;
        _fault = null;
        try
        {
            Hook(harmony, typeof(Universe), nameof(Universe.ApplyVehicleSolvers), nameof(AfterSolvers), false);
            Hook(harmony, typeof(Universe), nameof(Universe.CreateSystem), nameof(Reset), true);
            Hook(harmony, typeof(Universe), nameof(Universe.DeserializeSave), nameof(Reset), true);
            Hook(harmony, typeof(Program), nameof(Program.Dispose), nameof(Stop), true);
            TrenchTrails.Install(harmony, log);
            _installed = true;
        }
        catch (Exception ex)
        {
            foreach (var (target, patch) in Applied) harmony.Unpatch(target, patch);
            Applied.Clear();
            Fault(ex);
        }
    }

    private static void Hook(Harmony harmony, Type owner, string method, string hook, bool prefix)
    {
        var target = AccessTools.DeclaredMethod(owner, method) ?? throw new MissingMethodException(owner.FullName, method);
        var patch = AccessTools.DeclaredMethod(typeof(TrenchSmoke), hook) ?? throw new MissingMethodException(hook);
        harmony.Patch(target, prefix: prefix ? new HarmonyMethod(patch) : null, postfix: prefix ? null : new HarmonyMethod(patch));
        Applied.Add((target, patch));
    }

    internal static void Stop()
    {
        Reset();
        _installed = false;
        TrenchTrails.Stop();
        _log = null;
        Applied.Clear();
    }

    internal static void Reset()
    {
        if (TrenchTrails.HasState) TrenchTrails.Clear();
        Flow.Clear();
        Array.Clear(StageSamples);
        _latest = _exitSample = default;
        _frontDistance = _lastRateChannel = _lastRateExit = _dt = _lod = 0;
        _hitEngines = 0;
        _lastTime = double.NaN;
        _nextScan = _flowUntil = double.NegativeInfinity;
        _hasFlow = false;
        _geometry = null;
        _site = null;
    }

    private static void AfterSolvers()
    {
        // No additional sampling, allocation or renderer work while disabled.
        if (!_installed || _fault != null || !TrenchTrails.Available || !ComplexOptions.TrenchSmoke || !ComplexOptions.Draw || !ComplexOptions.Site)
        {
            if (_site != null) Reset();
            return;
        }
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try { Step(); }
        catch (Exception ex) { Fault(ex); }
        finally
        {
            _cpuMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _cpuMsTotal += _cpuMs;
            Timings.Add(Program.FrameNumber, _cpuMs);
            _cpuSamples++;
            _allocatedBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
        }
    }

    private static void Step()
    {
        var system = LaunchComplexSystem.Current;
        if (system?.Layout is not { } layout || Program.EditorFlag || !GameSettings.Current.Graphics.Particles || !GameSettings.ShowPlumeTrails()
            || Universe.GetSimulationSpeed() > 16 || system.Scene == null || !system.TryGetSite(out var site) || site.Body.GetAtmosphereReference() == null)
        {
            if (_site != null) Reset();
            return;
        }
        var camera = Program.MainViewport.GetCamera();
        double distance = ReferenceEquals(camera.GetEffectiveNearbyCelestial(), site.Body)
            ? site.FromEgo(double3.Zero, camera).Length() : double.PositiveInfinity;
        bool viewNear = distance <= ViewLimit;
        // Already-born, body-fixed smoke ages when the primary view temporarily leaves the pad.
        // Distant views generate no new smoke. Return quickly once the last packet has gone.
        if (!viewNear && (!ReferenceEquals(site, _site) || !_hasFlow && TrenchTrails.Segments == 0))
        {
            if (_site != null) Reset();
            return;
        }
        _now = Universe.GetElapsedTime().Seconds();
        if (!ReferenceEquals(site, _site) || _now < _lastTime)
        {
            Reset();
            _site = site;
            _geometry = new FlameTrench(layout);
        }
        float delta = double.IsNaN(_lastTime) ? 0 : (float)(_now - _lastTime);
        _lastTime = _now;
        _dt = delta;
        if (delta > .5f)
        {
            Reset();
            return;
        }
        float quality = GameSettings.Current.Graphics.ParticleQuality switch
        {
            GameSettings.ParticleQuality.Low => .45f,
            GameSettings.ParticleQuality.Medium => .7f,
            _ => 1f
        };
        _lod = viewNear ? Math.Clamp((float)((ViewLimit - distance) / (ViewLimit - 500)), .2f, 1f) * quality : 0;
        _frames++;
        if (delta <= 0) return;  // Native ageing, motion and shading retain the same simulation time when paused.

        if (viewNear && system.PlatformAtPad)
        {
            // Recheck idle engines about 12 times per simulation second until ignition,
            // then read every applied solver frame for smooth lift-off and cutoff.
            if (_latest.Strength > .01f || _now >= _nextScan)
            {
                _latest = ReadNozzles(site);
                _nextScan = _now + .08;
            }
        }
        else
        {
            _latest = default;
            _hitEngines = 0;
            _nextScan = _now;
        }
        var geometry = _geometry!;
        if (_latest.Strength > .01f)
        {
            _hasFlow = true;
            _flowUntil = _now + geometry.Mouth / TrenchFlow.TravelSpeed + .11;
        }
        if (_hasFlow && _now <= _flowUntil)
        {
            Flow.Advance(delta, _latest);
            _frontDistance = 0;
            for (int i = 0; i < Stages; i++)
            {
                float x = geometry.Mouth * i / Stages;
                StageSamples[i] = Flow.AtDistance(x);
                if (StageSamples[i].Strength > .01f) _frontDistance = x;
            }
            _exitSample = Flow.AtDistance(geometry.Mouth);
            if (_exitSample.Strength > .01f) _frontDistance = geometry.Mouth;
        }
        else if (_hasFlow)
        {
            _hasFlow = false;
            Flow.Clear();
            Array.Clear(StageSamples);
            _frontDistance = 0;
            _exitSample = default;
        }
        if (!_hasFlow && TrenchTrails.Segments == 0)
        {
            if (TrenchTrails.HasState) TrenchTrails.Clear();
            _lastRateChannel = _lastRateExit = 0;
            return;
        }
        var rates = TrenchTrails.Step(site, geometry, StageSamples, _exitSample, _lod, delta, _now);
        _lastRateChannel = rates.Channel;
        _lastRateExit = rates.Outlet;
    }

    private static TrenchFlowSample ReadNozzles(SiteFrame site)
    {
        _hitEngines = 0;
        float mass = 0, x = 0, y = 0;
        doubleQuat cce2Ccf = site.Body.GetCce2Ccf();
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || vehicle is KittenEva || !ReferenceEquals(vehicle.Parent, site.Body)) continue;
            double3 position = vehicle.GetPositionCce().Transform(cce2Ccf);
            double3 center = site.FromCcf(position);
            double reach = vehicle.BoundingSphereRadiusBody + 65;
            if (center.LengthSquared() > reach * reach) continue;
            doubleQuat body2Ccf = vehicle.Body2Cce.Concatenate(cce2Ccf);
            foreach (var n in vehicle.Parts.RocketNozzles.ModulesAndStates)
            {
                float thrust = n.State.Performance.TotalThrust;
                if (n.Module is not SolidMotorNozzle || !float.IsFinite(thrust) || !(thrust > 0)
                    || n.State.DutyCycle <= 0 || n.State.ExhaustVelocity <= 0) continue;
                double3 point = position + double3.Unpack(vehicle.PosAsmbToBody(n.State.FxExhaustLocationVehicleAsmb)).Transform(body2Ccf);
                double3 direction = double3.Unpack(in n.State.FxExhaustDirectionVehicleAsmb).NormalizeOrZero().Transform(body2Ccf);
                if (!_geometry!.Intercept(Vector(site.FromCcf(point)), Vector(site.DirectionFromCcf(direction)), n.Module.FxExitRadius, out var hit)) continue;
                float flow = thrust * hit.Weight;
                if (flow < 100) continue;
                mass += flow;
                x += hit.X * flow;
                y += hit.Y * flow;
                _hitEngines++;
            }
        }
        return mass > 0 ? new TrenchFlowSample(Math.Clamp(MathF.Sqrt(mass / 450_000), 0, 1.75f), x / mass, y / mass) : default;
    }

    private static Vector3 Vector(double3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static void Fault(Exception ex)
    {
        if (_fault != null) return;
        _fault = ex.ToString();
        Reset();
        _log?.Invoke("launch-complex: flame trench smoke disabled: " + _fault);
    }

    internal static JsonObject State()
    {
        var counts = TrenchTrails.Counts();
        var timings = Timings.Read();
        var nativeTimings = TrenchTrails.TimingSummary;
        return new JsonObject
        {
            ["enabled"] = ComplexOptions.TrenchSmoke && _installed && _fault == null && TrenchTrails.Available,
            ["fault"] = _fault ?? TrenchTrails.Fault, ["body"] = _site?.Body.Id,
            ["hitEngines"] = _hitEngines, ["solidEngines"] = _hitEngines,
            ["source"] = _latest.Strength, ["frontDistance"] = _frontDistance, ["exitSource"] = _exitSample.Strength,
            ["rateChannel"] = _lastRateChannel, ["rateExit"] = _lastRateExit,
            ["channelSegments"] = counts.Channel, ["exitSegments"] = counts.Outlet,
            ["tail"] = _latest.Strength <= .01f && (TrenchTrails.Segments > 0 || _hasFlow),
            ["simSeconds"] = _now, ["simDelta"] = _dt, ["sampledFrames"] = _frames, ["cpuMs"] = _cpuMs,
            ["cpuMsTotal"] = _cpuMsTotal, ["cpuSamples"] = _cpuSamples, ["allocatedBytes"] = _allocatedBytes,
            ["cpuMedianMs"] = timings.Median, ["cpuP95Ms"] = timings.P95, ["cpuFrameSamples"] = timings.Frames,
            ["backend"] = "trail", ["trailPaths"] = TrenchTrails.Paths, ["trailLoops"] = TrenchTrails.Loops,
            ["trailSegments"] = TrenchTrails.Segments, ["segmentLimit"] = TrenchTrails.SegmentLimit,
            ["trailMerged"] = TrenchTrails.Merged, ["trailSelected"] = TrenchTrails.Selected, ["trailAppended"] = TrenchTrails.Appended,
            ["trailCpuMsTotal"] = TrenchTrails.CpuMsTotal, ["trailCpuSamples"] = TrenchTrails.CpuSamples,
            ["trailAllocatedBytes"] = TrenchTrails.AllocatedBytes, ["maintenanceCalls"] = TrenchTrails.MaintenanceCalls,
            ["trailCpuMedianMs"] = nativeTimings.Median, ["trailCpuP95Ms"] = nativeTimings.P95, ["trailCpuFrameSamples"] = nativeTimings.Frames,
            ["lod"] = _lod
        };
    }
}
