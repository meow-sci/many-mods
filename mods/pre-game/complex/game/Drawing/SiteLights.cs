using System;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.PreGame.Complex.Core;

namespace MeowSci.PreGame.Complex.Drawing;

/// <summary>
/// The site's lamps and room lights (docs/complex/integration.md, "Lights"), from scene.json's light table, handed to the
/// game's clustered light system with <c>Program.LightSystem.CreateLightInstance</c> per viewport and frame, as
/// <c>LightModule.UpdateRenderData</c> does for a part. The nearest <see cref="MostLights"/> to the camera are sent; when
/// more compete, the farthest of those fade out over the last 15 % of the distance so that none pops. Outdoor (night)
/// lights fade in as the sun goes down (sun height 6 to -4 degrees at the site), indoor lights shine day and night at
/// <see cref="IndoorByDay"/> by day, "always" lights (screens, signs) always; every light fades out between
/// <see cref="FadeStart"/> and <see cref="FadeEnd"/> from the camera. Called from the renderer's postfix; allocates nothing.
/// </summary>
internal sealed class SiteLights
{
    internal const int MostLights = 48;
    internal const float IndoorByDay = 0.35f;
    internal const double FadeStart = 1500, FadeEnd = 2500;

    private readonly SceneLight[] _lights;
    private readonly double3[] _pos;
    private readonly double3[] _dir;
    private readonly float[] _outer, _inner;
    private readonly double[] _distance;
    private readonly int[] _chosen = new int[MostLights];

    public SiteLights(SceneFile scene)
    {
        int n = scene.Lights.Count;
        _lights = new SceneLight[n];
        _pos = new double3[n];
        _dir = new double3[n];
        _outer = new float[n];
        _inner = new float[n];
        _distance = new double[n];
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
        }
    }

    public int Count => _lights.Length;

    /// <summary>Lights sent last frame.</summary>
    public int Sent { get; private set; }

    /// <summary>The night factor last frame: 0 by day, 1 at night.</summary>
    public float Night { get; private set; }

    public void Clear() => Sent = 0;

    public void Add(IViewport viewport, Camera camera, double3 cameraSite, double3 origin, double3 east, double3 north, double3 up)
    {
        Sent = 0;
        if (_lights.Length == 0) return;

        float night = 1f;
        if (Universe.WorldSun != null)
        {
            double3 sun = camera.GetPositionEgo(Universe.WorldSun).Normalized();
            double elevation = Math.Asin(Math.Clamp(double3.Dot(sun, up), -1.0, 1.0)) * 180.0 / Math.PI;
            night = (float)Math.Clamp((6.0 - elevation) / 10.0, 0.0, 1.0);
        }
        Night = night;

        for (int i = 0; i < _pos.Length; i++) _distance[i] = (_pos[i] - cameraSite).Length();
        int count = ZoneChoice.Nearest(_distance, _chosen);
        double cut = double.MaxValue;
        if (_lights.Length > MostLights)
            for (int k = 0; k < count; k++) cut = k == 0 ? _distance[_chosen[k]] : Math.Max(cut, _distance[_chosen[k]]);

        int sent = 0;
        for (int k = 0; k < count; k++)
        {
            int i = _chosen[k];
            var l = _lights[i];
            double d = _distance[i];
            double factor = Math.Clamp((FadeEnd - d) / (FadeEnd - FadeStart), 0.0, 1.0);
            if (cut < double.MaxValue) factor *= Math.Clamp((cut - d) / (0.15 * cut), 0.0, 1.0);
            factor *= l.When switch
            {
                SceneLightWhen.Night => night,
                SceneLightWhen.Indoor => IndoorByDay + (1 - IndoorByDay) * night,
                _ => 1.0,
            };
            if (factor <= 0.001) continue;
            double3 p = origin + east * _pos[i].X + north * _pos[i].Y + up * _pos[i].Z;
            var color = new float3(l.Color.X, l.Color.Y, l.Color.Z);
            float intensity = (float)(l.Intensity * factor);
            Light light;
            if (l.Kind == SceneLightKind.Spot)
            {
                double3 dir = east * _dir[i].X + north * _dir[i].Y + up * _dir[i].Z;
                light = Light.CreateSpotLight(p, dir, l.Range, _outer[i], _inner[i], color, intensity, ELightFlags.None);
            }
            else light = Light.CreatePointLight(p, l.Range, color, intensity, ELightFlags.None);
            Program.LightSystem.CreateLightInstance(light, viewport);
            sent++;
        }
        Sent = sent;
    }
}
