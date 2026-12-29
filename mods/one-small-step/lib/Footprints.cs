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

namespace MeowSci.OneSmallStepLib;

public static partial class Footprints
{
    public const int Default = Trail.Default, Max = Trail.Max;
    private static readonly Harmony Patches = new("meowsci.one-small-step");
    private static readonly ProfilerRows Profile = new(["OneSmallStep.Sample", "OneSmallStep.Draw", "OneSmallStep.Cull", "OneSmallStep.Upload", "OneSmallStep.Submit"], ["One Small Step"]);
    private static Trail _trail = new();
    private static PrintRenderer? _renderer;
    private static DrawRange[] _ranges = [];
    private static int _rangeCount, _submitted;
    private static string? _distantBody;
    private static Point _distantEye;
    private static CelestialSystem? _world;
    private static bool _started;
    private static long _draws, _bytes;
    private static string? _fault;
    private static string _save = "", _load = "";
    public static bool Enabled => _started && _fault == null && Limit > 0;
    public static int Limit => _trail.Limit;
    public const int DefaultFullPercent = Impressions.DefaultFullPercent;
    public static int FullPercent { get; private set; }
    public static int SaveLimit { get; private set; }
    public static int Count => _trail.Count;
    public static string? Problem => _fault;
    private sealed record Settings(int Retain = Default, int Save = Default, int FullPercent = DefaultFullPercent);
    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "one-small-step", "settings.json");

    public static void Start()
    {
        _fault = null;
        Settings settings = new();
        try
        {
            if (File.Exists(SettingsPath)) settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? settings;
        }
        catch (Exception ex) { Log("settings", ex); }
        Configure(settings.Retain, settings.Save, settings.FullPercent, false);
        Profile.Register();
        try
        {
            Patches.Patch(AccessTools.DeclaredMethod(typeof(KittenEva), nameof(KittenEva.UpdateRenderData)),
                postfix: Hook(nameof(AfterPose)));
            Patches.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)), prefix: Hook(nameof(BeforeDispose)));
            Patches.Patch(AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write), []),
                prefix: Hook(nameof(Writing)), postfix: Hook(nameof(Written)));
            Patches.Patch(AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded", []),
                prefix: Hook(nameof(Clear)), postfix: Hook(nameof(Loaded)));
            DecalPassHook.Apply(Patches, "one-small-step", Draw);
            _started = true;
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static HarmonyMethod Hook(string name) => new(typeof(Footprints), name);

    public static void Stop()
    {
        _started = false;
        Clear();
        Release();
        Profile.Unregister();
        Patches.UnpatchAll(Patches.Id);
        _world = null;
    }

    private static void BeforeDispose()
    {
        _started = DecalPassHook.Active = false;
        if (_renderer == null) return;
        JobSystems.WaitAll();
        Release();
    }

    public static void Configure(int retain, int save, int fullPercent, bool persist)
    {
        retain = Math.Clamp(retain, 0, Max);
        FullPercent = Math.Clamp(fullPercent, 0, 100);
        SaveLimit = Math.Clamp(save, 0, retain);
        if (retain != Limit)
        {
            _distantBody = null;
            _trail.Resize(retain);
            _ranges = new DrawRange[retain];
            Release();
            _rangeCount = _submitted = 0;
            if (retain == 0) Clear();
        }
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(retain,SaveLimit,FullPercent)));
        }
        catch (Exception ex) { Log("settings not saved", ex); }
    }

    public static void Clear()
    {
        DecalPassHook.Active = false;
        _rangeCount = _submitted = _previousTile = 0;
        _scuffs = 0;
        _lastScuff = 0;
        _downward = _sideways = 0;
        _landings = _left = _right = _rejected = 0;
        _distantBody = null;
        Walkers.Clear();
        _trail.Clear();
        _world = Universe.CurrentSystem;
    }

    private static void CheckWorld()
    {
        if (!ReferenceEquals(Universe.CurrentSystem, _world)) Clear();
    }

    private static void Writing(UncompressedSave __instance, out byte[]? __state)
    {
        __state = null;
        try { __state = SaveFile.PreserveNewer(Path.Combine(__instance.Directory.FullName, SaveFile.Name)); }
        catch (Exception ex) { Log("version check",ex); }
    }

    private static void Written(UncompressedSave __instance, bool __result, byte[]? __state)
    {
        if (!__result) return;
        try
        {
            CheckWorld();
            SaveFile.Save(Path.Combine(__instance.Directory.FullName, SaveFile.Name), _trail, SaveLimit, __state);
            _save = __state == null ? "saved" : "preserved";
        }
        catch (Exception ex) { Log(_save = "save failed",ex); }
    }

    private static void Loaded(UncompressedSave __instance)
    {
        _world = Universe.CurrentSystem;
        _load = "disabled";
        if (_world == null || SaveLimit == 0) return;
        try
        {
            string path = Path.Combine(__instance.Directory.FullName, SaveFile.Name);
            if (!File.Exists(path)) { _load = "missing"; return; }
            var bodies = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (Astronomical item in _world.All.AsSpan())
                if (item is Celestial body) bodies.TryAdd(body.Id, body.Id);
            using var file = File.OpenRead(path);
            Trail restored = SaveFile.Read(file, SaveLimit, bodies);
            restored.Resize(Limit);
            _trail = restored;
            if (Count > 0) _previousTile = Math.Abs((int)_trail[Count-1].Tile);
            DecalPassHook.Active = Enabled && Count > 0;
            _load = "loaded";
        }
        catch (Exception ex) { Log(_load = "load failed",ex); }
    }

    // Conservative bounds for contiguous, same-body groups. Merge adjacent visible
    // ranges in insertion order. The vertex shader handles the exact distance cut.
    private static void Gather(Camera camera, string body, Point eye, in Matrix4x4 rotation)
    {
        using var cpu = Profile.Cpu(2);
        // Cache only distance rejection. Turning in place must always recheck the frustum.
        if (_distantBody == body && eye.RelativeTo(_distantEye).LengthSquared() < 8*8) return;
        bool distant = true;
        int slot = _trail.First;
        for (int remaining = Count; remaining > 0;)
        {
            if (slot == Limit) slot = 0;
            int start = slot;
            ref readonly Chunk chunk = ref _trail.Group(start);
            slot += chunk.Length;
            remaining -= chunk.Length;
            if (_trail.Physical(start).Body != body) continue;
            Vector3 delta = chunk.Anchor.RelativeTo(eye);
            float reach = 96 + chunk.Radius;
            float distance2 = delta.LengthSquared();
            if (distance2 > (reach+8)*(reach+8)) continue;
            distant = false;
            if (distance2 > reach*reach) continue;
            Vector3 centre = Vector3.TransformNormal(delta, rotation);
            if (camera.IsSphereOutsideFrustum(new double3(centre.X,centre.Y,centre.Z), chunk.Radius+.86)) continue;
            _submitted += chunk.Length;
            DrawRange prev = _rangeCount > 0 ? _ranges[_rangeCount-1] : default;
            if (prev.Count != 0 && prev.Start+prev.Count == start)
                _ranges[_rangeCount-1] = new(prev.Start, prev.Count+chunk.Length);
            else
                _ranges[_rangeCount++] = new(start, chunk.Length);
        }
        _distantBody = distant ? body : null;
        _distantEye = eye;
    }

    private static void Draw(CommandBuffer command)
    {
        using var cpu = Profile.Cpu(1);
        _rangeCount = _submitted = 0;
        try
        {
            CheckWorld();
            if (!Enabled || Count == 0 || Program.OffscreenTarget is not { } target
                || target.DepthImage is not { HasStencil: true } depth || target.ColorImage is not { } colour) return;
            Camera camera = Program.MainViewport.GetCamera();
            if (camera.GetEffectiveNearbyCelestial() is not { } body) return;
            doubleQuat q = body.GetCcf2Cce();
            double3 ccf = (-camera.GetPositionEgo(body)).Transform(q.Inverse());
            var eye = new Point(ccf.X,ccf.Y,ccf.Z);
            var r = Matrix4x4.CreateFromQuaternion(new Quaternion((float)q.X,(float)q.Y,(float)q.Z,(float)q.W));
            Gather(camera, body.Id, eye, r);
            if (_rangeCount == 0) return;
            var renderer = Program.GetRenderer();
            if (_renderer != null && !_renderer.Matches(renderer,colour,depth)) Release();
            _renderer ??= new PrintRenderer(renderer,colour.Format,depth.Format,Limit);
            using (Profile.Cpu(3))
                _bytes += _renderer.Sync(_trail) * Unsafe.SizeOf<PrintRenderer.Instance>();
            var high = eye.RelativeTo(default);
            var low = eye.RelativeTo(new Point(high.X,high.Y,high.Z));
            var view = new PrintRenderer.View
            {
                EyeHighAtlas = new(high.X, high.Y, high.Z, _renderer.Atlas),
                EyeLow = new(low.X, low.Y, low.Z, 0),
                X = new(r.M11,r.M12,r.M13,0), Y = new(r.M21,r.M22,r.M23,0), Z = new(r.M31,r.M32,r.M33,0),
            };
            using (Profile.Cpu(4))
            using (Profile.Gpu(0,command))
                _renderer.Record(command,target,depth,colour,_ranges.AsSpan(0,_rangeCount),view);
            _draws += _rangeCount;
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static void Release()
    {
        if (_renderer is not { } renderer) return;
        _renderer = null;
        try
        {
            Program.GetRenderer().Device.WaitIdle();
            renderer.Dispose();
        }
        catch (Exception ex) { Log("renderer cleanup", ex); }
    }

    private static void Log(string message, Exception ex) => Console.WriteLine($"one-small-step: {message}: {ex}");

    private static void Fault(Exception ex)
    {
        if (_fault != null) return;
        _fault = ex.Message;
        DecalPassHook.Active = false;
        Log("disabled",ex);
    }

    public static bool TryGetPose(int newestOffset, string body, out double3 point, out double3 normal, out double3 forward, out int tile)
    {
        point = normal = forward = default;
        tile = 0;
        if ((uint)newestOffset >= Count) return false;
        ref readonly Print p = ref _trail[Count-1-newestOffset];
        if (body != p.Body) return false;
        point = new(p.Centre.X, p.Centre.Y, p.Centre.Z);
        normal = new(p.Normal.X, p.Normal.Y, p.Normal.Z);
        forward = new(p.Forward.X, p.Forward.Y, p.Forward.Z);
        tile = p.Tile;
        return true;
    }

    public static JsonObject State() => new()
    {
        ["enabled"] = Enabled, ["fault"] = _fault, ["limit"] = Limit, ["saveLimit"] = SaveLimit,
        ["count"] = Count, ["submitted"] = _submitted, ["ranges"] = _rangeCount, ["draws"] = _draws, ["uploadedBytes"] = _bytes,
        ["scuffs"] = _scuffs, ["scuffTile"] = _lastScuff,
        ["scuffLayout"] = Print.LayoutOf(_lastScuff),
        ["impactSpeed"] = _downward, ["slideSpeed"] = _sideways,
        ["landings"] = _landings, ["left"] = _left, ["right"] = _right, ["rejected"] = _rejected, ["save"] = _save, ["load"] = _load,
        ["fullPercent"] = FullPercent,
        ["managedBytes"] = Limit * (Unsafe.SizeOf<Chunk>() + 2*sizeof(long) + Unsafe.SizeOf<Wear>() + Unsafe.SizeOf<Print>() + Unsafe.SizeOf<DrawRange>())
            + _trail.Changes.Words.Length * sizeof(ulong) * (1 + (_renderer?.FrameSlots ?? 0)),
        ["gpuInstanceBytes"] = Limit * Unsafe.SizeOf<PrintRenderer.Instance>() * (_renderer?.FrameSlots ?? 0),
        ["profiler"] = Profile.Report(["sample","draw","cull","upload","submit"],["draw"]),
    };
}
