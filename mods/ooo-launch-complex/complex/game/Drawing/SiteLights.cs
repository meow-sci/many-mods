using System;
using System.Diagnostics;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>
/// The site's lamps and room lights (docs/complex/integration.md, "Lights"), from scene.json's light table, handed to the
/// game's clustered light system with <c>Program.LightSystem.CreateLightInstance</c> per viewport and frame, as
/// <c>LightModule.UpdateRenderData</c> does for a part. Called from the renderer's postfix; allocates nothing per frame.
/// <list type="bullet">
/// <item>By day nothing outdoors is even looked at: one sun height check, and the night list is skipped whole. Each
/// outdoor lamp has its own switch-on height (a photocell, 2 to 6 degrees) and comes up over the next 3 degrees.</item>
/// <item>Indoor lights by day: only those of the building the camera is in or right beside (and room lights outside any
/// bubble within <see cref="NearRoom"/>), at <see cref="IndoorByDay"/>. At dusk and night all compete, those of other
/// buildings at <see cref="OtherBuilding"/> of their weight.</item>
/// <item>The <see cref="MostLights"/> most important at the camera are sent: intensity x range² over distance², as the
/// game ranks its own forward lights. Inside a building, lights whose range ends far from the camera rank lower.
/// A light chosen last frame counts <see cref="Hold"/> times (hysteresis), and every light fades in and out over
/// <see cref="FadeSeconds"/> instead of popping. All fade out between <see cref="FadeStart"/> and <see cref="FadeEnd"/>
/// from the camera.</item>
/// <item><see cref="ComplexOptions.OutdoorGain"/> and <see cref="ComplexOptions.IndoorGain"/> scale every light live.</item>
/// </list>
/// </summary>
internal sealed class SiteLights
{
    // The clustered system takes 1024 a frame for everything (ClusteredLightSystem.MaxLights) and walks only the lights
    // of each cluster; the forward list (other viewports) keeps 256 and shades the 8 to 16 strongest.
    internal const int MostLights = 160;
    internal const int Fading = 32;
    internal const float IndoorByDay = 0.6f;
    internal const double FadeStart = 1500, FadeEnd = 2500;
    internal const double SwitchHigh = 6.0, SwitchLow = 2.0, SwitchRamp = 3.0;
    internal const double NearRoom = 25, Beside = 12;
    internal const float OtherBuilding = 0.3f, Hold = 1.3f, FadeSeconds = 0.6f;

    private readonly SceneLight[] _lights;
    private readonly double3[] _pos;
    private readonly double3[] _dir;
    private readonly float[] _outer, _inner;
    // Per light: intensity x range², the sun height (degrees) at which a night lamp switches on, its building (-1: none).
    private readonly double[] _weight;
    private readonly double[] _switch;
    private int[] _building;
    private readonly int[] _night, _indoor, _always;
    // Per light: fade, the factor when scored, the factor last used for submission, and the last chosen frame.
    private readonly float[] _shown, _scoredFactor, _submittedFactor;
    private readonly int[] _chosenIn;
    private int[] _active, _nextActive;
    private int _activeCount;
    private readonly int[] _heap = new int[MostLights];
    private readonly double[] _heapScore = new double[MostLights];
    private int _heapCount;
    // Buildings: centre, radius, top (layout.json: the VAB and the domes), resolved at the first frame.
    private double[] _bx = [], _by = [], _br = [], _btop = [];
    private bool _resolved;
    private int _frame;
    private long _lastTicks;
    // Lights on the platform ride it ("moves": "platform"): their place and direction at rest in the VAB.
    private readonly int[] _platform;
    private readonly int[] _dishBowl;
    private readonly double3[] _restPos, _restDir;

    public SiteLights(SceneFile scene)
    {
        int n = scene.Lights.Count;
        _lights = new SceneLight[n];
        _pos = new double3[n];
        _dir = new double3[n];
        _outer = new float[n];
        _inner = new float[n];
        _weight = new double[n];
        _switch = new double[n];
        _building = new int[n];
        _shown = new float[n];
        _scoredFactor = new float[n];
        _submittedFactor = new float[n];
        _chosenIn = new int[n];
        _active = new int[n];
        _nextActive = new int[n];
        int nights = 0, indoors = 0;
        for (int i = 0; i < n; i++)
        {
            var l = scene.Lights[i];
            _lights[i] = l;
            _pos[i] = new double3(l.Position.X, l.Position.Y, l.Position.Z);
            var d = new double3(l.Direction.X, l.Direction.Y, l.Direction.Z);
            _dir[i] = d.Length() > 1e-9 ? d.Normalized() : new double3(0, 0, -1);
            // scene.json: full cone angles in degrees (Blender's spot size); the game: half angles in radians.
            _outer[i] = (float)(l.Outer * Math.PI / 360);
            _inner[i] = (float)(l.Inner * Math.PI / 360);
            _weight[i] = l.Intensity * (double)l.Range * l.Range;
            // a fixed scatter from the lamp's place, so that the same lamp always switches at the same moment
            uint h = (uint)(Math.Round(l.Position.X * 10) * 73856093) ^ (uint)(Math.Round(l.Position.Y * 10) * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            _switch[i] = SwitchLow + (SwitchHigh - SwitchLow) * (h & 0xffff) / 65535.0;
            _building[i] = -1;
            _chosenIn[i] = -1;
            if (l.When == SceneLightWhen.Night) nights++;
            else if (l.When == SceneLightWhen.Indoor) indoors++;
        }
        _night = new int[nights];
        _indoor = new int[indoors];
        _always = new int[n - nights - indoors];
        int a = 0, b = 0, c = 0;
        for (int i = 0; i < n; i++)
        {
            if (_lights[i].When == SceneLightWhen.Night) _night[a++] = i;
            else if (_lights[i].When == SceneLightWhen.Indoor) _indoor[b++] = i;
            else _always[c++] = i;
        }
        _platform = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(System.Linq.Enumerable.Range(0, n), i => _lights[i].Moves == "platform"));
        _dishBowl = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(System.Linq.Enumerable.Range(0, n), i => _lights[i].Moves == "dish-bowl"));
        _restPos = (double3[])_pos.Clone();
        _restDir = (double3[])_dir.Clone();
    }

    /// <summary>Share the lamps and their moving positions, but keep ranking and fade history per site camera.
    /// Otherwise a distant main camera clears another view's lights on every frame.</summary>
    internal SiteLights ForCamera()
    {
        if (!_resolved) Resolve();
        return new SiteLights(this);
    }

    private SiteLights(SiteLights source)
    {
        _lights = source._lights;
        _pos = source._pos;
        _dir = source._dir;
        _outer = source._outer;
        _inner = source._inner;
        _weight = source._weight;
        _switch = source._switch;
        _building = source._building;
        _night = source._night;
        _indoor = source._indoor;
        _always = source._always;
        _platform = source._platform;
        _dishBowl = source._dishBowl;
        _restPos = source._restPos;
        _restDir = source._restDir;
        _bx = source._bx;
        _by = source._by;
        _br = source._br;
        _btop = source._btop;
        _resolved = true;
        _shown = new float[Count];
        _scoredFactor = new float[Count];
        _submittedFactor = new float[Count];
        _chosenIn = new int[Count];
        _active = new int[Count];
        _nextActive = new int[Count];
    }

    /// <summary>Puts the platform's lights where the visible platform stands.</summary>
    public void PlacePlatform(MovingPose moving, PlatformPose pose)
    {
        foreach (int i in _platform)
        {
            var rest = _restPos[i];
            var p = moving.PlatformPoint(pose, new System.Numerics.Vector3((float)rest.X, (float)rest.Y, (float)rest.Z));
            moving.Platform(pose, System.Numerics.Vector3.Zero, 0, System.Numerics.Vector3.Zero, out _, out _, out _, out double turn);
            double c = Math.Cos(turn), s = Math.Sin(turn);
            var d = _restDir[i];
            _pos[i] = new double3(p.X, p.Y, p.Z);
            _dir[i] = new double3(c * d.X - s * d.Y, s * d.X + c * d.Y, d.Z);
        }
    }

    /// <summary>The aviation beacon moves with the telescope's focus cabin.</summary>
    internal void PlaceDish(DishControl dish, double3 pivot)
    {
        dish.Rotation(true, out double3 east, out double3 north, out double3 up);
        foreach (int i in _dishBowl)
        {
            double3 rest = _restPos[i] - pivot;
            double3 direction = _restDir[i];
            _pos[i] = pivot + east * rest.X + north * rest.Y + up * rest.Z;
            _dir[i] = east * direction.X + north * direction.Y + up * direction.Z;
        }
    }

    public int Count => _lights.Length;

    /// <summary>Lights sent last frame.</summary>
    public int Sent { get; private set; }

    public int DishLightsSent { get; private set; }

    internal double3? DishBeaconPosition => _dishBowl.Length == 0 ? null : _pos[_dishBowl[0]];

    /// <summary>Lights ranked last frame (0 outdoors by day).</summary>
    public int Ranked { get; private set; }

    /// <summary>The night factor last frame: 0 by day, 1 at night.</summary>
    public float Night { get; private set; }

    /// <summary>The sun's height at the site last frame, degrees.</summary>
    public double SunHeight { get; private set; }

    /// <summary>The building the camera is in or beside last frame (index into the layout's VAB and domes), or -1.</summary>
    public int CameraBuilding { get; private set; } = -1;

    public void Clear()
    {
        Sent = 0;
        DishLightsSent = 0;
        Ranked = 0;
        _activeCount = 0;
        Array.Clear(_shown);
    }

    private void Resolve()
    {
        _resolved = true;
        var layout = LaunchComplexSystem.Current?.Layout;
        if (layout == null) return;
        int nb = 1 + layout.Domes.Count;
        _bx = new double[nb]; _by = new double[nb]; _br = new double[nb]; _btop = new double[nb];
        _bx[0] = layout.Vab.Centre.X; _by[0] = layout.Vab.Centre.Y; _br[0] = layout.Vab.BulgeRadius; _btop[0] = layout.Vab.TopZ;
        int k = 1;
        foreach (var d in layout.Domes.Values)
        {
            _bx[k] = d.Centre.X; _by[k] = d.Centre.Y; _br[k] = d.Radius; _btop[k] = d.SphereZ + d.Radius;
            k++;
        }
        foreach (int i in _indoor) _building[i] = BuildingAt(_pos[i], 0.5);
    }

    private int BuildingAt(double3 p, double margin)
    {
        int best = -1;
        double bestGap = double.MaxValue;
        for (int b = 0; b < _bx.Length; b++)
        {
            if (p.Z > _btop[b]) continue;
            double gap = Math.Sqrt((p.X - _bx[b]) * (p.X - _bx[b]) + (p.Y - _by[b]) * (p.Y - _by[b])) - _br[b];
            if (gap < margin && gap < bestGap) { best = b; bestGap = gap; }
        }
        return best;
    }

    private void Offer(int i, double score)
    {
        if (_heapCount < MostLights)
        {
            int k = _heapCount++;
            while (k > 0)
            {
                int parent = (k - 1) >> 1;
                if (_heapScore[parent] <= score) break;
                _heap[k] = _heap[parent]; _heapScore[k] = _heapScore[parent];
                k = parent;
            }
            _heap[k] = i; _heapScore[k] = score;
            return;
        }
        if (score <= _heapScore[0]) return;
        int j = 0;
        while (true)
        {
            int l = 2 * j + 1;
            if (l >= MostLights) break;
            int r = l + 1;
            int m = r < MostLights && _heapScore[r] < _heapScore[l] ? r : l;
            if (_heapScore[m] >= score) break;
            _heap[j] = _heap[m]; _heapScore[j] = _heapScore[m];
            j = m;
        }
        _heap[j] = i; _heapScore[j] = score;
    }

    private void Score(int i, double3 cameraSite, float factor, double weight, double roomPriority)
    {
        double d = (_pos[i] - cameraSite).Length();
        factor *= (float)Math.Clamp((FadeEnd - d) / (FadeEnd - FadeStart), 0.0, 1.0);
        if (factor <= 0.001f) return;
        _scoredFactor[i] = factor;
        double score = _weight[i] * factor * weight / Math.Max(d * d, 1.0);
        if (roomPriority > 0)
        {
            // Local pools can light the room in view. Distant floods chiefly matter in outdoor views.
            double outsideReach = Math.Clamp((d - _lights[i].Range - 18) / 45, 0.0, 1.0);
            score *= 1 - 0.95 * roomPriority * outsideReach;
        }
        if (_chosenIn[i] == _frame - 1 && _shown[i] > 0) score *= Hold;
        // The manually switched observatory lights are few and should be reliable at night.
        // Reserve their places within the existing cap whenever they are in light draw range.
        if (_lights[i].SwitchGroup == "dish") score = double.MaxValue;
        Offer(i, score);
    }

    public void Add(IViewport viewport, Camera camera, double3 cameraSite, double3 origin, double3 east, double3 north, double3 up, bool dishLights)
    {
        Sent = 0;
        DishLightsSent = 0;
        if (_lights.Length == 0) return;
        if (!_resolved) Resolve();
        _frame++;
        long now = Stopwatch.GetTimestamp();
        float dt = _lastTicks == 0 ? 1f : (float)Math.Clamp((now - _lastTicks) / (double)Stopwatch.Frequency, 0.0, 0.25);
        _lastTicks = now;
        float step = dt / FadeSeconds;

        double elevation = -90;
        if (Universe.WorldSun != null)
        {
            double3 sun = camera.GetPositionEgo(Universe.WorldSun).Normalized();
            elevation = Math.Asin(Math.Clamp(double3.Dot(sun, up), -1.0, 1.0)) * 180.0 / Math.PI;
        }
        SunHeight = elevation;
        float night = (float)Math.Clamp((6.0 - elevation) / 10.0, 0.0, 1.0);
        Night = night;
        float outdoorGain = ComplexOptions.OutdoorGain, indoorGain = ComplexOptions.IndoorGain;

        int inside = -1;
        double nearest = double.MaxValue;
        for (int b = 0; b < _bx.Length; b++)
        {
            if (cameraSite.Z > _btop[b]) continue;
            double gap = Math.Sqrt((cameraSite.X - _bx[b]) * (cameraSite.X - _bx[b]) + (cameraSite.Y - _by[b]) * (cameraSite.Y - _by[b])) - _br[b];
            if (gap < Beside && gap < nearest) { inside = b; nearest = gap; }
        }
        CameraBuilding = inside;

        double roomPriority = Math.Clamp(-nearest / Beside, 0.0, 1.0);
        _heapCount = 0;
        foreach (int i in _always) Score(i, cameraSite, 1f, outdoorGain, roomPriority);
        float indoorFactor = IndoorByDay + (1 - IndoorByDay) * night;
        foreach (int i in _indoor)
        {
            int b = _building[i];
            bool own = b >= 0 ? b == inside : (_pos[i] - cameraSite).Length() < NearRoom;
            if (!own && night <= 0) continue;                          // by day: only the rooms the camera is at
            Score(i, cameraSite, indoorFactor, own ? indoorGain : indoorGain * OtherBuilding, roomPriority);
        }
        if (elevation < SwitchHigh)                                    // by day the lamps are not even looked at
            foreach (int i in _night)
            {
                if (!dishLights && _lights[i].SwitchGroup == "dish") continue;
                float f = (float)Math.Clamp((_switch[i] - elevation) / SwitchRamp, 0.0, 1.0);
                if (f <= 0) continue;
                Score(i, cameraSite, f, outdoorGain, roomPriority);
            }
        Ranked = _heapCount;

        // fade: the chosen come up, those that left go down and are sent until they are out
        int next = 0;
        for (int k = 0; k < _heapCount; k++)
        {
            int i = _heap[k];
            _chosenIn[i] = _frame;
            // Keep this factor while fading out, even when this light stops being eligible for scoring.
            _submittedFactor[i] = _scoredFactor[i];
            if (_shown[i] <= 0) _nextActive[next++] = i;
            _shown[i] = Math.Min(1f, _shown[i] + step);
        }
        for (int k = 0; k < _activeCount; k++)
        {
            int i = _active[k];
            if (_chosenIn[i] == _frame) { _nextActive[next++] = i; continue; }
            _shown[i] = Math.Max(0f, _shown[i] - step);
            if (_shown[i] > 0) _nextActive[next++] = i;
        }
        (_active, _nextActive) = (_nextActive, _active);
        _activeCount = next;

        int sent = 0, fading = 0;
        for (int k = 0; k < _activeCount; k++)
        {
            int i = _active[k];
            var l = _lights[i];
            bool dish = l.SwitchGroup == "dish";
            if (dish && !dishLights) continue;
            float gain = l.When == SceneLightWhen.Indoor ? indoorGain : outdoorGain;
            float intensity = l.Intensity * _submittedFactor[i] * _shown[i] * gain;
            if (intensity <= 0.001f) continue;
            if (_chosenIn[i] != _frame && ++fading > Fading) continue;
            double3 p = origin + east * _pos[i].X + north * _pos[i].Y + up * _pos[i].Z;
            var color = new float3(l.Color.X, l.Color.Y, l.Color.Z);
            Light light;
            if (l.Kind == SceneLightKind.Spot)
            {
                double3 dir = east * _dir[i].X + north * _dir[i].Y + up * _dir[i].Z;
                light = Light.CreateSpotLight(p, dir, l.Range, _outer[i], _inner[i], color, intensity, ELightFlags.None);
            }
            else light = Light.CreatePointLight(p, l.Range, color, intensity, ELightFlags.None);
            Program.LightSystem.CreateLightInstance(light, viewport);
            sent++;
            if (dish) DishLightsSent++;
        }
        Sent = sent;
    }
}
