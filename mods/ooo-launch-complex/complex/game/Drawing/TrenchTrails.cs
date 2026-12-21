using System;
using System.Diagnostics;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>One native plume trail through the plate and channel, then further east around a horizontal
/// circle. The intercepted motor supplies the stock plume template, and the independent native store
/// performs ordinary expansion, motion, wind, merging, LOD and expiry. Only our own packed records
/// are appended to the game's existing renderer.</summary>
internal static class TrenchTrails
{
    internal const int SegmentLimit = 192;
    private const int SampleLimitPerFrame = 32;
    private const float OutletLead = 32f, LoopRadius = 32f, OutletPathSpeed = 65f;
    private const float OutletSampleSpacing = 7.5f, LoopLength = MathF.Tau * LoopRadius;
    private static readonly PlumeSegmentStore Store = new();
    private static readonly TrenchTimings Timings = new();
    private static readonly PlumeTrailSettings Settings = new();
    private static readonly PlumeTrailEmitterState Cursor = new();
    private static readonly PlumeSegmentMaintenance Maintenance = new(Store, Settings);
    private static readonly PlumeTrailUploadBuilder Upload = new(Store, Settings);
    private static readonly TrailSegmentData[] Scratch = new TrailSegmentData[SegmentLimit];
    private static SiteFrame? _site;
    private static FlameTrench? _geometry;
    private static Celestial? _lodParent;
    private static TrenchPlumeProfile _pendingProfile, _profile;
    private static double _now, _lastMaintenance = double.NegativeInfinity;
    private static float _impactX, _impactY, _channelStrength, _channelX, _targetChannelX;
    private static float _outletDistance, _targetOutletDistance, _outletExtent;
    private static bool _wantRoute, _finishRoute, _blocked, _installed;
    private static Action<string>? _log;

    internal readonly record struct SegmentState(int Channel, int Outlet, float Lifetime, float ExpandedRadius, float Density);
    internal static string? Fault { get; private set; }
    internal static bool Available => _installed && Fault == null;
    internal static bool HasState => Segments > 0 || Cursor.IsActive || _wantRoute;
    internal static long Paths { get; private set; }
    internal static long Loops { get; private set; }
    internal static int Segments => Store.SegmentCount;
    internal static int Merged => Maintenance.SegmentsSavedByMerging;
    internal static int Selected => Upload.LodSelectedSegmentCount;
    internal static int Appended { get; private set; }
    internal static float OutletExtent => _outletExtent;
    internal static float OutletPathDistance => _outletDistance;
    internal static TrenchPlumeProfile Profile => _profile.Valid ? _profile : _pendingProfile;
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

    internal static void Step(SiteFrame site, FlameTrench geometry, TrenchFlowSample[] channel, TrenchFlowSample outlet,
        TrenchPlumeProfile profile, float frontDistance, float dt, double now)
    {
        _site = site;
        _geometry = geometry;
        _now = now;
        _channelStrength = 0;
        int first = -1;
        for (int i = 0; i < channel.Length; i++)
        {
            _channelStrength = Math.Max(_channelStrength, channel[i].Strength);
            if (first < 0 && channel[i].Strength > .01f) first = i;
        }
        bool outflow = outlet.Strength > .01f;
        if (first < 0 && !outflow)
        {
            _finishRoute = _wantRoute || Cursor.IsActive;
            _wantRoute = _blocked = false;
            return;
        }
        if (_blocked) return;
        if (!_wantRoute && !Cursor.IsActive)
        {
            _pendingProfile = profile;
            if (!_pendingProfile.Valid) return;
            _impactX = first == 0 ? Math.Clamp(channel[0].X, -5.5f, geometry.BayEast)
                : first > 0 ? geometry.Mouth * first / channel.Length : geometry.Mouth;
            _impactY = first >= 0 ? channel[first].Y : outlet.Y;
            _targetChannelX = _impactX;
            _targetOutletDistance = 0;
        }
        _wantRoute = true;
        _finishRoute = false;
        _targetChannelX = Math.Max(_targetChannelX, outflow ? geometry.Mouth : frontDistance);
        if (outflow) _targetOutletDistance += OutletPathSpeed * dt;
    }

    internal static void Suspend(double now)
    {
        // Camera distance or a large forward warp only stops new emission. The native store still
        // receives the simulation clock and ages the trail according to its stock lifetime.
        _now = now;
        _wantRoute = _finishRoute = _blocked = false;
        _channelStrength = 0;
    }

    internal static void Stop()
    {
        Clear();
        _installed = false;
        _log = null;
    }

    internal static void Clear()
    {
        Cursor.Deactivate(_now, false);
        if (Store.SegmentCount > 0) Store.Clear();
        Upload.Clear();
        _site = null;
        _geometry = null;
        _lodParent = null;
        _profile = _pendingProfile = default;
        _wantRoute = _finishRoute = _blocked = false;
        _impactX = _impactY = _channelX = _targetChannelX = _channelStrength = 0;
        _outletDistance = _targetOutletDistance = _outletExtent = 0;
        Appended = 0;
        _lastMaintenance = double.NegativeInfinity;
    }

    private static void BeforeFinalize(Celestial? lodParent)
    {
        if (!Available || !ComplexOptions.TrenchSmoke || !ComplexOptions.Draw || !ComplexOptions.Site || _site == null
            || _geometry == null || !GameSettings.ShowPlumeTrails() || !HasState) return;
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            bool changed = false;
            if (Program.EditorFlag && (_wantRoute || _finishRoute || Cursor.IsActive)) Suspend(_now);
            if (Cursor.IsActive && !_wantRoute && !_finishRoute)
            {
                Cursor.Deactivate(_now, false);
                changed = true;
            }
            // The normal native plume age/motion/merge pass. Its 20 Hz simulation-time cadence
            // also works for forward warp: already-born segments advance and expire, unmodified.
            if (Segments > 0 && _now - _lastMaintenance >= .05)
            {
                Maintenance.Run(Settings.CreateTimingProfile());
                _lastMaintenance = _now;
                MaintenanceCalls++;
                changed = true;
            }
            if (_wantRoute && !_blocked)
            {
                if (!Cursor.IsActive && _pendingProfile.Valid && Segments < SegmentLimit)
                {
                    _profile = _pendingProfile;
                    _channelX = _impactX;
                    _outletDistance = _outletExtent = 0;
                    var settings = Settings.CreateCursorSettings();
                    EmitChannel(_site, _geometry, _channelX, in settings);
                    Paths++;
                    changed = true;
                }
                if (Cursor.IsActive) changed |= AdvanceRoute(_site, _geometry, finishing: false);
                if (Segments >= SegmentLimit)
                {
                    // The native renderer shares a finite record capacity. Keep all living paths;
                    // skip new segments until a subsequent ignition if this one reaches our budget.
                    Cursor.Deactivate(_now, false);
                    _wantRoute = false;
                    _blocked = true;
                    changed = true;
                }
            }
            else if (_finishRoute && Cursor.IsActive)
            {
                AdvanceRoute(_site, _geometry, finishing: true);
                Cursor.Deactivate(_now, false);
                _finishRoute = false;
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
        finally { ProfileTiming(start, bytes); }
    }

    private static bool AdvanceRoute(SiteFrame site, FlameTrench trench, bool finishing)
    {
        var settings = Settings.CreateCursorSettings();
        bool changed = false;
        int samples = 0;
        // Native segment creation gets physical samples rather than a new segment per display frame.
        // The plate has a tighter curve than the straight run through the brick channel.
        while (samples < SampleLimitPerFrame && Segments < SegmentLimit && _channelX < _targetChannelX)
        {
            float next = Math.Min(trench.Mouth, _channelX + (_channelX < trench.BayEast ? 2.7f : 7.8f));
            if (next > _targetChannelX)
            {
                if (!finishing || _targetChannelX - _channelX < .15f) break;
                next = _targetChannelX;
            }
            EmitChannel(site, trench, next, in settings);
            _channelX = next;
            samples++;
            changed = true;
        }
        while (samples < SampleLimitPerFrame && Segments < SegmentLimit && _channelX >= trench.Mouth && _outletDistance < _targetOutletDistance)
        {
            float next = _outletDistance + OutletSampleSpacing;
            if (_outletDistance < OutletLead) next = Math.Min(next, OutletLead);
            if (next > _targetOutletDistance)
            {
                if (!finishing || _targetOutletDistance - _outletDistance < .15f) break;
                next = _targetOutletDistance;
            }
            int previousLoop = CompletedLoops(_outletDistance);
            EmitOutlet(site, trench, next, in settings);
            _outletDistance = next;
            Loops += CompletedLoops(next) - previousLoop;
            samples++;
            changed = true;
        }
        if (changed) Cursor.CompleteFrame(_now, in settings);
        return changed;
    }

    private static void EmitChannel(SiteFrame site, FlameTrench trench, float x, in TrailCursorSettings settings)
    {
        float bend = Math.Clamp((x + 5.5f) / 11.5f, 0, 1);
        float open = Math.Clamp((x - 6f) / Math.Max(.1f, trench.BayEast - 6f), 0, 1);
        float radius = Math.Max(_profile.StockInitialRadius, trench.HalfWidth * (.38f + .30f * bend + .37f * open));
        float yRoom = Math.Max(.25f, trench.HalfWidth - radius * .85f);
        float y = Math.Clamp(_impactY * (1f - .9f * bend), -yRoom, yRoom);
        float z = trench.Floor(x) + radius * (.70f + .04f * open) + .22f;
        // The rocket's fast jet has struck the steel and mixed with air/water. Along the plate
        // the slower plume stays close to the opening; it releases more quickly down the channel.
        float speed = Math.Clamp(_profile.ExhaustSpeed * (.003f + .017f * Math.Clamp(x / trench.Mouth, 0, 1)), .5f, 85f);
        double3 point = site.ToCcf(new double3(x, y, z));
        double3 motion = site.DirectionToCcf(new double3(speed, 0, .25f));
        Update(site, point, motion, radius, in settings);
    }

    private static int CompletedLoops(float distance) => Math.Max(0, (int)((distance - OutletLead) / LoopLength));

    private static void EmitOutlet(SiteFrame site, FlameTrench trench, float distance, in TrailCursorSettings settings)
    {
        float radius = Math.Max(_profile.StockInitialRadius, trench.HalfWidth * 1.05f);
        double x, y, z;
        if (distance <= OutletLead)
        {
            x = trench.Mouth + distance;
            y = 0;
            z = radius * .78f + 1.8f * (distance / OutletLead);
        }
        else
        {
            // A single connected horizontal circle from the western edge, traced repeatedly if
            // the engine keeps feeding the site. Stock plume expansion fills its interior.
            double angle = Math.PI + (distance - OutletLead) / LoopRadius;
            x = trench.Mouth + OutletLead + LoopRadius + Math.Cos(angle) * LoopRadius;
            y = Math.Sin(angle) * LoopRadius;
            z = radius * .78f + 1.8f;
        }
        _outletExtent = Math.Max(_outletExtent, (float)x - trench.Mouth);
        float speed = Math.Clamp(_profile.ExhaustSpeed * .045f, 18f, 130f);
        double3 point = site.ToCcf(new double3(x, y, z));
        // Same deflected direction at every point in the loop: native entrainment and wind
        // translate it downstream while widening the cloud, without radial artificial forces.
        double3 motion = site.DirectionToCcf(new double3(speed, 0, speed * .045f));
        Update(site, point, motion, radius, in settings);
    }

    private static void Update(SiteFrame site, double3 point, double3 motion, float radius, in TrailCursorSettings settings) =>
        Cursor.Update(Store, site.Body, point, motion, _profile.JetRadius, radius, _profile.ExpandedRadius,
            _profile.Color, _profile.Density, _profile.Lifetime, _now, in settings);

    private static void AfterCopy(TrailSegmentData[] destination, Celestial parent, double3 cameraPositionCcf,
        floatPlane[] frustumPlanesEgo, double maxDistance, double lodProjectionScale, double3 parentPositionEgo, doubleQuat ccf2Cce,
        ref int __result)
    {
        if (!Available || !ComplexOptions.TrenchSmoke || !ComplexOptions.Draw || !ComplexOptions.Site || Program.EditorFlag
            || Segments == 0 || _site?.Body != parent) return;
        long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            // Trail records share the renderer's fixed array with stock trails and explosion volumes.
            // Do not replace their records or consume room for an explosion's body and eight lobes.
            int reserved = 9 * (Program.Instance?.ExplosionVolumes.ActiveVolumeCount ?? 0);
            int space = Math.Max(0, destination.Length - __result - reserved);
            if (space == 0) return;
            int count = Upload.CopySegmentsTo(Scratch, parent, cameraPositionCcf, frustumPlanesEgo,
                maxDistance, lodProjectionScale, parentPositionEgo, ccf2Cce);
            count = Math.Min(count, space);
            // The native cursor initializes hot jet emission; the deflected wet smoke is cool.
            // Keep the small glow under the inlet only, leaving the stock airborne plume intact.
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
        finally { ProfileTiming(start, bytes); }
    }

    private static float InletGlow(float x) => .035f * Math.Min(_channelStrength, 1f) * Math.Max(0, 1 - Math.Abs(x) / 8);

    /// <summary>Actual native segment values and conservative overlap of its expanding volume with
    /// the channel and outlet. A long or wide segment can cover both regions, so the counts overlap.</summary>
    internal static SegmentState Inspect()
    {
        int channel = 0, outlet = 0;
        float lifetime = 0, expanded = 0, density = 0;
        if (_site != null && _geometry != null && Store.TryGetBucket(_site.Body, out var bucket))
            for (int i = 0; i < bucket.Count; i++)
            {
                var segment = bucket[i];
                var a = segment.Start;
                var b = segment.End;
                if (i == 0) { lifetime = a.LifetimeSeconds; expanded = a.ExpandedRadius; density = a.DensityMultiplier; }
                double radius = Math.Max(Radius(a, segment.IsGroupOwned), Radius(b, segment.IsGroupOwned));
                double3 p = _site.FromCcf(a.PositionCcf), q = _site.FromCcf(b.PositionCcf);
                double minX = Math.Min(p.X, q.X) - radius, maxX = Math.Max(p.X, q.X) + radius;
                if (minX <= _geometry.Mouth && maxX >= -5.5 && Math.Min(p.Y, q.Y) - radius <= _geometry.HalfWidth
                    && Math.Max(p.Y, q.Y) + radius >= -_geometry.HalfWidth) channel++;
                if (maxX >= _geometry.Mouth) outlet++;
            }
        return new SegmentState(channel, outlet, lifetime, expanded, density);
    }

    private static float Radius(PlumeVertex vertex, bool group) => PlumeTimingProfile.EvaluateEndpointRadius(
        (float)vertex.GetAgeSeconds(_now), group, vertex.HandoffAgeSeconds, vertex.InitialRadius, vertex.ExpandedRadius, vertex.ExpansionTimeScale);

    private static void ProfileTiming(long start, long bytes)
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
