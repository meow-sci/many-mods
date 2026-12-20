using System.Diagnostics;
using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using KsaAgent.Protocol;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

/// <summary>Only the opt-in studio profile patches rendering. The scene has no vehicle or simulation objects.</summary>
internal static class Studio
{
    private static bool _installed;
    private static StudioAssets? _assets;
    private static StudioView? _view;
    private static string? _fault;
    private static JsonObject? _request;
    private static JsonObject _defaults = [];
    private static double4x4 _assetToEgo;
    private static long _frames, _generation;
    private static double _loadMs;
    private static double _originalFov;
    private static readonly List<StudioSlot> Slots = [];

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod Own(string method) => new(typeof(Studio), method);
        harmony.Patch(AccessTools.Method(typeof(DeviceMeshInterleaved.Shared), "BuildBuffers"),
            prefix: new HarmonyMethod(typeof(StudioAssets), nameof(StudioAssets.Reserve)));
        harmony.Patch(AccessTools.Method(typeof(Camera), nameof(Camera.OnFrame)), prefix: Own(nameof(Position)));
        harmony.Patch(AccessTools.Method(typeof(Program), nameof(Program.UpdateShaderData)), postfix: Own(nameof(Illuminate)));
        harmony.Patch(AccessTools.Method(typeof(PartModelRenderer), nameof(PartModelRenderer.UpdateRenderData)),
            prefix: Own(nameof(Submit)));
        harmony.Patch(AccessTools.Method(typeof(StaticObjectRenderer), "WriteCommandsColor"),
            prefix: Own(nameof(StartStaticPass)), finalizer: Own(nameof(EndStaticPass)));
        harmony.Patch(AccessTools.Method(typeof(Program), nameof(Program.Dispose)), prefix: Own(nameof(Release)));
        harmony.Patch(AccessTools.Method(typeof(GameSettings), nameof(GameSettings.ShowStars)), postfix: Own(nameof(Stars)));
        harmony.Patch(AccessTools.Method(typeof(GameSettings), nameof(GameSettings.ShowVesselInCascadeShadows)),
            postfix: Own(nameof(Shadows)));
        _installed = true;
    }

    private static void RequireHost()
    {
        Flight();
        if (!_installed || !StudioAssets.Ready || !Bridge.AtSimPointNow || Universe.WorldSun == null)
            throw new BridgeException(BridgeProtocol.Errors.NotReady, "Launch with --profile studio in Sol. Check the bridge log for patch failures.");
        if (Program.MainViewport.Mode != CameraMode.Orbit)
            throw new BridgeException(BridgeProtocol.Errors.NotReady, "Studio requires camera.mode mode=Orbit.");
    }

    [BridgeCommand("studio.load", "Read or replace a preview scene in the running studio. No arguments reload the last scene.",
        Params = ["path:string - scene JSON file relative to the repository or absolute, assets resolve beside it",
            "models:array - inline models with paths relative to the repository", "view:object - inline scene defaults",
            "lights:array - native Point and Spot emitters"])]
    public static object Load(CommandContext context)
    {
        RequireHost();
        var timer = Stopwatch.StartNew();
        var next = new StudioAssets(1 - (_assets?.Bank ?? 1));
        var request = context.Params.Count == 0 ? _request ?? throw CommandContext.Invalid("path", "a scene file") : context.Params;
        try
        {
            var scene = request;
            string directory = Environment.GetEnvironmentVariable("KSA_AGENT_STUDIO_ROOT") ?? Environment.CurrentDirectory;
            if (request["path"] is { } file)
            {
                string path = Path.GetFullPath(file.GetValue<string>(), directory);
                scene = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                directory = Path.GetDirectoryName(path)!;
            }
            next.Load(directory, scene["models"] as JsonArray ?? throw CommandContext.Invalid("models", "an array"),
                scene["lights"]?.AsArray());
            var defaults = scene["view"]?.AsObject() ?? [];
            var view = new StudioView(next, defaults);
            // PartModel.Get caches templates by key for the process. Reuse slots, detaching old references.
            while (Slots.Count < next.Draws.Count) Slots.Add(new StudioSlot(Slots.Count));
            for (int i = 0; i < next.Draws.Count; i++) Slots[i].Prepare(next.Draws[i].Kind);
            if (_assets == null) _originalFov = Degrees(Program.MainViewport.GetCamera().GetFieldOfView());
            Detach();
            for (int i = 0; i < next.Draws.Count; i++) Slots[i].Attach(next.Draws[i]);
            _assets = next;
            _view = view;
            _defaults = defaults;
            _request = request;
            _frames = 0;
            _fault = null;
            _generation++;
            _loadMs = timer.Elapsed.TotalMilliseconds;
        }
        catch (Exception error)
        {
            next.Dispose();
            throw new BridgeException(BridgeProtocol.Errors.InvalidParams, "Could not load preview: " + error.GetBaseException().Message);
        }
        return State(context);
    }

    [BridgeCommand("studio.view", "Set a fresh view over the scene defaults. Angles in degrees, distances in metres unless marked.",
        Params = ["preset:string - isolated, transit or earth/luna/mars followed by -surface, -orbit or -shadow",
            "azimuth:number", "elevation:number", "roll:number", "distance:number", "fov:number", "eye:array", "target:array", "up:array",
            "sunAzimuth:number", "sunElevation:number", "distanceAu:number", "irradiance:number - multiplier vs KSA sunlight",
            "altitude:number", "site:number - rotation about sun axis", "stars:boolean", "shadows:boolean - vessel cascade shadows",
            "actuation:number - 0 to 360 degrees of clip travel", "playback:number - speed multiplier, zero holds pose",
            "lightsOn:boolean", "emission:boolean", "lightShadows:boolean", "lightScale:number", "lightColor:array", "glass:boolean"])]
    public static object View(CommandContext context)
    {
        RequireHost();
        if (_assets == null) throw new BridgeException(BridgeProtocol.Errors.NotReady, "Call studio.load first.");
        var args = _defaults.DeepClone().AsObject();
        foreach (var (key, value) in context.Params) args[key] = value?.DeepClone();
        _view = new StudioView(_assets, args);
        _frames = 0;
        _fault = null;
        return State(context);
    }

    [BridgeCommand("studio.state", "Preview status, bounds, counts and frames submitted since last load/view.")]
    public static object State(CommandContext context) => new
    {
        enabled = _installed && StudioAssets.Ready, active = _assets != null, fault = _fault,
        frames = _frames, generation = _generation, loadMs = Math.Round(_loadMs, 2),
        models = _assets?.Draws.Count, vertices = _assets?.Vertices, triangles = _assets?.Indices / 3, textures = _assets?.TextureCount,
        stars = _view?.Stars, shadows = _view?.Shadows, slots = Slots.Count,
        clips = _assets?.ClipCount, animated = _assets?.Draws.Count(x => x.Motion.Animated),
        lights = _assets?.Lights.Count, spots = _assets?.Lights.Count(x => x.Spot),
        glassModels = _assets?.Draws.Count(x => x.Kind == StudioAssets.RenderKind.Glass),
        staticModels = _assets?.Draws.Count(x => x.Kind == StudioAssets.RenderKind.Static),
        staticFallback = _assets?.StaticFallback != null && Program.MainViewport.GetCamera().NearbyCelestial == null,
        registeredClips = KeyframeAnimationData.InstanceLookup.Count,
        lightsOn = _view?.LightsOn, emission = _view?.Emission, lightShadows = _view?.LightShadows,
        glass = _view?.Glass, actuation = _view?.Phase * 360, playback = _view?.Playback,
        lightScale = _view?.LightScale, lightColor = _view == null ? null : V(double3.Unpack(_view.LightColor)),
        boundTextures = _installed && Program.IsLoaded ? Program.Instance.BindlessTextures.TextureCount : (int?)null,
        center = _assets == null ? null : V(_assets.Center, 6), radius = _assets?.Radius,
        preset = _view?.Preset, eye = _view == null ? null : V(_view.Eye, 6),
        target = _view == null ? null : V(_view.Target, 6), fov = _view?.Fov,
        sunAzimuth = _view?.SunAzimuth, sunElevation = _view?.SunElevation,
        distanceAu = _view?.DistanceAu, irradiance = _view?.Irradiance
    };

    [BridgeCommand("studio.pose", "Sample model positions, local +Z axes and light directions in scene coordinates.")]
    public static object Pose(CommandContext context)
    {
        if (_assets == null || _view == null) throw new BridgeException(BridgeProtocol.Errors.NotReady, "Call studio.load first.");
        var view = _view;
        double elapsed = view.Elapsed;
        return new
        {
            models = _assets.Draws.Select(draw =>
            {
                var pose = draw.Motion.Sample(view.Phase, elapsed);
                return new
                {
                    key = draw.Motion.Key, animated = draw.Motion.Animated, renderer = draw.Kind.ToString(),
                    origin = V(double3.Transform(double3.Zero, pose), 7),
                    forward = V(double3.TransformNormal(double3.UnitZ, pose).Normalized(), 7)
                };
            }).ToArray(),
            lights = _assets.Lights.Select(emitter =>
            {
                var light = emitter.Evaluate(view, elapsed, double4x4.Identity);
                return new
                {
                    type = light.Type.ToString(), origin = V(light.Position, 7), direction = V(light.Direction, 7),
                    rgb = V(double3.Unpack(light.Color), 6), range = light.Range, intensity = view.LightsOn ? light.Intensity : 0,
                    innerAngle = Degrees(light.InnerAngle), outerAngle = Degrees(light.OuterAngle)
                };
            }).ToArray()
        };
    }

    [BridgeCommand("studio.clear", "Release preview textures, geometry and camera control.")]
    public static object Clear(CommandContext context)
    {
        RequireHost();
        if (_assets != null) Program.MainViewport.GetCamera().SetFieldOfView((float)_originalFov);
        Release();
        return State(context);
    }

    private static void Release()
    {
        if (_assets == null) return;
        try
        {
            Program.GetRenderer().Device.WaitIdle();
            Detach();
            _frames = 0;
            _view = null;
            _fault = null;
        }
        catch (Exception error) { Fault(error); }
    }

    private static void Detach()
    {
        if (_assets == null) return;
        foreach (var slot in Slots) slot.Detach();
        _assets.Dispose();
        _assets = null;
    }

    private static void Fault(Exception error)
    {
        _fault = error.Message;
        BridgeLog.Error("preview renderer", error);
    }

    private static bool Active => _view != null && _fault == null && !Program.EditorFlag &&
        Program.MainViewport.Mode == CameraMode.Orbit;

    private static void Stars(ref bool __result)
    {
        if (Active) __result = _view!.Stars;
    }

    private static void Shadows(ref bool __result)
    {
        if (Active) __result = _view!.Shadows;
    }

    // Camera.OnFrame runs after its controller and before rebuilding matrices and terrain visibility.
    private static void Position(Camera __instance)
    {
        try
        {
            if (Active && ReferenceEquals(__instance, Program.MainViewport.GetCamera()))
                _assetToEgo = _view!.Pose(__instance);
        }
        catch (Exception error) { Fault(error); }
    }

    private static void Illuminate(IViewport viewport, UboLightingData[] ____lightingData, ref double3 ____sunPositionEgo)
    {
        try
        {
            if (!Active || !ReferenceEquals(viewport, Program.MainViewport)) return;
            ref var data = ref ____lightingData[viewport.ShaderSlot];
            ____sunPositionEgo = ____sunPositionEgo.Normalized() * (_view!.DistanceAu * StudioView.Au);
            data.SunPositionRadius = new float4(float3.Pack(____sunPositionEgo), data.SunPositionRadius.W);
            // MeshIndirect.frag uses unit direct attenuation. Supply distance falloff exactly once.
            data.SunColor = new float4(data.SunColor.XYZ * (float)_view.Irradiance, data.SunColor.W);
        }
        catch (Exception error) { Fault(error); }
    }

    // The native static colour pass returns before drawing if no body is near the camera.
    // Supply an airless reference only during that call. Restore even if recording fails.
    private static void StartStaticPass(IViewport viewport, StaticObjectModel.DrawBucket bucket, out Camera? __state)
    {
        __state = null;
        if (!Active || _assets?.StaticFallback is not { } fallback || bucket == StaticObjectModel.DrawBucket.OpaqueTerrain ||
            !ReferenceEquals(viewport, Program.MainViewport)) return;
        var camera = viewport.GetCamera();
        if (camera.NearbyCelestial != null) return;
        __state = camera;
        camera.NearbyCelestial = fallback;
    }

    private static void EndStaticPass(Camera? __state)
    {
        if (__state != null) __state.NearbyCelestial = null;
    }

    private static void Submit(IViewport viewport, int frameIndex)
    {
        try
        {
            if (!Active || !ReferenceEquals(viewport, Program.MainViewport)) return;
            double elapsed = _view!.Elapsed;
            for (int i = 0; i < _assets!.Draws.Count; i++)
                Slots[i].Submit(_assets.Draws[i], _view, elapsed, _assetToEgo, viewport, frameIndex);
            if (_view.LightsOn)
                foreach (var emitter in _assets.Lights)
                    Program.LightSystem.CreateLightInstance(emitter.Evaluate(_view, elapsed, _assetToEgo), viewport);
            _frames++;
        }
        catch (Exception error) { Fault(error); }
    }
}
