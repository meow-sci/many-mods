using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using MeowSci.GameProfiler;
using MeowSci.ProjectedDecals;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Owns the main-thread, bounded tire marks for all OutOfOptions rovers in the current world.</summary>
internal static partial class TireTracks
{
    public const int DefaultLimit = 2048, MaxLimit = TrackSaveCodec.MaxTracks;
    private const double ViewDistance = 160;
    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-rovers-core", "tire-tracks.json");
    private sealed record Settings(int Count = DefaultLimit);
    private readonly struct Entry(Celestial body, TrackStrip strip)
    {
        public readonly Celestial Body = body;
        public readonly TrackStrip Strip = strip;
    }
    private static readonly TrackRing<Entry> Store = new(MaxLimit);
    private static readonly TrackRenderer.Instance[] Instances = new TrackRenderer.Instance[MaxLimit];
    private static readonly ProfilerRows Profile = new(["OutOfOptions.TrackSamples", "OutOfOptions.TrackPass"], ["OutOfOptions Tire Tracks"]);
    private static readonly string[] ProfileCpu = ["samples", "pass"], ProfileGpu = ["pass"];
    private static CelestialSystem? _world;
    private static TrackRenderer? _renderer;
    private static Action<string>? _log;
    private static string? _fault;
    private static int _visible;
    private static bool _installed, _suppressDraw;
    private static long _draws, _uploads, _uploadedBytes, _rejected, _segments, _frames;
    private static double _collectMicros, _renderMicros, _recordMicros, _emittedMetres;
    public static int Epoch { get; private set; }
    public static bool Enabled => _installed && _fault == null && Store.Limit > 0;
    public static int Limit => Store.Limit;
    public static int Retained => Store.Count;

    // Harness only. Anchor on a saved strip so lighting comparisons can repeat the same view.
    internal static void Inspect(int back, double height, double behind, double side, float fov)
    {
        if (Program.ControlledVehicle is not { Parent: Celestial body } vehicle)
            throw new ArgumentException("Control a vehicle on the body to inspect.");
        if (height < 0.1 || (behind == 0 && side == 0))
            throw new ArgumentException("Use a positive height of at least 0.1 m and a horizontal offset.");
        for (int i = Store.Count - 1; i >= 0; --i)
        {
            ref readonly var entry = ref Store.At(i);
            if (entry.Body != body || back-- != 0) continue;
            ref readonly var strip = ref entry.Strip;
            doubleQuat rotation = body.GetCcf2Cce();
            double3 Direction(Vector3 v) => new double3(v.X, v.Y, v.Z).Transform(rotation);
            double3 up = Direction(strip.Normal);
            double3 view = Direction(strip.Forward) * behind - Direction(strip.Right) * side - up * height;
            var c = strip.Centre;
            var viewport = Program.MainViewport;
            viewport.SetCameraMode(CameraMode.Free);
            var camera = viewport.BaseCamera;
            camera.PositionCce = new double3(c.X, c.Y, c.Z).Transform(rotation) - vehicle.GetPositionCce() - view;
            camera.LocalRotation = Camera.LookAtRotation(view, up);
            viewport.FlyController.CacheOffset();
            camera.SetFieldOfView(Math.Clamp(fov, 2, 90));
            return;
        }
        throw new ArgumentException("No such tire strip on this body.");
    }

    public static void Start(Harmony harmony, Action<string> log)
    {
        _log = log;
        _fault = null;
        _suppressDraw = false;
        Profile.Register();
        int limit = DefaultLimit;
        try
        {
            if (File.Exists(SettingsPath)) limit = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))?.Count ?? DefaultLimit;
        }
        catch (Exception ex) { log("tire tracks settings: " + ex.Message); }
        Store.Limit = limit;
        try
        {
            DecalPassHook.Apply(harmony, "ooo-rovers-core tire tracks", Record);
            _installed = true;
        }
        catch (Exception ex) { Fault(ex); }
    }

    public static void Stop(Harmony harmony)
    {
        if (_installed) DecalPassHook.Remove(harmony);
        _installed = false;
        ClearWorld();
        _world = null;
        _log = null;
    }

    /// <summary>Release Vulkan resources while the game's device is still alive. Late mod unload is then safe.</summary>
    internal static void BeforeGameDispose()
    {
        DecalPassHook.Active = false;
        if (_renderer == null) return;
        JobSystems.WaitAll();
        ReleaseRenderer();
    }

    public static void SetLimit(int value, bool persist)
    {
        int limit = Math.Clamp(value, 0, MaxLimit);
        if (limit != Limit)
        {
            Store.Limit = limit;
            if (limit == 0) ClearWorld();
        }
        if (persist)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(limit)));
            }
            catch (Exception ex) { _log?.Invoke("tire tracks settings not saved: " + ex.Message); }
        }
    }

    /// <summary>A loaded save or changed celestial system never inherits another world's tire tracks.</summary>
    public static void ClearWorld()
    {
        DecalPassHook.Active = false;
        Store.Clear();
        _visible = 0;
        Epoch++;
        ReleaseRenderer();
    }

    /// <summary>Called with workers idle. No per-frame allocation or game/renderer calls while disabled.</summary>
    public static void BeginFrame()
    {
        if (Universe.CurrentSystem != _world)
        {
            ClearWorld();
            _world = Universe.CurrentSystem;
        }
    }

    public static void Sample(RoverInstance rover)
    {
        using var cpu = Profile.Cpu(0);
        long start = Stopwatch.GetTimestamp();
        try { rover.SampleTireTracks(); }
        catch (Exception ex) { Fault(ex); }
        _collectMicros += Micros(start);
    }

    public static bool Write(Celestial body, ref TrackChain chain, in TrackStrip strip)
    {
        if (!chain.Write(Store, new Entry(body, strip), strip)) return false;
        if (chain.ReplacedLength == 0) _segments++;
        _emittedMetres += strip.Length - chain.ReplacedLength;
        DecalPassHook.Active = !_suppressDraw;
        return true;
    }

    /// <summary>Harness-only render gate for measuring the same parked world with and without the pass.</summary>
    public static void SuppressDraw(bool suppress)
    {
        _suppressDraw = suppress;
        DecalPassHook.Active = !suppress && Enabled && Store.Count > 0;
        if (suppress) _visible = 0;
    }

    public static void Reject() => _rejected++;

    private static double Micros(long start) => Stopwatch.GetElapsedTime(start).TotalMicroseconds;

    private static void Record(CommandBuffer command)
    {
        _visible = 0;
        if (!Enabled || Store.Count == 0 || Program.OffscreenTarget is not { } target
            || target.DepthImage is not { HasStencil: true } depth || target.ColorImage is not { } colour)
            return;

        long start = Stopwatch.GetTimestamp();
        using var cpu = Profile.Cpu(1);
        try
        {
            Camera camera = Program.MainViewport.GetCamera();
            if (camera.GetEffectiveNearbyCelestial() is not { } body) return;
            double radius = body.MeanRadius;
            float lift = TrackStrip.LowGravityLift(((IParentBody)body).Mu / (radius * radius));
            doubleQuat ccfToCce = body.GetCcf2Cce();
            double3 bodyEgo = camera.GetPositionEgo(body);
            double3 cameraCcf = (-bodyEgo).Transform(ccfToCce.Inverse());
            var eye = new Vec3d(cameraCcf.X, cameraCcf.Y, cameraCcf.Z);
            var rotation = Matrix4x4.CreateFromQuaternion(new Quaternion((float)ccfToCce.X, (float)ccfToCce.Y,
                (float)ccfToCce.Z, (float)ccfToCce.W));
            for (int i = 0; i < Store.Count; i++)
            {
                ref readonly Entry entry = ref Store.At(i);
                if (entry.Body != body) continue;
                ref readonly TrackStrip strip = ref entry.Strip;
                // Subtract in body-fixed double precision before casting to the camera-relative floats.
                Vec3d offset = strip.Centre - eye;
                if (!strip.WithinRange(offset, ViewDistance)) continue;
                Vector3 position = Vector3.TransformNormal(offset.ToFloat(), rotation);
                if (camera.IsSphereOutsideFrustum(new double3(position.X, position.Y, position.Z), strip.Radius)) continue;
                Vector3 right = Vector3.TransformNormal(strip.Right, rotation);
                Vector3 forward = Vector3.TransformNormal(strip.Forward, rotation);
                Vector3 normal = Vector3.TransformNormal(strip.Normal, rotation);
                Instances[_visible++] = new TrackRenderer.Instance
                {
                    CentreStrength = Vector(position, strip.Coverage(lift) * Store.Opacity(i)),
                    RightWidth = Vector(right, strip.Width), ForwardLength = Vector(forward, strip.Length),
                    NormalDepth = Vector(normal, strip.HalfDepth),
                    Tread = new float4(strip.WearTile, strip.Phase, strip.Overlap,
                        strip.Kind == TrackKind.Legacy ? strip.Slip : 0),
                    Disturbance = strip.Kind == TrackKind.Legacy ? default : new float4(
                        Math.Max(0, strip.Slip), Math.Max(0, -strip.Slip), strip.Side, strip.Kind == TrackKind.Pit ? 1 : 0),
                };
            }
            _frames++;
            if (_visible == 0) return;
            var renderer = Program.GetRenderer();
            if (_renderer != null && !_renderer.Matches(renderer, colour, depth)) ReleaseRenderer();
            _renderer ??= new TrackRenderer(renderer, colour.Format, depth.Format, MaxLimit);
            long recordStart = Stopwatch.GetTimestamp();
            using (var gpu = Profile.Gpu(0, command))
                _renderer.Record(command, target, depth, colour, Instances.AsSpan(0, _visible));
            _recordMicros += Micros(recordStart);
            _draws++;
            _uploads++;
            _uploadedBytes += _visible * (long)Unsafe.SizeOf<TrackRenderer.Instance>();
        }
        catch (Exception ex) { Fault(ex); }
        finally { _renderMicros += Micros(start); }
    }

    private static float4 Vector(Vector3 p, float w) => new(p.X, p.Y, p.Z, w);


    private static void Fault(Exception ex)
    {
        if (_fault != null) return;
        _fault = ex.ToString();
        DecalPassHook.Active = false;
        _log?.Invoke("tire tracks disabled: " + _fault);
        // There may be a command buffer currently recording the pass: release at the next safe
        // lifecycle boundary, rather than invalidating a command the game is about to submit.
    }

    private static void ReleaseRenderer()
    {
        if (_renderer is not { } renderer) return;
        _renderer = null;
        try
        {
            Program.GetRenderer().Device.WaitIdle();
            renderer.Dispose();
        }
        catch (Exception ex) { _log?.Invoke("tire tracks teardown: " + ex.Message); }
    }

    public static void ResetCounters()
    {
        _draws = _uploads = _uploadedBytes = _rejected = _segments = _frames = 0;
        _collectMicros = _renderMicros = _recordMicros = _emittedMetres = 0;
        foreach (RoverInstance rover in RoverRegistry.Published) rover.ResetTrackMetrics();
    }

    public static JsonObject State()
    {
        double retainedMetres = 0;
        int tiles = 0, pits = 0, back = 0, spinBack = -1, skidBack = -1, slideBack = -1, pitBack = -1;
        float spin = 0, skid = 0, slide = 0;
        var body = Program.ControlledVehicle?.Parent;
        for (int i = 0; i < Store.Count; i++)
        {
            ref readonly var strip = ref Store.At(i).Strip;
            retainedMetres += strip.Length;
            tiles |= 1 << strip.WearTile;
            if (Store.At(i).Body != body) continue;
            if (strip.Kind == TrackKind.Pit) { pits++; pitBack = back; }
            if (strip.Kind == TrackKind.Rolling)
            {
                if (strip.Slip > spin) { spin = strip.Slip; spinBack = back; }
                if (-strip.Slip > skid) { skid = -strip.Slip; skidBack = back; }
                if (Math.Abs(strip.Side) > slide) { slide = Math.Abs(strip.Side); slideBack = back; }
            }
            back++;
        }
        int frameSlots = _renderer?.FrameSlots ?? 0;
        int instanceBytes = Unsafe.SizeOf<TrackRenderer.Instance>();
        var rovers = new JsonArray();
        foreach (RoverInstance rover in RoverRegistry.Published)
            rovers.Add(new JsonObject
            {
                ["id"] = rover.Vehicle.Id, ["wheels"] = rover.Rig?.WheelCount ?? 0,
                ["segments"] = rover.TrackSegments, ["metres"] = rover.TrackMetres,
                ["meanStripMetres"] = rover.TrackSegments > 0 ? rover.TrackMetres / rover.TrackSegments : 0,
            });
        return new JsonObject
        {
            ["limit"] = Limit, ["enabled"] = Enabled, ["retained"] = Retained, ["visible"] = _visible,
            ["spin"] = spin, ["skid"] = skid, ["slide"] = slide, ["pits"] = pits,
            ["spinBack"] = spinBack < 0 ? -1 : back - 1 - spinBack,
            ["skidBack"] = skidBack < 0 ? -1 : back - 1 - skidBack,
            ["slideBack"] = slideBack < 0 ? -1 : back - 1 - slideBack,
            ["pitBack"] = pitBack < 0 ? -1 : back - 1 - pitBack,
            ["wearVariants"] = BitOperations.PopCount((uint)tiles), ["drawSuppressed"] = _suppressDraw,
            ["segments"] = _segments, ["rejected"] = _rejected, ["frames"] = _frames, ["draws"] = _draws,
            ["emittedMetres"] = _emittedMetres, ["retainedMetres"] = retainedMetres,
            ["meanStripMetres"] = _segments > 0 ? _emittedMetres / _segments : 0,
            ["ringBytes"] = MaxLimit * Unsafe.SizeOf<Entry>(), ["instanceStagingBytes"] = MaxLimit * instanceBytes,
            ["chainBytesPerWheel"] = Unsafe.SizeOf<TrackChain>(), ["frameSlots"] = frameSlots,
            ["gpuBufferBytes"] = frameSlots == 0 ? 0 : frameSlots * MaxLimit * instanceBytes + 8 * 3 * sizeof(float) + 36 * sizeof(ushort),
            ["rovers"] = rovers,
            ["uploads"] = _uploads, ["uploadedBytes"] = _uploadedBytes, ["collectMicros"] = _collectMicros,
            ["renderMicros"] = _renderMicros, ["recordMicros"] = _recordMicros, ["fault"] = _fault,
            ["gameProfiler"] = Profile.Report(ProfileCpu, ProfileGpu),
            ["persistence"] = PersistenceState(),
        };
    }
}
