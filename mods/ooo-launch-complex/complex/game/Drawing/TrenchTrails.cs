using System;
using System.Diagnostics;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>Uses KSA's actual plume segment motion, expansion, merging, LOD and packing for our own
/// independent store. Only the bounded packed records are appended to the native view upload;
/// no stock nozzle, trail store, setting, or rendering pipeline is modified.</summary>
internal static class TrenchTrails
{
    internal const int SegmentLimit = 160;
    private const int LoopPoints = 8, ChannelReserve = 24;
    private static readonly PlumeSegmentStore Store = new();
    private static readonly TrenchTimings Timings = new();
    private static readonly PlumeTrailSettings Settings = new()
    {
        ExpansionTimeSeconds = 4f,
        MinimumExpandedSegmentLength = 6f,
        AngleThresholdDegrees = 6f,
        WindSpeed = 1.7f,
        MaintenanceJunctionsPerFrame = 64,
        HeatCommitsPerGlow = 0
    };
    private static readonly PlumeTrailEmitterState Cursor = new();
    private static readonly PlumeSegmentMaintenance Maintenance = new(Store, Settings);
    private static readonly PlumeTrailUploadBuilder Upload = new(Store, Settings);
    private static readonly TrailSegmentData[] Scratch = new TrailSegmentData[SegmentLimit];
    private static SiteFrame? _site;
    private static FlameTrench? _geometry;
    private static Celestial? _lodParent;
    private static TrenchFlowSample[]? _channel;
    private static TrenchFlowSample _outlet;
    private static double _now, _lastMaintenance = double.NegativeInfinity;
    private static float _channelAccumulator, _outletAccumulator, _channelStrength;
    private static uint _random = 0x253AB87u;
    private static Action<string>? _log;
    private static bool _installed;

    internal readonly record struct Rates(float Channel, float Outlet);
    internal readonly record struct SegmentCounts(int Channel, int Outlet);
    internal static string? Fault { get; private set; }
    internal static bool Available => _installed && Fault == null;
    internal static bool HasState => _site != null || Segments > 0;
    internal static long Loops { get; private set; }
    internal static long Paths { get; private set; }
    internal static int Segments => Store.SegmentCount;
    internal static int Merged => Maintenance.SegmentsSavedByMerging;
    internal static int Selected => Upload.LodSelectedSegmentCount;
    internal static int Appended { get; private set; }
    internal static double CpuMsTotal { get; private set; }
    internal static long CpuSamples { get; private set; }
    internal static long AllocatedBytes { get; private set; }
    internal static long MaintenanceCalls { get; private set; }
    internal static (double Median, double P95, int Frames) TimingSummary => Timings.Read();

    internal static void Install(Harmony harmony, Action<string> log)
    {
        _log = log;
        Fault = null;
        try
        {
            var finalize = AccessTools.DeclaredMethod(typeof(VolumetricTrailRenderer), nameof(VolumetricTrailRenderer.FinalizeTrailSegments))
                ?? throw new MissingMethodException("VolumetricTrailRenderer.FinalizeTrailSegments");
            var copy = AccessTools.DeclaredMethod(typeof(PlumeTrailSegmentsManager), nameof(PlumeTrailSegmentsManager.CopySegmentsTo))
                ?? throw new MissingMethodException("PlumeTrailSegmentsManager.CopySegmentsTo");
            harmony.Patch(finalize, prefix: new HarmonyMethod(typeof(TrenchTrails), nameof(BeforeFinalize)));
            harmony.Patch(copy, postfix: new HarmonyMethod(typeof(TrenchTrails), nameof(AfterCopy)));
            _installed = true;
        }
        catch (Exception ex) { Disable(ex); }
    }

    internal static Rates Step(SiteFrame site, FlameTrench geometry, TrenchFlowSample[] channel, TrenchFlowSample outlet, float lod, float dt, double now)
    {
        if (!Available) return default;
        _site = site;
        _geometry = geometry;
        _channel = channel;
        _now = now;
        float strength = 0;
        foreach (var sample in channel) strength = Math.Max(strength, sample.Strength);
        float channelRate = 5f * Math.Clamp(strength, 0f, 1f) * lod;
        float outletRate = Math.Min(2.8f, outlet.Strength * 2.3f) * lod;
        Accumulate(ref _channelAccumulator, channelRate, _channelStrength <= .01f && strength > .01f, dt);
        Accumulate(ref _outletAccumulator, outletRate, _outlet.Strength <= .01f && outlet.Strength > .01f, dt);
        _channelStrength = strength;
        _outlet = outlet;
        return new Rates(channelRate, outletRate);
    }

    private static void Accumulate(ref float accumulator, float rate, bool started, float dt)
    {
        if (rate <= .01f) accumulator = 0;
        else accumulator = started ? 1f : Math.Min(1f, accumulator + rate * dt);
    }

    internal static void Stop()
    {
        Clear();
        _installed = false;
        _log = null;
    }

    internal static void Clear()
    {
        if (Store.SegmentCount > 0) Store.Clear();
        Cursor.Deactivate(_now, false);
        Upload.Clear();
        _site = null;
        _geometry = null;
        _channel = null;
        _lodParent = null;
        _outlet = default;
        _channelAccumulator = _outletAccumulator = _channelStrength = 0;
        Appended = 0;
        _lastMaintenance = double.NegativeInfinity;
    }

    private static void BeforeFinalize(Celestial? lodParent)
    {
        if (!Available || !ComplexOptions.TrenchSmoke || !ComplexOptions.Draw || !ComplexOptions.Site || _site == null
            || _geometry == null || _channel == null || !GameSettings.ShowPlumeTrails()) return;
        if (Segments == 0 && _channelAccumulator < 1f && _outletAccumulator < 1f) return;
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            bool changed = false;
            // Native ageing, advection and merging. A 20 Hz simulation-time cadence bounds native
            // maintenance jobs and allocations. Paused views reuse the retained geometry and its LOD.
            if (Segments > 0 && _now - _lastMaintenance >= .05)
            {
                Maintenance.Run(Settings.CreateTimingProfile());
                _lastMaintenance = _now;
                MaintenanceCalls++;
                changed = true;
            }
            if (_channelAccumulator >= 1f && Segments <= SegmentLimit - ChannelReserve)
            {
                _channelAccumulator = 0;
                AddChannel(_site, _geometry, _channel);
                changed = true;
            }
            if (_outletAccumulator >= 1f && Segments <= SegmentLimit - ChannelReserve - LoopPoints)
            {
                _outletAccumulator = 0;
                AddLoop(_site, _geometry.Mouth, _outlet);
                changed = true;
            }
            if (changed || _lodParent != lodParent)
            {
                if (Segments == 0) Upload.Clear();
                else Upload.BuildLod(lodParent);
                _lodParent = lodParent;
            }
            Appended = 0;
        }
        catch (Exception ex) { Disable(ex); }
        finally { Profile(start, bytes); }
    }

    private static void AfterCopy(TrailSegmentData[] destination, Celestial parent, double3 cameraPositionCcf,
        floatPlane[] frustumPlanesEgo, double maxDistance, double lodProjectionScale, double3 parentPositionEgo, doubleQuat ccf2Cce,
        ref int __result)
    {
        if (!Available || !ComplexOptions.TrenchSmoke || !ComplexOptions.Draw || !ComplexOptions.Site || Segments == 0 || _site?.Body != parent) return;
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            // Trail records share the renderer's fixed array with stock trails and explosion volumes.
            // Do not replace their records or consume room for an explosion's main body and eight lobes.
            int reserved = 9 * (Program.Instance?.ExplosionVolumes.ActiveVolumeCount ?? 0);
            int space = Math.Max(0, destination.Length - __result - reserved);
            if (space == 0) return;
            int count = Upload.CopySegmentsTo(Scratch, parent, cameraPositionCcf, frustumPlanesEgo,
                maxDistance, lodProjectionScale, parentPositionEgo, ccf2Cce);
            count = Math.Min(count, space);
            // The native cursor initialized hot exhaust emission. Restrict our added glow to the small
            // space beneath the opening; the downstream channel and outlet carry cool condensed smoke.
            double3 originEgo = parentPositionEgo + _site.ToCcf(double3.Zero).Transform(ccf2Cce);
            double3 eastEgo = _site.EastCcf.Transform(ccf2Cce);
            for (int i = 0; i < count; i++)
            {
                float x0 = (float)double3.Dot(double3.Unpack(Scratch[i].Start.XYZ) - originEgo, eastEgo);
                float x1 = (float)double3.Dot(double3.Unpack(Scratch[i].End.XYZ) - originEgo, eastEgo);
                Scratch[i].Colors.Z = TrailSegmentData.PackHalf2(InletGlow(x0), InletGlow(x1));
            }
            Array.Copy(Scratch, 0, destination, __result, count);
            __result += count;
            Appended = count;
        }
        catch (Exception ex) { Disable(ex); }
        finally { Profile(start, bytes); }
    }

    private static float InletGlow(float x) => .035f * Math.Max(0, 1 - Math.Abs(x) / 8);

    private static void AddChannel(SiteFrame site, FlameTrench trench, TrenchFlowSample[] stages)
    {
        // Each short-lived packet follows a contiguous section of the travelling front. Linking
        // the samples through the native cursor creates a continuous plume even on the straight runs.
        float spacing = trench.Mouth / stages.Length;
        int stage = 0;
        while (stage < stages.Length && Segments < SegmentLimit - LoopPoints)
        {
            if (stages[stage].Strength <= .01f) { stage++; continue; }
            int last = stage;
            while (last + 1 < stages.Length && stages[last + 1].Strength > .01f) last++;
            float first = stage == 0 ? Math.Clamp(stages[0].X, -5.5f, trench.BayEast) : (stage - .5f) * spacing;
            float end = Math.Min(trench.Mouth, Math.Max(first + 1, (last + 1f) * spacing));
            AddPath(site, trench, stages, spacing, first, end);
            stage = last + 1;
        }
    }

    private static void AddPath(SiteFrame site, FlameTrench trench, TrenchFlowSample[] stages, float spacing, float start, float end)
    {
        var settings = Settings.CreateCursorSettings();
        float phase = MathF.Tau * Random(), spread = (Random() - .5f) * .75f;
        float tone = .82f + Random() * .10f, life = .65f + Random() * .25f;
        float speed = 34f + Random() * 12f;
        float x = start;
        // More samples where the plate curves, then widely spaced along the brick channel.
        while (Segments < SegmentLimit - LoopPoints)
        {
            var flow = stages[Math.Clamp((int)MathF.Round(x / spacing), 0, stages.Length - 1)];
            float bend = Math.Clamp((x + 5.5f) / 11.5f, 0, 1);
            float openChannel = Math.Clamp((x - 6f) / Math.Max(.1f, trench.BayEast - 6f), 0, 1);
            // The plate and mobile launcher narrow the inlet. Past the bay the visible
            // core spans the brick walls, and the expanding edge can spill over them.
            float radius = trench.HalfWidth * (.38f + .30f * bend + .37f * openChannel);
            radius *= .88f + .12f * Math.Clamp(flow.Strength, .3f, 1f);
            float expanded = Math.Min(trench.HalfWidth * 1.30f, radius * 1.25f);
            float yRoom = Math.Max(.25f, trench.HalfWidth - radius * .85f);
            float y = Math.Clamp(spread + flow.Y * (1f - .90f * bend) + MathF.Sin(x * .13f + phase) * .35f, -yRoom, yRoom);
            float z = trench.Floor(x) + radius * (.70f + .04f * openChannel) + .22f + MathF.Cos(x * .11f + phase) * .13f;
            float warmth = Math.Clamp(1 - Math.Max(0, x) / 10, 0, 1);
            var color = new float3(tone, tone * (1f - .09f * warmth), tone * (.96f - .16f * warmth));
            double3 position = site.ToCcf(new double3(x, y, z));
            double3 motion = site.DirectionToCcf(new double3(speed, .45 * Math.Sin(x * .13 + phase), .55));
            float density = .29f * Math.Clamp(flow.Strength, .15f, 1.25f);
            Cursor.Update(Store, site.Body, position, motion, 1.9f, radius, expanded, color, density, life, _now, in settings);
            if (x >= end) break;
            x = Math.Min(end, x + (x < trench.BayEast ? 2.7f : 8f));
        }
        Cursor.CompleteFrame(_now, in settings);
        Cursor.Deactivate(_now, false);
        Paths++;
    }

    private static void AddLoop(SiteFrame site, float mouth, TrenchFlowSample flow)
    {
        // Irregular overlapping ellipses, each with a different orientation. Native tubes expand,
        // merge adjacent vertices and blend with each other into one billowing ground cloud.
        float horizontal = 4.2f + Random() * 3.8f, vertical = 2.4f + Random() * 2.6f;
        float initial = 5f + Random() * 2.8f, expanded = 28f + Random() * 14f;
        float height = initial * .70f + 2.7f + Random() * 3f;
        float centreY = (Random() - .5f) * 8.5f + flow.Y * .18f;
        float centreX = mouth + 1.5f + Random() * 8f;
        float angle = Random() * MathF.Tau, tilt = (Random() - .5f) * 1.4f;
        float life = 16f + Random() * 6f;
        float density = (.11f + Random() * .06f) * Math.Clamp(flow.Strength, .6f, 1.5f);
        float tone = .82f + Random() * .1f;
        var color = new float3(tone, tone * .98f, tone * .96f);
        var settings = Settings.CreateCursorSettings();
        // Larger effective exhaust radii delay native entrainment enough that the cloud
        // travels well into the field instead of swelling in place at the outlet.
        float jetRadius = 3.5f + Random();
        float speed = 45f + Random() * 19f, across = (Random() - .5f) * 13f, rise = 10f + Random() * 9f;
        float phase = Random() * MathF.Tau;
        double3 first = default, firstMotion = default;
        for (int i = 0; i <= LoopPoints; i++)
        {
            float t = phase + MathF.Tau * i / LoopPoints;
            float u = MathF.Cos(t) * horizontal * (.82f + Random() * .36f);
            float v = MathF.Sin(t) * vertical * (.82f + Random() * .36f);
            double3 point = i == LoopPoints ? first : site.ToCcf(new double3(centreX + u * MathF.Cos(angle) + v * tilt,
                centreY + u * MathF.Sin(angle), Math.Max(initial * .64f, height + v)));
            double3 motion = i == LoopPoints ? firstMotion : site.DirectionToCcf(new double3(speed + u * .85f, across + u * .85f, rise + v * 1.2f));
            if (i == 0) { first = point; firstMotion = motion; }
            Cursor.Update(Store, site.Body, point, motion, jetRadius, initial, expanded, color, density, life, _now, in settings);
        }
        Cursor.CompleteFrame(_now, in settings);
        Cursor.Deactivate(_now, false);
        Loops++;
    }

    internal static SegmentCounts Counts()
    {
        int channel = 0, outlet = 0;
        if (_site != null && Store.TryGetBucket(_site.Body, out var bucket))
            for (int i = 0; i < bucket.Count; i++)
            {
                if (bucket[i].Start.LifetimeSeconds < 2) channel++;
                else outlet++;
            }
        return new SegmentCounts(channel, outlet);
    }

    private static float Random()
    {
        _random ^= _random << 13; _random ^= _random >> 17; _random ^= _random << 5;
        return (_random >> 8) * (1f / 16777216f);
    }

    private static void Profile(long start, long bytes)
    {
        double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        CpuMsTotal += milliseconds;
        Timings.Add(Program.FrameNumber, milliseconds);
        CpuSamples++;
        AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
    }

    private static void Disable(Exception ex)
    {
        Fault = ex.ToString();
        Clear();
        _log?.Invoke("launch-complex: native flame trench trails unavailable: " + Fault);
    }
}
