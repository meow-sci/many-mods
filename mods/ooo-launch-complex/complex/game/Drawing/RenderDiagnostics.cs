using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using RenderCore;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

internal static class RenderDiagnostics
{
    internal static readonly string[] TimingNames =
        ["Frame interval", "Main CPU", "Whole GPU", "Static opaque", "Static blended", "Cascaded shadows", "Ground clutter", "Opaque depth pre-pass"];
    private static readonly ProfilerTag BlendedTag = new("Pre-game.Static blended"u8);
    private static readonly int[] GpuTags = [Profiler.GpuTag.StaticObjects.Index, BlendedTag.Index,
        Profiler.GpuTag.CascadedShadows.Index, Profiler.GpuTag.GroundClutterRender.Index, Profiler.GpuTag.OpaquePrePass.Index];
    private const int History = 64;
    private static readonly Queue<double> Wall = new(History);
    private static readonly Dictionary<StaticObject, Asset> Assets = new(ReferenceEqualityComparer.Instance);
    private static readonly GeometryCollector Collector = new();
    private static bool _enabled, _collectNext, _gpuWasActive, _cpuWasActive, _ownsCamera;
    private static long _lastFrame, _nextSample, _settleUntil;
    private static long _rendererFrames, _rendererTicks;
    private static double _speedBefore;
    private static CelestialSystem? _world;
    private static CameraMode _cameraMode;

    internal readonly record struct Timing(double Median, double P95);
    internal readonly record struct Load(int Instances, long Triangles)
    {
        public static Load operator +(Load a, Load b) => new(a.Instances + b.Instances, a.Triangles + b.Triangles);
    }
    internal readonly record struct Row(string Name, Load Camera, Load Offscreen, Load Shadows, int Batches);
    internal sealed record SceneSample(Load Opaque, Load Blended, Load Offscreen, int Batches, Load Shadows,
        int ShadowBatches, int TextureCount, ulong TextureBytes, Row[] Zones, Row[] Models);
    internal sealed record Snapshot(Timing[] Times, SceneSample? Scene, int GpuFrames, double SiteCpu, int SiteLights, float[] FrameHistory);
    private sealed record Mesh(string Key, int Triangles, bool Blended, bool Glass, TextureReference[] Textures);
    private sealed record Asset(string Name, Mesh[] Meshes)
    {
        public bool IsGlass { get; } = Meshes.Length > 0 && Meshes.All(mesh => mesh.Glass);
    }

    internal static Snapshot? Live { get; private set; }
    internal static Snapshot? Baseline { get; private set; }
    internal static SceneSample? Scene { get; private set; }
    internal static bool Held { get; private set; }
    internal static bool HideGlass { get; private set; }
    internal static bool HideShadows { get; private set; }
    internal static bool HideLights { get; private set; }
    internal static string? HiddenZone { get; private set; }
    internal static double3? Position { get; private set; }
    internal static double? SunHour { get; private set; }
    internal static bool BlendedTimingInstalled { get; private set; }

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ProfilerWindow), nameof(ProfilerWindow.SetSourcesActive)),
            prefix: new HarmonyMethod(typeof(RenderDiagnostics), nameof(KeepProfilerActive)));
        harmony.Patch(AccessTools.Method(typeof(StaticObjectRenderer), nameof(StaticObjectRenderer.WriteCommandsBlended)),
            prefix: new HarmonyMethod(typeof(RenderDiagnostics), nameof(BeginBlended)),
            finalizer: new HarmonyMethod(typeof(RenderDiagnostics), nameof(EndBlended)));
        BlendedTimingInstalled = true;
    }

    private static void BeginBlended(CommandBuffer commandBuffer, out GpuRegion? __state) =>
        __state = _enabled && Profiler.Gpu.IsActive ? commandBuffer.TagRegion(BlendedTag) : null;

    private static void EndBlended(GpuRegion? __state) => __state?.Dispose();

    private static void KeepProfilerActive(ref bool active) => active |= _enabled;

    internal static void Start()
    {
        if (_enabled) return;
        _enabled = true;
        _gpuWasActive = Profiler.Gpu.IsActive;
        _cpuWasActive = Profiler.MainThread.IsActive;
        if (Profiler.Gpu.IsSupported) Profiler.Gpu.IsActive = true;
        Profiler.MainThread.IsActive = true;
        ResetSamples();
    }

    internal static void Stop()
    {
        Release();
        if (!_enabled) return;
        _enabled = false;
        Profiler.Gpu.IsActive = _gpuWasActive || ProfilerUi.IsWindowOpen;
        Profiler.MainThread.IsActive = _cpuWasActive || ProfilerUi.IsWindowOpen;
        Assets.Clear();
        Collector.Clear();
        Scene = null;
        Live = null;
    }

    internal static string? Capture()
    {
        if (Held) return null;
        if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out var site) ||
            SiteRenderer.Current is not { CameraDistance: <= 60_000 } || Editor.VabRoom.Active)
            return "Capture from the launch complex in flight.";
        if (Universe.IsAutoWarpActive) return "Stop auto-warp to capture this view.";
        if (!SiteCamera.CanHoldCurrent) return "Switch to orbit or free-flight view to capture.";
        _world = Universe.CurrentSystem;
        _cameraMode = Program.MainViewport.Mode;
        var camera = Program.GetMainCamera();
        Position = site.FromEgo(double3.Zero, camera);
        SunHour = Universe.WorldSun == null ? null : SiteSun.SolarHours(site);
        _speedBefore = Universe.GetSimulationSpeed();
        _ownsCamera = !SiteCamera.Held;
        if (_ownsCamera) SiteCamera.HoldCurrent(site);
        Held = true;
        Universe.SetSimulationSpeed(0, alert: false);
        ResetSamples();
        return null;
    }

    internal static void Release()
    {
        if (!Held) return;
        Held = false;
        if (_ownsCamera) SiteCamera.Release();
        if (ReferenceEquals(_world, Universe.CurrentSystem) && Universe.GetSimulationSpeed() == 0)
            Universe.SetSimulationSpeed(_speedBefore, alert: false);
        _world = null;
        Position = null;
        SunHour = null;
        Baseline = null;
        (HideGlass, HideShadows, HideLights, HiddenZone) = (false, false, false, null);
        ResetSamples();
    }

    internal static void Compare(bool glass, bool shadows, bool lights, string? zone)
    {
        if (!Held || Baseline == null || (HideGlass, HideShadows, HideLights, HiddenZone) == (glass, shadows, lights, zone)) return;
        (HideGlass, HideShadows, HideLights, HiddenZone) = (glass, shadows, lights, zone);
        ResetSamples();
    }

    internal static bool Hidden(StaticObject so, string zone) =>
        HiddenZone == zone || (HideGlass && GetAsset(so).IsGlass);

    private static void ResetSamples()
    {
        Wall.Clear();
        _lastFrame = 0;
        _settleUntil = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 2;
        _nextSample = _settleUntil;
        Live = null;
        Scene = null;
        _collectNext = true;
        _rendererFrames = SiteRenderer.Current?.Frames ?? 0;
        _rendererTicks = SiteRenderer.Current?.Ticks ?? 0;
    }

    internal static void Tick()
    {
        if (!_enabled) return;
        if (Held && (!ReferenceEquals(_world, Universe.CurrentSystem) || Universe.GetSimulationSpeed() != 0 ||
            !SiteCamera.Held || Program.MainViewport.Mode != _cameraMode))
            Release();
        long now = Stopwatch.GetTimestamp();
        if (_lastFrame != 0 && now >= _settleUntil)
        {
            if (Wall.Count == History) Wall.Dequeue();
            Wall.Enqueue(Milliseconds(now - _lastFrame));
        }
        _lastFrame = now;
        if (now < _nextSample) return;
        _nextSample = now + Stopwatch.Frequency / 4;
        _collectNext = true;
        var timing = new Timing[TimingNames.Length];
        timing[0] = Summarize([.. Wall]);
        long cutoff = Math.Max(_settleUntil, now - Stopwatch.Frequency * 2);
        var cpu = Profiler.MainThread;
        timing[1] = Summarize(ReadRoot(cpu.Frames, cpu.LastCompleteFrameIndex, cutoff));
        var gpu = Profiler.Gpu;
        int gpuFrames = ReadGpu(timing, gpu.Frames, gpu.LastCompleteFrameIndex, cutoff);
        var renderer = SiteRenderer.Current;
        long frames = renderer?.Frames ?? 0, ticks = renderer?.Ticks ?? 0;
        double siteCpu = frames > _rendererFrames && ticks >= _rendererTicks
            ? Milliseconds(ticks - _rendererTicks) / (frames - _rendererFrames) : 0;
        (_rendererFrames, _rendererTicks) = (frames, ticks);
        Live = new Snapshot(timing, Scene, gpuFrames, siteCpu, renderer?.Lights.Sent ?? 0,
            Wall.Select(static value => (float)value).ToArray());
        if (Held && Baseline == null && Scene != null && Wall.Count >= 20 &&
            (gpuFrames >= 20 || !gpu.IsSupported || gpu.Paused))
            Baseline = Live;
    }

    internal static bool BeginGeometry(IViewport viewport)
    {
        if (!_enabled || !_collectNext || !IsMain(viewport)) return false;
        _collectNext = false;
        Collector.Clear();
        Collector.Drawing = true;
        return true;
    }

    internal static void AddGeometry(StaticObject so, string zone, bool offscreen) => Collector.Add(GetAsset(so), zone, offscreen);

    internal static bool CollectShadows(IViewport viewport) => _enabled && Collector.Drawing && IsMain(viewport);

    internal static void AddShadow(string key, int instances, long triangles) => Collector.AddShadow(key, new Load(instances, triangles));

    internal static void EndFrame()
    {
        if (!_enabled || !Collector.Drawing) return;
        Scene = Collector.Snapshot();
        Collector.Drawing = false;
    }

    private static bool IsMain(IViewport viewport) => ReferenceEquals(viewport, Program.MainViewport);

    private static Asset GetAsset(StaticObject so)
    {
        if (Assets.TryGetValue(so, out var asset)) return asset;
        var models = new List<Mesh>();
        Append(so.Template.Models);
        foreach (var child in so.Template.SubObjectInstances)
            if (child.Value is { } value) Append(value.Models);
        return Assets[so] = new Asset(so.Template.Id, [.. models]);

        void Append(List<PartModelModule.Template> templates)
        {
            foreach (var model in templates)
            {
                if (model.Mesh?.Value?.DeviceMeshInterleaved is not { } geometry) continue;
                var material = model.Material?.Value;
                var textures = new List<TextureReference>(6);
                void AddTexture(TextureReference? texture)
                {
                    if (texture != null) textures.Add(texture);
                }
                AddTexture(material?.DiffuseReference?.Value);
                AddTexture(material?.NormalReference?.Value);
                AddTexture(material?.PBRMap?.Value);
                AddTexture(material?.EmissiveMap?.Value);
                AddTexture(material?.AlphaMap?.Value);
                AddTexture(material?.ThinFilmMap?.Value);
                bool blended = !model.Terrain && material?.AlphaMap != null;
                models.Add(new Mesh(model.Key, geometry.IndexCount / 3, blended, blended && material?.ThinFilmMap != null, [.. textures]));
            }
        }
    }

    private static double Milliseconds(long ticks) => ticks * (1000.0 / Stopwatch.Frequency);

    private static Timing Summarize(List<double> samples)
    {
        if (samples.Count == 0) return default;
        samples.Sort();
        return new Timing(samples[samples.Count / 2], samples[(int)Math.Ceiling(samples.Count * .95) - 1]);
    }

    private static List<double> ReadRoot(ProfilerFrame[] frames, int last, long cutoff)
    {
        var result = new List<double>(History);
        foreach (var frame in RecentFrames(frames, last, cutoff)) result.Add(Milliseconds(frame.AsSpan()[0].Ticks));
        return result;
    }

    private static int ReadGpu(Timing[] timing, ProfilerFrame[] frames, int last, long cutoff)
    {
        var total = new List<double>(History);
        var tags = new List<double>[GpuTags.Length];
        for (int i = 0; i < tags.Length; i++) tags[i] = new List<double>(History);
        Span<long> ticks = stackalloc long[GpuTags.Length];
        foreach (var frame in RecentFrames(frames, last, cutoff))
        {
            var samples = frame.AsSpan();
            total.Add(Milliseconds(samples[0].Ticks));
            ticks.Clear();
            foreach (var sample in samples)
            {
                int index = Array.IndexOf(GpuTags, sample.IdIndex);
                if (index >= 0) ticks[index] += sample.Ticks;
            }
            for (int i = 0; i < tags.Length; i++) tags[i].Add(Milliseconds(ticks[i]));
        }
        timing[2] = Summarize(total);
        for (int i = 0; i < tags.Length; i++) timing[3 + i] = Summarize(tags[i]);
        return total.Count;
    }

    private static IEnumerable<ProfilerFrame> RecentFrames(ProfilerFrame[] frames, int last, long cutoff)
    {
        if (last < 0) yield break;
        for (int age = 0; age < Math.Min(History, frames.Length); age++)
        {
            var frame = frames[(last - age + frames.Length) % frames.Length];
            if (!frame.IsValid || frame.SampleCount == 0 || frame.WallTimestamp < cutoff) yield break;
            yield return frame;
        }
    }

    private sealed class GeometryCollector
    {
        private readonly Dictionary<string, Row> _zones = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Row> _models = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _assetByModel = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Model, string Zone), Load> _modelsByZone = new();
        private readonly Dictionary<string, int> _shadowPasses = new(StringComparer.Ordinal);
        private readonly HashSet<string> _batches = new(StringComparer.Ordinal);
        private readonly HashSet<SimpleVkTexture> _textures = new(ReferenceEqualityComparer.Instance);
        private Load _opaque, _blended, _offscreen, _shadows;
        private int _shadowBatches;
        public bool Drawing;

        public void Clear()
        {
            _zones.Clear();
            _models.Clear();
            _assetByModel.Clear();
            _modelsByZone.Clear();
            _shadowPasses.Clear();
            _batches.Clear();
            _textures.Clear();
            _opaque = _blended = _offscreen = _shadows = default;
            _shadowBatches = 0;
            Drawing = false;
        }

        public void Add(Asset asset, string zone, bool offscreen)
        {
            Load load = default;
            foreach (var mesh in asset.Meshes)
            {
                var work = new Load(1, mesh.Triangles);
                load += work;
                if (offscreen) _offscreen += work;
                else if (mesh.Blended) _blended += work;
                else _opaque += work;
                _batches.Add(mesh.Key);
                _assetByModel[mesh.Key] = asset.Name;
                var key = (mesh.Key, zone);
                _modelsByZone[key] = _modelsByZone.GetValueOrDefault(key) + work;
                foreach (var texture in mesh.Textures)
                    if (texture.Texture is { } image) _textures.Add(image);
            }
            AddRow(_zones, zone, offscreen ? default : load, offscreen ? load : default, default);
            AddRow(_models, asset.Name, offscreen ? default : load, offscreen ? load : default, default);
        }

        public void AddShadow(string key, Load load)
        {
            _shadows += load;
            _shadowBatches++;
            _shadowPasses[key] = _shadowPasses.GetValueOrDefault(key) + 1;
            if (_assetByModel.TryGetValue(key, out string? name)) AddRow(_models, name, default, default, load);
        }

        private static void AddRow(Dictionary<string, Row> rows, string name, Load camera, Load offscreen, Load shadows, int batches = 0)
        {
            rows.TryGetValue(name, out var old);
            rows[name] = new Row(name, old.Camera + camera, old.Offscreen + offscreen, old.Shadows + shadows, old.Batches + batches);
        }

        public SceneSample Snapshot()
        {
            foreach (var (key, load) in _modelsByZone)
            {
                int repeats = _shadowPasses.GetValueOrDefault(key.Model);
                AddRow(_zones, key.Zone, default, default, new Load(load.Instances * repeats, load.Triangles * repeats), batches: 1);
            }
            foreach (var name in _assetByModel.Values) AddRow(_models, name, default, default, default, batches: 1);
            ulong bytes = 0;
            foreach (var texture in _textures) bytes += texture.ImageEx.AllocationInfo.MemAllocationInfo.AllocSize.Bytes;
            return new SceneSample(_opaque, _blended, _offscreen, _batches.Count, _shadows, _shadowBatches,
                _textures.Count, bytes, [.. _zones.Values], [.. _models.Values]);
        }
    }
}
