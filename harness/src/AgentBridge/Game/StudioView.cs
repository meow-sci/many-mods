using System.Diagnostics;
using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal.Numerics;
using KSA;
using static AgentBridge.Game.GameAccess;

namespace AgentBridge.Game;

/// <summary>Asset-local +Y is up. Bearing zero sees the +Z face. Angles on the wire are degrees.</summary>
internal sealed class StudioView
{
    internal const double Au = 149597870700;
    internal readonly string Preset;
    internal readonly bool Stars, Shadows;
    internal readonly bool LightsOn, Emission, LightShadows, Glass;
    internal readonly float3 LightColor;
    internal readonly float LightScale;
    internal readonly double Phase, Playback;
    private readonly long _start = Stopwatch.GetTimestamp();
    internal double Elapsed => Playback == 0 ? 0 : Stopwatch.GetElapsedTime(_start).TotalSeconds * Playback;
    internal readonly double3 Target, Eye;
    internal readonly double Fov, DistanceAu, Irradiance, SunAzimuth, SunElevation;
    private readonly double3 _up;
    private readonly Celestial? _body;
    private readonly double _altitude, _site;
    private readonly bool _surface;

    internal StudioView(StudioAssets assets, JsonObject args)
    {
        var c = new CommandContext("studio.view", args);
        double Number(string key, double fallback, double min, double max)
        {
            double n = c.Num(key, fallback);
            return double.IsFinite(n) && min <= n && n <= max ? n : throw CommandContext.Invalid(key, $"between {min} and {max}");
        }

        Preset = c.Str("preset", "isolated")!.ToLowerInvariant();
        Stars = c.Flag("stars", Preset != "isolated");
        Shadows = c.Flag("shadows", true);
        LightsOn = c.Flag("lightsOn", true);
        Emission = c.Flag("emission", LightsOn);
        LightShadows = c.Flag("lightShadows", true);
        Glass = c.Flag("glass", true);
        LightColor = StudioLight.Color(c, "lightColor");
        LightScale = (float)Number("lightScale", 1, 0, 1000);
        Phase = Number("actuation", 0, 0, 360) / 360;
        Playback = Number("playback", 0, 0, 16);
        if (Preset is not ("isolated" or "transit"))
        {
            var parts = Preset.Split('-');
            if (parts.Length != 2 || parts[0] is not ("earth" or "luna" or "mars") ||
                parts[1] is not ("surface" or "orbit" or "shadow"))
                throw CommandContext.Invalid("preset", "isolated, transit or earth/luna/mars followed by -surface, -orbit or -shadow");
            _surface = parts[1] == "surface";
            _body = BodyFor(new CommandContext("studio.view", new JsonObject { ["body"] = parts[0] }), "body", null);
        }
        Fov = Number("fov", 32, 1, 150);
        Target = c.Vec3("target") is { } t ? ToDouble3(t) : assets.Center;
        double azimuth = Radians(Number("azimuth", 35, -36000, 36000));
        double elevation = Radians(Number("elevation", 20, -90, 90));
        double distance = Number("distance", Math.Max(0.15 + assets.Radius, assets.Radius * 1.07 / Math.Sin(Radians(Fov / 2))), 0.101, 1e7);
        Eye = c.Vec3("eye") is { } e ? ToDouble3(e) : Target + Direction(azimuth, elevation) * distance;
        if (!(Target.Length() < 1e7 && Eye.Length() < 1e7 && (Target - Eye).Length() > 0.1))
            throw CommandContext.Invalid("eye", "a finite position over 0.1 m from target");
        var forward = (Target - Eye).Normalized();
        var up = c.Vec3("up") is { } u ? ToDouble3(u) :
            Math.Abs(forward.Y) > 0.999999 ? Direction(azimuth, 0) * Math.Sign(forward.Y) : double3.UnitY;
        if (!(up.Length() < 1e7 && double3.Cross(forward, up).Length() > 1e-8))
            throw CommandContext.Invalid("up", "a direction independent of the view direction");
        _up = up.Normalized().Transform(QuaternionEx.CreateFromAxisAngle(forward, Radians(Number("roll", 0, -36000, 36000))));

        SunAzimuth = Number("sunAzimuth", 55, -36000, 36000);
        SunElevation = Number("sunElevation", Preset.EndsWith("-shadow", StringComparison.Ordinal) ? -90 : 35, -90, 90);
        _site = Radians(Number("site", 0, -36000, 36000));
        DistanceAu = Number("distanceAu", _body?.Id == "Mars" ? 1.524 : 1, 0.01, 1000);
        Irradiance = Number("irradiance", 1 / (DistanceAu * DistanceAu), 0, 1e4);
        _altitude = Number("altitude", _surface ? Math.Max(1, distance + assets.Radius) :
            _body?.Id == "Luna" ? 100000 : 400000, 0, 1e8);
    }

    private static double3 Direction(double a, double e) =>
        new(Math.Sin(a) * Math.Cos(e), Math.Sin(e), Math.Cos(a) * Math.Cos(e));

    /// <summary>
    /// Rotate the whole set and choose a site about the actual sun axis, keeping clouds, transmittance,
    /// celestial occlusion and shadow maps aligned. Recompute per frame as the planets move.
    /// </summary>
    internal double4x4 Pose(Camera camera)
    {
        var solar = Universe.WorldSun!.GetPositionEcl();
        var s = _body == null ? double3.UnitZ : (solar - _body.GetPositionEcl()).Normalized();
        var reference = Math.Abs(s.Z) < 0.99 ? double3.UnitZ : double3.UnitY;
        var tangent = double3.Cross(reference, s).Normalized().Transform(QuaternionEx.CreateFromAxisAngle(s, _site));
        var right = double3.Cross(tangent, s);
        double a = Radians(SunAzimuth), e = Radians(SunElevation);
        var up = s * Math.Sin(e) + tangent * Math.Cos(e);
        var horizontal = s * Math.Cos(e) - tangent * Math.Sin(e);
        var x = right * Math.Cos(a) + horizontal * Math.Sin(a);
        var z = horizontal * Math.Cos(a) - right * Math.Sin(a);
        double3 Rotate(double3 p) => x * p.X + up * p.Y + z * p.Z;

        var center = solar - s * (DistanceAu * Au);
        if (_body != null)
        {
            double height = _surface ? _body.GetTerrainHeightFromDirCce(up) : 0;
            if (_body.Id == "Earth") height = Math.Max(0, height);
            center = _body.GetPositionEcl() + up * (_body.MeanRadius + height + _altitude);
        }
        camera.SetFieldOfView((float)Fov);
        camera.PositionEcl = center + Rotate(Eye);
        camera.LocalRotation = Camera.LookAtRotation(Rotate(Target - Eye), Rotate(_up));
        var offset = -Rotate(Eye);
        return new double4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0,
            offset.X, offset.Y, offset.Z, 1);
    }
}
