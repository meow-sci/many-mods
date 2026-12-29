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
    private static readonly ProfilerRows Profile = new(["OneSmallStep.Sample", "OneSmallStep.Draw"], ["One Small Step"]);
    private static Trail _trail = new();
    private static PrintRenderer.Instance[] _instances = [];
    private static PrintRenderer? _renderer;
    private static ushort[] _near = [];
    private static int _nearCount;
    private static string? _nearBody;
    private static Point _nearEye;
    private static CelestialSystem? _world;
    private static bool _started;
    private static long _draws, _bytes;
    private static int _visible;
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
            _trail.Resize(retain);
            _nearBody = null;
            _near = new ushort[retain];
            _instances = new PrintRenderer.Instance[retain];
            Release();
            _visible = 0;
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
        _visible = _previousTile = 0;
        _nearBody = null;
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

    // Cache conservative candidates until the observer travels 8 m or the ring changes.
    // Far-away history costs a single distance check per frame, with no spatial index to maintain.
    private static void Gather(string body, Point eye)
    {
        if (body == _nearBody && eye.RelativeTo(_nearEye).LengthSquared() < 8*8) return;
        _nearEye = eye;
        _nearBody = body;
        _nearCount = 0;
        for (int i = 0; i < Count; i++)
        {
            ref readonly Print p = ref _trail[i];
            if (p.Body == body && p.Centre.RelativeTo(eye).LengthSquared() <= 104*104)
                _near[_nearCount++] = (ushort)i;
        }
    }

    private static void Draw(CommandBuffer command)
    {
        using var cpu = Profile.Cpu(1);
        _visible = 0;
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
            Gather(body.Id, eye);
            if (_nearCount == 0) return;
            var rotation = Matrix4x4.CreateFromQuaternion(new Quaternion((float)q.X,(float)q.Y,(float)q.Z,(float)q.W));
            for (int i = 0; i < _nearCount; i++)
            {
                ref readonly Print p = ref _trail[_near[i]];
                Vector3 delta = p.Centre.RelativeTo(eye);
                float distance2 = delta.LengthSquared();
                if (distance2 > 96*96) continue;
                Vector3 centre = Vector3.TransformNormal(delta, rotation);
                if (camera.IsSphereOutsideFrustum(new double3(centre.X,centre.Y,centre.Z), .24)) continue;
                if (_visible == 0)
                {
                    var renderer = Program.GetRenderer();
                    if (_renderer != null && !_renderer.Matches(renderer,colour,depth)) Release();
                    _renderer ??= new PrintRenderer(renderer,colour.Format,depth.Format,Limit);
                }
                Vector3 forward = Vector3.TransformNormal(p.Forward,rotation);
                Vector3 normal = Vector3.TransformNormal(p.Normal,rotation);
                float fade = Math.Min(1f,(96*96-distance2)/(96*96-72*72));
                _instances[_visible++] = new PrintRenderer.Instance
                {
                    Wear = _trail.WearAt(_near[i]),
                    CentreTile = Vector(centre,p.Tile), RightOpacity = Vector(Vector3.Cross(forward,normal),fade),
                    ForwardAtlas = Vector(forward,_renderer!.Atlas), Normal = Vector(normal,0),
                };
            }
            if (_visible == 0) return;
            using (Profile.Gpu(0,command))
                _renderer!.Record(command,target,depth,colour,_instances.AsSpan(0,_visible));
            _draws++;
            _bytes += _visible * Unsafe.SizeOf<PrintRenderer.Instance>();
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static float4 Vector(Vector3 p, float w) => new(p.X,p.Y,p.Z,w);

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
        ["count"] = Count, ["visible"] = _visible, ["draws"] = _draws, ["uploadedBytes"] = _bytes,
        ["left"] = _left, ["right"] = _right, ["rejected"] = _rejected, ["save"] = _save, ["load"] = _load,
        ["fullPercent"] = FullPercent, ["candidates"] = _nearBody == null ? 0 : _nearCount,
        ["managedBytes"] = Limit * (sizeof(ushort) + 2*sizeof(long) + Unsafe.SizeOf<Wear>() + Unsafe.SizeOf<Print>() + Unsafe.SizeOf<PrintRenderer.Instance>()),
        ["gpuInstanceBytes"] = Limit * Unsafe.SizeOf<PrintRenderer.Instance>() * (_renderer?.FrameSlots ?? 0),
        ["profiler"] = Profile.Report(["sample","draw"],["draw"]),
    };
}
